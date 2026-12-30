using System.IO;
using System.Runtime.InteropServices;
using NAudio.Wave;
namespace DAIRPro;

// Bounded, seekable PCM frames. Native callbacks never let a managed exception
// cross the ABI; the calling Read/Seek rethrows it after libFLAC returns.
internal sealed class FlacWaveStream : WaveStream,IChannelLayout
{
 readonly object gate=new();readonly FileStream file;IntPtr decoder;WaveFormat? format;long length,position;
 byte[] pcm=[],input=[];int[][] planar=[];int buffered,consumed;Exception? fault;bool finished,disposed,logicalEnd;CancellationToken opening;
 readonly FlacNative.ReadCallback read;readonly FlacNative.SeekCallback seek;readonly FlacNative.TellCallback tell,lengthCallback;
 readonly FlacNative.EofCallback eof;readonly FlacNative.WriteCallback write;readonly FlacNative.ErrorCallback error;
 long fileReadStarted,lastFileReadMs;int fileReading;
 internal string InputDiagnostics=>Volatile.Read(ref fileReading)!=0?$"Чтение файла FLAC выполняется {Math.Max(0,Environment.TickCount64-Volatile.Read(ref fileReadStarted))} мс":$"Последнее чтение файла FLAC: {Volatile.Read(ref lastFileReadMs)} мс";
 internal int DecodedFrames{get;private set;}internal long CompressedBytesRead{get;private set;}
 int taggedMask;
 public int ChannelMask=>ChannelLayout.ValidateMask(taggedMask==0?ChannelLayout.DefaultMask(WaveFormat.Channels):taggedMask,WaveFormat.Channels);
 internal FlacWaveStream(string path,CancellationToken token)
 {
  opening=token;file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.RandomAccess);
  read=ReadInput;seek=SeekInput;tell=TellInput;lengthCallback=LengthInput;eof=AtEnd;write=WriteFrame;error=(_,status,_)=>fault??=new InvalidDataException("Ошибка FLAC: "+status);
  try
  {
   using(var tags=TagLib.File.Create(path))if(tags.GetTag(TagLib.TagTypes.Xiph,false) is TagLib.Ogg.XiphComment comments && comments.GetFirstField("WAVEFORMATEXTENSIBLE_CHANNEL_MASK") is {Length:>0} text)
   {if(!int.TryParse(text.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?text[2..]:text,System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out taggedMask))throw new InvalidDataException("Некорректная маска каналов FLAC.");}
   decoder=FlacNative.New();if(decoder==IntPtr.Zero)throw new OutOfMemoryException("libFLAC");Initialize();
   ulong total=FlacNative.TotalSamples(decoder);if(total==0)throw new UnknownFlacLengthException();
   DecodeFrame();if(format is null)throw new InvalidDataException("FLAC не содержит аудиофреймов.");
   _=ChannelMask;length=checked((long)total*format.BlockAlign);opening=CancellationToken.None;token.ThrowIfCancellationRequested();
  }
  catch{Dispose();throw;}
 }
 void Initialize()
 {
  finished=false;file.Position=0;fault=null;FlacNative.Md5(decoder,1);
  if(FlacNative.Init(decoder,read,seek,tell,lengthCallback,eof,write,IntPtr.Zero,error,IntPtr.Zero)!=0)throw new InvalidDataException("Не удалось открыть FLAC.");
  if(FlacNative.Metadata(decoder)==0)ThrowFault();if(fault is not null)ThrowFault();
 }
 int ReadInput(IntPtr d,IntPtr target,ref nuint bytes,IntPtr user)
 {
  try
  {
   opening.ThrowIfCancellationRequested();int count=(int)Math.Min(bytes,(nuint)65536);if(count==0)return 2;
   if(input.Length<count)input=new byte[count];int n;Volatile.Write(ref fileReadStarted,Environment.TickCount64);Volatile.Write(ref fileReading,1);try{n=file.Read(input,0,count);}finally{Volatile.Write(ref lastFileReadMs,Math.Max(0,Environment.TickCount64-Volatile.Read(ref fileReadStarted)));Volatile.Write(ref fileReading,0);}bytes=(nuint)n;CompressedBytesRead+=n;if(n>0)Marshal.Copy(input,0,target,n);return n==0?1:0;
  }
  catch(Exception ex){fault=ex;bytes=0;return 2;}
 }
 int SeekInput(IntPtr d,ulong offset,IntPtr user){try{file.Position=checked((long)offset);return 0;}catch(Exception ex){fault=ex;return 1;}}
 int TellInput(IntPtr d,out ulong offset,IntPtr user){try{offset=(ulong)file.Position;return 0;}catch(Exception ex){fault=ex;offset=0;return 1;}}
 int LengthInput(IntPtr d,out ulong size,IntPtr user){try{size=(ulong)file.Length;return 0;}catch(Exception ex){fault=ex;size=0;return 1;}}
 int AtEnd(IntPtr d,IntPtr user){try{return file.Position>=file.Length?1:0;}catch(Exception ex){fault=ex;return 1;}}
 int WriteFrame(IntPtr d,IntPtr frame,IntPtr pointers,IntPtr user)
 {
  try
  {
   // FLAC__FrameHeader begins with blocksize, sample_rate, channels,
   // channel_assignment and bits_per_sample (all 32-bit fields).
   int frames=Marshal.ReadInt32(frame),rate=Marshal.ReadInt32(frame,4),channels=Marshal.ReadInt32(frame,8),bits=Marshal.ReadInt32(frame,16);
   if(frames is <1 or >65535 || channels is <1 or >8)throw new InvalidDataException("Некорректный фрейм FLAC.");
   if(bits is not 8 and not 16 and not 24 and not 32)throw new FlacFallbackRequiredException();
   if(format is not null && (format.SampleRate!=rate || format.BitsPerSample!=bits || format.Channels!=channels))throw new InvalidDataException("Формат FLAC изменился внутри файла.");format??=new WaveFormat(rate,bits,channels);
   int count=checked(frames*format.BlockAlign);if(pcm.Length<count)pcm=new byte[count];
   if(planar.Length!=channels)planar=new int[channels][];
   for(int ch=0;ch<channels;ch++){if(planar[ch] is null || planar[ch].Length<frames)planar[ch]=new int[frames];Marshal.Copy(Marshal.ReadIntPtr(pointers,ch*IntPtr.Size),planar[ch],0,frames);}
   int size=bits/8,offset=0;
   for(int i=0;i<frames;i++)for(int ch=0;ch<channels;ch++)
   {int value=planar[ch][i];if(bits==8)pcm[offset++]=(byte)(value+128);else for(int b=0;b<size;b++)pcm[offset++]=(byte)(value>>(8*b));}
   buffered=count;consumed=0;DecodedFrames++;return 0;
  }
  catch(Exception ex){fault=ex;return 1;}
 }
 void ThrowFault()=>throw fault??new InvalidDataException("Не удалось декодировать FLAC.");
 bool DecodeFrame()
 {
  buffered=consumed=0;
  while(buffered==0)
  {
   if(FlacNative.Single(decoder)==0 || fault is not null)ThrowFault();
   if(FlacNative.State(decoder)==4)return false;
  }
  return true;
 }
 void VerifyEnd()
 {
  if(finished)return;
  if(DecodeFrame() || position!=length)throw new InvalidDataException("Длина FLAC не совпадает с STREAMINFO.");
  bool valid=FlacNative.Finish(decoder)!=0;finished=true;if(!valid)throw new InvalidDataException("Контрольная сумма FLAC не совпадает.");
 }
 public override WaveFormat WaveFormat=>format??throw new InvalidOperationException();
 public override long Length=>length;
 public override long Position
 {
  get{lock(gate)return position;}
  set
  {
   lock(gate)
   {
    ObjectDisposedException.ThrowIf(disposed,this);long target=Math.Clamp(value,0,length)/WaveFormat.BlockAlign*WaveFormat.BlockAlign;
    if(target==position)return;
    if(target==length){position=target;buffered=consumed=0;logicalEnd=true;return;}
    if(finished)Initialize();fault=null;buffered=consumed=0;logicalEnd=false;
    if(FlacNative.Seek(decoder,(ulong)(target/WaveFormat.BlockAlign))==0 || fault is not null)ThrowFault();position=target;
   }
  }
 }
 public override int Read(byte[] buffer,int offset,int count)
 {
  ArgumentOutOfRangeException.ThrowIfNegative(offset);ArgumentOutOfRangeException.ThrowIfNegative(count);if(offset>buffer.Length-count)throw new ArgumentException("PCM buffer bounds");
  lock(gate)
  {
   ObjectDisposedException.ThrowIf(disposed,this);if(fault is not null)ThrowFault();int total=0;
   while(total<count && position<length)
   {
    if(consumed==buffered && !DecodeFrame())throw new InvalidDataException("FLAC неожиданно оборвался.");
    int size=(int)Math.Min(Math.Min(count-total,buffered-consumed),length-position);Buffer.BlockCopy(pcm,consumed,buffer,offset+total,size);consumed+=size;position+=size;total+=size;
   }
   if(position==length && !logicalEnd && !finished && consumed==buffered)VerifyEnd();return total;
  }
 }
 protected override void Dispose(bool disposing)
 {
  lock(gate)
  {
   if(!disposed){disposed=true;if(decoder!=IntPtr.Zero){if(!finished)FlacNative.Finish(decoder);FlacNative.Delete(decoder);decoder=IntPtr.Zero;}file.Dispose();}
  }
  base.Dispose(disposing);
 }
}
internal class FlacFallbackRequiredException:NotSupportedException{}
internal sealed class UnknownFlacLengthException:FlacFallbackRequiredException{}
internal static class FlacNative
{
 const string Lib="dairpro-flac";
 static FlacNative(){NativeLibrary.SetDllImportResolver(typeof(FlacNative).Assembly,(name,_,_)=>name==Lib?NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory,"Native","libFLAC.dll")):IntPtr.Zero);}
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]internal delegate int ReadCallback(IntPtr d,IntPtr buffer,ref nuint bytes,IntPtr user);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]internal delegate int SeekCallback(IntPtr d,ulong offset,IntPtr user);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]internal delegate int TellCallback(IntPtr d,out ulong offset,IntPtr user);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]internal delegate int EofCallback(IntPtr d,IntPtr user);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]internal delegate int WriteCallback(IntPtr d,IntPtr frame,IntPtr buffer,IntPtr user);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]internal delegate void ErrorCallback(IntPtr d,int status,IntPtr user);
 [DllImport(Lib,EntryPoint="FLAC__stream_decoder_new",CallingConvention=CallingConvention.Cdecl)]internal static extern IntPtr New();
 [DllImport(Lib,EntryPoint="FLAC__stream_decoder_delete",CallingConvention=CallingConvention.Cdecl)]internal static extern void Delete(IntPtr d);
 [DllImport(Lib,EntryPoint="FLAC__stream_decoder_init_stream",CallingConvention=CallingConvention.Cdecl)]internal static extern int Init(IntPtr d,ReadCallback read,SeekCallback seek,TellCallback tell,TellCallback length,EofCallback eof,WriteCallback write,IntPtr metadata,ErrorCallback error,IntPtr user);
 [DllImport(Lib,EntryPoint="FLAC__stream_decoder_set_md5_checking",CallingConvention=CallingConvention.Cdecl)]internal static extern int Md5(IntPtr d,int value);
 [DllImport(Lib,EntryPoint="FLAC__stream_decoder_process_until_end_of_metadata",CallingConvention=CallingConvention.Cdecl)]internal static extern int Metadata(IntPtr d);
 [DllImport(Lib,EntryPoint="FLAC__stream_decoder_process_single",CallingConvention=CallingConvention.Cdecl)]internal static extern int Single(IntPtr d);
 [DllImport(Lib,EntryPoint="FLAC__stream_decoder_get_total_samples",CallingConvention=CallingConvention.Cdecl)]internal static extern ulong TotalSamples(IntPtr d);
 [DllImport(Lib,EntryPoint="FLAC__stream_decoder_get_state",CallingConvention=CallingConvention.Cdecl)]internal static extern int State(IntPtr d);
 [DllImport(Lib,EntryPoint="FLAC__stream_decoder_seek_absolute",CallingConvention=CallingConvention.Cdecl)]internal static extern int Seek(IntPtr d,ulong sample);
 [DllImport(Lib,EntryPoint="FLAC__stream_decoder_finish",CallingConvention=CallingConvention.Cdecl)]internal static extern int Finish(IntPtr d);
}
