using System.IO;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;
internal static class TransportTests
{
 sealed class PullOutput(IWaveProvider source):IWavePlayer
 {
  internal IWaveProvider Source=>source;internal int Starts,Stops;internal bool Disposed;
  public WaveFormat OutputWaveFormat=>source.WaveFormat;public PlaybackState PlaybackState{get;private set;}
  public float Volume{get;set;}=1;public event EventHandler<StoppedEventArgs>? PlaybackStopped;
  public void Init(IWaveProvider provider)=>throw new NotSupportedException();
  public void Play(){Starts++;PlaybackState=PlaybackState.Playing;}
  public void Pause()=>PlaybackState=PlaybackState.Paused;
  public void Stop(){Stops++;PlaybackState=PlaybackState.Stopped;PlaybackStopped?.Invoke(this,new());}
  public void Dispose(){Disposed=true;Stop();}
  internal byte[] Render(int frames)
  {var bytes=new byte[frames*source.WaveFormat.BlockAlign];source.Read(bytes,0,bytes.Length);return bytes;}
 }
 sealed class ProbeStream(byte[] bytes,WaveFormat format):RawSourceWaveStream(new MemoryStream(bytes,false),format)
 {
  internal bool Disposed;protected override void Dispose(bool disposing){Disposed=true;base.Dispose(disposing);}
 }
 static byte[] Constant(WaveFormat f,int frames,double level)
 {
  var bytes=new byte[frames*f.BlockAlign];int size=f.BitsPerSample/8;
  for(int offset=0;offset<bytes.Length;offset+=size)DspProvider.Encode(bytes.AsSpan(offset,size),f,level);return bytes;
 }
 static double Sample(byte[] bytes,WaveFormat f,int frame)=>DspProvider.Decode(bytes.AsSpan(frame*f.BlockAlign,f.BitsPerSample/8),f);
 internal static async Task RunAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  foreach(int rate in new[]{44100,48000,96000,192000})foreach(int channels in new[]{1,2})foreach(int bits in new[]{8,16,24,32,0})
  {
   var f=bits==0?WaveFormat.CreateIeeeFloatWaveFormat(rate,channels):new WaveFormat(rate,bits,channels);
   int fade=Math.Max(2,(int)Math.Round(rate*.008));using var raw=new ProbeStream(Constant(f,fade*12,.5),f);
   var transport=new SharedTransportProvider(raw);var buffer=new byte[fade*f.BlockAlign+8];Array.Fill(buffer,(byte)93);
   int read=transport.Read(buffer,4,fade*f.BlockAlign);var ramp=buffer.AsSpan(4,read).ToArray();
   Check(read==fade*f.BlockAlign && buffer.Take(4).Concat(buffer.TakeLast(4)).All(b=>b==93),$"aligned envelope and offset guards {bits}/{rate}/{channels}");
   Check(Sample(ramp,f,0)==0 && Sample(ramp,f,fade-1)==.5,"initial envelope has zero and full endpoints");
   var stable=new byte[fade*f.BlockAlign];transport.Read(stable,0,stable.Length);Check(stable.SequenceEqual(Constant(f,fade,.5)),"stable PCM is byte exact");
   transport.SetPaused(true);var quiet=transport.WaitForQuiet();transport.Read(ramp,0,ramp.Length);
   Check(Sample(ramp,f,0)==.5 && Sample(ramp,f,fade-1)==0 && quiet.IsCompletedSuccessfully,"pause reaches zero before completion");
   double maxStep=0;for(int i=1;i<fade;i++)maxStep=Math.Max(maxStep,Math.Abs(Sample(ramp,f,i)-Sample(ramp,f,i-1)));
   Check(maxStep<.012,"pause has no abrupt DC discontinuity");long position=raw.Position;transport.Read(stable,0,stable.Length);
   Check(raw.Position==position && stable.SequenceEqual(Constant(f,fade,0)),"paused read supplies silence without consuming music");
   transport.SetPaused(false);transport.Read(ramp,0,ramp.Length);Check(Sample(ramp,f,0)==0 && Sample(ramp,f,fade-1)==.5,"resume starts from zero");
   transport.SetPaused(true);var partial=new byte[fade/3*f.BlockAlign];transport.Read(partial,0,partial.Length);double last=Sample(partial,f,fade/3-1);
   transport.SetPaused(false);transport.Read(ramp,0,ramp.Length);Check(Math.Abs(Sample(ramp,f,0)-last)<.00001,"rapid reversal begins at current envelope gain");
   bool repositioned=false;transport.SetPaused(true);transport.WhenQuiet(()=>{repositioned=true;raw.Position=0;});transport.SetPaused(false);
   Check(!repositioned,"paused seek remains deferred while a fade is in progress");transport.Read(ramp,0,ramp.Length);
   Check(repositioned && Sample(ramp,f,fade-1)==0,"deferred seek executes at zero even on immediate resume");transport.Read(ramp,0,ramp.Length);
   Check(Sample(ramp,f,0)==0 && Sample(ramp,f,fade-1)==.5,"deferred seek resumes through the envelope");
  }
  var format=new WaveFormat(48000,24,2);var outputs=new List<PullOutput>();var streams=new List<ProbeStream>();
  var pending=new TaskCompletionSource<DecodedTrack>(TaskCreationOptions.RunContinuationsAsynchronously);
  DecodedTrack Decode(string path)
  {
   var f=path=="different"?new WaveFormat(96000,24,2):format;
   var stream=new ProbeStream(Constant(f,f.SampleRate*5,path=="a"?.5:-.5),f);streams.Add(stream);return new(stream);
  }
  using var player=new AudioPlayer((path,_)=>path=="slow"?pending.Task:Task.FromResult(Decode(path)),source=>{var result=new PullOutput(source);outputs.Add(result);return result;});
  var pref=new Preferences{Mode="WASAPI Shared",Device="Bluetooth fixture",Volume=1,EqualizerEnabled=false};int ended=0;player.Ended+=_=>ended++;
  await player.OpenAsync(new(){Path="a"},pref,CancellationToken.None);var first=outputs[0];first.Render(1000);
  player.Pause();var down=first.Render(1000);double pausedPosition=player.Position;first.Render(1000);
  Check(player.IsPaused && player.HasOutput && player.Position==pausedPosition && first.Stops==0,"Shared pause retains renderer and freezes position after fade");
  player.Resume(pref);var up=first.Render(1000);Check(first.Starts==1 && first.Stops==0 && Sample(down,format,999)==0 && Sample(up,format,0)==0,"play/pause never restarts Shared endpoint");
  player.Pause();player.Seek(2,pref);player.Resume(pref);first.Render(1000);
  Check(player.Position>=2 && player.Position<2.1 && first.Stops==0,"pause-seek-immediate-resume preserves running renderer");
  player.Pause();player.Seek(1,pref);player.Resume(pref);player.Seek(3,pref);first.Render(1000);
  Check(player.Position>=3 && player.Position<3.1 && player.IsPlaying,"a new seek after immediate resume supersedes the deferred paused seek");
  var replace=player.OpenAsync(new(){Path="b"},pref,CancellationToken.None,()=>1);down=first.Render(1000);await replace;up=first.Render(1000);
  Check(outputs.Count==1 && first.Starts==1 && first.Stops==0 && streams[0].Disposed && player.ActiveTrack?.Path=="b","manual same-format change safely reuses endpoint and disposes old decoder");
  Check(Sample(down,format,999)==0 && Sample(up,format,0)==0 && Sample(up,format,999)==-.5 && player.Position>=1,"manual replacement crosses silence and applies initial seek before render");
  player.Pause();first.Render(1000);using var cancel=new CancellationTokenSource();var slow=player.OpenAsync(new(){Path="slow"},pref,cancel.Token);
  await Task.Yield();cancel.Cancel();await player.OpenAsync(new(){Path="a"},pref,CancellationToken.None);var stale=Decode("b");var staleStream=streams[^1];pending.SetResult(stale);
  try{await slow;throw new Exception("Canceled decode accepted");}catch(OperationCanceledException){}
  Check(staleStream.Disposed && player.ActiveTrack?.Path=="a" && outputs.Count==1,"canceled stale decode cannot replace newer Shared track");first.Render(1000);
  var changed=player.OpenAsync(new(){Path="different"},pref,CancellationToken.None);down=first.Render(1000);await changed;var next=outputs[^1];up=next.Render(2000);
  Check(outputs.Count==2 && first.Disposed && next.Starts==1 && player.SourceFormat?.SampleRate==96000,"different PCM format recreates correct output");
  Check(Sample(down,format,999)==0 && Sample(up,next.OutputWaveFormat,0)==0,"format change ends and begins at silence");
  player.Pause();player.Seek(2,pref);player.SuspendForDeviceLoss();Check(next.Disposed && !player.HasOutput && player.IsPaused && ended==0 && player.Position==2,"device disconnect releases endpoint, commits pending paused seek and suppresses stale ended event");
  pref.Device="Other fixture";player.Resume(pref);Check(outputs.Count==3 && player.IsPlaying,"explicit output change initializes a new endpoint");
  foreach(string mode in new[]{"ASIO","WASAPI Exclusive"})
  {
   PullOutput? direct=null;using var other=new AudioPlayer((_,_)=>Task.FromResult(Decode("a")),source=>direct=new(source));
   await other.OpenAsync(new(){Path="a"},new(){Mode=mode,Volume=1,EqualizerEnabled=false},CancellationToken.None);
   Check(Sample(direct!.Render(1),format,0)==.5,"Shared envelope does not alter "+mode+" direct PCM");
  }
  Check(await MainWindow.VerifyPausedSharedDisconnectAsync(),"headphone disconnect on Shared pause releases retained renderer and shows output choice");
  File.WriteAllText(Path.Combine(directory,"transport-verification.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,fadeMilliseconds=8,soundPlayed=false,scope="PCM envelopes and real AudioPlayer transitions with controlled in-memory render callbacks. Hardware Bluetooth listening and driver latency are not measured."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
public partial class MainWindow
{
 internal static async Task<bool> VerifyPausedSharedDisconnectAsync()
 {
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="Bluetooth fixture",Gapless=false,Volume=1});
  var f=new WaveFormat(48000,24,2);CollectionOutput? output=null;
  var window=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(new byte[f.AverageBytesPerSecond],f)),source=>output=new(source))){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  try
  {
   window.Show();await window.StartTrackAsync(new(){Path="fixture.wav",DurationSeconds=1},true);window.audio.Pause();
   if(!window.audio.HasOutput || output!.Stops!=0)return false;
   window.deviceWatcher!.OnDeviceStateChanged(window.preferences.Device,NAudio.CoreAudioApi.DeviceState.Unplugged);
   await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   return window.deviceBlocked && window.audio.IsPaused && !window.audio.HasOutput && output.Stops>0 && window.disconnectedWindow is not null;
  }
  finally{window.Close();}
 }
}
