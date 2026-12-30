using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.Wave;

namespace DAIRPro;

// Wave analysis only. Playback keeps the existing native decoder and output path.
// First use the established PCM decoder; retry only a source-decoding failure,
// before saving a vector. No bundled third-party executable or PCM temp file.
internal static class WaveAnalysisDecoder
{
 internal static bool IsSourceError(Exception ex)=>ex is IOException or InvalidDataException or NotSupportedException or COMException;
 static bool CanFallback(string path)=>File.Exists(path)&&(Path.GetExtension(path).Equals(".m4a",StringComparison.OrdinalIgnoreCase)||Path.GetExtension(path).Equals(".flac",StringComparison.OrdinalIgnoreCase));
 sealed class InputFault(Exception inner):IOException(inner.Message,inner);
 // Do not catch model/runtime errors from the analysis callback as input errors.
 sealed class CheckedInput(WaveStream inner):WaveStream
 {
  static T Guard<T>(Func<T> read){try{return read();}catch(Exception ex) when(IsSourceError(ex)){throw new InputFault(ex);}}
  public override WaveFormat WaveFormat=>Guard(()=>inner.WaveFormat);
  public override long Length=>Guard(()=>inner.Length);
  public override long Position{get=>Guard(()=>inner.Position);set=>Guard(()=>inner.Position=value);}
  public override int Read(byte[] buffer,int offset,int count)=>Guard(()=>{
   int n=inner.Read(buffer,offset,count);
   if(n<0||n%inner.WaveFormat.BlockAlign!=0)throw new InvalidDataException("Partial PCM frame");
   return n;
  });
 }
 internal static async Task<T> ReadAsync<T>(string path,Func<WaveStream,T> read,CancellationToken ct)
 {
  Exception? nativeFailure=null;DecodedTrack? decoded=null;
  try{decoded=await Decoder.OpenAsync(path,ct).ConfigureAwait(false);}
  catch(Exception ex) when(CanFallback(path)&&IsSourceError(ex)){nativeFailure=ex;}
  if(decoded!=null)
  {
   using(decoded)
   {
    try{return await ReadWorker(new CheckedInput(decoded.Stream),read,ct).ConfigureAwait(false);}
    catch(InputFault ex) when(CanFallback(path)){nativeFailure=ex.InnerException??ex;}
   }
  }
  ct.ThrowIfCancellationRequested();
  if(nativeFailure is null)throw new InvalidDataException("Native audio decoder returned no stream");
  try
  {
   using var fallback=await FfmpegAnalysisStream.OpenAsync(path,ct).ConfigureAwait(false);
   return await ReadWorker(fallback,read,ct).ConfigureAwait(false);
  }
  catch(FfmpegUnavailableException ex){throw new FfmpegUnavailableException("Wave: optional FFmpeg decoder unavailable. Install FFmpeg + ffprobe on PATH or set DAIRPRO_FFMPEG to its absolute executable path. "+nativeFailure.Message,ex);}
 }
 static Task<T> ReadWorker<T>(WaveStream stream,Func<WaveStream,T> read,CancellationToken ct)=>Task.Run(()=>{
  var previous=Thread.CurrentThread.Priority;Thread.CurrentThread.Priority=ThreadPriority.BelowNormal;
  try{ct.ThrowIfCancellationRequested();return read(stream);}
  finally{Thread.CurrentThread.Priority=previous;}
 },ct);
}
internal sealed class FfmpegUnavailableException(string message,Exception? inner=null):IOException(message,inner);

// Forward-only, bounded raw PCM pipe. Seeking before the first read is exactly
// sample-based using atrim after decode, including CUE boundaries. Its initial
// Length is an aligned upper bound, not a container-duration estimate; EOF sets
// the actual length. Wave models already read until EOF or the CUE end.
internal sealed class FfmpegAnalysisStream:WaveStream
{
 readonly string filePath,ffmpeg;
 readonly WaveFormat format;
 readonly CancellationToken cancellation;
 Process? process;Task<string>? errors;
 CancellationTokenRegistration registration;
 long position,length;
 bool completed,disposed;
 FfmpegAnalysisStream(string path,string executable,WaveFormat fmt,CancellationToken ct)
 {filePath=path;ffmpeg=executable;format=fmt;cancellation=ct;length=long.MaxValue/fmt.BlockAlign*fmt.BlockAlign;}
 internal static (string Ffmpeg,string Ffprobe)? Find(string sourcePath)
 {
  string sourceFolder=Path.GetDirectoryName(Path.GetFullPath(sourcePath))!;
  (string,string)? Pair(string exe){
   if(!Path.IsPathFullyQualified(exe)||!Path.GetFileName(exe).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(exe))return null;
   var dir=Path.GetDirectoryName(Path.GetFullPath(exe))!;
   // Never search the media directory or implicitly run a neighboring executable.
   if(Path.TrimEndingDirectorySeparator(dir).Equals(Path.TrimEndingDirectorySeparator(sourceFolder),StringComparison.OrdinalIgnoreCase)
      ||sourceFolder.StartsWith(Path.TrimEndingDirectorySeparator(dir)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)
      ||dir.StartsWith(Path.TrimEndingDirectorySeparator(sourceFolder)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return null;
   string probe=Path.Combine(dir,"ffprobe.exe");
   return File.Exists(probe)?(Path.GetFullPath(exe),Path.GetFullPath(probe)):null;
  }
  var configured=Environment.GetEnvironmentVariable("DAIRPRO_FFMPEG");
  if(!string.IsNullOrWhiteSpace(configured))return Pair(configured.Trim().Trim('"'));
  foreach(var entry in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries))
  {
   try{var dir=entry.Trim().Trim('"');if(Path.IsPathFullyQualified(dir)&&Pair(Path.Combine(dir,"ffmpeg.exe")) is {} pair)return pair;}
   catch(ArgumentException){}
  }
  return null;
 }
 static Process Start(string executable,IEnumerable<string> args)
 {
  var psi=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,
   WorkingDirectory=Path.GetDirectoryName(executable)!};
  foreach(var arg in args)psi.ArgumentList.Add(arg);
  Process p;
  try{p=Process.Start(psi)??throw new FfmpegUnavailableException("Unable to start optional FFmpeg tool");}
  catch(System.ComponentModel.Win32Exception ex){throw new FfmpegUnavailableException("Unable to start optional FFmpeg tool",ex);}
  try{p.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
  return p;
 }
 static void Stop(Process p){try{if(!p.HasExited)p.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}
 // Keep the diagnostic bounded, while continuously draining stderr so a malformed
 // input can never deadlock a filled pipe.
 static async Task<string> Drain(StreamReader reader)
 {
  var buf=new char[512];var text=new System.Text.StringBuilder();
  int n;while((n=await reader.ReadAsync(buf).ConfigureAwait(false))>0)
   if(text.Length<4096)text.Append(buf,0,Math.Min(n,4096-text.Length));
  return text.ToString();
 }
 internal static async Task<FfmpegAnalysisStream> OpenAsync(string path,CancellationToken ct)
 {
  ct.ThrowIfCancellationRequested();var tools=Find(path)??throw new FfmpegUnavailableException("FFmpeg/ffprobe not found");
  var full=Path.GetFullPath(path);if(!File.Exists(full))throw new FileNotFoundException("Missing local source",full);
  using var p=Start(tools.Ffprobe,["-v","error","-protocol_whitelist","file,pipe","-select_streams","a:0","-show_entries","stream=sample_rate,channels","-of","json","-f",InputFormat(full),"-i",full]);
  using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(30));
  using var cancel=timeout.Token.Register(()=>Stop(p));
  var stdout=Drain(p.StandardOutput);var stderr=Drain(p.StandardError);
  try{await p.WaitForExitAsync(timeout.Token).ConfigureAwait(false);}
  catch(OperationCanceledException){Stop(p);await p.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);ct.ThrowIfCancellationRequested();throw new InvalidDataException("FFprobe timeout");}
  ct.ThrowIfCancellationRequested();
  string output=await stdout.ConfigureAwait(false),error=await stderr.ConfigureAwait(false);
  if(p.ExitCode!=0)throw new InvalidDataException("FFprobe source error: "+error.Trim());
  try
  {
   using var info=JsonDocument.Parse(output);
   if(info.RootElement.ValueKind!=JsonValueKind.Object||!info.RootElement.TryGetProperty("streams",out var streams)||streams.ValueKind!=JsonValueKind.Array||streams.GetArrayLength()==0)
    throw new InvalidDataException("No audio stream");
   var stream=streams[0];
   if(stream.ValueKind!=JsonValueKind.Object||!stream.TryGetProperty("sample_rate",out var sr)||sr.ValueKind!=JsonValueKind.String||!int.TryParse(sr.GetString(),out int rate)||rate is <4000 or >384000)
    throw new InvalidDataException("Unsupported source sampling rate");
   if(!stream.TryGetProperty("channels",out var count)||count.ValueKind!=JsonValueKind.Number||!count.TryGetInt32(out int channels)||channels is <1 or >32)
    throw new InvalidDataException("Unsupported source channel count");
   return new(full,tools.Ffmpeg,WaveFormat.CreateIeeeFloatWaveFormat(rate,channels),ct);
  }
  catch(JsonException ex){throw new InvalidDataException("Invalid FFprobe audio metadata",ex);}
 }
 static string InputFormat(string path)=>Path.GetExtension(path).ToLowerInvariant() switch {".flac"=>"flac",".m4a"=>"mov",".wav"=>"wav",_=>throw new NotSupportedException("Unsupported optional decode container")};
 internal int? ActiveProcessId=>process?.Id;
 public override WaveFormat WaveFormat=>format;
 public override long Length=>length;
 public override long Position
 {
  get=>position;
  set
  {
   ObjectDisposedException.ThrowIf(disposed,this);
   if(value<0||value%format.BlockAlign!=0||value>length)throw new ArgumentOutOfRangeException(nameof(value));
   if(process!=null&&value!=position)throw new NotSupportedException("Analysis PCM pipe is forward-only after reading");
   position=value;
  }
 }
 void Begin()
 {
  cancellation.ThrowIfCancellationRequested();
  List<string> args=["-hide_banner","-loglevel","error","-nostdin","-xerror","-protocol_whitelist","file,pipe","-threads","1","-f",InputFormat(filePath),"-i",filePath,"-map","0:a:0","-vn","-sn","-dn","-filter_threads","1"];
  if(position>0)args.AddRange(["-af","atrim=start_sample="+(position/format.BlockAlign).ToString(System.Globalization.CultureInfo.InvariantCulture)]);
  // Preserve all source channels and rate; the model's existing arithmetic
  // mono average and anti-aliasing resampler stay identical to native input.
  args.AddRange(["-c:a","pcm_f32le","-f","f32le","pipe:1"]);
  process=Start(ffmpeg,args);errors=Drain(process.StandardError);registration=cancellation.Register(()=>Stop(process));
 }
 public override int Read(byte[] buffer,int offset,int count)
 {
  ObjectDisposedException.ThrowIf(disposed,this);ArgumentNullException.ThrowIfNull(buffer);
  if(offset<0||count<0||offset>buffer.Length-count||count%format.BlockAlign!=0)throw new ArgumentOutOfRangeException(nameof(count));
  cancellation.ThrowIfCancellationRequested();
  if(completed||count==0)return 0;
  if(process is null)Begin();
  int total=0;
  while(total<count)
  {
   cancellation.ThrowIfCancellationRequested();
   int n;
   try{n=process!.StandardOutput.BaseStream.Read(buffer,offset+total,count-total);}
   catch(IOException) when(cancellation.IsCancellationRequested){throw new OperationCanceledException(cancellation);}
   cancellation.ThrowIfCancellationRequested();
   if(n==0)
   {
    process.WaitForExitAsync(cancellation).GetAwaiter().GetResult();cancellation.ThrowIfCancellationRequested();
    string error=errors!.GetAwaiter().GetResult();
    if(process.ExitCode!=0)throw new InvalidDataException("FFmpeg decode error: "+error.Trim());
    if(total%format.BlockAlign!=0)throw new InvalidDataException("FFmpeg partial PCM frame");
    completed=true;length=position+total;break;
   }
   total+=n;
  }
  position+=total;return total;
 }
 protected override void Dispose(bool disposing)
 {
  if(disposing&&!disposed)
  {
   disposed=true;
   registration.Dispose();
   if(process!=null)
   {
    Stop(process);
    try{if(process.WaitForExit(5000))errors?.Wait(1000);}catch(InvalidOperationException){}catch(AggregateException){}
    process.Dispose();process=null;
   }
  }
  base.Dispose(disposing);
 }
}
