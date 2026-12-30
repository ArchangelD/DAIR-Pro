using DairSuperEqPilot;
namespace DAIRPro;
internal static class EqualizerResponse
{
 static readonly Dictionary<string,double[]> cache=new();
 internal static double[] Curve(EqualizerPreset preset,int points)
 {
  if(preset.Mode=="parametric"){
   var filters=ParametricBand.Normalize(preset.ParametricBands).Where(b=>b.Enabled).Select(b=>new PeakFilter(48000,1,b.Frequency,b.Gain,b.Q,b.Type)).ToArray();
   return Enumerable.Range(0,points).Select(i=>{double f=20*Math.Pow(1000,i/(double)(points-1)),m=1;foreach(var q in filters)m*=q.Magnitude(2*Math.PI*f/48000);return 20*Math.Log10(Math.Max(1e-12,m));}).ToArray();
  }
  var bands=Equalizer.Normalize(preset.Bands);string key=points+":"+string.Join(",",bands.Select(x=>x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
  if(cache.TryGetValue(key,out var existing))return existing;
  const int count=16384,center=count/2;var impulse=new float[count];var chunk=new float[SuperEqBank.MaxInput];var output=new float[SuperEqBank.RequiredOutput];int offset=0;
  using var bank=new SuperEqBank(48000,1,bands);
  for(int n=0;n<count;n+=chunk.Length){Array.Clear(chunk);if(center>=n&&center<n+chunk.Length)chunk[center-n]=1;int got=bank.Push(chunk,output);Array.Copy(output,0,impulse,offset,got);offset+=got;}
  while(offset<count){int got=bank.Drain(output);if(got==0)break;Array.Copy(output,0,impulse,offset,got);offset+=got;}
  if(offset!=count)throw new System.IO.InvalidDataException("Incomplete FIR response");
  var curve=new double[points];
  for(int i=0;i<points;i++){
   double f=20*Math.Pow(1000,i/(double)(points-1)),w=2*Math.PI*f/48000,stepC=Math.Cos(w),stepS=Math.Sin(w);
   double c=Math.Cos(-center*w),s=Math.Sin(-center*w),re=0,im=0;
   for(int j=0;j<count;j++){re+=impulse[j]*c;im+=impulse[j]*s;double next=c*stepC-s*stepS;s=s*stepC+c*stepS;c=next;}
   curve[i]=20*Math.Log10(Math.Max(1e-12,Math.Sqrt(re*re+im*im)));
  }
  if(cache.Count>=32)cache.Clear();cache[key]=curve;return curve;
 }
}
