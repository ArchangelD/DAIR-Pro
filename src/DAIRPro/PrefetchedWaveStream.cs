using NAudio.Wave;
namespace DAIRPro;

// A bounded decoded prefix for the single next track. Its source stays open at
// the end of the prefix; playback consumes cached PCM before touching the disk.
internal sealed class PrefetchedWaveStream:WaveStream,IChannelLayout
{
 readonly WaveStream source;readonly byte[] prefix;long position;
 internal int CachedBytes=>prefix.Length;
 internal PrefetchedWaveStream(WaveStream source,CancellationToken token)
 {
  this.source=source;int align=source.WaveFormat.BlockAlign;
  int wanted=(int)Math.Min(source.Length,Math.Min(2*1024*1024,source.WaveFormat.AverageBytesPerSecond*.75));wanted-=wanted%align;
  var bytes=new byte[wanted];int read=0;
  while(read<wanted){token.ThrowIfCancellationRequested();int count=source.Read(bytes,read,wanted-read);if(count==0)break;read+=count;}
  prefix=bytes.AsSpan(0,read).ToArray();
 }
 public override WaveFormat WaveFormat=>source.WaveFormat;
 public int ChannelMask=>source is IChannelLayout layout?layout.ChannelMask:ChannelLayout.Mask(source.WaveFormat);
 public override long Length=>source.Length;
 public override long Position{get=>position;set{position=Math.Clamp(value,0,Length);if(position>=prefix.Length)source.Position=position;}}
 public override int Read(byte[] buffer,int offset,int count)
 {
  int copied=(int)Math.Min(count,Math.Max(0,prefix.Length-position));
  if(copied>0){Buffer.BlockCopy(prefix,(int)position,buffer,offset,copied);position+=copied;}
  if(copied==count)return copied;
  if(source.Position!=position)source.Position=position;
  int read=source.Read(buffer,offset+copied,count-copied);position+=read;return copied+read;
 }
 protected override void Dispose(bool disposing){if(disposing)source.Dispose();base.Dispose(disposing);}
}
