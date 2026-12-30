using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 sealed class PrefixProbe(WaveFormat format):WaveStream
 {
  readonly byte[] data=Enumerable.Range(0,format.AverageBytesPerSecond*5).Select(i=>(byte)(i%113)).ToArray();long position;
  internal int Reads,ReadThread;internal bool Disposed;
  public override WaveFormat WaveFormat=>format;public override long Length=>data.Length;public override long Position{get=>position;set=>position=value;}
  public override int Read(byte[] buffer,int offset,int count){Reads++;ReadThread=Environment.CurrentManagedThreadId;int n=(int)Math.Min(count,Length-position);Buffer.BlockCopy(data,(int)position,buffer,offset,n);position+=n;return n;}
  protected override void Dispose(bool disposing){Disposed=true;base.Dispose(disposing);}
 }
 internal static async Task VerifyReliabilityAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  var format=new WaveFormat(48000,32,2);var raw=new PrefixProbe(format);using(var warmed=new PrefetchedWaveStream(raw,CancellationToken.None))
  {
   int reads=raw.Reads;var first=new byte[format.BlockAlign*50];warmed.Read(first,0,first.Length);
   Check(raw.Reads==reads && first.SequenceEqual(Enumerable.Range(0,first.Length).Select(i=>(byte)(i%113))),"cached prefix renders exact source PCM without further disk reads");
   warmed.Position=0;var second=new byte[(int)warmed.Length];int count=warmed.Read(second,0,second.Length);
   Check(count==second.Length && second.SequenceEqual(Enumerable.Range(0,count).Select(i=>(byte)(i%113))),"prefix-to-live boundary has no dropped or duplicated samples");
   warmed.Position=1;warmed.Read(first,0,first.Length);Check(first[0]==1 && warmed.Position==first.Length+1,"seek back inside the prefix remains sample accurate");
   Check(warmed.CachedBytes<=2*1024*1024 && warmed.CachedBytes==format.AverageBytesPerSecond*3/4,"prefetch is bounded to 750 ms and two MiB");
  }
  var sources=new List<PrefixProbe>();int decodes=0;CollectionOutput? renderer=null;
  DecodedTrack Decode(string path){decodes++;var source=new PrefixProbe(path=="hi"?new WaveFormat(96000,32,2):format);sources.Add(source);return new(source);}
  using(var player=new AudioPlayer((path,_)=>Task.FromResult(Decode(path)),source=>renderer=new CollectionOutput(source)))
  {
   var prefs=new Preferences{Mode="WASAPI Shared",Device="fixture",Volume=1,Gapless=false};
   await player.OpenAsync(new(){Path="one"},prefs,CancellationToken.None);var next=new Track{Path="two"};await player.PrepareNextAsync(next,false);int before=decodes,reads=sources[^1].Reads;
   Check(sources[^1].ReadThread!=Environment.CurrentManagedThreadId,"next-track prefix is decoded off the dispatcher thread");
   await player.PrepareNextAsync(next,false);Check(decodes==before,"unchanged successor preparation is deduplicated");
   await player.OpenAsync(next,prefs,CancellationToken.None);Check(decodes==before,"manual next reuses the prepared decoder when gapless is disabled");
   renderer!.Source.Read(new byte[400],0,400);Check(sources[^1].Reads==reads,"manual switch starts from warmed PCM");
   var hi=new Track{Path="hi"};await player.PrepareNextAsync(hi);before=decodes;await player.OpenAsync(hi,prefs,CancellationToken.None);
   Check(decodes==before && player.OutputFormat!.SampleRate==96000,"different-rate successor is retained and reused without resampling");
   await player.PrepareNextAsync(new(){Path="cancel"},false);var discarded=sources[^1];player.CancelPreparedNext();Check(discarded.Disposed,"queue cancellation closes prepared file handles");
  }
  foreach(string mode in new[]{"ASIO","WASAPI Shared","WASAPI Exclusive"})
  {
   long clock=10000;int outputs=0,errors=0;var prefs=new Preferences{Mode=mode,Device="fixture",Volume=.23};
   using var player=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new PrefixProbe(format))),source=>{outputs++;return new CollectionOutput(source);},()=>clock);
   player.Ended+=error=>{if(error is not null)errors++;};await player.OpenAsync(new(){Path="sound"},prefs,CancellationToken.None);clock+=2001;player.Poll();
   Check(outputs==2 && player.IsPlaying && player.ActiveOutputMode==mode && prefs.Volume==.23,"stalled callbacks recover the same output and settings · "+mode);
   clock+=2001;player.Poll();Check(player.IsPaused && !player.HasOutput && errors==1,"repeated stall pauses once instead of entering a restart loop · "+mode);
   int count=outputs;clock+=40000;player.Poll();Check(outputs==count,"no autonomous restart after a repeated failure · "+mode);
  }
  string music=Path.Combine(directory,"music");Directory.CreateDirectory(music);string file=Path.Combine(music,"history.wav");using(var writer=new WaveFileWriter(file,new WaveFormat(48000,16,2)))writer.Write(new byte[48000*4*10],0,48000*4*10);
  using(var tags=TagLib.File.Create(file)){tags.Tag.Title="History fixture";tags.Tag.Performers=["Artist"];tags.Tag.Album="Album";tags.Save();}
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Gapless=false,Volume=.5});var t=Library.ReadTrack(file);var probe=new ListeningHistory(Path.Combine(directory,"history-fixture"));
  probe.Begin(t,0);probe.Capture(t,3.25);await probe.FlushAsync();var saved=new ListeningHistory(Path.Combine(directory,"history-fixture"));
  Check(saved.Entries.Count==1 && saved.Entries[0].Position==3.25 && !saved.Entries[0].Completed,"history position survives application restart");
  var cue=t.MetadataCopy();cue.CuePath=Path.Combine(music,"album.cue");cue.TrackNumber=2;probe.Begin(cue,1);probe.Capture(t,8);Check(probe.Entries[^1].Position==1,"CUE identity prevents another track overwriting its saved position");
  probe.Clear();await probe.FlushAsync();Check(new ListeningHistory(Path.Combine(directory,"history-fixture")).Entries.Count==0,"cleared history persists without stale pending writes");
  string bounded=Path.Combine(directory,"bounded-history");Directory.CreateDirectory(bounded);var fixture= saved.Entries[0];File.WriteAllText(Path.Combine(bounded,"listening-history.json"),JsonSerializer.Serialize(Enumerable.Range(0,1005).Select(i=>fixture with{Id=i.ToString()})));var limited=new ListeningHistory(bounded);Check(limited.Entries.Count==1000 && limited.Entries[0].Id=="5","history loading is bounded to the latest 1000 entries");
  int slowProbe=0;var probeRelease=new ManualResetEventSlim(false);
  var playerUi=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new PrefixProbe(new WaveFormat(48000,16,2)))),s=>renderer=new CollectionOutput(s));var window=new MainWindow(playerUi,_=>{if(Volatile.Read(ref slowProbe)==1)probeRelease.Wait(4000);return [new("fixture","Fixture")];});
  var blocker=new ManualResetEventSlim(false);int entered=0;window.InspectorCoverReader=(_,_)=>{Interlocked.Increment(ref entered);blocker.Wait(4000);return null;};
  try
  {
   window.Show();window.tracks.AddRange([t]);window.UpdateCounts();var clock=Stopwatch.StartNew();await window.StartTrackAsync(t,true);
   Check(clock.ElapsedMilliseconds<800 && playerUi.IsPlaying,"slow cover access does not delay starting sound or block the UI thread");
   int beats=0;var tick=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(20)};tick.Tick+=(_,_)=>beats++;tick.Start();await Task.Delay(250);tick.Stop();
   Check(entered>0 && beats>=5,"dispatcher keeps rendering while an artwork read is blocked");blocker.Set();
   renderer!.Source.Read(new byte[48000*4*2],0,48000*4*2);window.CaptureListeningPosition();var entry=window.listeningHistory.Entries[^1];Check(entry.Position>=2,"actual transport position is captured in listening history");
   window.StopPlayback();Check(!playerUi.HasTrack && window.listeningHistory.Entries[^1].Position>=2,"Stop saves the position before releasing the decoder");
   await window.PlayHistoryAsync(entry,true);Check(playerUi.IsPlaying && playerUi.Position>=2 && window.current==t,"history resumes from its saved position before audio starts");
   window.HandleSystemSleep();double position=playerUi.Position;var queue=window.queue.ToArray();window.HandleSystemWake();Check(playerUi.IsPaused && !playerUi.HasOutput && window.queue.SequenceEqual(queue) && playerUi.Position==position,"sleep releases output and wake preserves queue/position without auto-play");
   var profile=new DeviceProfile{Name="Fixture profile"};profile.Capture(window.preferences);window.preferences.DeviceProfiles.Add(profile);window.preferences.ActiveProfileId=profile.Id;
   window.BlockDisconnectedOutput();Check(await window.ResumeSelectedOutput("WASAPI Shared","fixture") && playerUi.IsPlaying && playerUi.Position==position && window.preferences.ActiveProfileId==profile.Id && window.preferences.Volume==.5,"explicit recovery preserves selected profile, volume and playback position");window.disconnectedWindow?.Close();
   int count=window.listeningHistory.Entries.Count;try{await window.PlayHistoryAsync(entry with{Path=file+".missing"},true);}catch(FileNotFoundException){}Check(playerUi.IsPlaying && window.listeningHistory.Entries.Count==count,"unavailable history source never interrupts the current track");
   window.ShowListeningHistory();window.RenderPreview(Path.Combine(directory,"listening-history.png"));window.RenderPreview(Path.Combine(directory,"listening-history-small.png"),700,540);window.HideHistory();
   window.BlockDisconnectedOutput();Volatile.Write(ref slowProbe,1);var recovery=window.ResumeSelectedOutput("WASAPI Shared","fixture");await Task.Delay(50);window.StopPlayback();window.preferences.Device="another";Volatile.Write(ref slowProbe,0);probeRelease.Set();Check(!await recovery && !playerUi.IsPlaying && window.preferences.Device=="another","a delayed recovery cannot undo Stop or overwrite a newly selected output");window.disconnectedWindow?.Close();
  }
  finally{blocker.Set();probeRelease.Set();window.Close();}
  Check(new ListeningHistory(directory).Entries.Count>=2,"closing the player flushes listening history");
  File.WriteAllText(Path.Combine(directory,"reliability.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="PCM byte boundaries, bounded next-track buffer/reuse across formats, all-mode render watchdog, history restart/CUE/resume/Stop, actual WPF dispatcher during blocked artwork and sleep/reconnect seams. In-memory output; no audible Bluetooth/ASIO hardware verification."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
