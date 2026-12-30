using System.IO;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;

internal static class OutputRecoveryTests
{
 sealed class TestOutput(IWaveProvider source):IWavePlayer
 {
  internal IWaveProvider Source=>source;internal bool Disposed;internal int Starts,Stops;
  public WaveFormat OutputWaveFormat=>source.WaveFormat;public PlaybackState PlaybackState{get;private set;}
  public float Volume{get;set;}=1;public event EventHandler<StoppedEventArgs>? PlaybackStopped;
  public void Init(IWaveProvider provider)=>throw new NotSupportedException();
  public void Play(){Starts++;PlaybackState=PlaybackState.Playing;}
  public void Pause()=>PlaybackState=PlaybackState.Paused;
  public void Stop(){Stops++;PlaybackState=PlaybackState.Stopped;PlaybackStopped?.Invoke(this,new());}
  public void Dispose(){Disposed=true;Stop();}
  internal byte[] Render(int frames){var bytes=new byte[frames*source.WaveFormat.BlockAlign];source.Read(bytes,0,bytes.Length);return bytes;}
 }
 sealed class BrokenSource(WaveFormat format):IWaveProvider
 {
  public WaveFormat WaveFormat=>format;
  public int Read(byte[] bytes,int offset,int count)=>throw new InvalidDataException("fixture decoder fault");
 }
 static DecodedTrack Track(WaveFormat f,double level=0)
 {
  var bytes=new byte[f.AverageBytesPerSecond*5];int size=f.BitsPerSample/8;
  for(int offset=0;offset<bytes.Length;offset+=size)DspProvider.Encode(bytes.AsSpan(offset,size),f,level);
  return new(new RawSourceWaveStream(new MemoryStream(bytes,false),f));
 }
 internal static async Task RunAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  foreach(int rate in new[]{44100,48000,96000,192000})
  {
   var f=new WaveFormat(rate,32,2);long now=10000;using var source=Track(f,.25);
   var monitor=new RenderHealthProvider(source.Stream,()=>now);monitor.Arm();var exact=new byte[128*f.BlockAlign+8];Array.Fill(exact,(byte)75);
   monitor.Read(exact,4,128*f.BlockAlign);
   Check(exact.Take(4).Concat(exact.TakeLast(4)).All(b=>b==75) && Enumerable.Range(0,128*2).All(i=>DspProvider.Decode(exact.AsSpan(4+i*4,4),f)==.25),$"ASIO monitor preserves PCM and buffer guards at {rate}");
   now+=1999;Check(monitor.Problem() is null,"no premature callback timeout");now+=1;
   Check(monitor.Problem()?.Contains("перестал") ==true,"missing callbacks detected independently of PlaybackState");
   monitor.Read(exact,4,128*f.BlockAlign);Check(monitor.Problem() is null,"actual callback resets heartbeat");
   double actual=rate;monitor.DeviceSampleRate=()=>actual;actual=rate==48000?44100:48000;
   Check(monitor.Problem()?.Contains("Частота")==true,"external driver rate change detected");actual=rate;
   monitor.RequestReset();Check(monitor.Problem()?.Contains("переинициализацию")==true,"native reset callback only records a pending request");
  }
  long clock=10000;var format=new WaveFormat(48000,24,2);var outputs=new List<TestOutput>();int decodes=0,recovered=0;Exception? error=null;
  using var player=new AudioPlayer((_,_)=>{decodes++;return Task.FromResult(Track(format));},source=>{var o=new TestOutput(source);outputs.Add(o);return o;},()=>clock);
  var p=new Preferences{Mode="ASIO",Device="Selected ASIO fixture",ChannelOffset=2,Volume=.17,EqualizerEnabled=true,EqualizerPreamp=-2,Gapless=true};
  player.OutputRecovered+=_=>recovered++;player.Ended+=ex=>error=ex;
  await player.OpenAsync(new(){Path="a",Title="A"},p,CancellationToken.None);var original=outputs[0];original.Render(4800);double position=player.Position;
  clock+=1900;player.Poll();Check(outputs.Count==1 && player.IsPlaying,"initial grace period does not restart a quiet driver");
  clock+=101;player.Poll();
  Check(outputs.Count==2 && original.Disposed && player.IsPlaying && recovered==1 && error is null,"stalled Playing renderer is recreated exactly once");
  File.WriteAllText(Path.Combine(directory,"recovery-position-metrics.json"),JsonSerializer.Serialize(new{before=position,after=player.Position,beforeFrames=Math.Round(position*format.SampleRate),afterFrames=Math.Round(player.Position*format.SampleRate),decodes}));
  Check(decodes==1 && Math.Round(player.Position*format.SampleRate)==Math.Round(position*format.SampleRate) && player.ActiveTrack?.Path=="a" && player.HasTrack,"recovery retains decoder, active track and exact PCM position");
  Check(p.Device=="Selected ASIO fixture" && p.Mode=="ASIO" && p.ChannelOffset==2 && p.Volume==.17 && player.ActualProcessing.EqualizerPreamp==-2 && player.SourceFormat?.SampleRate==48000,"selected output, channels, gain, EQ and sample rate are retained");
  Check(player.LastOutputRecovery.Contains("перезапущен"),"recovery reason remains available to the signal path");
  var next=outputs[1];clock+=50;Check(next.Render(4800).All(b=>b==0),"musical silence remains exact silence after recovery");player.Poll();
  Check(player.Position>position && outputs.Count==2,"successful reads restore actual transport progress even with silent PCM");
  ((RenderHealthProvider)original.Source).RequestReset();player.Poll();Check(outputs.Count==2,"late reset from disposed renderer cannot affect replacement");
  clock+=2001;player.Poll();
  Check(!player.IsPlaying && player.IsPaused && !player.HasOutput && player.HasTrack && error?.Message.Contains("Повторный сбой")==true,"repeated failure pauses with reason instead of fighting the driver indefinitely");
  int before=outputs.Count;for(int i=0;i<10;i++){clock+=5000;player.Poll();}Check(outputs.Count==before,"failed recovery never silently resumes or switches device later");
  player.Resume(p);outputs[^1].Render(1000);Check(player.IsPlaying && outputs.Count==before+1 && decodes==1,"explicit Play can reopen the same selected output without decoding again");
  clock+=31000;outputs[^1].Render(1000);var live=outputs[^1];var health=(RenderHealthProvider)live.Source;
  health.RequestReset();Check(outputs[^1]==live && !live.Disposed,"reset callback never stops or rebuilds native output on callback thread");player.Poll();
  Check(outputs[^1]!=live && live.Disposed && player.IsPlaying && recovered==2,"Poll handles driver reset on control thread");
  clock+=31000;outputs[^1].Render(1000);await player.PrepareNextAsync(new(){Path="b",Title="B"});var retained=outputs[^1];((RenderHealthProvider)retained.Source).RequestReset();player.Poll();
  outputs[^1].Render(format.SampleRate*6);player.Poll();Check(player.ActiveTrack?.Path=="b" && decodes==2,"prepared gapless successor survives output recovery");
  // A real decoded-PCM pause in the simulated direct output releases its renderer.
  player.Pause();int pausedCount=outputs.Count;for(int i=0;i<5;i++){clock+=5000;player.Poll();}
  Check(player.IsPaused && !player.HasOutput && outputs.Count==pausedCount,"user pause never triggers autonomous playback");
  var broken=new RenderHealthProvider(new BrokenSource(new WaveFormat(48000,32,2)),()=>clock);broken.Arm();var buffer=Enumerable.Repeat((byte)88,256).ToArray();
  Check(broken.Read(buffer,4,248)==248 && broken.Failure is InvalidDataException && buffer.Skip(4).Take(248).All(b=>b==0) && buffer[0]==88 && buffer[^1]==88,"decoder exception stays inside managed callback and fills only requested output with silence");
  int failures=0;var badOutputs=new List<TestOutput>();using var failed=new AudioPlayer((_,_)=>Task.FromResult(Track(format)),source=>{if(badOutputs.Count==1)throw new IOException("fixture busy output");var o=new TestOutput(source);badOutputs.Add(o);return o;},()=>clock);
  failed.Ended+=ex=>{if(ex?.Message.Contains("fixture busy output")==true)failures++;};await failed.OpenAsync(new(){Path="a"},p,CancellationToken.None);
  ((RenderHealthProvider)badOutputs[0].Source).RequestReset();failed.Poll();
  Check(failures==1 && failed.IsPaused && !failed.IsPlaying && !failed.HasOutput && failed.HasTrack,"unavailable same-device reopen leaves decoded music paused and reports actual error");
  failed.Poll();Check(failures==1,"failed reopen error delivered once");
  // Fake rate changes use the same cached-rate hook as the native ASIO adapter.
  long rateClock=10000;var rateOutputs=new List<TestOutput>();using var ratePlayer=new AudioPlayer((_,_)=>Task.FromResult(Track(format)),s=>{var o=new TestOutput(s);rateOutputs.Add(o);return o;},()=>rateClock);
  await ratePlayer.OpenAsync(new(){Path="rate"},p,CancellationToken.None);((RenderHealthProvider)rateOutputs[0].Source).DeviceSampleRate=()=>44100;ratePlayer.Poll();
  Check(rateOutputs.Count==2 && ratePlayer.IsPlaying && ratePlayer.OutputFormat?.SampleRate==48000,"external rate change reinitializes original source rate without resampling or route fallback");
  await MainWindow.VerifyOutputRecoveryUiAsync(checks);
  // The rendered timeline is PCM frames, not TimeSpan-rounded byte offsets.
  // Verify exact recovery at nonintegral-ms positions across source formats.
  foreach(var (rate,bits,channels,floating) in new[]{
   (44100,16,1,false),(44100,24,2,false),(44100,32,6,false),
   (48000,16,2,false),(48000,24,6,false),(48000,32,1,true),
   (96000,16,6,false),(96000,24,1,false),(96000,32,2,true),
   (192000,16,1,false),(192000,24,2,false),(192000,32,6,true)})
  {
   var fmt=floating?WaveFormat.CreateIeeeFloatWaveFormat(rate,channels):new WaveFormat(rate,bits,channels);
   long tick=10000;int opened=0;var created=new List<TestOutput>();
   using var exact=new AudioPlayer((_,_)=>{opened++;return Task.FromResult(Track(fmt));},source=>{var o=new TestOutput(source);created.Add(o);return o;},()=>tick,_=>Math.Max(2,channels));
   var settings=new Preferences{Mode="ASIO",Device="fixture",Gapless=false,Volume=1,EqualizerEnabled=true,EqualizerEngine="fir"};
   settings.EqualizerBands[8]=2;
   await exact.OpenAsync(new(){Path="matrix",Title="Matrix"},settings,CancellationToken.None);
   int sent=rate/10+7;created[0].Render(sent);
   long beforeFrame=(long)Math.Round(exact.Position*rate);
   Check(beforeFrame==sent,$"FIR timeline is exact at {rate}/{bits}/{channels}/{floating}");
   tick+=2001;exact.Poll();long afterFrame=(long)Math.Round(exact.Position*rate);
   Check(created.Count==2&&opened==1&&exact.IsPlaying&&afterFrame==beforeFrame,$"PCM frame preserved through recovery at {rate}/{bits}/{channels}/{floating}");
   created[1].Render(257);Check((long)Math.Round(exact.Position*rate)==sent+257,$"PCM timeline resumes exactly at {rate}/{bits}/{channels}/{floating}");
  }
  File.WriteAllText(Path.Combine(directory,"output-recovery.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Deterministic render callbacks, missing callbacks, native-reset notification seam, external-rate seam, repeated failure, selected-route preservation and real WPF error UI. Physical ASIO is tested separately with digital silence."},new JsonSerializerOptions{WriteIndented=true}));
 }
}

public partial class MainWindow
{
 internal static async Task VerifyOutputRecoveryUiAsync(List<string> checks)
 {
  var p=new Preferences{Mode="ASIO",Device="ASIO fixture",Volume=.17,Gapless=false};Library.Save(p);long clock=10000;
  var format=new WaveFormat(48000,24,2);IWaveProvider? source=null;
  var player=new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(new byte[format.AverageBytesPerSecond*5],format)),s=>{source=s;return new CollectionOutput(s);},()=>clock,readAhead:true);
  var w=new MainWindow(player,_=>[new("ASIO fixture","ASIO fixture")]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};w.timer.Stop();
  try
  {
   w.Show();await w.StartTrackAsync(new(){Path="fixture",Title="Fixture",DurationSeconds=5},true);((RenderHealthProvider)source!).RequestReset();player.Poll();
   if(!w.CaptureAudioPath().Steps.Any(s=>s.Name=="Состояние ASIO" && s.Detail.Contains("перезапущен")))throw new Exception("ASIO recovery absent from audio path");checks.Add("expanded audio path includes actual recovery reason");
   var incident=w.playbackJournal.Entries.LastOrDefault();if(incident is null || incident.Recovered || !incident.Detail.Contains("Обнаружено:") || !incident.Detail.Contains("На момент сбоя") || !incident.Detail.Contains("Запросов:") || !incident.Detail.Contains("Буфер PCM:") || !incident.Detail.Contains("ожидается подтверждение"))throw new Exception("Recovery journal lost its pre-recovery ASIO snapshot");checks.Add("recovery journal retains timestamp, callback state and outcome from before reinitialization");
   source!.Read(new byte[4096],0,4096);player.Poll();if(w.playbackJournal.Entries.Last().Title!="Запросы драйвера возобновились")throw new Exception("Successful callbacks were not recorded after recovery");checks.Add("recovery confirmation is logged only after a completed real render request");
   ((RenderHealthProvider)source!).RequestReset();player.Poll();await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   if(!w.deviceBlocked || player.IsPlaying || w.disconnectedWindow is null || !w.StatusText.Text.Contains("Повторный сбой") || !w.disconnectedWindow.Title.Contains("Аудиовыход остановлен"))throw new Exception("Output failure UI did not pause and explain actual reason");checks.Add("real WPF transport pauses and presents output error instead of a false Playing indicator");
  }
  finally{w.Close();}
 }
}
