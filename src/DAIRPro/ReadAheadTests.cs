using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Documents;
using NAudio.MediaFoundation;
using NAudio.Wave;
namespace DAIRPro;

internal static class ReadAheadTests
{
 sealed class SlowStream(byte[] bytes,WaveFormat format):RawSourceWaveStream(new MemoryStream(bytes,false),format)
 {
  internal readonly ManualResetEventSlim Release=new(true),Reading=new(false),ReleaseSeek=new(true),Seeking=new(false);
  internal readonly ConcurrentBag<int> ReadThreads=[],SeekThreads=[];internal bool Disposed,Fail;internal int DisposeThread;
  public override int Read(byte[] data,int offset,int count){ReadThreads.Add(Environment.CurrentManagedThreadId);if(!Release.IsSet)Reading.Set();Release.Wait();if(Fail)throw new InvalidDataException("fixture delayed decoder fault");return base.Read(data,offset,count);}
  public override long Position{get=>base.Position;set{SeekThreads.Add(Environment.CurrentManagedThreadId);if(!ReleaseSeek.IsSet)Seeking.Set();ReleaseSeek.Wait();base.Position=value;}}
  protected override void Dispose(bool disposing){Disposed=true;DisposeThread=Environment.CurrentManagedThreadId;base.Dispose(disposing);}
 }
 sealed class Output(IWaveProvider source):IWavePlayer
 {
  internal IWaveProvider Source=>source;internal int Starts,Stops;public WaveFormat OutputWaveFormat=>source.WaveFormat;public PlaybackState PlaybackState{get;private set;}public float Volume{get;set;}=1;
  public event EventHandler<StoppedEventArgs>? PlaybackStopped{add{}remove{}}
  public void Init(IWaveProvider provider)=>throw new NotSupportedException();public void Play(){Starts++;PlaybackState=PlaybackState.Playing;}public void Pause()=>PlaybackState=PlaybackState.Paused;public void Stop(){Stops++;PlaybackState=PlaybackState.Stopped;}public void Dispose()=>Stop();
 }
 static byte[] Pcm(WaveFormat format,int frames,Func<int,int,double> value)
 {
  var bytes=new byte[frames*format.BlockAlign];int size=format.BitsPerSample/8;for(int i=0;i<frames;i++)for(int ch=0;ch<format.Channels;ch++)DspProvider.Encode(bytes.AsSpan(i*format.BlockAlign+ch*size,size),format,value(i,ch));return bytes;
 }
 static async Task Wait(Func<bool> condition,string label){for(int i=0;i<1000;i++){if(condition())return;await Task.Delay(5);}throw new Exception("Timed out: "+label);}
 internal static async Task RunAsync(string directory)
 {
  var checks=new List<string>();void Check(bool value,string label){if(!value)throw new Exception(label);checks.Add(label);}
  foreach(int channels in new[]{1,2,6})foreach(int bits in new[]{16,24,32})
  {
   var format=new WaveFormat(48000,bits,channels);var bytes=Pcm(format,2400,(frame,ch)=>.1*Math.Sin(frame*.013+ch));var raw=new SlowStream(bytes,format);var buffered=new ReadAheadWaveStream(raw,"fixture");
   try
   {
    await buffered.PrimeAsync(CancellationToken.None);var output=Enumerable.Repeat((byte)71,bytes.Length+12).ToArray();int caller=Environment.CurrentManagedThreadId,n=buffered.Read(output,6,bytes.Length);
    Check(n==bytes.Length && output.AsSpan(6,n).SequenceEqual(bytes) && output.Take(6).Concat(output.TakeLast(6)).All(b=>b==71),$"buffered {channels}-channel {bits}-bit PCM is byte exact with buffer guards");
    Check(raw.ReadThreads.All(id=>id!=caller) && raw.ReadThreads.Distinct().Count()==1,$"{channels}/{bits} decoding is owned by one dedicated thread");
    await Wait(()=>buffered.AtEnd,"source EOF");Check(buffered.Read(output,0,format.BlockAlign)==0 && buffered.Position==bytes.Length,$"{channels}/{bits} reports real EOF after all PCM has been consumed");
   }
   finally{buffered.Dispose();await buffered.Completion;}
   Check(raw.Disposed && raw.DisposeThread==raw.ReadThreads.First(),$"{channels}/{bits} closes the decoder on its owning thread");
  }
  {
   var format=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);var data=Pcm(format,48000*3,(_,_)=>.1);var raw=new SlowStream(data,format);var full=new ReadAheadWaveStream(raw,"full-end-fixture");
   try{await full.PrimeAsync(CancellationToken.None);await Wait(()=>full.BufferedBytes==data.Length,"full reserve at exact EOF");raw.Release.Reset();var output=new byte[data.Length+format.BlockAlign*256];int count=full.Read(output,0,output.Length);Check(count==data.Length && full.Read(output,0,format.BlockAlign)==0 && output.Take(count).SequenceEqual(data),"exactly full PCM reserve ends without synthetic silence or another decoder request");}
   finally{raw.Release.Set();full.Dispose();await full.Completion;}
  }
  foreach(int channels in new[]{2,6})
  {
   var format=new WaveFormat(48000,24,channels);var first=Pcm(format,2400,(frame,ch)=>.1*Math.Sin(frame*.01+ch));var next=Pcm(format,2400,(frame,ch)=>.2*Math.Sin(frame*.03+ch));Output? boundary=null;
   using var gapless=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new RawSourceWaveStream(new MemoryStream(path=="first"?first:next,false),format))),provider=>boundary=new(provider),channelCapacity:_=>channels,readAhead:true);
   var preferences=new Preferences{Mode="ASIO",Device="fixture",Volume=1};await gapless.OpenAsync(new(){Path="first"},preferences,CancellationToken.None);await gapless.PrepareNextAsync(new(){Path="next"});var identity=gapless.OutputIdentity;
   var data=new byte[first.Length+100*format.BlockAlign];int count=boundary!.Source.Read(data,0,data.Length);gapless.Poll();
   Check(count==data.Length && data.SequenceEqual(first.Concat(next.Take(100*format.BlockAlign))) && gapless.ActiveTrack?.Path=="next" && ReferenceEquals(identity,gapless.OutputIdentity),$"buffered {channels}-channel gapless transition retains exact PCM and the same renderer");
  }
  {
   var format=new WaveFormat(48000,16,2);var data=Pcm(format,4800,(frame,ch)=>.1*Math.Sin(frame*.01+ch));var owner=new DecodedTrack(new RawSourceWaveStream(new MemoryStream(data,false),format));var cue=new DecodedTrack(new CueSegmentStream(owner,new(){StartSeconds=.025,EndSeconds=.075}));
   try{await cue.BufferAsync("cue-fixture",CancellationToken.None);var output=new byte[2400*format.BlockAlign];int count=cue.Stream.Read(output,0,output.Length);Check(count==output.Length && output.SequenceEqual(data.Skip(1200*format.BlockAlign).Take(output.Length)),"buffered CUE keeps exact segment boundaries and PCM");}
   finally{cue.Dispose();await cue.Closed;}
  }
  var stereo=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);var music=Pcm(stereo,48000*15,(frame,ch)=>frame<48000*5?.2*(ch==0?1:-1):.7*(ch==0?1:-1));
  var source=new SlowStream(music,stereo);var readAhead=new ReadAheadWaveStream(source,"blocked-fixture");double maxCallbackMs=0;
  try
  {
   await readAhead.PrimeAsync(CancellationToken.None);await Wait(()=>readAhead.BufferedBytes>=stereo.AverageBytesPerSecond*2.8,"full initial buffer");source.Release.Reset();
   var chunk=new byte[480*stereo.BlockAlign];readAhead.Read(chunk,0,chunk.Length);await Wait(()=>source.Reading.IsSet,"background read entered deliberate stall");
   var clock=Stopwatch.StartNew();int count=readAhead.Read(chunk,0,chunk.Length);clock.Stop();maxCallbackMs=clock.Elapsed.TotalMilliseconds;
   Check(count==chunk.Length && !source.Release.IsSet && chunk.AsSpan().SequenceEqual(music.AsSpan(chunk.Length,chunk.Length)),"render consumes cached PCM while its decoder is deliberately blocked");
   Check(maxCallbackMs<100,"blocked decoder does not block the PCM callback");
   while(readAhead.BufferedBytes>0)readAhead.Read(chunk,0,Math.Min(chunk.Length,readAhead.BufferedBytes));long position=readAhead.Position;var silence=new byte[chunk.Length];readAhead.Read(silence,0,silence.Length);readAhead.Read(silence,0,silence.Length);
   Check(readAhead.Underruns==1 && readAhead.Position==position && silence.All(b=>b==0),"buffer exhaustion returns silence without pretending to be EOF or consuming music frames");
   await Task.Delay(2100);Check(readAhead.IsStalled,"a prolonged blocked decoder remains observable after the PCM reserve is exhausted");
   var seek=Stopwatch.StartNew();readAhead.Position=stereo.AverageBytesPerSecond*5;seek.Stop();Check(seek.ElapsedMilliseconds<100 && !source.Release.IsSet,"a seek invalidates cached data immediately without entering the blocked decoder");
   source.Release.Set();await readAhead.PrimeAsync(CancellationToken.None);var resumed=new byte[960*stereo.BlockAlign];readAhead.Read(resumed,0,resumed.Length);
   Check(Math.Abs(DspProvider.Decode(resumed.AsSpan(900*stereo.BlockAlign,4),stereo)-.7)<1e-6 && Math.Abs(DspProvider.Decode(resumed.AsSpan(900*stereo.BlockAlign+4,4),stereo)+.7)<1e-6,"late pre-seek reads are discarded and the new region resumes with the correct channels");
   Check(source.SeekThreads.All(id=>id==source.ReadThreads.First()),"decoder seeking stays on the same background thread as decoding");
   Check(!readAhead.IsStalled,"returning decoder data clears the exhausted-buffer stall state");
   source.Reading.Reset();source.Release.Reset();readAhead.Read(chunk,0,chunk.Length);await Wait(()=>source.Reading.IsSet,"second deliberate stall");var stop=Stopwatch.StartNew();readAhead.Dispose();stop.Stop();
   Check(stop.ElapsedMilliseconds<100 && !readAhead.Completion.IsCompleted && !source.Disposed,"closing a stalled source returns without concurrently disposing its decoder");
   using(var cancel=new CancellationTokenSource()){var waiting=ReadAheadWaveStream.WaitForPathAsync("blocked-fixture",cancel.Token);cancel.Cancel();bool stopped=false;try{await waiting;}catch(OperationCanceledException){stopped=true;}Check(stopped,"waiting to replace a music file is cancellable while its old decoder closes");}
  }
  finally{source.Release.Set();source.ReleaseSeek.Set();readAhead.Dispose();await readAhead.Completion;}
  Check(source.Disposed && source.DisposeThread==source.ReadThreads.First(),"blocked source is safely released after its pending read returns");
  var broken=new SlowStream(music,stereo);var failing=new ReadAheadWaveStream(broken,"fault-fixture");
  try
  {
   await failing.PrimeAsync(CancellationToken.None);broken.Fail=true;var data=new byte[480*stereo.BlockAlign];failing.Read(data,0,data.Length);await Wait(()=>failing.Completion.IsCompleted,"decoder exception");
   var health=new RenderHealthProvider(failing,()=>0);health.Read(data,0,data.Length);Check(health.Failure is IOException && data.All(b=>b==0),"background decode failures reach the managed health monitor without escaping through native ASIO");
  }
  finally{failing.Dispose();await failing.Completion;}
  var canceledSource=new SlowStream(music,stereo);canceledSource.Release.Reset();var canceled=new ReadAheadWaveStream(canceledSource,"cancel-fixture");
  try{using var token=new CancellationTokenSource();var prime=canceled.PrimeAsync(token.Token);token.Cancel();bool canceledPrime=false;try{await prime;}catch(OperationCanceledException){canceledPrime=true;}Check(canceledPrime,"canceling track preparation does not wait for a blocked decoder");}
  finally{canceled.Dispose();canceledSource.Release.Set();await canceled.Completion;}
  var slowSeek=new SlowStream(music,stereo);slowSeek.ReleaseSeek.Reset();Output? latestRenderer=null;
  using(var latest=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(path=="slow"?slowSeek:new SlowStream(music,stereo))),s=>latestRenderer=new(s),readAhead:true))
  {
   using var oldCancellation=new CancellationTokenSource();var preferences=new Preferences{Mode="ASIO",Device="fixture",Volume=1};var oldOpen=latest.OpenAsync(new(){Path="slow",Title="Slow"},preferences,oldCancellation.Token,()=>5);
   try
   {
    await Wait(()=>slowSeek.Seeking.IsSet,"initial source seek deliberately stalled");oldCancellation.Cancel();await latest.OpenAsync(new(){Path="fast",Title="Fast"},preferences,CancellationToken.None);
    bool canceledOpen=false;try{await oldOpen;}catch(OperationCanceledException){canceledOpen=true;}catch(ObjectDisposedException){canceledOpen=true;}
    Check(canceledOpen && latest.IsPlaying && latest.ActiveTrack?.Path=="fast" && latestRenderer!.Stops==0,"a late canceled buffered preparation cannot stop the newer playing track");
   }
   finally{slowSeek.ReleaseSeek.Set();slowSeek.Release.Set();}
  }
  await Wait(()=>slowSeek.Disposed,"retire canceled source");
  MediaFoundationApi.Startup();string m4a=Path.Combine(directory,"fixture.m4a");var aacFormat=new WaveFormat(44100,16,2);var aacPcm=Pcm(aacFormat,44100*5,(frame,ch)=>.15*Math.Sin(2*Math.PI*(ch==0?440:660)*frame/44100));
  using(var wave=new RawSourceWaveStream(new MemoryStream(aacPcm,false),aacFormat))MediaFoundationEncoder.EncodeToAac(wave,m4a,192000);
  byte[] expected;WaveFormat decodedFormat;
  using(var reference=await Decoder.OpenAsync(m4a,CancellationToken.None)){decodedFormat=reference.Stream.WaveFormat;expected=new byte[decodedFormat.AverageBytesPerSecond];int n=reference.Stream.Read(expected,0,expected.Length);expected=expected.AsSpan(0,n).ToArray();}
  var aac=await Decoder.OpenAsync(m4a,CancellationToken.None);var aacBuffer=new ReadAheadWaveStream(aac.Stream,m4a);
  try{await aacBuffer.PrimeAsync(CancellationToken.None);await Wait(()=>aacBuffer.BufferedBytes>=expected.Length,"AAC PCM prefetch");var actual=new byte[expected.Length];aacBuffer.Read(actual,0,actual.Length);Check(actual.SequenceEqual(expected),"real Media Foundation M4A decoding remains sample exact through read-ahead");}
  finally{aacBuffer.Dispose();await aacBuffer.Completion;}
  Output? renderer=null;int opens=0;var track=Library.ReadTrack(m4a);
  using(var player=new AudioPlayer(async(path,token)=>{opens++;return await Decoder.OpenAsync(path,token);},provider=>renderer=new(provider),readAhead:true))
  {
   var p=new Preferences{Mode="ASIO",Device="fixture",Volume=1};await player.OpenAsync(track,p,CancellationToken.None);Check(player.HealthDiagnostics.Contains("Буфер PCM") && player.SourceFormat?.Channels==2,"production player pipeline buffers actual M4A before starting output");
   var data=new byte[256*renderer!.Source.WaveFormat.BlockAlign];renderer.Source.Read(data,0,data.Length);var initial=player.OutputIdentity;player.Seek(2,p);renderer.Source.Read(data,0,data.Length);Check(ReferenceEquals(initial,player.OutputIdentity) && player.Position>=2,"continuous seeking through buffered M4A preserves the renderer");
   player.Pause();player.Resume(p);Check(player.IsPlaying && opens==1,"pause/resume retains the existing M4A decoder and buffer");
   ((RenderHealthProvider)renderer!.Source).RequestReset();player.Poll();Check(player.IsPlaying && opens==1 && player.LastOutputRecovery.Contains("перезапущен"),"same-output recovery retains the decoded M4A source and PCM buffer");
   player.Pause();Check(player.HealthDiagnostics.Contains("Запросов:") && player.HealthDiagnostics.Contains("Буфер PCM"),"callback and buffer diagnostics remain available after releasing the output");
  }
  var editPreferences=new Preferences{Mode="ASIO",Device="fixture",Volume=1,Gapless=false};Library.Save(editPreferences);var editingAudio=new AudioPlayer(Decoder.OpenAsync,provider=>new Output(provider),readAhead:true);
  var editing=new MainWindow(editingAudio,_=>[new("fixture","Fixture")]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};
  try
  {
   editing.Show();await editing.InitializeLibraryAsync([],false);await editing.StartTrackAsync(track,true);await editing.NextTrackReady;
   var saved=await editing.SaveTagsAsync([track],new TagPatch(Title:"Buffered M4A fixture"),_=>{},CancellationToken.None);
   using var tags=TagLib.File.Create(m4a);Check(saved.Saved==1 && saved.Errors.Count==0 && tags.Tag.Title=="Buffered M4A fixture" && editingAudio.IsPlaying,"tag editing waits for buffered file handles and resumes the buffered M4A track");
  }
  finally{editing.Close();}
  var text=new TextBlock();var run=new Run("history row");text.Inlines.Add(run);Check(MainWindow.FindAncestor<TextBlock>(run)==text,"history hit testing accepts Run content without calling VisualTreeHelper on a non-visual");
  File.WriteAllText(Path.Combine(directory,"read-ahead.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,maxCallbackMs,soundPlayed=false,scope="Dedicated background PCM ownership; byte-exact mono/stereo/5.1 16/24/32-bit paths; a deliberately blocked decoder, underflow/EOF distinction, seek-generation discard, bounded callback/control completion, safe asynchronous disposal/file-edit cancellation, decoder faults/cancellation, real encoded M4A Media Foundation, player seek/pause/recovery and retained diagnostics, Run hit testing. In-memory output; no physical ASIO or extended user-library soak."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
