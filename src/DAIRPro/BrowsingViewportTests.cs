using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Media;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyBrowsingViewportAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  string root=Path.Combine(directory,"Music");Directory.CreateDirectory(root);string basis=Path.Combine(directory,"basis.wav");var format=new WaveFormat(48000,16,2);using(var writer=new WaveFileWriter(basis,format))writer.Write(new byte[format.AverageBytesPerSecond/5],0,format.AverageBytesPerSecond/5);
  var tracks=new List<Track>();
  string Add(string name,string album)
  {
   string file=Path.Combine(root,name+".wav");File.Copy(basis,file);using(var tags=TagLib.File.Create(file)){tags.Tag.Title=name;tags.Tag.Album=album;tags.Tag.Performers=["Artist"];tags.Save();}return file;
  }
  for(int i=0;i<320;i++)tracks.Add(Library.ReadTrack(Add("Track "+i.ToString("000"),"Album "+(i/2).ToString("000"))));
  for(int i=0;i<80;i++)tracks.Add(Library.ReadTrack(Add("Detail "+i.ToString("000"),"Long detail album")));
  var index=LibraryWatchIndex.Load(root,CancellationToken.None);index.Seed(tracks);index.Save(root,CancellationToken.None);
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Gapless=false,LibraryMusicFolder=root,Volume=1});CollectionOutput? output=null;
  var player=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new PrefixProbe(format))),source=>output=new(source));var window=new MainWindow(player,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();
  async Task Idle(){await window.FullscreenReady;await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  async Task Refresh(){window.watchDebounce.Stop();await window.RefreshLibraryAutomaticallyAsync();await Idle();window.watchDebounce.Stop();}
  AlbumVirtualPanel Panel()=>FindVisual<AlbumVirtualPanel>(window.AlbumList)!;
  string TopAlbum()=>Panel().CaptureViewport()!.Candidates[0].Key;
  string TopTrack()
  {
   var viewer=SmoothScrolling.Viewer(window.TrackGrid)!;var surface=FindVisual<ScrollContentPresenter>(viewer)!;var presenter=FindVisual<DataGridRowsPresenter>(window.TrackGrid)!;
   return presenter.Children.OfType<DataGridRow>().Where(row=>{var top=row.TranslatePoint(new Point(),surface).Y;return top+row.ActualHeight>0 && top<surface.ActualHeight;}).OrderBy(row=>row.TranslatePoint(new Point(),surface).Y).Select(row=>((Track)row.Item).Identity).First();
  }
  string TopDetail()
  {
   var viewer=SmoothScrolling.Viewer(window.AlbumTracks)!;var surface=FindVisual<ScrollContentPresenter>(viewer)!;var panel=FindVisual<VirtualizingStackPanel>(window.AlbumTracks)!;
   return panel.Children.OfType<ListBoxItem>().Where(row=>{double top=row.TranslatePoint(new Point(),surface).Y;return top+row.ActualHeight>0 && top<surface.ActualHeight;}).OrderBy(row=>row.TranslatePoint(new Point(),surface).Y).Select(row=>((Track)row.DataContext).Identity).First();
  }
  bool VisibleAlbum(string key)
  {
   var card=window.albums.First(a=>a.Key==key);var item=window.AlbumList.ItemContainerGenerator.ContainerFromItem(card) as FrameworkElement;if(item is null || !item.IsVisible)return false;
   var surface=FindVisual<ScrollContentPresenter>(SmoothScrolling.Viewer(window.AlbumList)!)!;double top=item.TranslatePoint(new Point(),surface).Y;return top+item.ActualHeight>0 && top<surface.ActualHeight;
  }
  try
  {
   window.Show();await window.InitializeLibraryAsync([]);await window.OpenLibraryFolderAsync(root);await Refresh();window.AlbumList.ScrollIntoView(window.albums[90]);await Idle();var gallery=Panel();gallery.SetVerticalOffset(gallery.VerticalOffset+37.25);await Idle();
   var anchor=gallery.CaptureViewport()!;string key=anchor.Candidates[0].Key;double fraction=anchor.Fraction;
   foreach(double width in new[]{900d,1536d,700d,1140d})
   {
    window.Width=width;await Idle();var next=Panel().CaptureViewport()!;Check(next.Candidates.Any(c=>c.Key==key && c.Index<next.Index+next.Columns) && Math.Abs(next.Fraction-fraction)<.02,"resizing preserves the visible album and relative row position · "+width+" · expected="+anchor.Index+"/"+fraction+" actual="+next.Index+"/"+next.Fraction);key=next.Candidates[0].Key;
   }
   window.EnterFullscreen();await Idle();Check(Panel().CaptureViewport()!.Candidates.Any(c=>c.Key==key),"fullscreen keeps the browsed album in the top visible row");key=TopAlbum();window.ExitFullscreen();await Idle();Check(Panel().CaptureViewport()!.Candidates.Any(c=>c.Key==key),"leaving fullscreen keeps the same browsed album row");
   var playing=window.tracks[0];await window.StartTrackAsync(playing,true);await window.NextTrackReady;await Idle();window.AlbumList.ScrollIntoView(window.albums[90]);await Idle();gallery=Panel();gallery.SetVerticalOffset(gallery.VerticalOffset+27.5);await Idle();key=TopAlbum();fraction=gallery.CaptureViewport()!.Fraction;var queue=window.queue.ToArray();var renderer=output!;renderer.Source.Read(new byte[4096],0,4096);double position=player.Position;int starts=renderer.Starts;
   Add("Added before", "AAA newly added");await Refresh();var inserted=Panel().CaptureViewport()!;Check(inserted.Candidates.Any(c=>c.Key==key && c.Index<inserted.Index+inserted.Columns) && Math.Abs(inserted.Fraction-fraction)<.02,"background insertion before the viewport preserves the browsed album row and clipped-row fraction · expected="+key+"/"+fraction+" actual="+inserted.Candidates[0].Key+"/"+inserted.Fraction);
   var old=Panel().CaptureViewport()!;var removed=old.Candidates[0].Card;var neighbour=old.Candidates.First(c=>c.Key!=removed.Key).Key;foreach(var track in removed.Tracks)File.Delete(track.Path);await Refresh();Check(Panel().CaptureViewport()!.Candidates.Any(c=>c.Key==neighbour) && Panel().VerticalOffset>0,"removing the top album retains a surviving neighbour instead of jumping to the beginning");
   window.SetAlbumView(false,false);await Idle();var scroll=SmoothScrolling.Viewer(window.TrackGrid)!;scroll.ScrollToVerticalOffset(9000.5);await Idle();string rowId=TopTrack();Add("Another before","AAA another album");await Refresh();Check(TopTrack()==rowId,"background insertion preserves the first visible track in the pixel-scrolling table");
   window.SetAlbumView(true,false);window.AlbumList.SelectedItem=window.albums.First(a=>a.Title=="Long detail album");window.OpenAlbumTracks();await Idle();var detailScroll=SmoothScrolling.Viewer(window.AlbumTracks)!;detailScroll.ScrollToVerticalOffset(1800.5);await Idle();string detailId=TopDetail();Add("AAA new detail track","Long detail album");await Refresh();Check(window.compactAlbumTracks && window.selectedAlbum?.Title=="Long detail album" && TopDetail()==detailId,"background insertion keeps the album detail open and retains its visible track");window.compactAlbumTracks=false;window.SetAlbumView(false,false);await Idle();
   var captured=window.CaptureBrowsingViewport();scroll.ScrollToVerticalOffset(1000);await Idle();window.SearchBox.Text="title:\"Track 001\"";window.ApplySearch();captured.Restore();await Idle();Check(window.SearchBox.Text=="title:\"Track 001\"" && window.view!.Cast<Track>().Count()==1,"an obsolete bookmark cannot undo a newer search or navigation context · actual="+window.SearchBox.Text+" rows="+window.view!.Cast<Track>().Count());window.SearchBox.Clear();window.ApplySearch();await Idle();
   Check(player.IsPlaying && ReferenceEquals(renderer,player.OutputIdentity) && renderer.Starts==starts && renderer.Stops==0 && player.Position==position && window.queue.SequenceEqual(queue),"viewport retention never changes the audio renderer, position or playback queue");
   window.ReturnToLibraryAlbums();await Idle();var random=new Random(742);
   for(int pass=0;pass<32;pass++)
   {
    var target=window.albums[random.Next(window.albums.Count)];window.AlbumList.ScrollIntoView(target);await Idle();
    var container=window.AlbumList.ItemContainerGenerator.ContainerFromItem(target) as FrameworkElement;Check(container is not null && ReferenceEquals(container.DataContext,target),"distant navigation realizes the requested album binding · "+pass);
    var beforeResize=Panel().CaptureViewport()!;string resizeKey=beforeResize.Candidates[0].Key;window.Width=new[]{700d,900d,1140d,1536d}[pass%4];await Idle();var afterResize=Panel().CaptureViewport()!;bool bottomClamped=Panel().VerticalOffset>=Panel().ExtentHeight-Panel().ViewportHeight-.5;Check(afterResize.Candidates.Any(c=>c.Key==resizeKey && c.Index<afterResize.Index+afterResize.Columns) || bottomClamped && VisibleAlbum(resizeKey),"repeated resizing retains the browsed album, including the clamped end of the list · "+pass+" expected="+resizeKey+" actual="+afterResize.Candidates[0].Key+" clamped="+bottomClamped);
    var panel=Panel();
    for(int i=0;i<VisualTreeHelper.GetChildrenCount(panel);i++)
    {
     var item=(FrameworkElement)VisualTreeHelper.GetChild(panel,i);int itemIndex=window.AlbumList.ItemContainerGenerator.IndexFromContainer(item);
     Check(itemIndex>=0 && ReferenceEquals(item.DataContext,window.AlbumList.Items[itemIndex]),"recycled album bindings remain consistent · "+pass+"/"+i);
    }
   }
   foreach(var track in window.tracks.Where(t=>t.Title.StartsWith("Track ")))track.IsFavorite=true;
   window.SetCategory("favorites","Избранное");window.SearchBox.Text="artist:Artist";window.ApplySearch();await Idle();
   window.AlbumList.ScrollIntoView(window.albums[80]);await Idle();var filtered=Panel();filtered.SetVerticalOffset(filtered.VerticalOffset+21);await Idle();
   var savedReturn=Panel().CaptureViewport()!;string returnKey=savedReturn.Candidates[0].Key;
   window.AlbumList.SelectedItem=savedReturn.Candidates[0].Card;await window.ActivateSelectedAlbumAsync();await Idle();
   Check(window.compactAlbumTracks,"activating a multi-track album opens detail in the filtered library");
   window.LibraryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();var albumReturn=Panel().CaptureViewport()!;
   Check(!window.compactAlbumTracks && window.SearchBox.Text=="artist:Artist" && window.category=="favorites" && albumReturn.Candidates.Take(albumReturn.Columns).Any(c=>c.Key==returnKey) && Math.Abs(albumReturn.Fraction-savedReturn.Fraction)<.02,"clicking Library returns to the same album row, fractional scroll, search and favorites filter");
   window.ExitLibrarySession();window.SearchBox.Clear();window.SetCategory("all","Коллекция");await Idle();
   window.AlbumList.ScrollIntoView(window.albums[80]);await Idle();var collection=Panel().CaptureViewport()!;string collectionKey=collection.Candidates[0].Key;
   window.AlbumList.SelectedItem=collection.Candidates[0].Card;await window.ActivateSelectedAlbumAsync();await Idle();
   window.AlbumBackButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();
   var collectionReturn=Panel().CaptureViewport()!;Check(!window.compactAlbumTracks && collectionReturn.Candidates.Take(collectionReturn.Columns).Any(c=>c.Key==collectionKey),"visible back arrow restores the browsed album row in Collection");
   window.Width=900;window.UpdateLayout();var manualPanel=Panel();manualPanel.SetVerticalOffset(manualPanel.ExtentHeight*.3);window.UpdateLayout();var manualAnchor=manualPanel.CaptureViewport()!;string manualKey=manualAnchor.Candidates[0].Key;
   window.Width=1140;window.UpdateLayout();var afterManual=manualPanel.CaptureViewport()!;Check(afterManual.Candidates.Any(c=>c.Key==manualKey && c.Index<afterManual.Index+afterManual.Columns),"manual scrolling during a resize batch takes priority over the older layout anchor");await Idle();
   window.RenderPreview(Path.Combine(directory,"preserved-gallery.png"),1140,790);
  }
  finally{window.Close();}
  File.WriteAllText(Path.Combine(directory,"browsing-viewport.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real WPF layout at several window widths and native fullscreen; file-backed indexed library insert/delete; top album/fraction and track identity, stale-search guard and unchanged in-memory playback."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
