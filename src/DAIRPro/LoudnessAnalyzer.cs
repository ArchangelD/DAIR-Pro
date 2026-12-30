using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;

internal sealed record LoudnessData(string Key,double? Gain,double Peak,double[] Blocks,double SamplePeak=0);
internal static class LoudnessAnalyzer
{
 const string Algorithm="k-gated-tp4-v2";internal const double Target=-18;

 internal static string Key(Track t){var info=new FileInfo(t.Path);return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Algorithm}|{info.FullName.ToUpperInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{t.StartSeconds:R}|{t.EndSeconds:R}")));}
 // BS.1770 K weighting, bilinear coefficients at the source sample rate. Two
 // cascaded biquads; 400 ms blocks every 100 ms, -70 LUFS and -10 LU gates.
 sealed class KFilter
 {
  readonly double b0,b1,b2,a1,a2;double z1,z2;
  internal KFilter(int rate,bool shelf)
  {
   double f=shelf?1681.974450955533:38.13547087602444,q=shelf?.7071752369554196:.5003270373238773;
   double k=Math.Tan(Math.PI*f/rate),d=1+k/q+k*k;
   if(shelf){double vh=Math.Pow(10,3.999843853973347/20),vb=Math.Pow(vh,.4996667741545416);b0=(vh+vb*k/q+k*k)/d;b1=2*(k*k-vh)/d;b2=(vh-vb*k/q+k*k)/d;}
   else{b0=1;b1=-2;b2=1;}
   a1=2*(k*k-1)/d;a2=(1-k/q+k*k)/d;
  }
  internal double Process(double x){double y=b0*x+z1;z1=b1*x-a1*y+z2;z2=b2*x-a2*y;return y;}
 }
 internal static double? Integrated(IEnumerable<double> blocks)
 {
  double absolute=Math.Pow(10,(-70+.691)/10);var gated=blocks.Where(e=>double.IsFinite(e) && e>absolute).ToArray();if(gated.Length==0)return null;
  double relative=gated.Average()*.1;var selected=gated.Where(e=>e>relative).ToArray();return selected.Length==0?null:-.691+10*Math.Log10(selected.Average());
 }
 internal static LoudnessData Scan(WaveStream stream,Track track,CancellationToken token)
 {
  var f=stream.WaveFormat;if(f.Channels is <1 or >2 || f.SampleRate<8000)throw new NotSupportedException("Анализ громкости поддерживает моно и стерео от 8 кГц.");
  long total=stream.Length/f.BlockAlign,start=Math.Clamp((long)Math.Round(track.StartSeconds*f.SampleRate),0,total),end=track.EndSeconds is double stop?Math.Clamp((long)Math.Round(stop*f.SampleRate),start,total):total;
  stream.Position=start*f.BlockAlign;var buffer=new byte[4096*f.BlockAlign];var truePeak=new TruePeakMeter(f.Channels);var shelf=Enumerable.Range(0,f.Channels).Select(_=>new KFilter(f.SampleRate,true)).ToArray();var hp=Enumerable.Range(0,f.Channels).Select(_=>new KFilter(f.SampleRate,false)).ToArray();
  int step=(int)Math.Round(f.SampleRate*.1),window=step*4;var ring=new double[window];double energy=0;long frame=0;var blocks=new List<double>();
  while(frame<end-start)
  {
   MediaWork.Checkpoint(token);int read=stream.Read(buffer,0,(int)Math.Min(buffer.Length,(end-start-frame)*f.BlockAlign));if(read==0 || read%f.BlockAlign!=0)throw new EndOfStreamException("Аудиофайл закончился раньше ожидаемой границы анализа.");
   for(int i=0;i+f.BlockAlign<=read;i+=f.BlockAlign,frame++)
   {
    double sum=0;for(int ch=0;ch<f.Channels;ch++){double x=DspProvider.Decode(buffer.AsSpan(i+ch*f.BitsPerSample/8,f.BitsPerSample/8),f);if(!double.IsFinite(x))x=0;truePeak.Push(x,ch);double y=hp[ch].Process(shelf[ch].Process(x));sum+=y*y;}
    int slot=(int)(frame%window);energy+=sum-ring[slot];ring[slot]=sum;
    if(frame+1>=window && (frame+1-window)%step==0)blocks.Add(Math.Max(0,energy/window));
   }
  }
  truePeak.Finish();double? loudness=Integrated(blocks);return new("",loudness is double l?Math.Clamp(Target-l,-60,30):null,truePeak.Peak,blocks.ToArray(),truePeak.SamplePeak);
 }
 internal static async Task<LoudnessData> GetAsync(Track track,CancellationToken token,string? reusableWave=null)
 {
  using var analysis=await MediaWork.AnalysisAsync(token);try{return await Task.Run(async()=>
  {
   string key=Key(track),folder=Path.Combine(App.DataDirectory,"Cache","Loudness"),file=Path.Combine(folder,key+".json");Directory.CreateDirectory(folder);using var pin=CacheMaintenance.Pin(file);
   if(File.Exists(file))try{var cached=JsonSerializer.Deserialize<LoudnessData>(File.ReadAllText(file));if(cached is not null && cached.Key==key && cached.Blocks is not null && cached.Blocks.All(v=>double.IsFinite(v) && v>=0) && double.IsFinite(cached.Peak) && cached.Peak>=0 && double.IsFinite(cached.SamplePeak) && cached.SamplePeak>=0 && cached.Peak>=cached.SamplePeak && (cached.Gain is null || ReplayGain.ValidGain(cached.Gain.Value) is not null)){CacheMaintenance.Touch(file);return cached;}}catch(IOException){}catch(JsonException){}
   token.ThrowIfCancellationRequested();LoudnessData result;
   FileStream? reusable=null;
   if(reusableWave is not null)try{reusable=new FileStream(reusableWave,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);}catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
   if(reusable is not null){using(reusable){using var reader=new WaveFileReader(reusable);result=Scan(reader,track,token) with{Key=key};}}
   else{using var decoded=await Decoder.OpenAsync(track.Path,token);result=Scan(decoded.Stream,track,token) with{Key=key};}token.ThrowIfCancellationRequested();
   string temporary=file+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(temporary,JsonSerializer.Serialize(result));token.ThrowIfCancellationRequested();File.Move(temporary,file,true);}finally{if(File.Exists(temporary))File.Delete(temporary);}return result;
  },token);}finally{CacheMaintenance.Schedule();}
 }
 internal static void ApplyAlbum(IReadOnlyList<Track> tracks,IReadOnlyList<LoudnessData> results)
 {
  double? level=Integrated(results.SelectMany(r=>r.Blocks));double? gain=level is double l?Math.Clamp(Target-l,-60,30):null;double peak=results.Count>0?results.Max(r=>r.Peak):0;
  for(int i=0;i<tracks.Count;i++){tracks[i].AnalyzedGain=results[i].Gain;tracks[i].AnalyzedLufs=Integrated(results[i].Blocks);tracks[i].AnalyzedAlbumLufs=level;tracks[i].AnalyzedPeak=results[i].Peak;tracks[i].AnalyzedAlbumGain=gain;tracks[i].AnalyzedAlbumPeak=peak;}
 }
}
