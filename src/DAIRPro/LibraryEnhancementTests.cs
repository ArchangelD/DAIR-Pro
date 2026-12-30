using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using NAudio.Wave;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task BenchmarkLibraryAsync(string directory,string root)
 {
  await Task.Run(()=>
  {
   var clock=Stopwatch.StartNew();var index=LibraryWatchIndex.Load(root,CancellationToken.None);double load=clock.Elapsed.TotalMilliseconds;
   if(!index.LoadedFromDisk)throw new InvalidOperationException("Benchmark requires a copied existing index in an isolated data directory.");
   clock.Restart();var tracks=index.Scan(root,CancellationToken.None);double full=clock.Elapsed.TotalMilliseconds;int fullExamined=index.ExaminedFiles,reads=index.Reads;
   var selected=tracks.First(t=>t.CuePath is null);clock.Restart();index.ScanChanges(root,[selected.ImportPath],CancellationToken.None);double incremental=clock.Elapsed.TotalMilliseconds;
   File.WriteAllText(Path.Combine(directory,"real-library-benchmark.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,tracks=tracks.Count,loadIndexMs=load,fullAuditMs=full,fullExamined,metadataReads=reads,incrementalMs=incremental,incrementalExamined=index.ExaminedFiles,soundPlayed=false,musicModified=false,scope="Read-only comparison on the existing music root using a copy of its index. Full audit first, targeted unchanged-file notification second; cache warming and operating-system caching affect timings."},new JsonSerializerOptions{WriteIndented=true}));
  });
 }
 internal static async Task VerifyLibraryEnhancementsAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  async Task Wait(Func<bool> ready,string label){var clock=Stopwatch.StartNew();while(!ready() && clock.ElapsedMilliseconds<12000)await Task.Delay(50);Check(ready(),label);}
  var changes=new LibraryChanges();changes.Add("one");changes.Add("ONE");Check(changes.Take().Paths.Length==1 && !changes.Pending,"native notifications are deduplicated and drained");
  for(int i=0;i<4100;i++)changes.Add(i.ToString());Check(changes.Take().Full && !changes.Pending,"notification overflow requests one bounded full reconciliation");
  string root=Path.Combine(directory,"Музыка HDD"),outside=Path.Combine(directory,"outside.wav");Directory.CreateDirectory(root);
  string basis=Path.Combine(directory,"fixture.wav");var format=new WaveFormat(48000,24,2);using(var writer=new WaveFileWriter(basis,format))writer.Write(new byte[format.AverageBytesPerSecond],0,format.AverageBytesPerSecond);
  using(var file=TagLib.File.Create(basis)){file.Tag.Title="Ambient fixture";file.Tag.Performers=["Artist"];file.Tag.Album="Fixture album";file.Tag.Genres=["Ambient"];file.Save();}
  const int count=512;for(int i=0;i<count;i++)File.Copy(basis,Path.Combine(root,$"Track {i:0000}.wav"));File.Copy(basis,outside);
  var index=new LibraryWatchIndex();var watch=Stopwatch.StartNew();index.Scan(root,CancellationToken.None);double cold=watch.Elapsed.TotalMilliseconds;
  watch.Restart();index.Scan(root,CancellationToken.None);double audit=watch.Elapsed.TotalMilliseconds;int fullExamined=index.ExaminedFiles;
  string first=Path.Combine(root,"Track 0000.wav");var added=index.Tracks().First(t=>t.Path==first).AddedUtc;using(var file=TagLib.File.Create(first)){file.Tag.Title="Changed one";file.Save();}File.SetLastWriteTimeUtc(first,DateTime.UtcNow.AddSeconds(2));
  watch.Restart();var updated=index.ScanChanges(root,[first],CancellationToken.None);double incremental=watch.Elapsed.TotalMilliseconds;int incrementalExamined=index.ExaminedFiles;
  Check(updated.Count==count && updated.Any(t=>t.Title=="Changed one") && fullExamined==count && incrementalExamined==1 && index.Reads==count+1,"one modified file stats and rereads only its entry instead of 512 music files");
  Check(updated.First(t=>t.Path==first).AddedUtc==added,"tag edits retain the original date added");
  int before=index.Reads;index.ScanChanges(root,[first],CancellationToken.None);Check(index.Reads==before && index.ExaminedFiles==1,"duplicate notifications do not reread unchanged tags");
  Check(index.ScanChanges(root,[outside],CancellationToken.None).Count==count && index.ExaminedFiles==0,"events outside the selected root are ignored");
  string nested=Path.Combine(root,"Nested");Directory.CreateDirectory(nested);File.Copy(basis,Path.Combine(nested,"New.wav"));index.ScanChanges(root,[nested],CancellationToken.None);
  string renamed=nested+" renamed";Directory.Move(nested,renamed);updated=index.ScanChanges(root,[nested,renamed],CancellationToken.None);Check(updated.Any(t=>t.Path==Path.Combine(renamed,"New.wav")) && updated.All(t=>!t.Path.StartsWith(nested+Path.DirectorySeparatorChar)),"directory rename replaces only that subtree");
  Directory.Delete(renamed,true);updated=index.ScanChanges(root,[renamed],CancellationToken.None);Check(updated.Count==count,"directory deletion removes its indexed descendants");
  string cue=Path.Combine(root,"parts.cue");File.WriteAllText(cue,"FILE \"Track 0000.wav\" WAVE\n TRACK 01 AUDIO\n INDEX 01 00:00:00\n TRACK 02 AUDIO\n INDEX 01 00:00:30\n");
  updated=index.ScanChanges(root,[cue],CancellationToken.None);Check(updated.Count(t=>t.CuePath==cue)==2 && updated.All(t=>t.Path!=first || t.CuePath is not null),"new CUE hides the corresponding whole-file entry");
  File.SetLastWriteTimeUtc(first,DateTime.UtcNow.AddSeconds(4));index.ScanChanges(root,[first],CancellationToken.None);Check(index.ExaminedFiles==2,"changed audio refreshes its dependent CUE without a full scan");
  File.Delete(cue);updated=index.ScanChanges(root,[cue],CancellationToken.None);Check(updated.Count==count && updated.Any(t=>t.Path==first && t.CuePath is null),"deleting CUE restores the indexed whole-file entry");
  string copying=Path.Combine(root,"copying.wav");File.WriteAllBytes(copying,[1,2,3]);index.ScanChanges(root,[copying],CancellationToken.None);Check(index.Failures==1 && index.FailedPaths.Contains(copying),"unfinished copy is queued for a targeted retry");File.Copy(basis,copying,true);Check(index.ScanChanges(root,[copying],CancellationToken.None).Any(t=>t.Path==copying) && index.Failures==0,"completed copy succeeds on targeted retry");
  Check(index.Save(root,CancellationToken.None) && LibraryWatchIndex.Load(root,CancellationToken.None).Tracks().First(t=>t.Path==first).AddedUtc==added,"date added survives index persistence");
  using(var cancel=new CancellationTokenSource()){cancel.Cancel();bool cancelled=false;try{index.ScanChanges(root,[first],cancel.Token);}catch(OperationCanceledException){cancelled=true;}Check(cancelled,"incremental updates honor cancellation");}
  DateTimeOffset now=DateTimeOffset.UtcNow;Check(MusicSearch.Parse("жанр:ambient bits:>=24 добавлено:30д",now).Matches(new Track{Genre="Ambient",Bits=24,AddedUtc=now.AddDays(-2)}) && !MusicSearch.Parse("added:30d",now).Matches(new Track{AddedUtc=now.AddDays(-31)}) && !MusicSearch.Parse("added:30d",now).Matches(new Track()),"recently added filters distinguish new, old and unknown dates");
  var pref=new Preferences{Mode="WASAPI Shared",Volume=.23,Gapless=false,LibraryMusicFolder=root,Theme="album",EqualizerEnabled=true,EqualizerPreamp=-3,EqualizerStereoWidth=1.1,ChannelBalance=.2};
  pref.DeviceProfiles=[new(){Name="My headphones",Mode="WASAPI Shared",Volume=.23}];pref.Favorites=[first];pref.Bookmarks=[new(){TrackId=first,Name="Intro",Seconds=.2}];pref.SmartPlaylists=[new(){Name="Ambient 24",Query="жанр:ambient bits:>=24",Root=root}];pref.EqualizerPresets["My EQ"]=new(){Bands=Enumerable.Repeat(1d,18).ToArray(),Preamp=-3};
  string backup=Path.Combine(directory,"settings.dairpro-backup.json");SettingsBackup.Write(backup,pref);var restored=SettingsBackup.Read(backup);
  Check(restored.Volume==.23 && restored.Favorites.SequenceEqual(pref.Favorites) && restored.DeviceProfiles[0].Name=="My headphones" && restored.EqualizerPresets["My EQ"].Bands[0]==1 && restored.Bookmarks[0].Name=="Intro" && restored.SmartPlaylists[0].Root==root,"one settings backup roundtrips profiles, EQ, favorites, bookmarks and smart playlists");
  string backupText=File.ReadAllText(backup);File.WriteAllText(backup,backupText.Replace("My headphones","tampered headphones"));bool rejected=false;try{SettingsBackup.Read(backup);}catch(InvalidDataException){rejected=true;}Check(rejected,"corrupted backup checksum is rejected before applying settings");
  File.WriteAllText(backup,backupText);var future=JsonNode.Parse(backupText)!;future["Version"]=9;File.WriteAllText(backup,future.ToJsonString());rejected=false;try{SettingsBackup.Read(backup);}catch(InvalidDataException){rejected=true;}Check(rejected,"future backup version is rejected safely");File.WriteAllText(backup,backupText);
  Library.Save(pref);CollectionOutput? output=null;var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),provider=>output=new(provider));var window=new MainWindow(player){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  try
  {
   window.Show();await window.InitializeLibraryAsync([]);await window.OpenLibraryFolderAsync(root);await Wait(()=>window.libraryWatcher is not null,"native folder watcher is attached");window.watchDebounce.Stop();await window.RefreshLibraryAutomaticallyAsync();
   await window.StartTrackAsync(window.tracks.First(t=>t.Path==first),true);output!.Source.Read(new byte[24000],0,24000);var queue=window.queue.ToArray();double position=player.Position;int starts=output.Starts,stops=output.Stops,scans=window.watchIndex!.FullScans;
   await window.OpenSmartPlaylistAsync(window.preferences.SmartPlaylists[0]);Check(window.SearchBox.Text==pref.SmartPlaylists[0].Query && player.IsPlaying && output.Starts==starts && output.Stops==stops && window.queue.SequenceEqual(queue),"opening a saved rule preserves playback and the existing queue");
   string live=Path.Combine(root,"Live.wav");File.Copy(basis,live);await Wait(()=>window.view!.Cast<Track>().Any(t=>t.Path==live),"new matching track appears in the open smart playlist via native notification");Check(window.watchIndex.FullScans==scans && player.IsPlaying && player.Position==position && window.queue.SequenceEqual(queue),"native update uses the incremental index and preserves renderer, position and queue");
   window.watchDebounce.Stop();int incrementalScans=window.watchIndex.IncrementalScans;await window.RefreshLibraryAutomaticallyAsync(false);Check(window.watchIndex.FullScans==scans && window.watchIndex.IncrementalScans==incrementalScans,"idle refresh performs no filesystem scan");
   Check(window.watchAudit.Interval==TimeSpan.FromMinutes(15),"full periodic reconciliation is reduced from 30 seconds to 15 minutes");
   var manager=new SmartPlaylistsWindow(window.preferences.SmartPlaylists,"added:30d",root,()=>{},_=>Task.CompletedTask){Owner=window,Opacity=0,ShowInTaskbar=false};manager.NameBox.Text="Recently added";manager.Save();Check(window.preferences.SmartPlaylists.Count==2 && window.preferences.SmartPlaylists[1].Query=="added:30d","actual smart-playlist editor saves a new independent rule");manager.RenderPreview(Path.Combine(directory,"smart-playlists.png"));manager.Width=610;manager.Height=470;manager.RenderPreview(Path.Combine(directory,"smart-playlists-small.png"));manager.Close();
   var musicHash=EmbeddedArtworkTests.Hash(first);restored.Volume=.17;restored.Favorites=[live];restored.AlbumView=false;await window.RestoreSettingsAsync(restored);
   Check(!player.IsPlaying && !player.HasOutput && window.current?.Path==first && window.queue.SequenceEqual(queue) && window.tracks.Any(t=>t.Path==live),"restoring settings stops sound but preserves the displayed collection and queue");
   Check(window.preferences.Volume==.17 && window.VolumeSlider.Value==17 && window.tracks.First(t=>t.Path==live).IsFavorite && !window.tracks.First(t=>t.Path==first).IsFavorite && window.preferences.SmartPlaylists.Count==1,"restored preferences update volume, favorite markers and saved rules in the live UI");
   Check(Directory.EnumerateFiles(Path.Combine(directory,"SettingsBackups")).Any() && EmbeddedArtworkTests.Hash(first)==musicHash,"automatic pre-restore backup is saved and music bytes stay untouched");
   window.ShowSettingsBackup();window.settingsBackupWindow!.RenderPreview(Path.Combine(directory,"settings-backup.png"));window.settingsBackupWindow.Close();
   window.RecordPlaybackProblem(new FileNotFoundException("fixture missing",first));window.RecordPlaybackRecovery("Тот же выход восстановлен");await window.playbackJournal.FlushAsync();Check(window.playbackJournal.Entries.TakeLast(2).First().Title=="Музыкальный файл недоступен" && !window.playbackJournal.Entries.Last().Recovered && window.playbackJournal.Entries.Last().Title=="Аудиовыход перезапущен","main window records understandable failure and pending recovery with track context");
   window.ShowPlaybackDiagnostics();window.diagnosticsWindow!.RenderPreview(Path.Combine(directory,"playback-diagnostics.png"));window.diagnosticsWindow.Width=540;window.diagnosticsWindow.Height=460;window.diagnosticsWindow.RenderPreview(Path.Combine(directory,"playback-diagnostics-small.png"));window.diagnosticsWindow.Close();
  }finally{window.Close();}
  Check(PlaybackJournal.Explain(new IOException("Драйвер ASIO перестал запрашивать аудиоданные")).Title=="Аудиодрайвер остановил передачу" && PlaybackJournal.Explain(new InvalidDataException()).Title=="Не удалось прочитать аудио" && PlaybackJournal.Explain(new Exception("unknown")).Title=="Воспроизведение прервано","driver stall, invalid PCM and unknown faults receive distinct explanations");
  var journal=new PlaybackJournal(Path.Combine(directory,"journal-limit"));for(int i=0;i<105;i++)journal.Add(new(now,"Event "+i,"Why","Advice","WASAPI Shared","device","track",first,0,"details"));await journal.FlushAsync();var reload=new PlaybackJournal(Path.Combine(directory,"journal-limit"));Check(reload.Entries.Count==100 && reload.Entries[0].Title=="Event 5" && reload.Entries[^1].Title=="Event 104","diagnostic history is bounded and persists in order");
  File.WriteAllText(Path.Combine(directory,"library-enhancements.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,benchmark=new{files=count,fullExamined,incrementalExamined,coldMs=cold,unchangedAuditMs=audit,incrementalMs=incremental},soundPlayed=false,scope="Actual isolated tagged WAVE/CUE files and native folder notifications, WPF saved rules/backup/diagnostics, in-memory sound output; filesystem counts measured on local fixtures, not a physical HDD timing benchmark."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
