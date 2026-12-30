using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyTrackPresentation227Async(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  Library.Save(new Preferences{Theme="graphite",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false,GalleryGap=1,GalleryLabels=2});
  var root=Path.Combine(directory,"Music");Directory.CreateDirectory(root);string seed=Path.Combine(root,"track-0000.wav");
  using(var wave=new WaveFileWriter(seed,new WaveFormat(44100,16,2)))wave.Write(new byte[44100*4*3],0,44100*4*3);
  using(var artworkFile=TagLib.File.Create(seed)){artworkFile.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(EmbeddedArtworkTests.Picture(188))){Type=TagLib.PictureType.FrontCover}];artworkFile.Save();}
  var rows=Enumerable.Range(0,7000).Select(i=>new Track{Path=Path.Combine(root,$"track-{i:0000}.wav"),Title=i<2?$"Needle {i:0000}":$"Track {i:0000}",Artist="Synthetic cards",Album=i==0?"One-track fixture":$"Album {i/100:000}",TrackNumber=i%100+1,DurationSeconds=3,Format="WAV",SampleRate=i%2==0?96000:44100,Bits=i%2==0?24:16,Channels=2,IsFavorite=i%5==0}).ToList();
  CollectionOutput? output=null;var player=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(seed))),source=>output=new CollectionOutput(source));
  var w=new MainWindow(player,_=>[new("fixture","Fixture")]){Width=1400,Height=820,Opacity=0,ShowInTaskbar=false,ShowActivated=false};w.timer.Stop();
  async Task Idle(MainWindow window){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  async Task Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle(w);}
  bool Cards(MainWindow window)=>window.TrackCards.IsVisible&&!window.TrackGrid.IsVisible;
  bool List(MainWindow window)=>window.TrackGrid.IsVisible&&!window.TrackCards.IsVisible;
  try
  {
   w.Show();await w.InitializeLibraryAsync([],false);w.tracks.AddRange(rows);w.UpdateCounts();await Idle(w);
   Check(List(w)&&w.GalleryQuick.IsEnabled&&w.preferences.LibraryGalleryGap==1&&w.preferences.LibraryGalleryLabels==2,"legacy profile stays list and migrates library density independently");
   w.TrackGrid.SelectedItem=rows[0];w.TrackGrid.SelectedItems.Add(rows[1]);await Click(w.GalleryQuick);
   Check(Cards(w)&&w.preferences.TracksAsCards&&!w.preferences.HiResAsCards&&!w.preferences.FavoritesAsCards&&ReferenceEquals(w.TrackCards.ItemsSource,w.view)&&w.TrackCards.Items.Count==7000,"real GalleryQuick toggles all tracks only, same 7000-item view");
   Check(w.TrackCards.SelectedItems.Count==2&&w.TrackCards.SelectedItems.Contains(rows[0])&&w.TrackCards.SelectedItems.Contains(rows[1]),"switch preserves both selected rows");
   var panel=FindVisual<AlbumVirtualPanel>(w.TrackCards)!;Check(panel.RealizedCount>0&&panel.RealizedCount<100,"7000 tracks use viewport-only card virtualization");
   w.TrackCards.SelectAll();Check(w.TrackCards.SelectedItems.Count==7000&&w.TrackGrid.SelectedItems.Count==7000&&panel.RealizedCount<100,"select all mirrors 7000 selections without realizing all cards");w.TrackCards.UnselectAll();Check(w.TrackGrid.SelectedItems.Count==0,"clear card selection mirrors canonical list");
   panel.SetVerticalOffset(panel.ExtentHeight*.72);await Idle(w);
   Check(panel.RealizedCount>0&&panel.RealizedCount<100&&panel.VerticalOffset>1000,"distant scroll keeps bounded consistent containers");
   w.Width=850;w.UpdateLayout();await Idle(w);Check(panel.RealizedCount<100&&w.TrackCardTileSize>=80&&w.TrackCards.ActualWidth>0,"narrow responsive cards retain virtualization");
   w.Width=1400;await Idle(w);w.TrackCards.ScrollIntoView(rows[6999]);await Idle(w);
   Check(w.TrackCards.ItemContainerGenerator.ContainerFromItem(rows[6999]) is ListBoxItem,"last track reachable by scroll, even with footer");
   w.TrackCards.SelectedItem=rows[6999];Check(ReferenceEquals(w.TrackGrid.SelectedItem,rows[6999]),"card selection synchronizes canonical track selection");
   await Click(w.GalleryQuick);Check(List(w)&&ReferenceEquals(w.TrackGrid.SelectedItem,rows[6999]),"return to list restores the selected track");
   await Click(w.GalleryQuick);w.SearchBox.Text="Needle";w.ApplySearch();await Idle(w);
   Check(Cards(w)&&w.TrackCards.Items.Count==2&&w.TrackGrid.Items.Count==2&&w.TrackCards.Items.OfType<Track>().SequenceEqual(w.view!.Cast<Track>()),"search applies the exact same filtered view in cards and list");
   w.TrackCards.SelectedItem=rows[0];w.TrackCards.SelectedItems.Add(rows[1]);Check(w.TrackGrid.SelectedItems.Count==2&&ReferenceEquals(w.TrackCards.ContextMenu,w.TrackGrid.ContextMenu),"card extended selection mirrors and uses the existing full context menu");
   var first=w.TrackCards.ItemContainerGenerator.ContainerFromItem(rows[0]) as ListBoxItem;Check(first is not null&&FindVisual<IdleArtwork>(first) is not null,"real card template contains adaptive no-cover fallback");
   await rows[0].EnsureThumbnailAsync();await Idle(w);Check(FindVisual<Image>(first!)?.Source is not null,"actual synthetic embedded artwork loads in a card");
   w.TrackCards.UnselectAll();w.TrackCards.SelectedItem=rows[0];var second=(ListBoxItem)w.TrackCards.ItemContainerGenerator.ContainerFromItem(rows[1]);var right=new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Right){RoutedEvent=UIElement.PreviewMouseRightButtonDownEvent,Source=second};w.TrackCards.RaiseEvent(right);Check(ReferenceEquals(w.TrackGrid.SelectedItem,rows[1]),"right click selects the card in the canonical list");
   var favorite=(MenuItem)w.TrackCards.ContextMenu.Items[4];favorite.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Check(rows[1].IsFavorite,"actual shared context-menu favorite command targets right-clicked card");favorite.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Check(!rows[1].IsFavorite,"same context-menu command toggles the chosen card back");
   w.TrackCards.SelectedItem=rows[0];await Idle(w);first=w.TrackCards.ItemContainerGenerator.ContainerFromItem(rows[0]) as ListBoxItem;Check(first is not null,"refreshed card remains reachable after context action");
   // Exercise the real double-click handler with the realized tile as event source.
   var activation=new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=Control.MouseDoubleClickEvent,Source=first};w.TrackCards.RaiseEvent(activation);
   var deadline=DateTime.UtcNow.AddSeconds(5);while(!player.IsPlaying&&DateTime.UtcNow<deadline){await Task.Delay(20);await Idle(w);}
   Check(player.IsPlaying&&ReferenceEquals(w.current,rows[0])&&w.queue.Count==2&&w.queue.SequenceEqual(w.view!.Cast<Track>()),"double-click card starts track with unchanged filtered queue semantics and no hardware output");
   var continuousOutput=output;int initialStarts=output!.Starts,initialStops=output.Stops;double initialPosition=player.Position;
   w.SearchBox.Clear();w.ApplySearch();await Idle(w);
   await Click(w.HiResButton);Check(List(w)&&w.category=="hires"&&!w.preferences.AlbumView&&w.TrackGrid.Items.Count==3500,"Hi-Res has independent default list even when Tracks are cards");
   await Click(w.GalleryQuick);Check(Cards(w)&&w.preferences.HiResAsCards&&w.preferences.TracksAsCards&&w.TrackCards.Items.Count==3500,"Hi-Res switches its own individual cards only");
   await Click(w.FavButton);Check(List(w)&&w.category=="favorites"&&w.TrackGrid.Items.Count==1400,"Favorites keeps its independent default list");
   await Click(w.GalleryQuick);Check(Cards(w)&&w.preferences.FavoritesAsCards&&w.TrackCards.Items.Count==1400,"Favorites selects own card preference");
   await Click(w.HiResButton);await Click(w.GalleryQuick);Check(List(w)&&!w.preferences.HiResAsCards&&w.preferences.TracksAsCards&&w.preferences.FavoritesAsCards,"changing Hi-Res back to list leaves other two settings unchanged");
   await Click(w.AllButton);Check(Cards(w)&&w.TrackCards.Items.Count==7000,"return Tracks restores saved card mode");
   await Click(w.HistoryButton);Check(!w.GalleryQuick.IsEnabled&&w.TrackCards.Visibility==Visibility.Collapsed&&w.HistorySurface.IsVisible,"History fixed view disables context button honestly");
   await Click(w.AllButton);Check(Cards(w)&&w.GalleryQuick.IsEnabled,"leaving history restores card mode and button");
   await Click(w.WaveButton);Check(!w.GalleryQuick.IsEnabled&&w.TrackCards.Visibility==Visibility.Collapsed&&w.WaveSurface.IsVisible,"Wave fixed view disables context button honestly");
   await Click(w.AllButton);Check(Cards(w),"leaving Wave restores cards");
   await Click(w.AlbumsButton);Check(w.preferences.AlbumView&&w.AlbumList.IsVisible&&!w.TrackCards.IsVisible&&w.GalleryQuick.IsEnabled,"Albums uses original cover gallery and active density cycle");
   await Click(w.GalleryQuick);Check(w.preferences.GalleryGap==0&&w.preferences.GalleryLabels==0&&w.preferences.LibraryGalleryGap==1&&w.preferences.LibraryGalleryLabels==2,"album density change leaves separate migrated Library values intact");
   w.selectedAlbum=w.albums.First();w.AlbumList.SelectedItem=w.selectedAlbum;w.OpenAlbumTracks();await Idle(w);Check(!w.GalleryQuick.IsEnabled,"open album detail disables unrelated density command");w.AlbumBack_Click(w,new());await Idle(w);Check(w.GalleryQuick.IsEnabled,"return to album grid re-enables density");
   await Click(w.HiResButton);Check(List(w)&&!w.preferences.AlbumView&&w.category=="hires","Hi-Res entered from Albums is individual track list, not album cards");
   w.ShowLibrarySnapshot(root,rows,true);await Idle(w);
   Check(w.librarySession&&w.AlbumList.IsVisible&&w.GalleryQuick.IsEnabled,"Library retains its album gallery");
   await Click(w.GalleryQuick);await Click(w.GalleryQuick);Check(w.preferences.LibraryGalleryGap==1&&w.preferences.LibraryGalleryLabels==1&&w.preferences.GalleryGap==0&&w.preferences.GalleryLabels==0,"library density cycles independently of ordinary Albums");
   await Click(w.AlbumsButton);Check(w.EffectiveGalleryDensity()==(0,0),"ordinary Albums restores its own density");
   w.ShowLibrarySnapshot(root,rows,true);await Idle(w);Check(w.EffectiveGalleryDensity()==(1,1),"Library restores its own density when re-entered");
   // A previous album detail must not survive the navigation to Favorites.
   w.preferences.Favorites=rows.Where(t=>t.IsFavorite).Select(t=>t.Identity).ToList();
   await Click(w.AlbumsButton);w.selectedAlbum=w.albums.Single(a=>a.Title=="One-track fixture");w.AlbumList.SelectedItem=w.selectedAlbum;w.OpenAlbumTracks();await Idle(w);
   Check(w.AlbumDetail.IsVisible&&w.AlbumTracks.Items.Count==1,"fixture opens a single-track album in Albums");
   Check(ReferenceEquals(w.current,rows[0])&&rows[0].IsFavorite,"playing track is the one-track album favorite");await Click(w.FavoriteButton);Check(!rows[0].IsFavorite&&!w.preferences.Favorites.Contains(rows[0].Identity)&&w.AlbumDetail.IsVisible,"real footer heart removes currently playing track from Favorites while inside album");await Click(w.FavoriteButton);Check(rows[0].IsFavorite&&w.preferences.Favorites.Contains(rows[0].Identity)&&w.AlbumDetail.IsVisible,"real footer heart adds currently playing track to Favorites while inside album");
   await Click(w.FavButton);Check(Cards(w)&&!w.AlbumSurface.IsVisible&&!w.AlbumDetail.IsVisible&&w.TrackCards.Items.Count==1400&&w.TrackCards.Items.OfType<Track>().Select(t=>t.Album).Distinct().Count()>1,"Favorites returns every favorite card after opening one-track album in Albums");
   w.ShowLibrarySnapshot(root,rows,true);await Idle(w);w.selectedAlbum=w.albums.Single(a=>a.Title=="One-track fixture");w.AlbumList.SelectedItem=w.selectedAlbum;w.OpenAlbumTracks();await Idle(w);
   Check(w.AlbumDetail.IsVisible&&w.AlbumTracks.Items.Count==1,"fixture opens a single-track album in Library");
   await Click(w.FavButton);Check(Cards(w)&&!w.AlbumSurface.IsVisible&&w.TrackCards.Items.Count==1400&&w.TrackCards.Items.OfType<Track>().All(t=>t.IsFavorite),"Favorites returns all favorite tracks after opening one-track album in Library");
   await Click(w.HiResButton);Check(List(w)&&!w.AlbumSurface.IsVisible&&w.TrackGrid.Items.Count==3500,"Hi-Res retains individual list after Favorites return");
   await Click(w.FavButton);Check(Cards(w)&&w.TrackCards.Items.Count==1400,"Favorites cards restored when returning from Hi-Res");
   await Click(w.AllButton);Check(Cards(w)&&w.TrackCards.Items.Count==7000,"Tracks restores all cards after Favorites return");
   await Click(w.FavButton);Check(Cards(w)&&w.TrackCards.Items.Count==1400&&!w.AlbumSurface.IsVisible,"Favorites cards restored when returning from Tracks");
   await Click(w.AllButton);Check(Cards(w)&&w.preferences.TracksAsCards&&!w.preferences.HiResAsCards&&w.preferences.FavoritesAsCards,"all three track preferences survive library/album transitions");
   Check(ReferenceEquals(output,continuousOutput)&&output.Starts==initialStarts&&output.Stops==initialStops&&player.Position==initialPosition,"view, density and tab changes do not reopen audio or alter its position");
   w.SavePreferences();var p=Library.Load();Check(p.TracksAsCards&&!p.HiResAsCards&&p.FavoritesAsCards&&p.GalleryGap==0&&p.GalleryLabels==0&&p.LibraryGalleryGap==1&&p.LibraryGalleryLabels==1,"JSON persists independent settings for five tabs");
   var normal=w.TrackCardTileSize;w.SetTrackCardScale(1.6);await Idle(w);Check(w.TrackCardTileSize>normal+40&&w.GalleryQuick.ContextMenu!=null,"manual track card scale increases and exposes menu");
   var large=w.TrackCardTileSize;w.Width=1100;await Idle(w);Check(Math.Abs(w.TrackCardTileSize-large)<1,"track card size remains fixed when resizing window");
   await Click(w.FavButton);w.SetTrackCardScale(.8);await Idle(w);Check(w.TrackCardTileSize<normal&&w.preferences.TrackCardScale==1.6&&w.preferences.FavoriteCardScale==.8,"favorite size is independent");
   await Click(w.HiResButton);await Click(w.GalleryQuick);w.SetTrackCardScale(1.2);await Idle(w);Check(w.preferences.HiResCardScale==1.2&&w.preferences.FavoriteCardScale==.8,"Hi-Res has independent size");
   await Click(w.AllButton);await Idle(w);Check(Math.Abs(w.TrackCardTileSize-large)<1,"returning to Tracks restores manually selected size");
   w.SavePreferences();var sizes=Library.Load();Check(sizes.TrackCardScale==1.6&&sizes.HiResCardScale==1.2&&sizes.FavoriteCardScale==.8,"manual scale persists separately");
   await Click(w.HiResButton);await Click(w.GalleryQuick);await Click(w.AllButton);
   w.RenderPreview(Path.Combine(directory,"tracks-cards.png"),1400,820);
   w.Width=940;await Idle(w);w.RenderPreview(Path.Combine(directory,"tracks-cards-compact.png"),940,790);
  }
  finally{w.Close();w.DisposePlayer();}
  var again=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(seed))),source=>new CollectionOutput(source)),_=>[new("fixture","Fixture")]){Width=1140,Height=790,Opacity=0,ShowInTaskbar=false,ShowActivated=false};again.timer.Stop();
  try{again.Show();again.tracks.AddRange(rows.Take(20));again.UpdateCounts();await Idle(again);again.AllButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle(again);Check(Cards(again),"new window reloads Tracks card preference");again.HiResButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle(again);Check(List(again),"new window reloads Hi-Res list preference");again.FavButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle(again);Check(Cards(again),"new window reloads Favorites card preference");Check(again.preferences.GalleryGap==0&&again.preferences.LibraryGalleryGap==1,"new window reloads both separate density settings");}
  finally{again.Close();again.DisposePlayer();}
  File.WriteAllLines(Path.Combine(directory,"track-presentation-227.txt"),checks);
 }
}
