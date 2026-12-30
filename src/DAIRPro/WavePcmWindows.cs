using System.IO;
using NAudio.Wave;
namespace DAIRPro;
// Shared PCM test/streaming frontend, no model implementation or weights.
internal static class WavePcmWindows
{
 internal const int Rate=32000,Window=Rate*10,Minimum=Rate*2;
 // Streaming windowing: one window + small PCM buffer, including CUE boundaries.
 // Resampling uses a band-limited phase-table filter adapted from the player's
 // existing independent PCM resampling approach. No model-specific mel frontend
 // is needed: the official audio encoder contains that stage.
 internal static void ReadWindows(WaveStream stream,Track track,Action<float[]> consume,CancellationToken ct)
 {
  var f=stream.WaveFormat;
  if(f.SampleRate<4000||f.SampleRate>384000||f.Channels<1||f.BitsPerSample%8!=0||f.BlockAlign<f.Channels*f.BitsPerSample/8)
   throw new NotSupportedException("Unsupported PCM");
  long total=stream.Length/f.BlockAlign,start=Math.Clamp((long)Math.Round(track.StartSeconds*f.SampleRate),0,total),
   end=track.EndSeconds is double stop?Math.Clamp((long)Math.Round(stop*f.SampleRate),start,total):total;
  stream.Position=start*f.BlockAlign;
  var buffer=new byte[4096*f.BlockAlign];
  var window=new float[Window];int offset=0;
  void Emit(float value)
  {
   window[offset++]=float.IsFinite(value)?value:0;
   if(offset==Window){consume(window);offset=0;}
  }
  var resampler=f.SampleRate==Rate?null:new Resampler(f.SampleRate,Emit);
  long framesRead=0;
  while(framesRead<end-start)
  {
   MediaWork.Checkpoint(ct);
   int n=stream.Read(buffer,0,(int)Math.Min(buffer.Length,(end-start-framesRead)*f.BlockAlign));
   if(n==0)break;if(n%f.BlockAlign!=0)throw new InvalidDataException("Partial PCM frame");
   int bytes=f.BitsPerSample/8;
   for(int i=0;i<n;i+=f.BlockAlign)
   {
    double sum=0;for(int c=0;c<f.Channels;c++)sum+=DspProvider.Decode(buffer.AsSpan(i+c*bytes,bytes),f);
    double sample=sum/f.Channels;
    if(resampler is null)Emit((float)sample);else resampler.Accept(sample);
   }
   framesRead+=n/f.BlockAlign;
  }
  resampler?.Finish();
  if(offset>=Minimum)consume(window.AsSpan(0,offset).ToArray());
 }
 sealed class Resampler(int sourceRate,Action<float> emit)
 {
  const int Taps=32,Phases=512;
  readonly double[][] kernels=Kernels(sourceRate);
  readonly double[] ring=new double[64];
  long count,outputCount;
  static double[][] Kernels(int rate)
  {
   double cutoff=Math.Min(1,Rate/(double)rate)*.94;
   return Enumerable.Range(0,Phases).Select(p=>{
    double fraction=(double)p/Phases;
    var a=Enumerable.Range(0,Taps).Select(k=>{double d=k-15-fraction,z=Math.PI*d*cutoff;return cutoff*(Math.Abs(z)<1e-12?1:Math.Sin(z)/z)*Math.Max(0,.5+.5*Math.Cos(Math.PI*d/16));}).ToArray();
    double total=a.Sum();return a.Select(x=>x/total).ToArray();
   }).ToArray();
  }
  void Deliver(long limit,bool finish)
  {
   while(outputCount<limit)
   {
    long scaled=outputCount*(long)sourceRate,center=scaled/Rate;
    if(!finish&&center+16>=count)break;
    int phase=(int)((scaled%Rate)*Phases/Rate);
    double value=0;
    for(int k=0;k<Taps;k++){long i=center+k-15;if(i>=0&&i<count)value+=ring[i%64]*kernels[phase][k];}
    emit((float)value);outputCount++;
   }
  }
  internal void Accept(double x)
  {
   ring[count++%64]=double.IsFinite(x)?x:0;
   Deliver(long.MaxValue,false);
  }
  internal void Finish()=>Deliver((count*Rate+sourceRate-1)/sourceRate,true);
 }

}
