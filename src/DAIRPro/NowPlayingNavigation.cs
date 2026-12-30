using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 bool revealQueued,revealChangeAlbum;int playingRevealGeneration;
 Track? historyTrackPendingCollection;
 void KeepHistoryPlaybackVisible(Track track)
 {
  historyTrackPendingCollection=tracks.Any(t=>t.Identity.Equals(track.Identity,StringComparison.OrdinalIgnoreCase))?null:track;
  if(AddPendingHistoryTrack())UpdateCounts();
 }
 // History playback is an explicit action. Retain its record in the current
 // collection, but never inject an unrelated file into a watched Library root
 // or silently change the queue. Consume the pending record only once.
 bool AddPendingHistoryTrack()
 {
  if(historyTrackPendingCollection is not {} track)return false;
  if(current?.Identity.Equals(track.Identity,StringComparison.OrdinalIgnoreCase)!=true||!audio.HasTrack){historyTrackPendingCollection=null;return false;}
  if(librarySession)return false;
  historyTrackPendingCollection=null;
  if(tracks.Any(t=>t.Identity.Equals(track.Identity,StringComparison.OrdinalIgnoreCase)))return false;
  track.IsFavorite=preferences.Favorites.Contains(track.Identity,StringComparer.OrdinalIgnoreCase);tracks.Add(track);return true;
 }
 bool BelongsToDisplayedLibrary(Track track)
 {
  if(!librarySession)return true;
  try
  {
   var roots=displayedLibraryFolder.Equals(preferences.LibraryMusicFolder,StringComparison.OrdinalIgnoreCase)?ConfiguredLibraryRoots():new List<string>{displayedLibraryFolder};
   string path=Path.GetFullPath(track.ImportPath);
   return roots.Any(root=>!string.IsNullOrWhiteSpace(root)&&path.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
  }
  catch(ArgumentException){return false;}
 }
 void InitializePlayingRevealInput()
 {
  foreach(var list in new ItemsControl[]{TrackGrid,TrackCards,AlbumList,AlbumTracks,HistoryGrid})
  {
   list.AddHandler(UIElement.PreviewMouseWheelEvent,new MouseWheelEventHandler((_,_)=>CancelPendingPlayingReveal()),true);
   list.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent,new MouseButtonEventHandler((_,e)=>{if(FindAncestor<ScrollBar>(e.OriginalSource as DependencyObject)!=null)CancelPendingPlayingReveal();}),true);
   list.AddHandler(UIElement.PreviewKeyDownEvent,new KeyEventHandler((_,e)=>{if(e.Key is Key.PageUp or Key.PageDown or Key.Home or Key.End or Key.Up or Key.Down)CancelPendingPlayingReveal();}),true);
  }
 }
 void CancelPendingPlayingReveal(){playingRevealGeneration++;revealQueued=revealChangeAlbum=false;}
 void QueueRevealPlayingItem(bool changeAlbum)
 {
  if(closing || historyVisible || waveVisible || current is null || !audio.HasTrack)return;
  revealChangeAlbum|=changeAlbum;if(revealQueued)return;revealQueued=true;
  int generation=playingRevealGeneration;
  Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,()=>
  {
   if(generation!=playingRevealGeneration)return;
   bool change=revealChangeAlbum;revealQueued=revealChangeAlbum=false;
   if(closing || historyVisible || waveVisible || current is null || !audio.HasTrack)return;
   if(!BelongsToDisplayedLibrary(current))return;
   string identity=current.Identity;
   if(!preferences.AlbumView)
   {
    var track=view?.Cast<Track>().FirstOrDefault(t=>t.Identity.Equals(identity,StringComparison.OrdinalIgnoreCase));
    if(track is null)return;TrackGrid.SelectedItem=track;if(TrackCards.IsVisible)TrackCards.ScrollIntoView(track);else TrackGrid.ScrollIntoView(track);return;
   }
   // The index contains only this collection/root/filter. Never import an
   // outside track or clear the user's filter just to reveal playback.
   if(!albumByTrack.TryGetValue(identity,out var album))return;
   if(compactAlbumTracks)
   {
    if(!change && !ReferenceEquals(selectedAlbum,album))return;
    var version=album.Versions.FirstOrDefault(v=>v.Tracks.Any(t=>t.Identity.Equals(identity,StringComparison.OrdinalIgnoreCase)));
    if(version is not null)album.SelectedVersion=version;
    AlbumList.SelectedItem=album;selectedAlbum=album;ShowAlbum();
    var track=album.Tracks.FirstOrDefault(t=>t.Identity.Equals(identity,StringComparison.OrdinalIgnoreCase));
    if(track is not null){AlbumTracks.SelectedItem=track;AlbumTracks.ScrollIntoView(track);}
   }
   else{AlbumList.SelectedItem=album;AlbumList.ScrollIntoView(album);}
  });
 }
}
