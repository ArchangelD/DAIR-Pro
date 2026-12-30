using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyLibraryIndexAsync(string directory)
 {
  var checks=new List<string>();var timings=new List<object>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  var format=new WaveFormat(192000,24,2);var pcm=new byte[format.AverageBytesPerSecond];
  string root=Path.Combine(directory,"Музыка HDD & каталог");Directory.CreateDirectory(root);
  string Write(string name,string album="Album")
  {
   string path=Path.Combine(root,name);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
   using(var writer=new WaveFileWriter(path,format))writer.Write(pcm,0,pcm.Length);
   using(var file=TagLib.File.Create(path)){file.Tag.Title=name;file.Tag.Performers=["Artist"];file.Tag.Album=album;file.Tag.Genres=["Ambient"];file.Tag.ReplayGainTrackGain=-4;file.Save();}return path;
  }
  string a=Write("One.wav"),b=Write("Nested/Two.wav");var original=EmbeddedArtworkTests.Hash(a);
  var index=new LibraryWatchIndex();var cold=Stopwatch.StartNew();var first=index.Scan(root,CancellationToken.None);timings.Add(new{operation="Cold metadata read, two synthetic files",milliseconds=cold.Elapsed.TotalMilliseconds});
  Check(first.Count==2 && index.Reads==2 && index.Save(root,CancellationToken.None),"first scan reads real Hi-Res tags and saves an atomic index");
  string path=LibraryWatchIndex.CachePath(root);var bytes=File.ReadAllBytes(path);string text=File.ReadAllText(path);
  Check(!text.Contains("Thumbnail") && !text.Contains("IsPlaying") && !text.Contains("IsFavorite") && !text.Contains("AnalyzedGain"),"persistent records contain metadata only, never artwork getters or session/analysis state");
  var reload=LibraryWatchIndex.Load(root,CancellationToken.None);var cached=reload.Tracks();
  Check(reload.LoadedFromDisk && cached.Count==2 && cached.All(t=>t.Bits==24 && t.SampleRate==192000 && t.Genre=="Ambient" && t.ReplayGainTrackGain==-4 && t.IndexedFileSize>0),"new index instance restores full Hi-Res metadata and file size");
  Check(cached.All(t=>t.Format=="WAV") && reload.Reads==0,"a warm local index retains container formats without rereading the HDD");
  cached[0].Title="UI edit";Check(reload.Tracks()[0].Title!="UI edit","UI objects cannot mutate the worker's cached metadata");
  reload.Scan(root,CancellationToken.None);var stamp=File.GetLastWriteTimeUtc(path);Check(reload.Reads==0 && reload.Save(root,CancellationToken.None) && File.GetLastWriteTimeUtc(path)==stamp,"unchanged audit reads no tags and does not rewrite its index");
  string offline=root+" offline";Directory.Move(root,offline);
  try{var unavailable=LibraryWatchIndex.Load(root,CancellationToken.None);Check(unavailable.LoadedFromDisk && unavailable.Tracks().Count==2 && unavailable.Reads==0,"local catalogue loads even when the music root is disconnected");}finally{Directory.Move(offline,root);}
  using(var file=TagLib.File.Create(a)){file.Tag.Title="Changed title";file.Save();}File.SetLastWriteTimeUtc(a,DateTime.UtcNow.AddSeconds(2));string c=Write("Three.wav");File.Delete(b);
  var updated=reload.Scan(root,CancellationToken.None);Check(reload.Reads==2 && updated.Count==2 && updated.Any(t=>t.Title=="Changed title") && updated.Any(t=>t.Path==c) && updated.All(t=>t.Path!=b),"audit rereads only changed/new files and removes deleted paths");
  Check(reload.Save(root,CancellationToken.None) && LibraryWatchIndex.Load(root,CancellationToken.None).Tracks().Any(t=>t.Title=="Changed title"),"background changes survive the next application instance");
  byte[] complete=File.ReadAllBytes(path);using(var canceled=new CancellationTokenSource()){canceled.Cancel();try{reload.Save(root,canceled.Token);}catch(OperationCanceledException){}Check(File.ReadAllBytes(path).SequenceEqual(complete),"canceling a save preserves the previous complete index");}
  File.WriteAllText(path,"{broken");Check(!LibraryWatchIndex.Load(root,CancellationToken.None).LoadedFromDisk,"corrupt JSON safely requests a fresh scan");File.WriteAllBytes(path,complete);
  var malformed=System.Text.Json.Nodes.JsonNode.Parse(complete)!;malformed["Entries"]![0]!["Rows"]![0]=null;File.WriteAllText(path,malformed.ToJsonString());Check(!LibraryWatchIndex.Load(root,CancellationToken.None).LoadedFromDisk,"a malformed null entry inside otherwise valid JSON also falls back to scanning");File.WriteAllBytes(path,complete);
  var wrongRoot=text.Replace(JsonSerializer.Serialize(LibraryWatchIndex.NormalizeRoot(root)),JsonSerializer.Serialize(directory));File.WriteAllText(path,wrongRoot);Check(!LibraryWatchIndex.Load(root,CancellationToken.None).LoadedFromDisk,"an index for another root is rejected");File.WriteAllBytes(path,complete);
  using(var file=TagLib.File.Create(c)){file.Tag.Album="Changed again";file.Save();}File.SetLastWriteTimeUtc(c,DateTime.UtcNow.AddSeconds(4));reload.Scan(root,CancellationToken.None);
  File.Move(path,path+".bak");Directory.CreateDirectory(path);
  try{Check(!reload.Save(root,CancellationToken.None) && File.Exists(path+".bak"),"an unwritable cache cannot damage music or a previous catalogue");}finally{Directory.Delete(path);File.Move(path+".bak",path);}
  Check(!Directory.EnumerateFiles(Path.GetDirectoryName(path)!,"*.tmp").Any(),"failed/canceled writes leave no partial index files");
  // CUE source stats are dependencies, even when the CUE text itself is unchanged.
  string cue=Path.Combine(root,"Album.cue");File.WriteAllText(cue,"TITLE \"Cue album\"\nFILE \"One.wav\" WAVE\n TRACK 01 AUDIO\n TITLE \"First\"\n INDEX 01 00:00:00\n TRACK 02 AUDIO\n TITLE \"Second\"\n INDEX 01 00:00:30\n");
  var cues=new LibraryWatchIndex();var cueRows=cues.Scan(root,CancellationToken.None);cues.Save(root,CancellationToken.None);var cueReload=LibraryWatchIndex.Load(root,CancellationToken.None);cueReload.Scan(root,CancellationToken.None);Check(cueReload.Reads==0 && cueRows.Count==3 && cueReload.Tracks().Count(t=>t.CuePath==cue)==2,"CUE index restores segments and suppresses duplicate whole-file rows");
  using(var file=TagLib.File.Create(a)){file.Tag.Genres=["Jazz"];file.Save();}File.SetLastWriteTimeUtc(a,DateTime.UtcNow.AddSeconds(6));var changedCue=cueReload.Scan(root,CancellationToken.None);Check(cueReload.Reads==2 && changedCue.Where(t=>t.CuePath==cue).All(t=>t.Genre=="Jazz"),"changed CUE source metadata invalidates the dependent cue entry");
  File.Delete(cue);var beforeUiA=EmbeddedArtworkTests.Hash(a);var beforeUiC=EmbeddedArtworkTests.Hash(c);string? beforeUiD=null;var beforeUi=new LibraryWatchIndex();beforeUi.Scan(root,CancellationToken.None);beforeUi.Save(root,CancellationToken.None);
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="test",Gapless=false,Volume=.3,LibraryMusicFolder=root});CollectionOutput? output=null;
  var player=new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(pcm,format)),source=>output=new(source));var window=new MainWindow(player){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  async Task Wait(Func<bool> predicate,string label,int timeout=12000){var watch=Stopwatch.StartNew();while(!predicate() && watch.ElapsedMilliseconds<timeout)await Task.Delay(20);Check(predicate(),label);}
  try
  {
   window.Show();await window.InitializeLibraryAsync([]);Check(window.tracks.Count==0 && window.libraryWatcher is null,"ordinary startup remains empty despite a complete persistent library index");
   var outside=new Track{Path=Path.Combine(directory,"playing.wav"),Title="Already playing",DurationSeconds=1,Bits=24,SampleRate=192000};window.tracks.Add(outside);window.UpdateCounts();await window.StartTrackAsync(outside,true);output!.Source.Read(new byte[12000],0,12000);int starts=output.Starts,stops=output.Stops;double position=player.Position;var queue=window.queue.ToArray();
   Task<bool> opening;using(var interactive=MediaWork.Foreground())
   {
    opening=window.OpenLibraryFolderAsync(root);await Wait(()=>window.librarySession && !window.importing && window.tracks.Count==2,"cached rows become visible before the blocked HDD audit finishes");
    Check(!opening.IsCompleted && window.LibraryActivityText.Visibility==Visibility.Visible,"background verification is indicated separately from the audio path");
    window.SearchBox.Text="genre:ambient";window.ApplySearch();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Check(window.view!.Cast<Track>().Any() && window.SearchBox.IsEnabled,"search and the dispatcher remain usable during a blocked background scan");
    window.RenderPreview(Path.Combine(directory,"cached-library-checking.png"),1140,790);
   }
   await opening;Check(window.watchIndex!.LoadedFromDisk && window.watchIndex.Reads==0,"actual Library opening reuses persistent tag entries");
   Check(player.IsPlaying && window.current==outside && player.Position==position && output.Starts==starts && output.Stops==stops && window.queue.SequenceEqual(queue),"cached opening and reconciliation preserve current renderer, position and queue");
   Check(window.SearchBox.Text=="genre:ambient","background reconciliation preserves a search entered during loading");
   string d=Write("Watch added.wav");beforeUiD=EmbeddedArtworkTests.Hash(d);await Wait(()=>window.tracks.Any(t=>t.Path==d),"native watcher adds a file after cached opening");Check(LibraryWatchIndex.Load(root,CancellationToken.None).Tracks().Any(t=>t.Path==d),"watcher updates are persisted before their visible UI commit");
   var live=window.tracks.First(t=>t.Path==a);await window.StartTrackAsync(live,true);live.Title="Fresh live metadata";window.ExitLibrarySession();
   using(var interactive=MediaWork.Foreground())
   {
    var reopen=window.OpenLibraryFolderAsync(root);await Wait(()=>window.librarySession && !window.importing,"cached opening can include the already playing track");
    Check(ReferenceEquals(window.current,live) && live.Title=="Fresh live metadata","an older cached row never overwrites the playing track before filesystem verification");interactive.Dispose();await reopen;
   }
   window.ExitLibrarySession();Directory.Move(root,offline);
   try{await window.OpenLibraryFolderAsync(root);Check(window.tracks.Count==3 && window.LibraryActivityText.Text.Contains("Диск недоступен"),"offline root keeps its cached collection and an honest unavailable status");}finally{Directory.Move(offline,root);}
   await window.RefreshLibraryAutomaticallyAsync();Check(window.LibraryActivityText.Visibility==Visibility.Collapsed && window.tracks.Count==3,"reconnected drive reconciles and clears offline status");
   string another=Path.Combine(directory,"Other empty root");Directory.CreateDirectory(another);var otherIndex=new LibraryWatchIndex();otherIndex.Scan(another,CancellationToken.None);otherIndex.Save(another,CancellationToken.None);
   using(var interactive=MediaWork.Foreground())
   {
    var oldOpen=window.OpenLibraryFolderAsync(root);await Wait(()=>window.watchRefreshingGeneration==window.watchGeneration,"old root audit is pending");
    var newOpen=window.OpenLibraryFolderAsync(another,true);await Wait(()=>window.displayedLibraryFolder==another && !window.importing,"switching roots displays the other cache without waiting for the old audit");
    interactive.Dispose();await Task.WhenAll(oldOpen,newOpen);Check(window.displayedLibraryFolder==another && window.tracks.Count==0,"late completion of an old scan cannot overwrite a newly selected root");
   }
   string uncached=Path.Combine(directory,"Cancel cold scan");Directory.CreateDirectory(uncached);
   using(var interactive=MediaWork.Foreground())
   {
    var pending=window.OpenLibraryFolderAsync(uncached,true);await Wait(()=>window.libraryOpenCancellation is not null && window.LibraryActivityText.Text.Contains("Первое"),"cold scan announces its work before waiting on disk work");
    window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});Check(!await pending && window.displayedLibraryFolder==another && window.preferences.LibraryMusicFolder==another && !window.importing,"Escape cancels first indexing without changing the chosen library or existing collection");
   }
   window.StopPlayback();window.current=null;window.inspectorTrack=null;
   // A large saved catalogue with inaccessible music verifies independence from HDD.
   string large=Path.Combine(directory,"Large offline catalogue");Directory.CreateDirectory(large);string largePath=LibraryWatchIndex.CachePath(large);
   var entries=Enumerable.Range(0,20000).Select(i=>{string trackPath=Path.Combine(large,$"track-{i:00000}.flac");return new LibraryWatchIndex.Entry(trackPath,"unverified",[new(new Track{Path=trackPath,Title=$"Track {i:00000}",Artist="Artist "+i%20,Album="Album "+i/4,Genre="Ambient",Bits=24,SampleRate=192000,DurationSeconds=180},12345678)]);}).ToList();
   File.WriteAllText(largePath,JsonSerializer.Serialize(new LibraryWatchIndex.Snapshot(1,large,entries),new JsonSerializerOptions{IgnoreReadOnlyProperties=true}));
   using(var interactive=MediaWork.Foreground())
   {
    var clock=Stopwatch.StartNew();var pending=window.OpenLibraryFolderAsync(large,true);await Wait(()=>window.displayedLibraryFolder==large && !window.importing,"large catalogue becomes usable without reading any of its missing music files",20000);double shown=clock.Elapsed.TotalMilliseconds;timings.Add(new{operation="20,000 cached tracks / 5,000 albums displayed, HDD audit blocked",milliseconds=shown});
    Check(window.tracks.Count==20000 && window.albums.Count==5000 && window.watchIndex!.Reads==0,"twenty thousand indexed tracks restore without tag reads");
    Check(window.SourceText.Text.Contains("12,3") || window.SourceText.Text.Contains("12.3"),"inspector file size is available from the index without synchronous music file access");
    Check(window.CoverImage.Source is null && window.inspectorArtworkCancellation is not null,"inspector artwork waits on a background worker instead of blocking cached list presentation");
    window.SearchBox.Text="Track 19999";window.ApplySearch();Check(window.view!.Cast<Track>().Count()==1,"large cached catalogue can be searched while the HDD worker is blocked");
    window.RenderPreview(Path.Combine(directory,"large-index-ready.png"),1140,790);window.ExitLibrarySession();await pending;
   }
   Check(!window.importing && window.libraryWatcher is null,"leaving Library cancels pending verification and disposes the watcher");
   Check(EmbeddedArtworkTests.Hash(a)==beforeUiA && EmbeddedArtworkTests.Hash(c)==beforeUiC && EmbeddedArtworkTests.Hash(d)==beforeUiD,"cached loading, watchers, offline recovery and canceling never rewrite or delete music files");
   File.WriteAllText(Path.Combine(directory,"library-index.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,timings,soundPlayed=false,scope="Real tags/CUE and atomic cache; disconnected roots; actual WPF cached-first loading, blocked-worker responsiveness, cancel/root-switch races, native watcher persistence, uninterrupted in-memory output, and a synthetic 20,000-track catalogue. Timings are local fixture results, not a promise for the user's HDD."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{window.Close();}
 }
}
