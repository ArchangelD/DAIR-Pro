using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NAudio.Wave;

namespace DAIRPro;

// Models, session, and native thread pool are allocated only for an explicitly
// started session. The microphone is never opened by the recognizer.
internal sealed class TinyAsrRecognizer : IDisposable
{
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint VersionFn();
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr LoadFn(byte[] model,nuint modelLength,byte[] vad,nuint vadLength,[Out] byte[] error,nuint errorLength);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void FreeFn(IntPtr obj);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void ThreadsFn(IntPtr model,uint threads);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr SessionFn(IntPtr model,[MarshalAs(UnmanagedType.LPUTF8Str)] string language,IntPtr clock,uint beam,int lowCpu,[Out] byte[] error,nuint errorLength);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr PushFn(IntPtr session,float[] pcm,nuint n);
 IntPtr library,model,session;
 FreeFn? freeModel,freeSession;
 PushFn? push;
 T Load<T>(string name) where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library,name));
 static string Error(byte[] bytes)=>Encoding.UTF8.GetString(bytes,0,Array.IndexOf(bytes,(byte)0) is int p && p>=0?p:bytes.Length);
 static byte[] Inflate(string path)
 {
  using var file=File.OpenRead(path);using var gzip=new GZipStream(file,CompressionMode.Decompress);
  using var data=new MemoryStream();gzip.CopyTo(data);return data.ToArray();
 }
 internal TinyAsrRecognizer(string language)
 {
  var root=Path.Combine(AppContext.BaseDirectory,"Native","TinyASR");
  try
  {
   library=NativeLibrary.Load(Path.Combine(root,"tinyasr.dll"));
   if(Load<VersionFn>("tinyasr_version")()!=10)throw new NotSupportedException("TinyASR ABI version mismatch");
   freeModel=Load<FreeFn>("tinyasr_free");freeSession=Load<FreeFn>("tinyasr_session_free");
   var asr=Inflate(Path.Combine(root,"models","en-ru-uk.tzf.gz"));var vad=Inflate(Path.Combine(root,"models","silero_vad.onnx.gz"));
   var error=new byte[512];model=Load<LoadFn>("tinyasr_load")(asr,(nuint)asr.Length,vad,(nuint)vad.Length,error,(nuint)error.Length);
   if(model==IntPtr.Zero)throw new InvalidDataException(Error(error));
   Load<ThreadsFn>("tinyasr_set_threads")(model,(uint)Math.Min(2,Environment.ProcessorCount));
   Array.Clear(error);session=Load<SessionFn>("tinyasr_session_new")(model,language,IntPtr.Zero,4,1,error,(nuint)error.Length);
   if(session==IntPtr.Zero)throw new InvalidDataException(Error(error));
   push=Load<PushFn>("tinyasr_session_push");
  }catch{Dispose();throw;}
 }
 internal string[] Push(float[] pcm)
 {
  if(session==IntPtr.Zero||push is null)throw new ObjectDisposedException(nameof(TinyAsrRecognizer));
  return Committed(Marshal.PtrToStringUTF8(push(session,pcm,(nuint)pcm.Length)));
 }
 internal static string[] Committed(string? json)
 {
  if(string.IsNullOrEmpty(json))return [];
  using var doc=JsonDocument.Parse(json);var utterances=new List<string>();
  foreach(var item in doc.RootElement.EnumerateArray())
  {
   // Ignore partial and EOU events: never execute a moving hypothesis.
   if(item.GetProperty("type").GetString()!="commit")continue;
   var text=new StringBuilder();
   foreach(var word in item.GetProperty("words").EnumerateArray())
   {
    var part=word.GetProperty("text").GetString()??"";
    if(part.Length==0)continue;
    bool join=word.TryGetProperty("join",out var flag)&&flag.ValueKind==JsonValueKind.True;
    if(text.Length>0&&!join)text.Append(' ');
    text.Append(part);
   }
   if(text.ToString().Trim() is {Length:>0} sentence)utterances.Add(sentence);
  }
  return utterances.ToArray();
 }
 public void Dispose()
 {
  if(session!=IntPtr.Zero){freeSession!(session);session=IntPtr.Zero;}
  if(model!=IntPtr.Zero){freeModel!(model);model=IntPtr.Zero;}
  if(library!=IntPtr.Zero){NativeLibrary.Free(library);library=IntPtr.Zero;}
 }
}

internal interface IVoiceCapture:IDisposable
{
 void Start(Action<float[]> onSamples,Action<Exception?> onStopped);
}

// 16 kHz, mono PCM16 using the user's default Windows input. Audio is held
// only in RAM and never written to disk or sent over the network.
internal sealed class WindowsVoiceCapture:IVoiceCapture
{
 WaveInEvent? input;
 internal static float[] Decode(byte[] pcm,int count)
 {
  var samples=new float[count/2];
  for(int i=0;i<samples.Length;i++)samples[i]=(short)(pcm[i*2]|pcm[i*2+1]<<8)/32768f;
  return samples;
 }
 public void Start(Action<float[]> onSamples,Action<Exception?> onStopped)
 {
  if(input is not null)throw new InvalidOperationException("Voice input already running");
  input=new WaveInEvent{DeviceNumber=-1,WaveFormat=new WaveFormat(16000,16,1),BufferMilliseconds=100,NumberOfBuffers=3};
  input.DataAvailable+=(_,e)=>{if(e.BytesRecorded>0)onSamples(Decode(e.Buffer,e.BytesRecorded));};
  input.RecordingStopped+=(_,e)=>onStopped(e.Exception);
  input.StartRecording();
 }
 public void Dispose()
 {
  if(input is null)return;
  try{input.StopRecording();}finally{input.Dispose();input=null;}
 }
}

internal enum VoiceIntentKind{None,Search,Next,Previous,Pause,Resume,VolumeUp,VolumeDown,Favorite,Stop}
internal readonly record struct VoiceIntent(VoiceIntentKind Kind,string Text="")
{
 internal static string Normalize(string s)=>Regex.Replace(Regex.Replace(s.ToLowerInvariant().Replace('ё','е'),@"[^\p{L}\p{N}]+"," ").Trim(),@"\s+"," ");
 internal static VoiceIntent Parse(string utterance,bool handsFree)
 {
  var normalized=Normalize(utterance);
  if(normalized.Length==0)return new(VoiceIntentKind.None);
  var kind=normalized switch
  {
   "следующий трек" or "следующая композиция" or "следующая песня" or "next track" or "next song" or "наступний трек" or "наступна пісня"=>VoiceIntentKind.Next,
   "предыдущий трек" or "предыдущая композиция" or "предыдущая песня" or "previous track" or "previous song" or "попередній трек"=>VoiceIntentKind.Previous,
   "пауза" or "поставь на паузу" or "pause" or "pause playback" or "призупини"=>VoiceIntentKind.Pause,
   "продолжить" or "продолжи" or "воспроизвести" or "продолжить воспроизведение" or "resume" or "resume playback" or "play" or "продовжити" or "віднови"=>VoiceIntentKind.Resume,
   "громче" or "увеличь громкость" or "volume up" or "louder" or "гучніше" or "голосніше"=>VoiceIntentKind.VolumeUp,
   "тише" or "уменьши громкость" or "volume down" or "the volume down" or "quieter" or "тихіше"=>VoiceIntentKind.VolumeDown,
   "добавь в избранное" or "добавь вы избранное" or "добавить в избранное" or "лайк" or "add to favorites" or "add to favourites" or "like this track" or "додай в обране"=>VoiceIntentKind.Favorite,
   "останови голосовое управление" or "стоп микрофон" or "stop listening" or "stop voice control" or "зупини голосове керування"=>VoiceIntentKind.Stop,
   _=>VoiceIntentKind.None
  };
  if(kind!=VoiceIntentKind.None)return new(kind);
  // During continuous listening only explicit search requests are accepted;
  // incidental conversation/lyrics must not replace the search field.
  string cleaned=utterance.Trim().TrimEnd('.',',','?','!','…').Trim();
  var match=Regex.Match(cleaned,@"^(найди|поиск|отыщи|search for|search|find|знайди|пошук)[\s:]+(.+)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(match.Success)return new(VoiceIntentKind.Search,match.Groups[2].Value.Trim());
  return handsFree?new(VoiceIntentKind.None):new(VoiceIntentKind.Search,cleaned);
 }
}

