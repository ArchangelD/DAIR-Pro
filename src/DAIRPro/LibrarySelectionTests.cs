using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyLibrarySelectionAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  string root=Path.Combine(directory,"Music");Directory.CreateDirectory(root);var format=new WaveFormat(48000,16,2);
  string Write(int i)
  {
   string path=Path.Combine(root,$"Track-{i}.wav");using(var file=new WaveFileWriter(path,format))file.Write(new byte[format.AverageBytesPerSecond*3],0,format.AverageBytesPerSecond*3);
   using(var file=TagLib.File.Create(path)){file.Tag.Title=i==0?"Sai":"Track "+i;file.Tag.Performers=["Artist "+i/2];file.Tag.Album="Album "+i/2;file.Tag.Track=(uint)(i%2+1);file.Tag.Pictures=[new TagLib.Picture(EmbeddedArtworkTests.Picture((byte)(20+i*30))){Type=TagLib.PictureType.FrontCover}];file.Save();}return path;
  }
  var paths=Enumerable.Range(0,6).Select(Write).ToArray();var items=paths.Select(Library.ReadTrack).ToArray();
  File.WriteAllText(Path.Combine(directory,"listening-history.json"),JsonSerializer.Serialize(items.Select((t,i)=>new ListeningEntry("selected-"+i,DateTimeOffset.UtcNow.AddMinutes(i-6),t.Path,null,t.TrackNumber,t.Title,t.Artist,t.Album,t.DurationSeconds,1,false))));
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Gapless=false,LibraryMusicFolder=root});
  CollectionOutput? output=null;var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),source=>output=new(source));
  var window=new MainWindow(player,_=>[new("fixture","Fixture")]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  async Task Ready(){await Idle();await window.InspectorReady;await window.BackdropReady;}
  async Task Refresh(){window.watchDebounce.Stop();await window.RefreshLibraryAutomaticallyAsync();window.watchDebounce.Stop();await Ready();}
  try
  {
   window.Show();await window.InitializeLibraryAsync([]);await window.OpenLibraryFolderAsync(root);window.watchDebounce.Stop();foreach(var watcher in window.libraryWatchers.Values)watcher.EnableRaisingEvents=false;await Ready();
   Check(window.tracks[0].Title=="Sai" && window.selectedAlbum!.Artwork.Title=="Sai","fixture retains a first library album distinct from the browsed history item");
   Check(window.InspectorTitle.Text=="Sai" && window.CoverImage.Source is not null,"explicitly opening a library still initializes its first preview and embedded cover");
   window.ShowListeningHistory();await Ready();
   var chosen=window.historyRows.First(r=>r.Entry.Path==paths[3]);window.HistoryGrid.SelectedItem=chosen;await Ready();
   var cover=window.CoverImage.Source;string sourceLabel=window.SourceText.Text;window.UpdateCounts();await Ready();
   Check(ReferenceEquals(window.inspectorTrack,chosen.Artwork) && window.InspectorTitle.Text==chosen.Title && ReferenceEquals(window.CoverImage.Source,cover),"rebuilding hidden library albums cannot replace the selected history card or reload its cover");
   var unchangedAlbums=window.albums.ToArray();await Refresh();
   Check(window.albums.SequenceEqual(unchangedAlbums) && ReferenceEquals(window.inspectorTrack,chosen.Artwork),"an unchanged audit ignores independent history metadata and avoids rebuilding the collection");
   using(var file=TagLib.File.Create(paths[4])){file.Tag.Title="Unrelated metadata edit";file.Save();}await Refresh();
   Check(window.historyVisible && ReferenceEquals(window.HistoryGrid.SelectedItem,chosen) && ReferenceEquals(window.inspectorTrack,chosen.Artwork) && window.InspectorTitle.Text==chosen.Title,"actual background metadata reconciliation preserves a history selection represented by a separate Track object");
   Check(ReferenceEquals(window.CoverImage.Source,cover) && window.SourceText.Text==sourceLabel,"an unrelated tag edit neither rereads the selected cover nor resets its file information");
   Check(!player.HasTrack && window.listeningHistory.Entries.Count==6,"preview and refresh neither start playback nor add history sessions");
   foreach(var row in window.historyRows.Take(3))
   {
    window.HistoryGrid.SelectedItem=row;await Ready();window.UpdateCounts();window.RefreshLibraryTab();await Ready();
    Check(window.InspectorTitle.Text==row.Title && ReferenceEquals(window.inspectorTrack,row.Artwork),"repeated history selections survive collection counts and hidden-album refresh · "+row.Title);
   }
   window.HideHistory();window.SetAlbumView(false,false);var selected=window.tracks.First(t=>t.Path==paths[3]);window.TrackGrid.SelectedItem=selected;await Ready();window.UpdateCounts();await Ready();
   Check(ReferenceEquals(window.TrackGrid.SelectedItem,selected) && ReferenceEquals(window.inspectorTrack,selected),"track-table selection survives album metadata rebuilding while playback is stopped");
   window.HistoryGrid.SelectedItem=window.historyRows.First(r=>r.Entry.Path!=selected.Path);await Ready();Check(ReferenceEquals(window.inspectorTrack,selected),"changing a hidden history selection cannot overwrite the active track-table preview");
   window.SetAlbumView(true,false);var card=window.albums.First(a=>a.Tracks.Any(t=>t.Path==paths[3]));window.AlbumList.SelectedItem=card;window.OpenAlbumTracks();var detail=card.Tracks.First(t=>t.Path==paths[3]);window.AlbumTracks.SelectedItem=detail;await Ready();
   Check(ReferenceEquals(window.inspectorTrack,detail) && window.InspectorTitle.Text==detail.Title,"selecting a track inside an album previews that track instead of its first neighbour");
   string key=card.Key;string added=Write(6);await Refresh();
   Check(window.compactAlbumTracks && window.selectedAlbum?.Key==key && window.AlbumTracks.SelectedItem is Track retained && retained.Identity==detail.Identity && window.inspectorTrack?.Identity==detail.Identity,"adding a file in the background retains the open album and its selected non-first track");
   File.Delete(added);await Refresh();Check(window.inspectorTrack?.Identity==detail.Identity,"removing an unrelated file does not reset the selected preview");
   await window.StartTrackAsync(selected,true);await window.NextTrackReady;await Ready();var renderer=output!;renderer.Source.Read(new byte[4096],0,4096);double position=player.Position;int starts=renderer.Starts;var queue=window.queue.ToArray();
   window.ShowListeningHistory();window.HistoryGrid.SelectedItem=window.historyRows.First(r=>r.Entry.Path!=selected.Path);window.UpdateCounts();await Refresh();
   Check(player.IsPlaying && ReferenceEquals(player.OutputIdentity,renderer) && renderer.Starts==starts && player.Position==position && window.queue.SequenceEqual(queue) && ReferenceEquals(window.inspectorTrack,selected),"active playback, decoder, queue, position and playing card survive browsing and background refresh");
   window.StopPlayback();window.current=null;await Ready();window.InspectorCoverReader=(t,size)=>{Thread.Sleep(750);return Library.Cover(t,size);};
   window.UpdateInspector(detail,true);await Task.Delay(460);
   Check(window.backgroundOperations.Any(o=>o.Text.StartsWith("Загрузка обложки")) && window.tasksButton!.Visibility!=Visibility.Visible,"routine cover loading remains tracked without flashing a task counter while browsing");await Ready();
   window.libraryChanges.Audit();var refresh=window.RefreshLibraryAutomaticallyAsync(false);await refresh;window.watchDebounce.Stop();await Ready();
   using(var task=window.BeginBackgroundOperation("Длительная операция по запросу пользователя"))
   {
    var wait=System.Diagnostics.Stopwatch.StartNew();while(window.tasksButton!.Visibility!=Visibility.Visible && wait.ElapsedMilliseconds<2500)await Task.Delay(25);
    Check(window.tasksButton.Visibility==Visibility.Visible,"explicit long operations still advertise their task indicator");
   }
   await Idle();Check(window.tasksButton!.Visibility!=Visibility.Visible,"completed tasks leave no stale indicator");
   window.RenderPreview(Path.Combine(directory,"selection-retained.png"),1140,790);
  }
  finally{window.Close();}
  File.WriteAllText(Path.Combine(directory,"library-selection.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real WPF selection and embedded covers, independent history objects, hidden album rebuilds, real tag/file changes through library reconciliation, selected album track, no unsolicited playback, in-memory renderer continuity and task notice policy."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
