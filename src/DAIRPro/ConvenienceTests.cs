using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyConvenienceAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  string oldRoot=Path.Combine(directory,"Original"),newRoot=Path.Combine(directory,"Moved");Directory.CreateDirectory(oldRoot);Directory.CreateDirectory(newRoot);
  string basis=Path.Combine(directory,"basis.wav");var format=new WaveFormat(48000,16,2);using(var writer=new WaveFileWriter(basis,format))writer.Write(new byte[format.AverageBytesPerSecond*2],0,format.AverageBytesPerSecond*2);
  Track Create(string name,string artist,string album)
  {string path=Path.Combine(oldRoot,name+".wav");File.Copy(basis,path);using(var file=TagLib.File.Create(path)){file.Tag.Title=name;file.Tag.Performers=[artist];file.Tag.Album=album;file.Tag.Genres=["Ambient"];file.Save();}var t=Library.ReadTrack(path);t.IndexedFileSize=new FileInfo(path).Length;return t;}
  var first=Create("First","Artist one","Album one");var second=Create("Second","Artist two","Album two");var third=Create("Third","Artist one","Album three");
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="test",Gapless=false,RestoreLastSession=true,Volume=.2});
  CollectionOutput? output=null;var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),source=>output=new(source));
  var window=new MainWindow(player,_=>[new("test","Test")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  try
  {
   window.Show();await window.InitializeLibraryAsync([],false);window.tracks.AddRange([first,second,third]);window.UpdateCounts();window.SetAlbumView(true,false);await Idle();
   double normal=window.AlbumTileSize;window.SetAlbumScale(.65);await Idle();Check(window.AlbumTileSize<normal && window.AlbumList.Items.Count==3,"smaller covers change density without losing album cards");
   window.SetAlbumScale(100);Check(window.preferences.AlbumScale==1.65,"cover zoom clamps its upper bound");window.SetAlbumScale(double.NaN);Check(window.preferences.AlbumScale==1,"invalid zoom resets to normal");
   window.preferences.AlbumScale=.8;window.SavePreferences();Check(Library.Load().AlbumScale==.8,"cover density persists in preferences");
   window.BrowseMetadata("artist",first.Artist);await Idle();Check(window.view!.Cast<Track>().Count()==2 && window.preferences.AlbumView && !window.compactAlbumTracks,"artist link opens matching albums");
   window.BrowseMetadata("genre","Ambient");Check(window.view!.Cast<Track>().Count()==3 && window.SearchBox.Text=="genre:\"Ambient\"","genre link uses the shared search parser");window.SearchBox.Clear();window.ApplySearch();
   Check(IsTextEditing(window.SearchBox) && !IsTextEditing(window.InspectorArtist),"native text undo remains separate from collection undo");
   var unchanged=window.tracks.ToArray();using(var foreground=MediaWork.Foreground())
   {
    var loading=window.OpenLibraryFolderAsync(oldRoot);await Task.Delay(100);var scan=window.backgroundOperations.FirstOrDefault(o=>o.Text=="Открытие библиотеки…");Check(scan is not null,"first scan is exposed through the common task list");scan!.Cancel();
    Check(await Task.WhenAny(loading,Task.Delay(3000))==loading && !await loading && window.tracks.SequenceEqual(unchanged) && !window.importing,"cancelling a blocked first scan preserves the visible collection and releases import state");
   }
   window.queue=[first,second,third];window.RefreshQueue();window.MoveQueueTrack(third,0);Check(window.queue.SequenceEqual(new[]{third,first,second}),"queue reorder changes the intended row");Check(window.UndoCollectionAction() && window.queue.SequenceEqual(new[]{first,second,third}),"Ctrl+Z action restores the original queue order");
   window.SetAlbumView(false,false);window.TrackGrid.SelectedItem=second;window.ContextRemove_Click(window,new());Check(!window.tracks.Contains(second),"remove only changes collection rows");Check(window.UndoCollectionAction() && window.tracks.SequenceEqual(new[]{first,second,third}) && File.Exists(second.Path),"undo restores the removed row at its original position and preserves the file");
   await window.StartTrackAsync(first,false);await Idle();var renderer=output!;renderer.Source.Read(new byte[4096],0,4096);double position=player.Position;int starts=renderer.Starts;
   window.MoveQueueTrack(third,0);window.UndoCollectionAction();Check(player.IsPlaying && ReferenceEquals(renderer,player.OutputIdentity) && renderer.Starts==starts && player.Position==position,"undo never restarts or seeks active playback");
   window.TrackGrid.SelectedItem=third;window.ContextRemove_Click(window,new());window.tracks.Add(new Track{Path=Path.Combine(directory,"external.wav"),Title="External"});Check(!window.UndoCollectionAction() && window.tracks.Any(t=>t.Title=="External"),"stale undo cannot overwrite a newer collection update");window.tracks.ReplaceAll([first,second,third]);window.queue=[first,second,third];window.RefreshQueue();
   using(var cancellation=new CancellationTokenSource())
   {
    int count=window.backgroundOperations.Count;using(var operation=window.BeginBackgroundOperation("Fixture operation",cancellation.Cancel)){operation.Report("Fixture · 3 / 10");operation.Cancel();Check(cancellation.IsCancellationRequested && operation.Cancelling && window.backgroundOperations.Count==count+1,"task cancellation is cooperative and remains listed until work exits");}
    Check(window.backgroundOperations.Count==count,"completed tasks are removed from the task list");
   }
   await window.InspectorReady;window.preferences.Favorites=[first.Identity];first.IsFavorite=true;window.StoreBookmark(first,.3,"mark");window.CaptureListeningPosition();string original=first.Path;var missing=MissingMusic.From(first);string moved=Path.Combine(newRoot,"renamed.wav");
   string playlist=Path.Combine(directory,"saved.m3u8");PlaylistFile.Write(playlist,[first,second]);
   // Close only the fixture's file stream before moving, then use an in-memory
   // renderer to verify applying references does not touch active transport.
   player.Stop();File.Move(original,moved);var fresh=Library.ReadTrack(moved);fresh.IndexedFileSize=new FileInfo(moved).Length;
   Check(MusicRelocation.Find([missing],[fresh]).Count==1,"renamed file is found by tags, duration, format and recorded size");
   var duplicate=fresh.MetadataCopy();duplicate.Path=Path.Combine(newRoot,"duplicate.wav");File.Copy(moved,duplicate.Path);Check(MusicRelocation.Find([missing],[fresh,duplicate]).Count==0,"ambiguous candidate copies are never selected automatically");
   Check(MusicRelocation.Find([missing,missing with{Path=Path.Combine(oldRoot,"second-copy.wav")}],[fresh]).Count==0,"several old copies cannot collapse onto one destination");
   var wrong=fresh.MetadataCopy();wrong.DurationSeconds+=2;Check(!MusicRelocation.Matches(missing,wrong),"different recordings with matching titles fail duration validation");wrong=fresh.MetadataCopy();wrong.IndexedFileSize++;Check(!MusicRelocation.Matches(missing,wrong),"recorded file size distinguishes same-tag variants");
   window.RememberMissingMusic([first,second],[second]);Check(window.preferences.MissingMusic.Any(m=>m.Identity==original),"filesystem removals retain metadata for later path repair");
   window.ApplyRelocations([new(missing,fresh)]);await window.listeningHistory.FlushAsync();await window.sessionStore.FlushAsync();
   Check(first.Path==moved && window.preferences.Favorites.Contains(moved) && window.preferences.Bookmarks.Any(b=>b.TrackId==moved),"relocation updates visible objects, favourites and bookmarks");
   Check(window.listeningHistory.Entries.Any(e=>e.Path==moved) && new ListeningHistory(directory).Entries.Any(e=>e.Path==moved),"history path repair persists across reload");
   var restored=PlaylistFile.Read(playlist,window.preferences.RelocatedPaths);Check(restored.Issues.Count==0 && restored.Tracks[0].Path==moved && restored.Tracks[1].Path==second.Path,"old M3U8 resolves relocated paths without rewriting the playlist");
   Check(File.ReadAllText(playlist).Contains("Original") && !File.Exists(original),"repair does not copy music or rewrite original playlist files");
   window.ShowListeningHistory();await Idle();Check(window.historyRows.Any(r=>r.Artwork.Path==moved),"history covers use the repaired path");window.HideHistory();
   var oldCue=new MissingMusic(original,Path.Combine(oldRoot,"disc.cue"),2,"Cue part","Artist","Disc",1,null);var cueTrack=new Track{Path=moved,CuePath=Path.Combine(newRoot,"disc.cue"),TrackNumber=2,Title="Cue part",Artist="Artist",Album="Disc",DurationSeconds=1};Check(MusicRelocation.Matches(oldCue,cueTrack),"CUE matching retains the selected track number");cueTrack.TrackNumber=3;Check(!MusicRelocation.Matches(oldCue,cueTrack),"a different CUE segment cannot replace a saved track");
   var links=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{original,moved},{moved,duplicate.Path}};Check(MusicRelocation.ResolvePath(original,links)==duplicate.Path,"successive moves resolve the complete alias chain");
   Check(MusicRelocation.ResolveIdentity(oldCue.Identity,new Dictionary<string,string>{{oldCue.CuePath!,Path.Combine(newRoot,"disc.cue")}}).EndsWith("disc.cue|2"),"saved CUE identities preserve their segment suffix");
   await window.StartTrackAsync(first,false);await Idle();renderer=output!;renderer.Source.Read(new byte[4096],0,4096);position=player.Position;starts=renderer.Starts;
   player.CancelPreparedNext();await window.NextTrackReady;var secondMissing=MissingMusic.From(second);string secondNew=Path.Combine(newRoot,"second-renamed.wav");File.Move(second.Path,secondNew);var secondFresh=Library.ReadTrack(secondNew);secondFresh.IndexedFileSize=new FileInfo(secondNew).Length;window.ApplyRelocations([new(secondMissing,secondFresh)]);Check(player.IsPlaying && ReferenceEquals(renderer,player.OutputIdentity) && renderer.Starts==starts && player.Position==position,"updating unrelated references preserves the active output and position");
   window.PersistSession();await window.sessionStore.FlushAsync();var savedSession=window.sessionStore.Load()!;Check(savedSession.Tracks.Any(t=>t.Path==moved) && savedSession.Queue.Contains(moved),"session snapshot preserves repaired identities and queue references");
   var snapshot=SettingsBackup.Clone(window.preferences);SettingsBackup.Validate(snapshot);Check(snapshot.RelocatedPaths.ContainsKey(original.ToUpperInvariant()),"settings backup preserves case-insensitive repaired paths");
   window.SetAlbumView(true,false);window.SearchBox.Clear();window.ApplySearch();window.RenderPreview(Path.Combine(directory,"collection-convenience.png"),1140,790);
   using(var operation=window.BeginBackgroundOperation("Чтение библиотеки · 128 / 512",()=>{})){window.ShowBackgroundOperations();await Idle();window.tasksWindow!.RenderPreview(Path.Combine(directory,"background-tasks.png"));window.tasksWindow.Close();}
   window.SavePreferences();Check(Library.Load().RelocatedPaths.TryGetValue(original,out string? target) && target==moved,"relocation aliases persist in preferences");
  }
  finally{window.DisposePlayer();window.Close();}
  File.WriteAllText(Path.Combine(directory,"convenience.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="WPF controls and collection undo, tag-based relocation with ambiguity guards, actual file rename, favourites/bookmarks/history/playlist persistence and in-memory transport checks."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
