using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using NAudio.Wave;
namespace DAIRPro;

// Decoder ownership stays on one background thread. Read/Position on the render
// callback only touch bounded PCM memory; neither disk I/O nor decoder seeks run there.
internal sealed class ReadAheadWaveStream:WaveStream,IChannelLayout
{
 static readonly ConcurrentDictionary<ReadAheadWaveStream,byte> active=new();
 readonly WaveStream source;readonly WaveFormat format;readonly long length;readonly string path;readonly byte[] ring,chunk;readonly double[] last;
 readonly object gate=new();readonly AutoResetEvent wake=new(false);TaskCompletionSource ready=new(TaskCreationOptions.RunContinuationsAsynchronously);readonly TaskCompletionSource completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
 readonly int minimum,fadeFrames;int head,buffered,epoch,fadeOut,fadeIn;long position,seekTarget;bool seekPending,eof,closing,starving;Exception? fault;
 long readStarted,lastReadMs,maxReadMs,underruns,emptyFrames;int reading;bool wakeDisposed;
 public int ChannelMask{get;}public override WaveFormat WaveFormat=>format;public override long Length=>length;
 internal Task Completion=>completion.Task;internal int BufferedBytes{get{lock(gate)return buffered;}}internal bool AtEnd{get{lock(gate)return eof;}}
 internal long Underruns=>Interlocked.Read(ref underruns);
 internal bool IsStalled{get{lock(gate)return !closing && !eof && buffered==0 && Volatile.Read(ref reading)!=0 && Environment.TickCount64-Volatile.Read(ref readStarted)>=2000;}}
 internal string Diagnostics
 {
  get{lock(gate)return $"Буфер PCM: {buffered/(double)format.AverageBytesPerSecond:0.000} с / {ring.Length/(double)format.AverageBytesPerSecond:0.000} с; недостач: {underruns}; пустых кадров: {emptyFrames}; фоновое чтение: {(Volatile.Read(ref reading)!=0?Math.Max(0,Environment.TickCount64-Volatile.Read(ref readStarted)):0)} мс; последнее/максимальное: {Volatile.Read(ref lastReadMs)}/{Volatile.Read(ref maxReadMs)} мс\n"+(source is ExactWaveStream exact?exact.InputDiagnostics:"Источник: "+source.GetType().Name);}
 }
 internal ReadAheadWaveStream(WaveStream source,string path,double seconds=3)
 {
  this.source=source;this.path=path;format=source.WaveFormat;length=source.Length;position=source.Position;ChannelMask=source is IChannelLayout layout?layout.ChannelMask:ChannelLayout.Mask(format);
  int align=format.BlockAlign;int capacity=(int)Math.Clamp(format.AverageBytesPerSecond*seconds,256*1024,24*1024*1024);capacity-=capacity%align;ring=new byte[capacity];
  int size=Math.Clamp(format.AverageBytesPerSecond/16,4096,65536);size-=size%align;chunk=new byte[Math.Min(size,capacity)];last=new double[format.Channels];fadeFrames=Math.Max(2,(int)Math.Round(format.SampleRate*.008));
  minimum=(int)Math.Min(Math.Max(0,length-position),Math.Min(capacity/2,format.AverageBytesPerSecond/2));minimum-=minimum%align;
  active.TryAdd(this,0);new Thread(Produce){IsBackground=true,Name="DAIRPro PCM read-ahead"}.Start();
 }
 internal async Task PrimeAsync(CancellationToken token)
 {
  while(true){Task pending;lock(gate)pending=ready.Task;await pending.WaitAsync(token).ConfigureAwait(false);lock(gate){if(fault is not null)throw new IOException("Не удалось подготовить звуковой буфер: "+fault.Message,fault);ObjectDisposedException.ThrowIf(closing,this);if(ReferenceEquals(pending,ready.Task))return;}}
 }
 internal static Task WaitForPathAsync(string path,CancellationToken token)=>Task.WhenAll(active.Keys.Where(s=>s.path.Equals(path,StringComparison.OrdinalIgnoreCase) && s.IsClosing).Select(s=>s.Completion)).WaitAsync(token);
 bool IsClosing{get{lock(gate)return closing;}}
 void Produce()
 {
  try
  {
   while(true)
   {
    int stamp,wanted;bool move,low;long destination;
    lock(gate)
    {
     if(closing)break;stamp=epoch;move=seekPending;destination=seekTarget;seekPending=false;low=buffered<minimum;
     wanted=eof && !move?0:Math.Min(chunk.Length,ring.Length-buffered);wanted-=wanted%format.BlockAlign;
     if(buffered>=minimum || eof)ready.TrySetResult();
    }
    if(wanted==0 && !move){wake.WaitOne();continue;}
    long started=Environment.TickCount64;Volatile.Write(ref readStarted,started);Volatile.Write(ref reading,1);int count;bool ended;
    try{using var priority=low?MediaWork.Foreground():null;if(move)source.Position=destination;count=source.Read(chunk,0,wanted);ended=count==0 || source.Position>=length;}
    finally{long elapsed=Math.Max(0,Environment.TickCount64-started);Volatile.Write(ref lastReadMs,elapsed);Volatile.Write(ref maxReadMs,Math.Max(Volatile.Read(ref maxReadMs),elapsed));Volatile.Write(ref reading,0);}
    if(count<0 || count>wanted || count%format.BlockAlign!=0)throw new InvalidDataException("Декодер вернул неполный PCM-фрейм.");
    lock(gate)
    {
     if(closing)break;if(stamp!=epoch)continue;
     int tail=(head+buffered)%ring.Length,first=Math.Min(count,ring.Length-tail);Buffer.BlockCopy(chunk,0,ring,tail,first);Buffer.BlockCopy(chunk,first,ring,0,count-first);buffered+=count;
     if(ended)eof=true;if(buffered>=minimum || eof)ready.TrySetResult();
    }
   }
  }
  catch(Exception ex){lock(gate){if(!closing)fault=ex;ready.TrySetResult();}}
  finally
  {
   try{source.Dispose();}catch(Exception ex){App.Log(ex);}active.TryRemove(this,out _);ready.TrySetResult();completion.TrySetResult();lock(gate){if(closing && !wakeDisposed){wake.Dispose();wakeDisposed=true;}}
  }
 }
 public override long Position
 {
  get{lock(gate)return position;}
  set
  {
   lock(gate)
   {
    ObjectDisposedException.ThrowIf(closing,this);if(fault is not null)throw new IOException("Ошибка фонового чтения аудио.",fault);
    long target=Math.Clamp(value,0,length)/format.BlockAlign*format.BlockAlign;if(target==position)return;
    epoch++;position=seekTarget=target;seekPending=true;head=buffered=0;eof=false;Array.Clear(last);starving=true;fadeOut=0;fadeIn=fadeFrames;ready.TrySetResult();ready=new(TaskCreationOptions.RunContinuationsAsynchronously);wake.Set();
   }
  }
 }
 public override int Read(byte[] buffer,int offset,int count)
 {
  ArgumentOutOfRangeException.ThrowIfNegative(offset);ArgumentOutOfRangeException.ThrowIfNegative(count);if(offset>buffer.Length-count)throw new ArgumentException("PCM buffer bounds");count-=count%format.BlockAlign;
  lock(gate)
  {
   ObjectDisposedException.ThrowIf(closing,this);int total=0,size=format.BitsPerSample/8;
   while(total<count)
   {
    if(fault is not null)throw new IOException("Ошибка фонового декодирования: "+fault.Message,fault);
    if(starving && fadeOut>0)
    {
     int frames=Math.Min((count-total)/format.BlockAlign,fadeOut);for(int i=0;i<frames;i++)
     {double gain=.5-.5*Math.Cos(Math.PI*(fadeOut-1d)/(fadeFrames-1));for(int ch=0;ch<last.Length;ch++)DspProvider.Encode(buffer.AsSpan(offset+total+i*format.BlockAlign+ch*size,size),format,last[ch]*gain);fadeOut--;}
     total+=frames*format.BlockAlign;emptyFrames+=frames;continue;
    }
    int take=Math.Min(buffered,count-total);
    if(take>0)
    {
     int start=offset+total,first=Math.Min(take,ring.Length-head);Buffer.BlockCopy(ring,head,buffer,start,first);Buffer.BlockCopy(ring,0,buffer,start+first,take-first);head=(head+take)%ring.Length;buffered-=take;position+=take;
     if(starving){starving=false;fadeIn=fadeFrames;}
     for(int frame=0;frame<take && fadeIn>0;frame+=format.BlockAlign)
     {double gain=.5-.5*Math.Cos(Math.PI*(fadeFrames-fadeIn)/(fadeFrames-1d));for(int ch=0;ch<last.Length;ch++){var sample=buffer.AsSpan(start+frame+ch*size,size);DspProvider.Encode(sample,format,DspProvider.Decode(sample,format)*gain);}fadeIn--;}
     for(int ch=0;ch<last.Length;ch++){double value=DspProvider.Decode(buffer.AsSpan(start+take-format.BlockAlign+ch*size,size),format);last[ch]=double.IsFinite(value)?value:0;}
     total+=take;wake.Set();continue;
    }
    if(eof)break;
    if(!starving){starving=true;fadeOut=fadeFrames;underruns++;wake.Set();continue;}
    Array.Clear(buffer,offset+total,count-total);emptyFrames+=(count-total)/format.BlockAlign;total=count;
   }
   return total;
  }
 }
 protected override void Dispose(bool disposing)
 {
  lock(gate){if(!closing){closing=true;epoch++;buffered=0;wake.Set();ready.TrySetResult();}if(completion.Task.IsCompleted && !wakeDisposed){wake.Dispose();wakeDisposed=true;}}
  // A blocked native decoder must not block the UI or be disposed concurrently.
  // The producer closes it in finally when its in-flight read returns.
  base.Dispose(disposing);
 }
}
