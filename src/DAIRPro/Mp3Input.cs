using System.IO;
using NAudio.Wave;
namespace DAIRPro;

// ACM's Layer III reader indexes frame boundaries when a track is opened.
// Decode a short lead-in after a seek: later frames may refer to a preceding bit reservoir.
internal sealed class Mp3Input(string path) : Mp3FileReader(path)
{
 internal static WaveStream Open(string path)
 {
  try{return new Mp3Input(path);}
  catch(Exception e) when(e is NAudio.MmException or NotSupportedException or DllNotFoundException or EntryPointNotFoundException){return new MediaFoundationReader(path);}
 }
 bool atEnd;
 public override int Read(byte[] data,int offset,int count)=>atEnd?0:base.Read(data,offset,count);
 readonly byte[] scratch=new byte[16384];
 public override long Position
 {
  get=>atEnd?Length:base.Position;
  set
  {
   int align=WaveFormat.BlockAlign;long target=Math.Clamp(value,0,Length)/align*align;
   atEnd=target==Length;if(atEnd || target==base.Position)return;
   if(target==0){base.Position=target;return;}
   long start=Math.Max(0,target-(long)(WaveFormat.SampleRate/3)*align);
   base.Position=start;long left=target-start;
   while(left>0){int read=base.Read(scratch,0,(int)Math.Min(left,scratch.Length/align*align));if(read==0)break;left-=read;}
  }
 }
 // TagLib may estimate CBR duration using only the lower-bitrate Info frame.
 // Inspect just one bounded frame after ID3 instead of indexing the entire file on library scans.
 internal static double TaggedDuration(string path,long firstFrame,double fallback)
 {
  if(firstFrame<0)return fallback;
  try{
   using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
   if(firstFrame>=stream.Length)return fallback;
   stream.Position=firstFrame;var prefix=new byte[4096];int count=stream.ReadAtLeast(prefix,prefix.Length,false);
   using var first=new MemoryStream(prefix,0,count,false);
   var frame=Mp3Frame.LoadFromStream(first);if(frame is null)return fallback;
   var header=XingHeader.LoadXingHeader(frame);
   if(header is null||header.Frames<=0||(long)header.Frames>(stream.Length-firstFrame)/4)return fallback;
   return header.Frames*(double)frame.SampleCount/frame.SampleRate;
  }
  catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException){return fallback;}
 }
}