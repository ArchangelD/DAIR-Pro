using System.IO;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;
internal static class AsioReuseTests
{
 sealed class Output(IWaveProvider source):IWavePlayer
 {
  internal int Starts,Stops;internal bool Disposed;internal IWaveProvider Source=>source;
  public WaveFormat OutputWaveFormat=>source.WaveFormat;public PlaybackState PlaybackState{get;private set;}
  public float Volume{get;set;}=1;public event EventHandler<StoppedEventArgs>? PlaybackStopped;
  public void Init(IWaveProvider value)=>throw new NotSupportedException();
  public void Play(){Starts++;PlaybackState=PlaybackState.Playing;}
  public void Pause()=>throw new Exception("ASIO must stay running");
  public void Stop(){Stops++;PlaybackState=PlaybackState.Stopped;PlaybackStopped?.Invoke(this,new());}
  public void Dispose(){Disposed=true;Stop();}
  internal byte[] Render(int frames){var data=new byte[frames*source.WaveFormat.BlockAlign];if(source.Read(data,0,data.Length)!=data.Length)throw new Exception("ASIO received a short buffer");return data;}
 }
 sealed class Stream(byte[] bytes,WaveFormat format):RawSourceWaveStream(new MemoryStream(bytes,false),format)
 {internal bool Closed;protected override void Dispose(bool disposing){Closed=true;base.Dispose(disposing);}}
 static byte[] Samples(WaveFormat f,int frames,double level)
 {var bytes=new byte[frames*f.BlockAlign];int size=f.BitsPerSample/8;for(int i=0;i<bytes.Length;i+=size)DspProvider.Encode(bytes.AsSpan(i,size),f,level);return bytes;}
 static double Sample(byte[] bytes,WaveFormat f,int frame)=>DspProvider.Decode(bytes.AsSpan(frame*f.BlockAlign,f.BitsPerSample/8),f);
 internal static async Task RunAsync(string directory)
 {
  List<string> checks=[];void Check(bool value,string name){if(!value)throw new Exception(name);checks.Add(name);}
  List<Output> outputs=[];List<Stream> streams=[];TaskCompletionSource<DecodedTrack>? pending=null;TaskCompletionSource? decodeStarted=null;
  DecodedTrack Decode(string path)
  {
   var f=path=="rate"?new WaveFormat(96000,24,2):path=="mono"?new WaveFormat(48000,24,1):path=="six"?new WaveFormat(48000,24,6):path=="float"?WaveFormat.CreateIeeeFloatWaveFormat(48000,2):new WaveFormat(48000,path=="16"?16:path=="32"?32:24,2);
   var stream=new Stream(Samples(f,path=="short"?48:f.SampleRate*4,path=="negative"?-.25:.25),f);streams.Add(stream);return new(stream);
  }
  var preferences=new Preferences{Mode="ASIO",Device="fixture",Volume=1,EqualizerEnabled=false};
  Task<DecodedTrack> Load(string path,CancellationToken token){if(path=="slow"){decodeStarted?.TrySetResult();return pending!.Task;}return path=="bad"?Task.FromException<DecodedTrack>(new IOException("decoder fixture")):Task.FromResult(Decode(path));}
  using var player=new AudioPlayer(Load,source=>{var output=new Output(source);outputs.Add(output);return output;}){TestAsioLifecycle=true};
  int ended=0;player.Ended+=error=>{if(error is not null)throw error;ended++;};
  await player.OpenAsync(new(){Path="24"},preferences,CancellationToken.None);var first=outputs[0];
  Check(first.OutputWaveFormat.BitsPerSample==32 && Sample(first.Render(1024),first.OutputWaveFormat,0)==.25,"initial ASIO PCM32 packing remains exact without an added opening fade");
  async Task Change(string path,double? seek=null,bool paused=false)
  {var old=outputs[^1];var change=player.OpenAsync(new(){Path=path},preferences,CancellationToken.None,()=>seek,paused);old.Render(1024);await change;}
  foreach(string path in new[]{"negative","16","32","24"})
  {
   var old=streams[^1];await Change(path,1);var bytes=first.Render(1024);
   Check(outputs.Count==1 && first.Starts==1 && first.Stops==0 && old.Closed,"source replacement retains one driver and closes old decoder: "+path);
   Check(Sample(bytes,first.OutputWaveFormat,0)==0 && Sample(bytes,first.OutputWaveFormat,1023)==(path=="negative"?-.25:.25) && player.Position>=1,"replacement fades from silence and honors initial seek: "+path);
  }
  player.Pause();first.Render(1024);double position=player.Position;Check(first.Render(1024).All(b=>b==0) && player.Position==position && first.Stops==0,"ASIO pause keeps silence callbacks and freezes music");
  await Change("16",2,true);position=player.Position;Check(player.IsPaused && first.Render(1024).All(b=>b==0) && player.Position==position,"paused replacement keeps new track silent at the requested position");
  player.Seek(1,preferences);player.Resume(preferences);first.Render(1024);Check(player.IsPlaying && player.Position>=1 && first.Starts==1 && first.Stops==0,"paused seek and resume never restart driver");
  await player.PrepareNextAsync(new(){Path="negative"},false);await Change("negative");first.Render(1024);Check(outputs.Count==1 && player.ActiveTrack?.Path=="negative","prepared next decoder uses same running ASIO renderer");
  pending=new(TaskCreationOptions.RunContinuationsAsynchronously);decodeStarted=new(TaskCreationOptions.RunContinuationsAsynchronously);using(var cancel=new CancellationTokenSource())
  {
   var slow=player.OpenAsync(new(){Path="slow"},preferences,cancel.Token);first.Render(1024);await decodeStarted.Task;cancel.Cancel();await Change("32");var stale=Decode("16");var staleStream=streams[^1];pending.SetResult(stale);
   try{await slow;throw new Exception("stale decode accepted");}catch(OperationCanceledException){}
   Check(staleStream.Closed && player.ActiveTrack?.Path=="32" && outputs.Count==1 && first.Stops==0,"late canceled decoder cannot close or overwrite newer track/output");
  }
  first.Render(1024);await Change("short");first.Render(1024);player.Poll();player.Poll();Check(ended==1 && player.IsPaused && player.HasOutput && first.Stops==0,"musical EOF fires once while ASIO continues silence callbacks");
  Check(first.Render(1024).All(b=>b==0),"driver receives silence after EOF");await Change("24");first.Render(1024);Check(player.IsPlaying && outputs.Count==1 && first.Starts==1,"automatic next track can reuse ASIO after EOF");
  await Change("rate");Check(outputs.Count==2 && first.Disposed && player.SourceFormat?.SampleRate==96000,"sample-rate change rebuilds exact-rate output");
  await Change("float");Check(outputs.Count==3 && outputs[^1].OutputWaveFormat.Encoding==WaveFormatEncoding.IeeeFloat,"float container gets its own driver initialization");
  await Change("mono");Check(outputs.Count==4 && outputs[^1].OutputWaveFormat.Channels==1,"output channel-count change rebuilds renderer");
  await Change("six");Check(outputs.Count==5 && player.DownmixActive,"multichannel source is correctly downmixed for stereo hardware");
  await Change("24");Check(outputs.Count==5 && !player.DownmixActive && outputs[^1].Starts==1,"downmixed surround and stereo share compatible stereo PCM32 output");
  preferences.ChannelOffset=2;await Change("24");Check(outputs.Count==6,"ASIO channel offset change rebuilds output");
  preferences.Device="other";await Change("24");Check(outputs.Count==7,"device change rebuilds output");
  player.SuspendForDeviceLoss();Check(!player.HasOutput && player.IsPaused,"device loss releases retained output");player.Resume(preferences);Check(outputs.Count==8 && player.IsPlaying,"explicit resume rebuilds output after device loss");outputs[^1].Render(1024);
  var broken=player.OpenAsync(new(){Path="bad"},preferences,CancellationToken.None);outputs[^1].Render(1024);try{await broken;throw new Exception("decoder failure swallowed");}catch(IOException){}
  Check(!player.HasOutput && outputs[^1].Disposed,"decoder failure safely releases output instead of leaving a false playing state");
  await player.OpenAsync(new(){Path="24"},preferences,CancellationToken.None);player.Stop();Check(outputs[^1].Disposed && !player.HasTrack && !player.HasOutput,"explicit Stop fully releases driver and track");
  // Stop during decode must prevent a late completion from resurrecting ASIO.
  await player.OpenAsync(new(){Path="24"},preferences,CancellationToken.None);outputs[^1].Render(1024);pending=new(TaskCreationOptions.RunContinuationsAsynchronously);decodeStarted=new(TaskCreationOptions.RunContinuationsAsynchronously);var stopped=player.OpenAsync(new(){Path="slow"},preferences,CancellationToken.None);outputs[^1].Render(1024);await decodeStarted.Task;player.Stop();var late=Decode("24");var lateStream=streams[^1];pending.SetResult(late);try{await stopped;throw new Exception("stopped decode accepted");}catch(OperationCanceledException){}
  Check(lateStream.Closed && !player.HasOutput && !player.HasTrack,"Stop during replacement disposes late decoder and does not reopen driver");
  File.WriteAllText(Path.Combine(directory,"asio-reuse.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Production ASIO source packing, transport and replacement with controlled render callbacks; lifecycle, EOF, precision, formats, cancellation, prepared next, pause/seek and errors. Physical ASIO measured separately."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
