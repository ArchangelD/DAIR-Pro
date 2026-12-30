using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using NAudio.Wave;
namespace DAIRPro;

internal interface IChannelLayout {int ChannelMask{get;}}
internal static class ChannelLayout
{
 // Windows speaker-bit order; FLAC defaults follow RFC 9639 section 9.1.3.
 // NAudio 2.2.1 reads extensible WAV as WaveFormatExtraData, not necessarily WaveFormatExtensible.
 internal static int DefaultMask(int channels)=>channels switch{1=>4,2=>3,3=>7,4=>0x33,5=>0x37,6=>0x3f,7=>0x70f,8=>0x63f,_=>throw new NotSupportedException("Поддерживается от 1 до 8 каналов.")};
 internal static string Mode(string? mode)=>mode is "stereo" or "native"?mode:"auto";
 internal static byte[] Bytes(WaveFormat format){using var data=new MemoryStream();using(var writer=new BinaryWriter(data,System.Text.Encoding.UTF8,true))format.Serialize(writer);return data.ToArray();}
 internal static int Mask(WaveFormat format)
 {
  int mask=0;if(format.Encoding==WaveFormatEncoding.Extensible){var bytes=Bytes(format);if(bytes.Length<44)throw new InvalidDataException("Неполный WAVEFORMATEXTENSIBLE.");mask=BitConverter.ToInt32(bytes,24);}
  return ValidateMask(mask==0?DefaultMask(format.Channels):mask,format.Channels);
 }
 internal static int ValidateMask(int mask,int channels)
 {
  if(channels is <1 or >8 || BitOperations.PopCount((uint)mask)!=channels || (mask&~0x7ff)!=0)throw new NotSupportedException("Не поддерживается схема расположения каналов: 0x"+mask.ToString("X")+".");return mask;
 }
 internal static WaveFormat Standard(WaveFormat format)
 {
  if(format.Encoding!=WaveFormatEncoding.Extensible)return format;
  var bytes=Bytes(format);if(bytes.Length<44)throw new InvalidDataException("Неполный WAVEFORMATEXTENSIBLE.");
  var subtype=new Guid(bytes.AsSpan(28,16));
  if(subtype==new Guid("00000001-0000-0010-8000-00aa00389b71"))return new WaveFormat(format.SampleRate,format.BitsPerSample,format.Channels);
  if(subtype==new Guid("00000003-0000-0010-8000-00aa00389b71") && format.BitsPerSample is 32 or 64)return WaveFormat.CreateCustomFormat(WaveFormatEncoding.IeeeFloat,format.SampleRate,format.Channels,format.AverageBytesPerSecond,format.BlockAlign,format.BitsPerSample);
  throw new NotSupportedException("Поддерживаются декодированные PCM и IEEE float.");
 }
 internal static WaveFormat Extensible(WaveFormat standard,int mask,int? validBits=null)
 {
  ValidateMask(mask,standard.Channels);using var data=new MemoryStream();using var writer=new BinaryWriter(data);
  writer.Write((ushort)WaveFormatEncoding.Extensible);writer.Write((ushort)standard.Channels);writer.Write(standard.SampleRate);writer.Write(standard.AverageBytesPerSecond);writer.Write((ushort)standard.BlockAlign);writer.Write((ushort)standard.BitsPerSample);writer.Write((ushort)22);writer.Write((ushort)(validBits??standard.BitsPerSample));writer.Write(mask);
  writer.Write(new Guid(standard.Encoding==WaveFormatEncoding.IeeeFloat?"00000003-0000-0010-8000-00aa00389b71":"00000001-0000-0010-8000-00aa00389b71").ToByteArray());
  var bytes=data.ToArray();IntPtr memory=Marshal.AllocHGlobal(bytes.Length);try{Marshal.Copy(bytes,0,memory,bytes.Length);return WaveFormat.MarshalFromPtr(memory);}finally{Marshal.FreeHGlobal(memory);}
 }
 internal static bool Mix(string? mode,int sourceChannels,int capacity)
 {
  _=DefaultMask(sourceChannels);if(sourceChannels<=2)return false;
  mode=Mode(mode);if(mode=="native" && capacity<sourceChannels)throw new NotSupportedException($"Для записи с {sourceChannels} каналами нужны {sourceChannels} доступных каналов выхода. Выбранный выход предоставляет {capacity}. Выбери «Авто» или «Стерео · сведение».");
  return mode=="stereo" || mode=="auto" && capacity<sourceChannels;
 }
 internal static string Name(int channels)=>channels switch{6=>"5.1",8=>"7.1",_=>channels+" кан."};
 internal static int EndpointMask(int mask,int endpointMask,int channels)=>channels==6 && mask is 0x3f or 0x60f && endpointMask is 0x3f or 0x60f?endpointMask:mask;
}

// One input frame becomes one output frame; no resampling, decoder or ownership changes.
internal sealed class StereoDownmix:IWaveProvider,IReplayGainSource
{
 readonly IWaveProvider source;readonly double[] left,right;readonly PcmQuantizer quantizer=new(2);byte[] raw=[];
 internal double AttenuationDb{get;}public WaveFormat WaveFormat{get;}
 IReadOnlyList<ReplayGainSpan> IReplayGainSource.GainSpans=>(source as IReplayGainSource)?.GainSpans??[];
 ReplayGainSpan IReplayGainSource.CurrentGain=>(source as IReplayGainSource)?.CurrentGain??new(0,null,1);
 internal StereoDownmix(IWaveProvider source,int mask)
 {
  this.source=source;var format=source.WaveFormat;ChannelLayout.ValidateMask(mask,format.Channels);
  if(format.Channels is <3 or >8 || format.Encoding is not WaveFormatEncoding.Pcm and not WaveFormatEncoding.IeeeFloat)throw new NotSupportedException("Сведение поддерживает PCM/float от 3 до 8 каналов.");
  WaveFormat=format.Encoding==WaveFormatEncoding.IeeeFloat?WaveFormat.CreateIeeeFloatWaveFormat(format.SampleRate,2):new WaveFormat(format.SampleRate,32,2);
  left=new double[format.Channels];right=new double[format.Channels];int channel=0;
  for(int bit=0;bit<11;bit++)if((mask&(1<<bit))!=0)
  {
   (double l,double r)=bit switch{0=>(1d,0d),1=>(0d,1d),2=>(Math.Sqrt(.5),Math.Sqrt(.5)),3=>(.5,.5),4 or 6 or 9=>(Math.Sqrt(.5),0d),5 or 7 or 10=>(0d,Math.Sqrt(.5)),8=>(.5,.5),_=>throw new NotSupportedException()};left[channel]=l;right[channel]=r;channel++;
  }
  double bound=Math.Max(left.Sum(Math.Abs),right.Sum(Math.Abs));AttenuationDb=-20*Math.Log10(bound);for(int i=0;i<left.Length;i++){left[i]/=bound;right[i]/=bound;}
 }
 public int Read(byte[] buffer,int offset,int count)
 {
  ArgumentOutOfRangeException.ThrowIfNegative(offset);ArgumentOutOfRangeException.ThrowIfNegative(count);if(offset>buffer.Length-count)throw new ArgumentException("PCM buffer bounds");
  int frames=count/WaveFormat.BlockAlign;if(frames==0)return 0;int needed=checked(frames*source.WaveFormat.BlockAlign);if(raw.Length<needed)raw=new byte[needed];int read=source.Read(raw,0,needed);
  if(read%source.WaveFormat.BlockAlign!=0)throw new InvalidDataException("Неполный многоканальный PCM-фрейм.");int bytes=source.WaveFormat.BitsPerSample/8;
  for(int frame=0;frame<read/source.WaveFormat.BlockAlign;frame++)
  {
   double l=0,r=0;for(int ch=0;ch<left.Length;ch++){double value=DspProvider.Decode(raw.AsSpan(frame*source.WaveFormat.BlockAlign+ch*bytes,bytes),source.WaveFormat);if(!double.IsFinite(value))value=0;l+=value*left[ch];r+=value*right[ch];}
   int target=offset+frame*8;quantizer.Encode(buffer.AsSpan(target,4),WaveFormat,Math.Clamp(l,-1,1),0);quantizer.Encode(buffer.AsSpan(target+4,4),WaveFormat,Math.Clamp(r,-1,1),1);
  }
  return read/source.WaveFormat.BlockAlign*WaveFormat.BlockAlign;
 }
}
internal sealed class LayoutWaveProvider(IWaveProvider source,int mask):IWaveProvider
{
 public WaveFormat WaveFormat{get;}=ChannelLayout.Extensible(source.WaveFormat,mask);
 public int Read(byte[] buffer,int offset,int count)=>source.Read(buffer,offset,count);
}
