using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyLibraryPresentationAsync(string directory)
 {
  if(Environment.GetEnvironmentVariable("DAIR_QA_ALBUM_DEFAULT_255")=="1"){await VerifyAlbumDefault255Async(directory);return;}
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  string root=Path.Combine(directory,"Music");Directory.CreateDirectory(root);var format=new WaveFormat(96000,24,2);byte[] pcm=new byte[format.AverageBytesPerSecond];
  byte[] Cover()
  {
   var visual=new DrawingVisual();using(var draw=visual.RenderOpen())draw.DrawRectangle(new LinearGradientBrush(Color.FromRgb(28,78,140),Color.FromRgb(109,47,73),35),null,new Rect(0,0,240,240));
   var bitmap=new RenderTargetBitmap(240,240,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var stream=new MemoryStream();png.Save(stream);return stream.ToArray();
  }
  var picture=Cover();var files=new List<string>();
  foreach(var (name,album,number) in new[]{("Single","One track",1),("First track","An album with two tracks",1),("Second track","An album with two tracks",2)})
  {
   string path=Path.Combine(root,name+".wav");using(var writer=new WaveFileWriter(path,format))writer.Write(pcm,0,pcm.Length);
   using(var file=TagLib.File.Create(path)){file.Tag.Title=name;file.Tag.Performers=["DAIRPro"];file.Tag.Album=album;file.Tag.Track=(uint)number;file.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(picture)){Type=TagLib.PictureType.FrontCover}];file.Save();}files.Add(path);
  }
  bool modes150=Environment.GetEnvironmentVariable("AURA_QA_ALBUM_MODES")=="150";if(modes150){for(int i=1;i<=21;i++){string f=Path.Combine(root,$"Many {i:D2}.wav");File.Copy(files[0],f);using(var t=TagLib.File.Create(f)){t.Tag.Title=$"Track {i:D2}";t.Tag.Track=(uint)i;t.Tag.Album="View fixture";t.Tag.Disc=(uint)(i<=11?1:2);t.Save();}files.Add(f);}}
  var hashes=files.Select(EmbeddedArtworkTests.Hash).ToArray();Library.Save(new Preferences{Mode="WASAPI Shared",Device="test",Volume=.3,Gapless=false,LibraryMusicFolder=root});CollectionOutput? output=null;
  var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),source=>output=new(source));var window=new MainWindow(player){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  T? Named<T>(DependencyObject parent,string name) where T:FrameworkElement
  {
   if(parent is T element && element.Name==name)return element;
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var found=Named<T>(VisualTreeHelper.GetChild(parent,i),name);if(found is not null)return found;}
   return null;
  }
  async Task Idle()=>await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Wait(Func<bool> predicate,string label){var clock=Stopwatch.StartNew();while(!predicate() && clock.ElapsedMilliseconds<10000)await Task.Delay(20);Check(predicate(),label);}
  void SaveVisual(FrameworkElement element,string name)
  {
   var dpi=VisualTreeHelper.GetDpi(element);var bitmap=new RenderTargetBitmap((int)Math.Round(element.ActualWidth*dpi.DpiScaleX),(int)Math.Round(element.ActualHeight*dpi.DpiScaleY),96*dpi.DpiScaleX,96*dpi.DpiScaleY,PixelFormats.Pbgra32);bitmap.Render(element);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(Path.Combine(directory,name));png.Save(stream);
  }
  try
  {
   window.Show();await Idle();if(modes150){
    await window.OpenLibraryFolderAsync(root,true);await Idle();var trial=window.albums.Single(a=>a.Tracks.Count==21);window.AlbumList.SelectedItem=trial;await trial.Artwork.EnsureThumbnailAsync();await window.ActivateSelectedAlbumAsync();await Idle();window.UpdateLayout();
    foreach(double winWidth in new[]{940d,1440d,1920d}){
     window.Width=winWidth;window.Height=570;window.UpdateLayout();await Idle();
     foreach(var (id,label) in AlbumModes){window.albumTrackViewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));var menu=window.albumTrackViewButton.ContextMenu!;Check(menu.IsOpen&&menu.Items.Count==5&&menu.Items.Cast<MenuItem>().Count(m=>m.IsChecked)==1,"five options and single check");window.ChooseAlbumModeForTest(id);await Task.Delay(150);window.UpdateLayout();await Idle();
      Check(window.AlbumTracks.Items.Count==21&&Library.Load().AlbumTrackLayout==id,"all items preserved and selection persisted: "+id);var v=SmoothScrolling.Viewer(window.AlbumTracks)!;v.ScrollToTop();await Idle();window.UpdateLayout();
      if(id is "groups" or "columns"){var items=Enumerable.Range(0,21).Select(index=>(ListBoxItem)window.AlbumTracks.ItemContainerGenerator.ContainerFromIndex(index)).ToList();var zero=items[0].TranslatePoint(new Point(),window.AlbumTracks);var two=items[1].TranslatePoint(new Point(),window.AlbumTracks);var half=items[11].TranslatePoint(new Point(),window.AlbumTracks);
       if(id=="columns"){Check(two.Y>zero.Y,"columns read downward");if(v.ViewportWidth>=580)Check(Math.Abs(half.Y-zero.Y)<1&&half.X>zero.X+50,"second column starts at track 12");}
       else Check(AlbumTextPanel.GetGroupLabel(items[0])=="Диск 1"&&AlbumTextPanel.GetGroupLabel(items[11])=="Диск 2","group headers are genuine disc numbers");
       window.AlbumTracks.SelectedIndex=20;window.AlbumTracks.ScrollIntoView(window.AlbumTracks.SelectedItem);await Idle();Check(window.AlbumTracks.SelectedIndex==20,"last track accessible");v.ScrollToTop();await Idle();
      }
      if(id=="art")Check(window.albumArtField.IsVisible==(window.albumVista.Source!=null&&((Grid)window.AlbumTracks.Parent).ActualWidth>=540),"art backdrop responsive to available area and art");
      if(id is "art" or "columns" or "groups")SaveVisual((Grid)window.AlbumTracks.Parent,$"mode-{id}-{winWidth}.png");
     }
    }
    window.SetAlbumMode("groups",true);window.AlbumTracks.SelectedIndex=1;var wanted=(Track)window.AlbumTracks.SelectedItem;window.AlbumTracks.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent});await Wait(()=>player.IsPlaying&&window.current==wanted,"Enter starts exact selected grouped fixture");var outStarts=output!.Starts;window.SetAlbumMode("columns",true);Check(player.IsPlaying&&output.Starts==outStarts&&window.AlbumTracks.SelectedItem==wanted,"layout switch preserves playback and selection");window.StopPlayback();
    File.WriteAllLines(Path.Combine(directory,"modes-150.txt"),checks);return;}
   if(Environment.GetEnvironmentVariable("DAIR_QA_ALBUM_224")=="1"){
    await window.OpenLibraryFolderAsync(root,true);await Idle();var album=window.albums.Single(a=>a.Tracks.Count==2);window.AlbumList.SelectedItem=album;await window.ActivateSelectedAlbumAsync();await Idle();window.SetAlbumMode("list",false);window.UpdateLayout();
    var selection=window.AlbumTracks.SelectedItem;var expected=new Track{Format="FLAC",Bits=24,SampleRate=192000};
    Check(expected.AlbumQuality=="FLAC · "+expected.Resolution && expected.AlbumQuality.Contains("192"),"format and high resolution use the actual track metadata");
    Check(new Track{Format="MP3"}.AlbumQuality=="MP3" && new Track().AlbumQuality=="—","unknown resolution does not fabricate metadata");
    foreach(double winWidth in new[]{760d,940d,1440d,1920d}){
     window.Width=winWidth;window.Height=790;window.UpdateLayout();await Idle();
     foreach(var barMode in new[]{ScrollBarVisibility.Visible,ScrollBarVisibility.Hidden}){
      ScrollViewer.SetVerticalScrollBarVisibility(window.AlbumTracks,barMode);window.UpdateLayout();await Task.Delay(150);await Idle();window.UpdateLayout();
      var host=(Grid)window.AlbumTracks.Parent;var row224=(ListBoxItem)window.AlbumTracks.ItemContainerGenerator.ContainerFromIndex(0);
      var time=Named<TextBlock>(row224,"AlbumRowTime")!;var quality=Named<TextBlock>(row224,"AlbumRowFormat")!;var track=(Track)row224.DataContext;
      double Left(FrameworkElement e)=>e.TranslatePoint(new Point(),host).X;double Right(FrameworkElement e)=>e.TranslatePoint(new Point(e.ActualWidth,0),host).X;
      Check(Math.Abs(window.AlbumTracks.ActualWidth-host.ActualWidth)<=2 && host.ActualWidth-Right(time)<35,$"list and duration use the right edge: {winWidth} {barMode} host={host.ActualWidth:F1} row224-end={Right(time):F1}");
      Check(!window.AlbumTimeLabel.IsVisible||Math.Abs(Right(time)-Right(window.AlbumTimeLabel))<2,$"time column and heading align: {winWidth} {barMode}");
      var timeInRoot=time.TranslatePoint(new Point(time.ActualWidth,0),window.RootSurface).X;var hostInRoot=host.TranslatePoint(new Point(host.ActualWidth,0),window.RootSurface).X;
      Check(timeInRoot<window.RootSurface.ActualWidth && hostInRoot<=window.RootSurface.ActualWidth+1,$"duration inside visible root surface and not clipped: {winWidth} {barMode} root={window.RootSurface.ActualWidth:F1} timeEnd={timeInRoot:F1} hostEnd={hostInRoot:F1}");
      Check(quality.IsVisible==(host.ActualWidth>=620) && (!window.AlbumTracksHeader.IsVisible||window.AlbumFormatLabel.IsVisible==quality.IsVisible),$"quality column adapts to actual available width: {winWidth} {barMode} host={host.ActualWidth:F1}");
      if(quality.IsVisible){Check(quality.Text==track.AlbumQuality && quality.ActualWidth>=150 && Right(quality)<Left(time),$"quality shows real metadata without covering time: {winWidth} {barMode}");Check(!window.AlbumFormatLabel.IsVisible||Math.Abs(Left(quality)-Left(window.AlbumFormatLabel))<2,$"format column and heading align: {winWidth} {barMode}");}
     }
     var view=(Grid)window.AlbumTracks.Parent;var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen())dc.DrawRectangle(new VisualBrush(view){Stretch=Stretch.Fill},null,new Rect(0,0,view.ActualWidth,view.ActualHeight));
     var dpi=VisualTreeHelper.GetDpi(view);var image=new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth*dpi.DpiScaleX),(int)Math.Ceiling(view.ActualHeight*dpi.DpiScaleY),96*dpi.DpiScaleX,96*dpi.DpiScaleY,PixelFormats.Pbgra32);image.Render(drawing);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var stream=File.Create(Path.Combine(directory,$"album-list-{winWidth}.png")))encoder.Save(stream);
    }
    Check(ReferenceEquals(selection,window.AlbumTracks.SelectedItem)&&!player.IsPlaying,"resizing keeps selected track and never starts sound");
    foreach(var id in new[]{"tiles","groups","columns","art","list"}){window.SetAlbumMode(id,false);await Idle();window.UpdateLayout();Check(window.AlbumTracks.Items.Count==2&&ReferenceEquals(selection,window.AlbumTracks.SelectedItem),$"other album mode retains original tracks and selection: {id}");}
    File.WriteAllLines(Path.Combine(directory,"album-layout-224.txt"),checks);return;
   }
   if(Environment.GetEnvironmentVariable("AURA_QA_ALBUM_ROWS")=="149"){
    await window.OpenLibraryFolderAsync(root,true);await Idle();var album=window.albums.Single(a=>a.Tracks.Count==2);window.AlbumList.SelectedItem=album;await window.ActivateSelectedAlbumAsync();await Idle();window.SetAlbumTrackView(false,false);window.UpdateLayout();
    var sampleRow=(ListBoxItem)window.AlbumTracks.ItemContainerGenerator.ContainerFromIndex(0);var track=(Track)sampleRow.DataContext;window.AlbumTracks.SelectedItem=track;window.AlbumTracks.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent});await Wait(()=>player.IsPlaying&&window.current==track,"Enter on album track starts actual decoded fixture via isolated output");
    await Idle();window.UpdateLayout();var number=Named<TrackActivity>(sampleRow,"AlbumRowNumber")!;var wave=Named<TrackActivity>(sampleRow,"AlbumRowWave")!;var overlay=Named<Grid>(sampleRow,"AlbumRowPlaying")!;
    Check(number.Number=="01"&&!number.Active&&wave.Active&&overlay.IsVisible&&wave.BarCount==9,"Number remains while cover hosts waveform");
    Check(Math.Abs(wave.TranslatePoint(new Point(wave.ActualWidth/2,wave.ActualHeight/2),overlay).X-overlay.ActualWidth/2)<1&&Math.Abs(wave.TranslatePoint(new Point(wave.ActualWidth/2,wave.ActualHeight/2),overlay).Y-overlay.ActualHeight/2)<1,"wave precisely centered");sampleRow.IsSelected=true;window.TrackHover_Enter(sampleRow,new MouseEventArgs(Mouse.PrimaryDevice,0));await Task.Delay(250);
    var face=(Border)sampleRow.Template.FindName("TrackSurface",sampleRow);Check(face.Background is SolidColorBrush{Color.A:0}&&face.BorderBrush is SolidColorBrush{Color.A:0}&&sampleRow.FocusVisualStyle!=null,"hover/selection transparent, distinct keyboard adorner");SaveVisual(sampleRow,"playing-sampleRow.png");
    window.preferences.InterfaceAnimations=false;window.AppearanceChanged();await Idle();Check(!wave.IsAnimating&&wave.BarCount==9,"reduced animation retains static waveform");
    window.Play_Click(window,new RoutedEventArgs());await Idle();Check(!player.IsPlaying&&overlay.IsVisible&&number.Number=="01","pause keeps cover activity and track number");window.StopPlayback();await Idle();Check(!overlay.IsVisible,"stop clears activity");File.WriteAllLines(Path.Combine(directory,"album-sampleRow-checks.txt"),checks);return;}
   window.RenderPreview(Path.Combine(directory,"normal-light-rim.png"),1140,790);
   Check(window.RootSurface.BorderThickness==new Thickness(1) && window.RootSurface.CornerRadius==new CornerRadius(6) && window.RootSurface.Clip is null && window.MainContents.Clip is RectangleGeometry,"normal window has one light rim and explicitly clipped rounded content");
   var chrome=WindowChrome.GetWindowChrome(window);Check(chrome.ResizeBorderThickness.Left>=4 && chrome.CornerRadius==new CornerRadius(12),"normal rounded chrome retains native resize handles");
   var handle=new WindowInteropHelper(window).Handle;
   if(DwmGetWindowAttribute(handle,34,out int border,sizeof(int))==0)Check(border==unchecked((int)0xFFFFFFFE),"Windows DWM is explicitly told to hide its perimeter border");
   if(DwmGetWindowAttribute(handle,33,out int rounding,sizeof(int))==0)Check(rounding==1,"DWM second rounding is disabled; WindowChrome owns the shape");
   window.VerifyFrameCorners(directory,checks);
   void CheckCorners()
   {
    var dpi=VisualTreeHelper.GetDpi(window.RootSurface);var bitmap=new RenderTargetBitmap((int)Math.Round(window.RootSurface.ActualWidth*dpi.DpiScaleX),(int)Math.Round(window.RootSurface.ActualHeight*dpi.DpiScaleY),96*dpi.DpiScaleX,96*dpi.DpiScaleY,PixelFormats.Pbgra32);bitmap.Render(window.RootSurface);var pixel=new byte[4];
    foreach(var point in new[]{new Int32Rect(0,0,1,1),new Int32Rect(bitmap.PixelWidth-1,0,1,1),new Int32Rect(0,bitmap.PixelHeight-1,1,1),new Int32Rect(bitmap.PixelWidth-1,bitmap.PixelHeight-1,1,1)}){bitmap.CopyPixels(point,pixel,4,0);Check(pixel[3]==255,"rendered main corner is fully opaque at "+point.X+","+point.Y);}
   }
   window.WindowState=WindowState.Maximized;await Idle();window.UpdateLayout();
   Check(window.RootSurface.BorderThickness==new Thickness(0) && window.RootSurface.CornerRadius==new CornerRadius(0) && window.RootSurface.Clip is null && window.MainContents.Clip is null && chrome.CornerRadius==new CornerRadius(0),"maximizing removes the light rim, rounding and rounded clip");
   if(DwmGetWindowAttribute(handle,33,out rounding,sizeof(int))==0)Check(rounding==1,"maximized native frame stays square");
   CheckCorners();SaveVisual(window.RootSurface,"maximized-no-rim.png");window.WindowState=WindowState.Normal;await Idle();
   Check(window.RootSurface.BorderThickness.Left==1 && window.RootSurface.Clip is null && window.MainContents.Clip is RectangleGeometry && chrome.CornerRadius.TopLeft==12,"restoring reapplies the rounded light frame");
   // Actual application tooltip style, including wrapped generated string content.
   var tip=new ToolTip{Content="Переход без остановки выхода для записей одного PCM-формата. Это подсказка к функции, а не отдельное окно настроек."};tip.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));tip.Arrange(new Rect(tip.DesiredSize));tip.UpdateLayout();
   Check(tip.Background is SolidColorBrush bg && bg.Color.R<64 && tip.Foreground is SolidColorBrush ink && ink.Color.R>=220,"application tooltips pair a dark background with readable light text");
   var tipText=FindVisual<TextBlock>(tip)!;Check(tip.ActualWidth<=344.1 && tipText.TextWrapping==TextWrapping.Wrap && tipText.ActualHeight>tip.FontSize*1.6,$"long tooltip wraps at a bounded width instead of making a white strip: width={tip.ActualWidth}, wrap={tipText.TextWrapping}, height={tipText.ActualHeight}");SaveVisual(tip,"tooltip.png");
   window.StatusText.Text="Файл 24/96 → выход 24/96\nWASAPI Shared · исходная частота сохранена\nГромкость 30% · EQ выключен";window.UpdateLayout();window.AudioPathButton.ApplyTemplate();
   Check(window.AudioPathButton.Template.FindName("RouteSurface",window.AudioPathButton) is Border surface && surface.BorderThickness.Left==0 && window.AudioPathButton.ToolTip is string hint && hint.Contains("аудиотракт"),"audio path stays clickable with an arrow and explanatory tooltip, without a permanent frame");
   window.AudioPathButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(window.audioPathWindow is not null && !player.HasOutput,"actual audio-path button opens its window without starting an output");window.audioPathWindow!.Close();
   double collectionTile=window.AlbumTileSize;await window.OpenLibraryFolderAsync(root,true);await Idle();window.watchDebounce.Stop();
   Check(window.current is null && !player.IsPlaying,"opening/selection/indexing never starts music automatically");
   Check(window.AlbumTileSize>collectionTile && window.AlbumCaptionFontSize==14 && window.AlbumArtistFontSize==12,"Library gallery uses larger covers and readable album captions");
   var single=window.albums.Single(a=>a.Tracks.Count==1);var multi=window.albums.Single(a=>a.Tracks.Count==2);window.AlbumList.SelectedItem=multi;await multi.Artwork.EnsureThumbnailAsync();await Idle();window.RootSurface.UpdateLayout();await window.ActivateSelectedAlbumAsync();await Idle();window.RootSurface.UpdateLayout();
   if(InterfaceMotion.Enabled(window.preferences)){Check(window.albumMotionLayer is not null,"opening album animates the selected cover into its header");await Task.Delay(400);Check(window.albumMotionLayer is null,"album cover transition releases its temporary layer");}
   Check(window.compactAlbumTracks && window.AlbumDetail.Visibility==Visibility.Visible && !player.IsPlaying,"activating a multiple-track album opens its list without starting sound");
   Check(window.AlbumBackButton.Visibility==Visibility.Collapsed && window.LibraryButton.ToolTip!.ToString()!.Contains("Вернуться"),"Library drilldown uses the Library tab instead of a separate Back button");
   Check(window.AlbumHeaderArtwork.ActualWidth==96 && window.AlbumTitle.FontSize==18 && window.AlbumArtist.FontSize==13,"Library album header artwork and metadata are enlarged");
   var selectedTrack=window.AlbumTracks.SelectedItem;window.albumTrackViewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.ChooseAlbumModeForTest(window.preferences.AlbumTrackTileView?"list":"tiles");await Idle();window.RootSurface.UpdateLayout();
   Check(window.preferences.AlbumTrackTileView && Library.Load().AlbumTrackTileView && window.AlbumTracksHeader.Visibility==Visibility.Collapsed && ReferenceEquals(window.AlbumTracks.SelectedItem,selectedTrack) && Equals(window.albumTrackViewButton.Tag,"list"),"tile button persists the chosen view and preserves the selected track");
   Check(FindVisual<AlbumVirtualPanel>(window.AlbumTracks) is not null && VirtualizingPanel.GetIsVirtualizing(window.AlbumTracks),"album track tiles use a virtualized grid");
   var tile=(ListBoxItem)window.AlbumTracks.ItemContainerGenerator.ContainerFromIndex(0);var tileImage=FindVisual<Image>(tile);Check(tileImage is not null && tileImage.ActualWidth==136 && tileImage.ActualHeight==136,"track tile displays square artwork");window.RenderPreview(Path.Combine(directory,"album-track-tiles.png"),1140,790);
   window.albumTrackViewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.ChooseAlbumModeForTest(window.preferences.AlbumTrackTileView?"list":"tiles");await Idle();window.RootSurface.UpdateLayout();Check(!window.preferences.AlbumTrackTileView && !Library.Load().AlbumTrackTileView && ReferenceEquals(window.AlbumTracks.SelectedItem,selectedTrack),"list button restores the original view and selected track");
   var row=(ListBoxItem)window.AlbumTracks.ItemContainerGenerator.ContainerFromIndex(0);var title=FindVisual<MarqueeText>(row)!;var artwork=FindVisual<Image>(row)!;
   Check(title.FontSize==14 && artwork.ActualWidth==44 && artwork.ActualHeight==44,"Library track rows enlarge both song text and cover thumbnails");
   Check(window.AlbumDetail.Background is SolidColorBrush detailFill && detailFill.Color.A==0 && window.AlbumDetail.BorderThickness==new Thickness(0),"album detail exposes the same surrounding backdrop without a dark card or perimeter box");
   var divider=(Border)row.Template.FindName("TrackDivider",row);
   Check(divider.ActualHeight==1 && Math.Abs(divider.ActualWidth-row.ActualWidth)<.1 && ReferenceEquals(divider.Background,window.TrackGrid.HorizontalGridLinesBrush),"album rows have full-width horizontal separators using the same live brush as Tracks");
   window.RenderPreview(Path.Combine(directory,"library-tracks.png"),1140,790);int generation=window.watchGeneration,reads=window.watchIndex!.Reads;
   window.SearchBox.Text="DAIRPro";window.ApplySearch();var selectedBeforeReturn=window.AlbumList.SelectedItem;window.LibraryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(window.librarySession && !window.compactAlbumTracks && window.AlbumList.Visibility==Visibility.Visible && window.AlbumDetail.Visibility==Visibility.Collapsed && window.watchGeneration==generation && window.watchIndex.Reads==reads,"Library tab returns to gallery without rescanning or rebuilding the watching session");
   Check(window.SearchBox.Text=="DAIRPro" && ReferenceEquals(window.AlbumList.SelectedItem,selectedBeforeReturn) && window.selectedAlbum?.Key==multi.Key,"returning preserves search and the selected album");window.SearchBox.Clear();single=window.albums.Single(a=>a.Tracks.Count==1);multi=window.albums.Single(a=>a.Tracks.Count==2);
   window.RenderPreview(Path.Combine(directory,"library-albums.png"),1140,790);window.AlbumList.SelectedItem=single;Check(!player.IsPlaying,"merely selecting a one-track album still does not start music");
   window.AlbumList.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent});await Wait(()=>player.IsPlaying && window.current?.Path==files[0],"Enter explicitly activates the one-track album and starts its song");
   Check(!window.compactAlbumTracks && window.queue.Count==1 && window.queue[0]==window.current,"single-track activation skips drilldown and queues exactly that album");
   await Idle();window.RootSurface.UpdateLayout();
   var playingCard=(ListBoxItem)window.AlbumList.ItemContainerGenerator.ContainerFromItem(single);var coverWave=Named<TrackActivity>(playingCard,"PlayingCoverWave")!;var coverOverlay=Named<Grid>(playingCard,"PlayingCoverOverlay")!;
   Check(single.IsPlaying && !multi.IsPlaying && coverOverlay.IsVisible && coverWave.Active && coverWave.BarCount==9 && coverWave.ActualWidth>=64 && coverWave.ActualHeight>=48,"only the playing album cover shows the large nine-bar wave");
   Check(Named<Border>(playingCard,"PlayingCoverShade")!.Background is SolidColorBrush shade && shade.Color.A==153 && !coverOverlay.IsHitTestVisible,"playing cover is dimmed by 60 percent without intercepting album activation");
   int coverGeneration=coverWave.AnimationGeneration;for(int i=0;i<12;i++)window.SetPlayIcon();Check(coverWave.AnimationGeneration==coverGeneration,"repeated transport updates leave the cover animation phase intact");
   window.RenderPreview(Path.Combine(directory,"library-playing-cover.png"),1140,790);
   window.Play_Click(window,new());await Idle();Check(!single.IsPlaying && single.IsPausedTile && coverOverlay.IsVisible && !coverWave.IsAnimating && coverWave.LiveClockCount==0 && coverWave.BarCount==9,"pause keeps exact current album cover dimmed and releases all cover-wave clocks");
   window.Play_Click(window,new());await Idle();Check(single.IsPlaying && coverOverlay.IsVisible && coverWave.BarCount==9,"resume restores the dimmed cover and its animation");
   await window.StartTrackAsync(multi.Tracks[0],false);await Idle();Check(!single.IsPlaying && multi.IsPlaying && !coverOverlay.IsVisible,"changing album clears the old cover and marks the new one");
   await window.StartTrackAsync(single.Tracks[0],false);await Idle();
   window.SearchBox.Text="One track";window.ApplySearch();await Idle();Check(window.albums.Count==1 && window.albums[0].IsPlaying,"gallery rebuild and filtering preserve the currently playing album by track identity");
   window.SearchBox.Clear();await Idle();single=window.albums.Single(a=>a.Tracks.Count==1);multi=window.albums.Single(a=>a.Tracks.Count==2);
   output!.Source.Read(new byte[12000],0,12000);int starts=output.Starts,stops=output.Stops;double position=player.Position;
   window.AlbumList.SelectedItem=multi;await window.ActivateSelectedAlbumAsync();var queueBefore=window.queue.ToArray();window.albumTrackViewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.ChooseAlbumModeForTest(window.preferences.AlbumTrackTileView?"list":"tiles");await Idle();window.albumTrackViewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.ChooseAlbumModeForTest(window.preferences.AlbumTrackTileView?"list":"tiles");await Idle();Check(player.IsPlaying && output.Starts==starts && output.Stops==stops && player.Position==position && window.queue.SequenceEqual(queueBefore),"switching track views preserves active output, position and queue");window.LibraryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(player.IsPlaying && output.Starts==starts && output.Stops==stops && player.Position==position && window.current?.Path==files[0],"album browsing and Library return preserve current playback and its position");
   window.AlbumList.SelectedItem=single;((MenuItem)window.AlbumList.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Check(window.compactAlbumTracks && window.AlbumTracks.Items.Count==1 && output.Starts==starts,"context menu retains explicit access to a one-track album's metadata and versions");
   await Idle();window.RootSurface.UpdateLayout();var playingAlbumRow=(ListBoxItem)window.AlbumTracks.ItemContainerGenerator.ContainerFromIndex(0);var albumWave=FindVisual<TrackActivity>(playingAlbumRow)!;
   Check(albumWave.Active && albumWave.BarCount==9 && (!SystemParameters.ClientAreaAnimation || albumWave.IsAnimating),"Library detail uses the animated wave in place of the playing track number");
   Check(playingAlbumRow.Template.FindName("TrackSurface",playingAlbumRow) is Border trackSurface && trackSurface.BorderBrush is SolidColorBrush markerBrush && markerBrush.Color.A==0,"Library playing row has no vertical marker stripe");
   playingAlbumRow.IsSelected=true;window.RootSurface.UpdateLayout();
   Check(playingAlbumRow.Template.FindName("TrackSurface",playingAlbumRow) is Border playingSurface && playingSurface.Background is SolidColorBrush band && band.Color.A==0,"selected playing Library row is transparent; the mini-wave is its only playing indicator");
   window.RenderPreview(Path.Combine(directory,"library-playing-wave.png"),1140,790);
   window.LibraryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(!albumWave.IsAnimating && albumWave.BarCount==0,"leaving Library details releases the hidden wave clocks");
   window.AlbumList.SelectedItem=single;window.OpenAlbumTracks();await Idle();
   foreach(var (width,height) in new[]{(700,540),(760,650),(1140,790),(1600,900)})
   {
    window.RenderPreview(Path.Combine(directory,$"library-detail-{width}.png"),width,height);await Idle();window.RootSurface.UpdateLayout();
    window.VerifyInspectorSeparator(checks);
    Check(window.AlbumTracks.ActualHeight>24 && window.AlbumTracks.ActualWidth>200,"enlarged Library rows retain a usable viewport at "+width);
    var visibleRow=(ListBoxItem)window.AlbumTracks.ItemContainerGenerator.ContainerFromIndex(0);Check(visibleRow.ActualHeight<=window.AlbumTracks.ActualHeight+1,"at least one enlarged Library row fits fully at "+width);
    Check(window.AlbumBackButton.Visibility==Visibility.Collapsed,"Library back control stays absent at "+width);
    var point=window.AudioPathButton.TranslatePoint(new Point(),window.RootSurface);Check(point.X>=0 && point.Y>=0 && point.X+window.AudioPathButton.ActualWidth<=window.RootSurface.ActualWidth+1 && point.Y+window.AudioPathButton.ActualHeight<=window.RootSurface.ActualHeight+1,"audio-path action fits the player at "+width);
   }
   window.RenderPreview(Path.Combine(directory,"inspector-full-width-divider.png"),1140,790);await Idle();window.VerifyInspectorSeparator(checks);
   window.InspectorScroll.ScrollToVerticalOffset(30);await Idle();window.RootSurface.UpdateLayout();window.VerifyInspectorSeparator(checks);
   window.InspectorScroll.ScrollToTop();await Idle();window.RootSurface.UpdateLayout();window.VerifyInspectorSeparator(checks);
   var oldItems=window.AlbumTracks.ItemsSource;var many=Enumerable.Range(0,500).Select(i=>new Track{Path=files[0],Title="Track "+i,Artist="DAIRPro"}).ToArray();window.AlbumTracks.ItemsSource=many;window.AlbumTracks.SelectedItem=many[250];window.SetAlbumTrackView(true,true);await Idle();window.AlbumTracks.ScrollIntoView(many[250]);await Idle();window.RootSurface.UpdateLayout();
   var tilePanel=FindVisual<AlbumVirtualPanel>(window.AlbumTracks);Check(tilePanel is not null && tilePanel.RealizedCount<100 && ReferenceEquals(window.AlbumTracks.SelectedItem,many[250]),"large album tiles virtualize their items and retain the selected track");
   var visibleAnchor=window.FirstVisibleAlbumTrack();window.SetAlbumTrackView(false,true);await Idle();window.RootSurface.UpdateLayout();Check(ReferenceEquals(window.AlbumTracks.SelectedItem,many[250]) && visibleAnchor is not null && window.AlbumTracks.ItemContainerGenerator.ContainerFromItem(visibleAnchor) is ListBoxItem,"switching a long album keeps the selected track and visible neighbourhood");window.AlbumTracks.ItemsSource=oldItems;
   window.All_Click(window,new());Check(!window.librarySession && window.AlbumTrackCoverSize==44 && window.AlbumTrackFontSize==14,"ordinary Albums retain the enlarged track text and artwork");
   window.StopPlayback();Check(window.playingAlbum is null && window.albums.All(card=>!card.IsPlaying),"Stop clears every playing-cover state");
   for(int i=0;i<files.Count;i++)Check(EmbeddedArtworkTests.Hash(files[i])==hashes[i],"presentation/navigation never rewrite music · "+i);
   File.WriteAllText(Path.Combine(directory,"library-presentation.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Actual WPF tooltips/route action, normal rounded light frame/maximized opaque square corners and native DWM attributes, enlarged library/gallery/details, explicit single-track activation, no-I/O Library return, compact layout and in-memory playback continuity."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{window.Close();}
 }
}
