using System.Security.Cryptography;
using NAudio.Wave;
namespace DAIRPro;

// Non-subtractive TPDF, one final quantization after all DSP. Separate streams
// per channel; no dither in the unity byte bypass, float output or exact silence.
internal sealed class PcmQuantizer
{
 readonly ulong[] states;
 internal PcmQuantizer(int channels,ulong? seed=null)
 {
  ulong first=seed??BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
  states=new ulong[channels];for(int i=0;i<channels;i++)states[i]=(first+0x9E3779B97F4A7C15UL*(ulong)(i+1))|1;
 }
 double Uniform(int channel)
 {
  ulong x=states[channel];x^=x>>12;x^=x<<25;x^=x>>27;states[channel]=x;
  return ((x*0x2545F4914F6CDD1DUL)>>11)*(1d/9007199254740992d);
 }
 internal void Encode(Span<byte> sample,WaveFormat format,double value,int channel)
 {
  if(format.Encoding==WaveFormatEncoding.Pcm && value!=0 && value is >-1 and <1)
   value+=(Uniform(channel)-Uniform(channel))/Math.Pow(2,format.BitsPerSample-1);
  DspProvider.Encode(sample,format,value);
 }
}
