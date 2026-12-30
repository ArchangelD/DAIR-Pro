using NAudio.Wave;
namespace DAIRPro;

public sealed partial class AudioPlayer
{
 readonly Func<Preferences,int>? testChannelCapacity;
 int channelCapacity=2,routedChannels;string channelMode="auto",routingNote="";bool mixToStereo,duplicateMono;
 internal bool DownmixActive=>HasTrack && mixToStereo;
 internal bool MonoStereoActive=>HasTrack && duplicateMono;
 internal string ChannelRouting=>HasTrack?routingNote:"";
 internal WaveFormat? PlaybackFormat=>SourceFormat is {} raw?duplicateMono?MonoStereoProvider.StereoFormat(raw):mixToStereo?MixFormat(raw):raw:null;
 static WaveFormat MixFormat(WaveFormat source)=>source.Encoding==WaveFormatEncoding.IeeeFloat?WaveFormat.CreateIeeeFloatWaveFormat(source.SampleRate,2):new WaveFormat(source.SampleRate,32,2);
 void ConfigureChannelRouting(Preferences settings,int capacity)
 {
  var source=decoded!.Stream;duplicateMono=false;channelCapacity=Math.Max(0,capacity);channelMode=ChannelLayout.Mode(settings.MultichannelMode);mixToStereo=ChannelLayout.Mix(channelMode,source.WaveFormat.Channels,channelCapacity);routedChannels=mixToStereo?2:source.WaveFormat.Channels;
  if(mixToStereo){var plan=new StereoDownmix(source,source.ChannelMask);routingNote=$"{ChannelLayout.Name(source.WaveFormat.Channels)} → стерео · запас {plan.AttenuationDb:0.0} дБ";}
  else routingNote=source.WaveFormat.Channels>2?ChannelLayout.Name(source.WaveFormat.Channels)+" · без сведения":"";
 }
 IWaveProvider RouteSource(ExactWaveStream stream)=>duplicateMono?new MonoStereoProvider(stream):mixToStereo?new StereoDownmix(stream,stream.ChannelMask):stream;
}

// Mono is not mixed or resampled; the exact sample bytes go to both output channels.
internal sealed class MonoStereoProvider(IWaveProvider source):IWaveProvider,IReplayGainSource
{
 byte[] input=[];
 public WaveFormat WaveFormat{get;}=StereoFormat(source.WaveFormat);
 internal static WaveFormat StereoFormat(WaveFormat mono)
  =>mono.Encoding==WaveFormatEncoding.IeeeFloat?WaveFormat.CreateCustomFormat(WaveFormatEncoding.IeeeFloat,mono.SampleRate,2,mono.AverageBytesPerSecond*2,mono.BlockAlign*2,mono.BitsPerSample):new WaveFormat(mono.SampleRate,mono.BitsPerSample,2);
 IReadOnlyList<ReplayGainSpan> IReplayGainSource.GainSpans=>(source as IReplayGainSource)?.GainSpans??[];
 ReplayGainSpan IReplayGainSource.CurrentGain=>(source as IReplayGainSource)?.CurrentGain??new(0,null,1);
 public int Read(byte[] buffer,int offset,int count)
 {
  ArgumentOutOfRangeException.ThrowIfNegative(offset);ArgumentOutOfRangeException.ThrowIfNegative(count);if(offset>buffer.Length-count)throw new ArgumentException("PCM buffer bounds");
  int width=source.WaveFormat.BlockAlign,needed=count/WaveFormat.BlockAlign*width;
  if(needed==0)return 0;if(input.Length<needed)input=new byte[needed];
  int read=source.Read(input,0,needed);if(read%width!=0)throw new System.IO.InvalidDataException("Incomplete mono PCM frame");
  for(int i=0;i<read;i+=width){Buffer.BlockCopy(input,i,buffer,offset+2*i,width);Buffer.BlockCopy(input,i,buffer,offset+2*i+width,width);}
  return read*2;
 }
}