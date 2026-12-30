using System.IO;
using System.Text.Json;
using System.Windows;
using NAudio.Wave;
namespace DAIRPro;

internal static class AudioPrecisionTests
{
 sealed class Bytes(byte[] bytes,WaveFormat format):IWaveProvider
 {
  int position;public WaveFormat WaveFormat=>format;
  public int Read(byte[] buffer,int offset,int count){int n=Math.Min(count,bytes.Length-position);Array.Copy(bytes,position,buffer,offset,n);position+=n;return n;}
 }
 sealed class Output(IWaveProvider source):IWavePlayer
 {
  internal IWaveProvider Source=>source;public WaveFormat OutputWaveFormat=>source.WaveFormat;
  public PlaybackState PlaybackState {get;private set;}public float Volume {get;set;}=1;
  public event EventHandler<StoppedEventArgs>? PlaybackStopped {add{}remove{}}
  public void Init(IWaveProvider provider)=>throw new NotSupportedException();
  public void Play()=>PlaybackState=PlaybackState.Playing;public void Pause()=>PlaybackState=PlaybackState.Paused;
  public void Stop()=>PlaybackState=PlaybackState.Stopped;public void Dispose()=>Stop();
 }
 internal static async Task RunAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  foreach(int bits in new[]{8,16,24,32})
  {
   var format=new WaveFormat(48000,bits,2);double scale=Math.Pow(2,bits-1);int size=bits/8;
   var q=new PcmQuantizer(2,12345);var sample=new byte[size];double sum=0,square=0,cross=0,left=0,right=0;int changed=0;
   for(int i=0;i<100000;i++)
   {
    q.Encode(sample,format,100.25/scale,0);double a=DspProvider.Decode(sample,format)*scale-100.25;
    q.Encode(sample,format,100.25/scale,1);double b=DspProvider.Decode(sample,format)*scale-100.25;
    CheckRange(a);CheckRange(b);sum+=a;square+=a*a;left+=a;right+=b;cross+=a*b;if(a!=-.25)changed++;
   }
   void CheckRange(double error){if(Math.Abs(error)>1.500001)throw new Exception("Quantization error exceeds TPDF bound · "+bits);}
   Check(Math.Abs(sum/100000)<.01 && square/100000 is >.23 and <.27 && changed>10000,"TPDF is unbiased, has expected variance and bounded quantization error · "+bits);
   Check(Math.Abs(cross/100000-left*right/1e10)<.003,"independent per-channel TPDF · "+bits);
   q.Encode(sample,format,0,0);Check(DspProvider.Decode(sample,format)==0,"exact digital silence remains silent · "+bits);
   q.Encode(sample,format,1,0);Check(DspProvider.Decode(sample,format)==1-1/scale,"positive saturation cannot wrap · "+bits);
   q.Encode(sample,format,-1,0);Check(DspProvider.Decode(sample,format)==-1,"negative saturation cannot wrap · "+bits);
   byte[] raw=new byte[format.BlockAlign*1000];new Random(bits).NextBytes(raw);
   var dsp=new DspProvider(new Bytes(raw,format),new()){MeasureTruePeak=true};var buffer=new byte[raw.Length+16];Array.Fill(buffer,(byte)91);
   Check(dsp.Read(buffer,8,raw.Length)==raw.Length && buffer.AsSpan(8,raw.Length).SequenceEqual(raw) && buffer.Take(8).Concat(buffer.TakeLast(8)).All(v=>v==91),"metered unity bypass preserves every byte and offset guards · "+bits);
   Check(dsp.TruePeakDb is not null,"post-DSP meter observes bypassed PCM · "+bits);dsp.MeasureTruePeak=false;Check(dsp.TruePeakDb is null,"closed EQ meter releases measurement state · "+bits);
   var attenuated=new DspProvider(new Bytes(raw,format),new(){Volume=.5});var one=Render(attenuated,raw.Length,format.BlockAlign*31);
   for(int i=0;i<raw.Length;i+=size)if(Math.Abs(DspProvider.Decode(one.AsSpan(i,size),format)-.5*DspProvider.Decode(raw.AsSpan(i,size),format))>1.51/scale)throw new Exception("DSP integrated quantizer outside noise bound");
   Check(true,"actual DSP uses bounded dither after attenuation · "+bits);
  }
  var floatFormat=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);var floats=new byte[16000];for(int i=0;i<floats.Length;i+=4)DspProvider.Encode(floats.AsSpan(i,4),floatFormat,.25);
  var floating=new DspProvider(new Bytes(floats,floatFormat),new(){Volume=.5});Check(Render(floating,floats.Length,256).Chunk(4).All(b=>BitConverter.ToSingle(b)==.125f),"floating output has no integer dither");
  foreach(int rate in new[]{44100,48000,96000,192000})foreach(int channels in new[]{1,2})
  {
   var format=new WaveFormat(rate,24,channels);int frames=rate/16*4;var raw=new byte[frames*format.BlockAlign];
   // Fs/4 with pi/4 phase has a peak between original samples: .9/sqrt(2).
   for(int i=0;i<frames;i++)DspProvider.Encode(raw.AsSpan(i*format.BlockAlign,3),format,.9*Math.Sin(Math.PI*i/2+Math.PI/4));
   var meter=new TruePeakMeter(channels);meter.Measure(raw,0,raw.Length,format);meter.Finish();
   Check(Math.Abs(meter.SamplePeak-.9/Math.Sqrt(2))<2e-7 && meter.Peak>meter.SamplePeak*1.35 && Math.Abs(20*Math.Log10(meter.Peak/.9))<.25,"intersample peak recovered within .25 dB · "+rate+" / "+channels);
   var chunked=new TruePeakMeter(channels);for(int p=0;p<raw.Length;p+=format.BlockAlign*17)chunked.Measure(raw,p,Math.Min(format.BlockAlign*17,raw.Length-p),format);chunked.Finish();
   Check(chunked.Peak==meter.Peak && chunked.SamplePeak==meter.SamplePeak,"true peak is independent of block boundaries · "+rate+" / "+channels);
   using var stream=new RawSourceWaveStream(new MemoryStream(raw),format);var analysis=LoudnessAnalyzer.Scan(stream,new(),CancellationToken.None);
   Check(analysis.Peak==meter.Peak && analysis.SamplePeak==meter.SamplePeak,"loudness analysis caches true peak and source sample peak · "+rate+" / "+channels);
   Track track=new();LoudnessAnalyzer.ApplyAlbum([track],[analysis with{Gain=6}]);var gain=ReplayGain.Resolve(track,new("track",true,true)).Gain;
   Check(Math.Abs(gain*meter.Peak-1)<1e-12,"ReplayGain prevention uses the larger intersample peak · "+rate+" / "+channels);
   meter.Reset();meter.Measure(new byte[format.BlockAlign*20],0,format.BlockAlign*20,format);meter.Finish();Check(meter.Peak==0,"seek reset cannot carry old meter peaks into silence · "+rate+" / "+channels);
  }
  var tail=new TruePeakMeter(1);tail.Push(.9,0);tail.Push(.9,0);double before=tail.Peak;tail.Finish();Check(tail.Peak>before,"final FIR tail is included at EOF");
  var high=new WaveFormat(192000,32,2);var tone=new byte[high.AverageBytesPerSecond];for(int i=0;i<high.SampleRate;i++)DspProvider.Encode(tone.AsSpan(i*8,4),high,.1*Math.Sin(2*Math.PI*1000*i/high.SampleRate));
  var post=new DspProvider(new Bytes(tone,high),new(){Volume=.5}){MeasureTruePeak=true};Render(post,tone.Length,4096);Check(post.TruePeakDb is double db && Math.Abs(db+26.0206)<.15,"live meter reports the level after DSP attenuation");post.Reset();Check(post.TruePeakDb is null,"seek resets the live peak hold");
  // A real WPF EQ lifecycle must enable only its temporary meter, without
  // changing gain, route, source PCM or stored preferences.
  bool enabled=false;var eq=new EqualizerWindow(new(),()=>{},()=> (0,0),null,()=>post.TruePeakDb,v=>enabled=v);
  Check(enabled,"opening EQ enables temporary metering");eq.Show();eq.RenderPreview(Path.Combine(directory,"precision-eq.png"));eq.Close();Check(!enabled,"closing EQ disables metering");
  // Cache version and full-precision analysis, including short CUE boundaries.
  string path=Path.Combine(directory,"precision.wav");using(var writer=new WaveFileWriter(path,high))writer.Write(tone,0,tone.Length);var record=Library.ReadTrack(path);
  var fresh=await LoudnessAnalyzer.GetAsync(record,CancellationToken.None);var cached=await LoudnessAnalyzer.GetAsync(record,CancellationToken.None);
  Check(fresh.Peak==cached.Peak && fresh.SamplePeak==cached.SamplePeak && fresh.Peak>=fresh.SamplePeak,"true-peak cache roundtrip validates both peak fields");
  Output? renderer=null;
  using(var player=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new RawSourceWaveStream(new MemoryStream(tone),high))),s=>renderer=new(s)))
  {
   player.EnableTruePeak(true);var preferences=new Preferences{Mode="WASAPI Shared",Volume=.5};
   await player.OpenAsync(new(){Path="a"},preferences,CancellationToken.None);renderer!.Source.Read(new byte[high.BlockAlign*1000],0,high.BlockAlign*1000);
   Check(player.TruePeakDb is not null,"opening a renderer preserves active EQ metering");
   player.Pause();renderer.Source.Read(new byte[high.BlockAlign*2000],0,high.BlockAlign*2000);
   await player.OpenAsync(new(){Path="b"},preferences,CancellationToken.None);renderer.Source.Read(new byte[high.BlockAlign*2000],0,high.BlockAlign*2000);
   Check(player.TruePeakDb is not null,"same-format Shared track replacement preserves EQ metering");
   player.EnableTruePeak(false);Check(player.TruePeakDb is null,"disabling EQ metering reaches the current replacement DSP");
  }
  File.WriteAllText(Path.Combine(directory,"audio-precision.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="TPDF statistics and PCM paths, ITU Annex 2 FIR with analytic intersample tones and block/tail/reset checks, ReplayGain cache and WPF EQ meter lifecycle. No certified-meter claim or headphone listening test."},new JsonSerializerOptions{WriteIndented=true}));
 }
 static byte[] Render(DspProvider dsp,int length,int chunk)
 {
  var result=new byte[length];int offset=0;while(offset<length){int n=dsp.Read(result,offset,Math.Min(chunk,length-offset));if(n==0)throw new Exception("Early EOF");offset+=n;}return result;
 }
}
