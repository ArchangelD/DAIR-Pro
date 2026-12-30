using System.Runtime.InteropServices;
using System.IO;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace DAIRPro;
internal static class WasapiBuffer
{
 internal static double DurationMilliseconds(IWavePlayer output)
 {
  if(output is not WasapiOut wasapi)return 0;
  try
  {
   var client=(AudioClient?)typeof(WasapiOut).GetField("audioClient",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)?.GetValue(wasapi);
   return client is null?160:1000d*client.BufferSize/wasapi.OutputWaveFormat.SampleRate;
  }
  catch{return 160;}
 }
 // Keep a conservative event-driven buffer, with a fallback for older drivers.
 internal static T Initialize<T>(Func<int,T> initialize)
 {
  foreach(int milliseconds in new[]{40,80,160})
  {
   try{return initialize(milliseconds);}
   catch(COMException ex) when(milliseconds<160 && ex.ErrorCode is AudioClientErrorCode.BufferSizeError or AudioClientErrorCode.IncorrectBufferSize or AudioClientErrorCode.BufferSizeNotAligned or AudioClientErrorCode.InvalidDevicePeriod){}
  }
  throw new InvalidOperationException("Не удалось создать буфер WASAPI.");
 }
 internal static WasapiOut Create(MMDevice device,AudioClientShareMode mode,IWaveProvider source)=>Initialize(milliseconds=>
 {
  var output=new WasapiOut(device,mode,true,milliseconds);
  try{output.Init(source);return output;}
  catch{output.Dispose();throw;}
 });
}

// Widen signed PCM without rounding: unused low-order bytes are zero padding.
internal sealed class PcmIn32Provider : IWaveProvider
{
 readonly IWaveProvider source;byte[] input=[];
 public WaveFormat WaveFormat {get;}
 internal PcmIn32Provider(IWaveProvider source,int mask,WaveFormat? outputFormat=null)
 {
  this.source=source;var f=source.WaveFormat;
  if(f.Encoding!=WaveFormatEncoding.Pcm || f.BitsPerSample is not (16 or 24))throw new ArgumentException("Expected 16-bit or 24-bit PCM");
  WaveFormat=outputFormat??ChannelLayout.Extensible(new WaveFormat(f.SampleRate,32,f.Channels),mask,f.BitsPerSample);
 }
 public int Read(byte[] buffer,int offset,int count)
 {
  ArgumentOutOfRangeException.ThrowIfNegative(offset);ArgumentOutOfRangeException.ThrowIfNegative(count);if(offset>buffer.Length-count)throw new ArgumentException("PCM buffer bounds");
  int frames=count/WaveFormat.BlockAlign;if(frames==0)return 0;int needed=checked(frames*source.WaveFormat.BlockAlign);if(input.Length<needed)input=new byte[needed];
  int read=source.Read(input,0,needed);if(read%source.WaveFormat.BlockAlign!=0)throw new InvalidDataException("Incomplete PCM frame");
  int width=source.WaveFormat.BitsPerSample/8,pad=4-width,samples=read/width;
  for(int i=0;i<samples;i++){int o=offset+i*4,j=i*width;Array.Clear(buffer,o,pad);Buffer.BlockCopy(input,j,buffer,o+pad,width);}
  return samples*4;
 }
}
internal static class ExclusiveFormatChoice
{
 internal static (WaveFormat Format,bool Widened,bool DuplicateMono) SelectWithMonoFallback(WaveFormat format,int mask,int capacity,string mode,Func<WaveFormat,bool> supports)
 {
  try{var direct=Select(format,mask,supports);return(direct.Format,direct.Widened,false);}
  catch(NotSupportedException) when(format.Channels==1&&capacity>=2&&ChannelLayout.Mode(mode)!="native")
  {
   var stereo=Select(MonoStereoProvider.StereoFormat(format),3,supports);
   return(stereo.Format,stereo.Widened,true);
  }
 }
 internal static (WaveFormat Format,bool Widened) Select(WaveFormat format,int mask,Func<WaveFormat,bool> supports)
 {
  var initial=format.Channels>2?ChannelLayout.Extensible(format,mask):format;
  if(supports(initial))return(initial,false);
  if(format.Encoding==WaveFormatEncoding.Pcm && format.BitsPerSample is 16 or 24)
  {
   if(format.Channels<=2){var extensible=ChannelLayout.Extensible(format,mask);if(supports(extensible))return(extensible,false);}
   foreach(int valid in new[]{format.BitsPerSample,24,32}.Distinct())
   {
    var widened=ChannelLayout.Extensible(new WaveFormat(format.SampleRate,32,format.Channels),mask,valid);
    if(supports(widened))return(widened,true);
   }
  }
  // Some stereo USB drivers accept packed WAVEFORMATEX, but reject all equivalent extensible headers.
  if(format.Channels==2&&format.Encoding==WaveFormatEncoding.Pcm&&format.BitsPerSample is 16 or 24){
   var widenedPcm=new WaveFormat(format.SampleRate,32,2);
   if(supports(widenedPcm))return(widenedPcm,true);
  }
  throw new NotSupportedException($"Устройство не принимает формат {AudioPlayer.Describe(format)} в Exclusive. Выбери общий режим или другой выход; для многоканального файла можно выбрать сведение в стерео.");
 }
}
