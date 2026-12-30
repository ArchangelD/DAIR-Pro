using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 sealed class DelayedSource:WaveStream
 {
  readonly WaveFormat format=new(48000,32,2);long position;
  internal readonly ManualResetEventSlim Entered=new(false),Release=new(false);
  internal bool Delay,Disposed;internal int Reads;
  public override WaveFormat WaveFormat=>format;
  public override long Length=>format.AverageBytesPerSecond*30;
  public override long Position{get=>position;set=>position=value;}
  public override int Read(byte[] buffer,int offset,int count)
  {Reads++;if(Delay){Entered.Set();Release.Wait(10000);}int read=(int)Math.Min(count,Length-position);Array.Clear(buffer,offset,read);position+=read;return read;}
  protected override void Dispose(bool disposing){Disposed=true;base.Dispose(disposing);}
 }
 internal static async Task VerifyStabilityAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  async Task Wait(Func<bool> ready,string label,int timeout=7000){var clock=Stopwatch.StartNew();while(!ready() && clock.ElapsedMilliseconds<timeout)await Task.Delay(25);Check(ready(),label);}
  string aRoot=Path.Combine(directory,"root-a"),bRoot=Path.Combine(directory,"root-b");Directory.CreateDirectory(aRoot);Directory.CreateDirectory(bRoot);
  string Make(string root,string name){string path=Path.Combine(root,name+".wav");var format=new WaveFormat(48000,16,2);using(var writer=new WaveFileWriter(path,format))writer.Write(new byte[format.AverageBytesPerSecond*5],0,format.AverageBytesPerSecond*5);using(var tags=TagLib.File.Create(path)){tags.Tag.Title=name;tags.Tag.Performers=["Artist"];tags.Tag.Album="Album "+name;tags.Save();}return path;}
  string a=Make(aRoot,"Alpha"),b=Make(bRoot,"Beta"),outside=Make(directory,"Queue only");var aTrack=Library.ReadTrack(a);var bTrack=Library.ReadTrack(b);
  long clock=10000;int outputs=0,warnings=0;CollectionOutput? renderer=null;var slow=new DelayedSource();
  Library.Save(new Preferences{Mode="ASIO",Device="fixture",Volume=1,Gapless=false});
  var stalledPlayer=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(slow)),s=>{outputs++;return renderer=new(s);},()=>clock);
  var window=new MainWindow(stalledPlayer,_=>[new("fixture","Fixture")]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  try
  {
   window.Show();window.tracks.Add(aTrack);window.UpdateCounts();await window.StartTrackAsync(aTrack,true);await window.NextTrackReady;stalledPlayer.OutputWarning+=_=>warnings++;
   slow.Delay=true;var rendering=Task.Run(()=>renderer!.Source.Read(new byte[4096],0,4096));await Wait(()=>slow.Entered.IsSet,"source fixture is blocked inside an actual output read");clock+=2501;
   var latency=Stopwatch.StartNew();stalledPlayer.Poll();stalledPlayer.Poll();_ = stalledPlayer.Position;_ = stalledPlayer.Duration;_ = stalledPlayer.PlaybackProcessing;_ = stalledPlayer.HealthDiagnostics;
   window.preferences.EqualizerEnabled=true;window.DspChanged();
   Check(!stalledPlayer.DspUpdatePending&&latency.ElapsedMilliseconds<300,"neutral flat EQ applies immediately without taking the FIR input lock");
   window.preferences.EqualizerBands[9]=6;window.DspChanged();window.RefreshPlaybackPosition();
   File.WriteAllText(Path.Combine(directory,"blocked-source-metrics.json"),JsonSerializer.Serialize(new{elapsedMs=latency.ElapsedMilliseconds,warnings,outputs,pending=stalledPlayer.DspUpdatePending}));
   Check(latency.ElapsedMilliseconds<300 && warnings==1 && outputs==1 && !slow.Disposed && stalledPlayer.DspUpdatePending,"blocked decoding is diagnosed once; UI position and DSP settings remain nonblocking without restarting the driver");
   Check(PlaybackJournal.Explain(null,reason:"Чтение источника или декодирование не завершилось").Title.Contains("чтения"),"source latency has a different explanation from missing driver callbacks");
   int beats=0;var heartbeat=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(15)};heartbeat.Tick+=(_,_)=>beats++;heartbeat.Start();window.StopPlayback();await Task.Delay(150);heartbeat.Stop();
   Check(beats>=4 && stalledPlayer.HasTrack && !slow.Disposed && window.transportSettling,"Stop waits asynchronously while the dispatcher remains responsive and the active decoder stays alive");
   slow.Release.Set();await rendering;await Wait(()=>!window.transportSettling && !stalledPlayer.HasTrack,"pending Stop completes after the source read exits");
   Check(slow.Disposed && renderer!.Stops>0,"decoder and output are released after, never during, the active read");
   var silent=new byte[32];Array.Fill(silent,(byte)99);int before=slow.Reads;renderer!.Source.Read(silent,0,silent.Length);Check(silent.All(v=>v==0) && slow.Reads==before,"quiesced callbacks cannot reenter a released source");
  }
  finally{slow.Release.Set();window.Close();}
  // A deferred reconfiguration applies the latest requested FIR/IIR/FIR settings
  // once the render callback leaves, without recreating the selected output.
  var delayed=new DelayedSource();CollectionOutput? recoveredOutput=null;int deferredOutputs=0;
  using(var deferred=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(delayed)),s=>{deferredOutputs++;return recoveredOutput=new(s);},()=>clock))
  {
   var requested=new Preferences{Mode="ASIO",Device="fixture",Volume=1,Gapless=false,EqualizerEnabled=true,EqualizerEngine="fir",AutoHeadroom=true};
   requested.EqualizerBands[9]=3; // actual FIR must be active before blocked callback
   await deferred.OpenAsync(aTrack,requested,CancellationToken.None);
   delayed.Delay=true;var blocked=Task.Run(()=>recoveredOutput!.Source.Read(new byte[4096],0,4096));
   try{
    await Wait(()=>delayed.Entered.IsSet,"FIR source is blocked in a second render fixture");
    var latency=Stopwatch.StartNew();requested.EqualizerEngine="iir";deferred.UpdateDsp(requested);
    Check(deferred.DspUpdatePending&&latency.ElapsedMilliseconds<300,"FIR to IIR defers without blocking the UI");
    requested.EqualizerEngine="fir";requested.EqualizerBands[9]=6;deferred.UpdateDsp(requested);
    Check(deferred.DspUpdatePending&&latency.ElapsedMilliseconds<300,"Latest FIR coefficients replace the deferred IIR request");
   }finally{delayed.Release.Set();await blocked;}
   deferred.Poll();
   Check(!deferred.DspUpdatePending&&deferred.HeadroomDb<=-5.9&&deferredOutputs==1&&deferred.IsPlaying,"Latest deferred gain and FIR state apply after read exits without restart");
  }
  var index=LibraryWatchIndex.LoadMany([aRoot,bRoot],CancellationToken.None);var rows=index.Scan(aRoot,CancellationToken.None);Check(rows.Count==2 && index.Reads==2 && index.Save(aRoot,CancellationToken.None),"multiple roots share one view and save independent atomic indexes");
  var reloaded=LibraryWatchIndex.LoadMany([aRoot,bRoot],CancellationToken.None);Check(reloaded.LoadedFromDisk && reloaded.Tracks().Count==2 && reloaded.Reads==0,"multiple catalogues restore without reading music files");
  Check(LibraryWatchIndex.NormalizeRoots([aRoot,aRoot.ToUpperInvariant(),Path.Combine(aRoot,"nested"),bRoot]).Count==2,"overlapping roots and case-only duplicates are normalized");
  string offline=bRoot+".offline";Directory.Move(bRoot,offline);
  try
  {
   using(var tags=TagLib.File.Create(a)){tags.Tag.Title="Alpha changed";tags.Save();}File.SetLastWriteTimeUtc(a,DateTime.UtcNow.AddSeconds(2));
   rows=reloaded.Scan(aRoot,CancellationToken.None);Check(rows.Count==2 && rows.Single(t=>t.Path==b).IsUnavailable && rows.Single(t=>t.Path==a).Title=="Alpha changed" && reloaded.UnavailableRoots.Count==1,"an unavailable disk retains marked metadata while another root keeps updating");
  }
  finally{Directory.Move(offline,bRoot);}
  rows=reloaded.Scan(aRoot,CancellationToken.None);Check(rows.All(t=>!t.IsUnavailable) && reloaded.UnavailableRoots.Count==0,"reconnected roots clear their unavailable markers");
  reloaded.Save(aRoot,CancellationToken.None);
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Gapless=false,Volume=1,LibraryMusicFolder=aRoot,LibraryMusicFolders=[aRoot,bRoot]});
  CollectionOutput? multiOutput=null;var multiAudio=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new PrefixProbe(new WaveFormat(48000,32,2)))),s=>multiOutput=new(s));var multi=new MainWindow(multiAudio,_=>[new("fixture","Fixture")]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};multi.timer.Stop();
  try
  {
   multi.Show();await multi.InitializeLibraryAsync([]);await multi.OpenLibraryFolderAsync(aRoot);await Wait(()=>multi.libraryWatchers.Count==2,"native change notifications are attached to both roots");await multi.RefreshLibraryAutomaticallyAsync();await multi.StartTrackAsync(multi.tracks.First(t=>t.Path==a),true);await multi.NextTrackReady;var queue=multi.queue.ToArray();var output=multiAudio.OutputIdentity;multiOutput!.Source.Read(new byte[4096],0,4096);double position=multiAudio.Position;
   string added=Make(bRoot,"New in second root");await Wait(()=>multi.tracks.Any(t=>t.Path==added),"a native notification from the second root appears in the combined collection");
   Check(ReferenceEquals(output,multiAudio.OutputIdentity) && multiAudio.Position==position && multi.queue.SequenceEqual(queue),"multi-root reconciliation preserves the renderer, position and playback queue");
  }
  finally{multi.Close();}
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Gapless=false,Volume=1,RestoreLastSession=true});
  int decodes=0;CollectionOutput? sessionOutput=null;AudioPlayer Player()=>new((_,_)=>{decodes++;return Task.FromResult(new DecodedTrack(new PrefixProbe(new WaveFormat(48000,32,2))));},s=>sessionOutput=new(s));
  var firstPlayer=Player();var first=new MainWindow(firstPlayer,_=>[new("fixture","Fixture")]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};first.timer.Stop();
  try
  {
   first.Show();await first.InitializeLibraryAsync([],false);first.tracks.AddRange([aTrack,bTrack]);first.UpdateCounts();await first.StartTrackAsync(aTrack,true);await first.NextTrackReady;first.queue=[bTrack,aTrack,Library.ReadTrack(outside)];first.RefreshQueue();first.SearchBox.Text="Alpha";first.ApplySearch();sessionOutput!.Source.Read(new byte[48000*8],0,48000*8);first.PersistSession();await first.sessionStore.FlushAsync();
  }
  finally{first.Close();}
  var stored=new SessionStore(directory).Load();Check(stored is not null && stored.Visible!.Count==2 && stored.Tracks.Count==3 && stored.Queue[0]==b && stored.Position>=.99,"session persists exact queue order, separate visible collection and real position");
  int decodingBefore=decodes;var restoredPlayer=Player();var restored=new MainWindow(restoredPlayer,_=>[new("fixture","Fixture")]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};restored.timer.Stop();
  try
  {
   restored.Show();await restored.InitializeLibraryAsync([]);Check(restored.current?.Path==a && restored.tracks.Count==2 && restored.queue.Select(t=>t.Path).SequenceEqual(new[]{b,a,outside}) && restored.SearchBox.Text=="Alpha","startup restores the track, queue, search and only the original visible rows");
   Check(decodes==decodingBefore && !restoredPlayer.HasOutput && !restoredPlayer.IsPlaying && restored.sessionResumePosition>=.99,"restoring a session never opens the decoder or starts audio automatically");
   restored.Play_Click(restored.PlayButton,new());await Wait(()=>restoredPlayer.IsPlaying,"explicit Play resumes the restored session");Check(restoredPlayer.Position>=.99,"saved position is applied before the first output sample");
  }
  finally{restored.Close();}
  string snapshot=Path.Combine(directory,"last-session.json");string valid=File.ReadAllText(snapshot);File.WriteAllText(snapshot,"{broken");Check(new SessionStore(directory).Load() is null,"corrupt sessions safely fall back to an empty startup");
  var invalid=System.Text.Json.Nodes.JsonNode.Parse(valid)!;invalid["Queue"]![0]=null;File.WriteAllText(snapshot,invalid.ToJsonString());Check(new SessionStore(directory).Load() is null,"malformed null queue identities are rejected before UI restore");File.WriteAllText(snapshot,valid);
  var explicitPlayer=Player();var explicitWindow=new MainWindow(explicitPlayer,_=>[new("fixture","Fixture")]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};explicitWindow.timer.Stop();
  try{explicitWindow.Show();await explicitWindow.InitializeLibraryAsync([],false);Check(explicitWindow.current is null && explicitWindow.tracks.Count==0,"explicit file-open startup can bypass last-session restoration");explicitWindow.preferences.RestoreLastSession=false;}finally{explicitWindow.Close();}
  var visual=new Window{Width=200,Height=90,Opacity=0,ShowInTaskbar=false,ShowActivated=false};var activity=new TrackActivity{Active=true,Width=50,Height=30};visual.Content=activity;
  try{visual.Show();visual.UpdateLayout();await Task.Delay(50);Check(activity.BarCount==9,"active visual fixture has its wave bars");visual.SetValue(VisualActivity.SuspendedProperty,true);Check(activity.BarCount==0 && !activity.IsAnimating,"suspended main-window visuals release their animation clocks");visual.SetValue(VisualActivity.SuspendedProperty,false);Check(activity.BarCount==9,"restoring visibility recreates the activity without touching audio");}finally{visual.Close();}
  string cache=Path.Combine(directory,"eviction"),catalogue=Path.Combine(cache,"LibraryIndexes",new string('A',64)+".json"),thumbnail=Path.Combine(cache,"Thumbnails",new string('B',64)+".png");Directory.CreateDirectory(Path.GetDirectoryName(catalogue)!);Directory.CreateDirectory(Path.GetDirectoryName(thumbnail)!);File.WriteAllText(catalogue,"persistent catalogue");File.WriteAllBytes(thumbnail,new byte[2048]);CacheMaintenance.Prune(cache,1,DateTime.UtcNow);
  Check(File.Exists(catalogue) && !File.Exists(thumbnail),"thumbnail quota eviction never removes the persistent library index");
  File.WriteAllText(Path.Combine(directory,"stability.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Actual WPF dispatcher with a blocked managed source, safe delayed Stop, DSP configuration, independent roots and native watchers, offline/reconnect, opt-in session restart/explicit resume, corrupt session rejection, visual suspension and durable catalogue. In-memory output; not a physical ASIO/USB or Bluetooth stress test."},new JsonSerializerOptions{WriteIndented=true}));
 }
}

