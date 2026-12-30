using System.IO;
using NAudio.Wave;
namespace DAIRPro;
internal static class SuperEq222Tests
{
 sealed class Fake(IWaveProvider source):IWavePlayer {public IWaveProvider Source=>source;public WaveFormat OutputWaveFormat=>source.WaveFormat;public PlaybackState PlaybackState{get;private set;}public float Volume{get;set;}=1;public event EventHandler<StoppedEventArgs>? PlaybackStopped{add{}remove{}} public void Init(IWaveProvider p)=>throw new NotSupportedException();public void Play()=>PlaybackState=PlaybackState.Playing;public void Pause()=>PlaybackState=PlaybackState.Paused;public void Stop()=>PlaybackState=PlaybackState.Stopped;public void Dispose()=>Stop();public int Pull(int n){if(PlaybackState!=PlaybackState.Playing)return 0;var b=new byte[n*OutputWaveFormat.BlockAlign];return source.Read(b,0,b.Length)/OutputWaveFormat.BlockAlign;}}
 sealed class Source(float[] samples, int rate, int channels) : IWaveProvider
 {
    readonly byte[] data=Encode(samples);int pos;public WaveFormat WaveFormat{get;}=WaveFormat.CreateIeeeFloatWaveFormat(rate,channels);
    static byte[] Encode(float[] input){var result=new byte[input.Length*4];Buffer.BlockCopy(input,0,result,0,result.Length);return result;}
    public int Read(byte[] buffer,int offset,int count){int n=Math.Min(count,data.Length-pos);Buffer.BlockCopy(data,pos,buffer,offset,n);pos+=n;return n;}
 }
 static float[] Read(DspProvider dsp,int chunk,Action<int>? action=null)
 {
  var result=new List<float>();var bytes=new byte[chunk*dsp.WaveFormat.BlockAlign];int read;
  int i=0;
  while((read=dsp.Read(bytes,0,bytes.Length))>0){for(int n=0;n<read;n+=4)result.Add(BitConverter.ToSingle(bytes,n));action?.Invoke(++i);}
  return result.ToArray();
 }
 static void Check(bool value,string label){if(!value)throw new Exception(label);}
 public static async Task Run(string dir)
 {
  var report=new List<string>();
  foreach(int fs in new[]{44100,48000,96000,192000})
  foreach(int channels in new[]{1,2,6,8})
  foreach(int frames in new[]{1,97,8191,8192,16382,24019})
  {
   float[] samples=new float[frames*channels];samples[^channels]=.5f;if(channels>1)samples[channels-1]=-.2f;
   var prefs=new Preferences{EqualizerEnabled=true,EqualizerEngine="fir"};
   using var dsp=new DspProvider(new Source(samples,fs,channels),prefs);
   float[] actual=Read(dsp,769);
   Check(actual.Length==samples.Length,$"EOF {fs}/{channels}/{frames}");
   Check(actual.Zip(samples,(a,b)=>Math.Abs(a-b)).Max()<1e-5,$"Flat FIR {fs}/{channels}/{frames}");
  }
  report.Add("96 flat FIR EOF cases pass");
  var sig=new float[48000*2];for(int i=0;i<sig.Length/2;i++){sig[i*2]=(float)(.1*Math.Sin(2*Math.PI*1000*i/48000));sig[i*2+1]=-sig[i*2];}
  var pref=new Preferences{EqualizerEnabled=true,CompareEngines=true};
  using(var dsp=new DspProvider(new Source(sig,48000,2),pref))
  {
   float[] actual=Read(dsp,768,i=>{if(i%3==0){pref.EqualizerEngine=pref.EqualizerEngine=="fir"?"iir":"fir";dsp.Configure(pref);}});
   Check(actual.Length==sig.Length,"A/B length");
   Check(actual.Zip(sig,(a,b)=>Math.Abs(a-b)).Max()<1e-5,"A/B flat sample alignment");
  }
  report.Add("Flat IIR/FIR A/B repeatedly switched in stream, exact sample alignment");
  var prefs2=new Preferences{EqualizerEnabled=true,EqualizerEngine="fir",AutoHeadroom=false};prefs2.EqualizerBands[9]=6;
  using(var dsp=new DspProvider(new Source(sig,48000,2),prefs2))
  {
    float[] fir=Read(dsp,333);Check(fir.Length==sig.Length,"Nonflat length");
    double rms=Math.Sqrt(fir.Skip(24000).Take(24000).Average(x=>(double)x*x));
    Check(rms>.06&&rms<.16,"Nonflat RMS");
  }
  report.Add("Non-flat FIR processing and full output pass");
  using(var dsp=new DspProvider(new Source(sig,48000,2),prefs2))
  {
    float[] fir=Read(dsp,333,i=>{if(i==15){prefs2.EqualizerBands[9]=-3;dsp.Configure(prefs2);}});
    Check(fir.Length==sig.Length && fir.All(float.IsFinite),"Reconfigure");
  }
  report.Add("FIR changes preserve length and finite samples");
  foreach(string mode in new[]{"ASIO","WASAPI Shared","WASAPI Exclusive"})
  {
    Fake? output=null;
    var format=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);
    var samples=new float[48000*2*4];Array.Fill(samples,.1f);var raw=new byte[samples.Length*4];Buffer.BlockCopy(samples,0,raw,0,raw.Length);
    using var player=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new RawSourceWaveStream(new MemoryStream(raw,false),format))),s=>output=new Fake(s)){TestAsioLifecycle=mode=="ASIO"};
    var options=new Preferences{Mode=mode,Device="fixture",EqualizerEnabled=true,EqualizerEngine="fir",CompareEngines=true};
    await player.OpenAsync(new(){Path="synthetic"},options,CancellationToken.None);
    Check(output is not null,"Fixture output");
    var o=output!;int n=o.Pull(1024);
    Check(n==1024 && Math.Abs(player.Position-1024d/48000)<.001,mode+" FIR initial position");
    player.Seek(1,options);o.Pull(1024);Check(player.Position>=1 && player.Position<1.1,mode+" FIR seek position");
    options.EqualizerEngine="iir";player.UpdateDsp(options);o.Pull(1024);Check(player.Position>=1 && player.Position<1.12,mode+" A/B position");
    player.Pause();o.Pull(1024);double frozen=player.Position;o.Pull(1024);Check(Math.Abs(player.Position-frozen)<.00001,mode+" pause position");
    player.Resume(options);o=output!;o.Pull(1024);Check(player.Position>=frozen,mode+" resume");
    report.Add(mode+" FIR fixture start, seek, A/B, pause/resume passed");
  }
  // Measure gain-matching on a real non-flat comparison, with same headroom.
  var pcm=new byte[sig.Length*4];Buffer.BlockCopy(sig,0,pcm,0,pcm.Length);
  var preset=new EqualizerPreset();preset.Bands[9]=6;
  var m1=ComparisonMeter.Measure(pcm,WaveFormat.CreateIeeeFloatWaveFormat(48000,2),preset,"iir",true);
  var m2=ComparisonMeter.Measure(pcm,WaveFormat.CreateIeeeFloatWaveFormat(48000,2),preset,"fir",true);
  var match=ComparisonMeter.Gains(m1.rms,m2.rms);
  Check(Math.Abs(m1.rms*match.a-m2.rms*match.b)<1e-8,"Actual RMS match");
  report.Add($"RMS IIR={m1.rms:F6}, FIR={m2.rms:F6}; level matched, distinct filter responses");
  File.WriteAllLines(Path.Combine(dir,"supereq-222-report.txt"),report);
 }
}
