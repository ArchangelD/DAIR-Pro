using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyGalleryDensityIcon224Async(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  Library.Save(new Preferences{Theme="graphite",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var w=new MainWindow(){Width=1140,Height=790,Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();}
  try{
   w.Show();await Idle();w.SetAlbumView(true,false);await Idle();w.preferences.GalleryLabels=w.preferences.GalleryGap=0;w.LayoutAlbums(w.albumWidth);await Idle();
   var button=w.GalleryQuick;var canvas=button.Content as Canvas??throw new Exception("Gallery button has no vector canvas");var icon=canvas.Children.OfType<System.Windows.Shapes.Path>().Single();
   Check(canvas.ActualWidth==24&&canvas.ActualHeight==24&&button.ActualWidth==30&&!canvas.IsHitTestVisible&&button.IsHitTestVisible,"24 DIP vector inside unchanged 30 DIP click target");
   Check(ReferenceEquals(button.Style,w.FindResource("IconButton"))&&button.Template.Triggers.OfType<Trigger>().Any(t=>t.Property==IsMouseOverProperty),"same IconButton template and hover trigger");
   Check(icon.Stroke is SolidColorBrush c&&button.Foreground is SolidColorBrush b&&c.Color==b.Color&&icon.StrokeThickness==1.25&&icon.StrokeLineJoin==PenLineJoin.Round&&icon.StrokeStartLineCap==PenLineCap.Round&&icon.StrokeEndLineCap==PenLineCap.Round,"current theme stroke with rounded corners and caps");
   var figures=PathGeometry.CreateFromGeometry(icon.Data).Figures;Check(figures.Count==4&&figures.Select(f=>f.IsClosed).SequenceEqual(new[]{true,false,false,true}),"four figures: only upper left and lower right close");
   var flat=icon.Data.GetFlattenedPathGeometry();Point End(PathFigure f)=>(f.Segments.Last() as PolyLineSegment)?.Points.Last()??((LineSegment)f.Segments.Last()).Point;
   Check(flat.Figures[1].StartPoint==new Point(13.5,7.5)&&End(flat.Figures[1])==new Point(16.5,10.5),"upper-right gap opens at lower-left corner");
   Check(flat.Figures[2].StartPoint==new Point(7.5,13.5)&&End(flat.Figures[2])==new Point(10.5,16.5),"lower-left gap opens at upper-right corner");
   foreach(var (f,i) in figures.Select((f,i)=>(f,i))){var g=new PathGeometry(new[]{f.Clone()});var bounds=g.Bounds;double left=i%2==0?1.5:13.5,top=i<2?1.5:13.5;Check(Math.Abs(bounds.Left-left)<.01&&Math.Abs(bounds.Top-top)<.01&&Math.Abs(bounds.Width-9)<.01&&Math.Abs(bounds.Height-9)<.01,"square and uniform spacing: "+i);}
   double initialSlot=w.AlbumTileSize+w.GallerySlot;
   foreach(int mode in new[]{1,2,0}){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(w.preferences.GalleryLabels==mode&&w.preferences.GalleryGap==mode&&button.ContextMenu is null&&Math.Abs(initialSlot-w.AlbumTileSize-w.GallerySlot)<=1&&ReferenceEquals(canvas,button.Content),"click cycles density and labels unchanged: "+mode);}
   Check(button.TranslatePoint(new Point(),w).X<w.SearchBox.TranslatePoint(new Point(),w).X&&!string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(button)),"button stays before search with accessible current tooltip");
   var alternate=new SolidColorBrush(Color.FromRgb(170,200,230));button.Foreground=alternate;await Idle();Check(ReferenceEquals(icon.Stroke,alternate),"vector follows current button foreground");button.ClearValue(Control.ForegroundProperty);await Idle();
   foreach(double scale in new[]{1d,1.5d}){var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen())dc.DrawRectangle(new VisualBrush(canvas),null,new Rect(0,0,24,24));var bmp=new RenderTargetBitmap((int)(24*scale),(int)(24*scale),96*scale,96*scale,PixelFormats.Pbgra32);bmp.Render(drawing);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(Path.Combine(directory,$"gallery-density-{scale*100:0}.png"));png.Save(fs);}
   File.WriteAllLines(Path.Combine(directory,"gallery-density-icon-224.txt"),checks);
  }finally{w.Close();w.DisposePlayer();}
 }
 internal static async Task VerifyExplorerIcon224Async(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  var root=Path.Combine(directory,"BrowserFixture");Directory.CreateDirectory(root);File.WriteAllText(Path.Combine(root,"fixture.txt"),"test only");
  Library.Save(new Preferences{Theme="graphite",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false,LibraryMusicFolder=root});
  var w=new MainWindow(){Width=1140,Height=790,Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();}
  try{
   w.Show();await Idle();var button=w.ExplorerButton;var canvas=button.Content as Canvas??throw new Exception("Explorer button has no vector canvas");var icon=canvas.Children.OfType<System.Windows.Shapes.Path>().Single();
   Check(canvas.ActualWidth==24&&canvas.ActualHeight==24&&button.ActualWidth==34&&!canvas.IsHitTestVisible&&button.IsHitTestVisible,"24 DIP vector inside unchanged 34 DIP click target");
   Check(ReferenceEquals(button.Style,w.FindResource("IconButton"))&&button.Template.Triggers.OfType<Trigger>().Any(t=>t.Property==IsMouseOverProperty),"same IconButton template and hover trigger");
   Check(icon.Stroke is SolidColorBrush c&&button.Foreground is SolidColorBrush b&&c.Color==b.Color&&icon.StrokeThickness==1.25&&icon.StrokeLineJoin==PenLineJoin.Round&&icon.StrokeStartLineCap==PenLineCap.Round&&icon.StrokeEndLineCap==PenLineCap.Round&&icon.Fill is null,"matching theme stroke and rounded caps without fill");
   var gallery=((Canvas)w.GalleryQuick.Content).Children.OfType<System.Windows.Shapes.Path>().Single();Check(gallery.StrokeThickness==icon.StrokeThickness&&gallery.StrokeLineJoin==icon.StrokeLineJoin&&gallery.StrokeEndLineCap==icon.StrokeEndLineCap,"folder uses same vector design language as density button");
   var figures=PathGeometry.CreateFromGeometry(icon.Data).Figures;Check(figures.Count==1&&!figures[0].IsClosed,"single continuous open contour; no internal details");
   var bounds=icon.Data.Bounds;Check(Math.Abs(bounds.Left-1.5)<.01&&Math.Abs(bounds.Right-22.5)<.01&&Math.Abs(bounds.Top-3)<.01&&Math.Abs(bounds.Bottom-20.5)<.01,"outline fits the 24 DIP canvas with uniform horizontal margins");
   var flat=icon.Data.GetFlattenedPathGeometry();var f=flat.Figures.Single();Point end=(f.Segments.Last() as PolyLineSegment)?.Points.Last()??((LineSegment)f.Segments.Last()).Point;
   Check((f.StartPoint-new Point(17.25,20.5)).Length<.001&&(end-new Point(20.05,20.5)).Length<.001,"only opening is near lower-right corner");
   var pen=new Pen(Brushes.White,icon.StrokeThickness){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
   Check(icon.Data.StrokeContains(pen,new Point(5,3))&&icon.Data.StrokeContains(pen,new Point(16,5.7))&&!icon.Data.StrokeContains(pen,new Point(16,3)),"left tab rises above the main horizontal top edge");
   Check(icon.Data.StrokeContains(pen,new Point(15,20.5))&&!icon.Data.StrokeContains(pen,new Point(18.65,20.5))&&icon.Data.StrokeContains(pen,new Point(20.3,20.5)),"lower edge has the intended small opening and resumed curved right edge");
   Check(w.SearchBox.TranslatePoint(new Point(),w).X<button.TranslatePoint(new Point(),w).X&&button.TranslatePoint(new Point(),w).X<w.AddButton.TranslatePoint(new Point(),w).X&&!string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(button))&&button.ToolTip is string,"toolbar placement and accessible file-browser description retained");
   var alternate=new SolidColorBrush(Color.FromRgb(170,200,230));button.Foreground=alternate;await Idle();Check(ReferenceEquals(icon.Stroke,alternate),"vector follows current button foreground");button.ClearValue(Control.ForegroundProperty);await Idle();
   foreach(double scale in new[]{1d,1.5d}){var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen())dc.DrawRectangle(new VisualBrush(canvas),null,new Rect(0,0,24,24));var bmp=new RenderTargetBitmap((int)(24*scale),(int)(24*scale),96*scale,96*scale,PixelFormats.Pbgra32);bmp.Render(drawing);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(Path.Combine(directory,$"explorer-folder-{scale*100:0}.png"));png.Save(fs);}
   // A registered preview handler verifies that this exact toolbar element opens the normal browser on our synthetic folder;
   // hide its fixture window as soon as it is loaded, never open any music.
   EventManager.RegisterClassHandler(typeof(FileBrowserWindow),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,e)=>{if(sender is FileBrowserWindow browser){browser.Opacity=0;browser.ShowInTaskbar=false;}}),true);
   w.fileBrowserLastFolder=root;button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(w.fileBrowsers.Count==1,"same button still opens the existing independent file browser");
   var testBrowser=w.fileBrowsers.Single();await testBrowser.NavigationReady;Check(testBrowser.CurrentFolder==root&&testBrowser.CurrentEntries.Count==1&&testBrowser.CurrentEntries[0].Name=="fixture.txt"&&!w.audio.IsPlaying,"browser opens only synthetic folder and no playback");testBrowser.Close();await Idle();Check(w.fileBrowsers.Count==0,"closing test browser leaves main window operational");
   File.WriteAllLines(Path.Combine(directory,"explorer-icon-224.txt"),checks);
  }finally{w.Close();w.DisposePlayer();}
 }
 internal static async Task VerifyFooterSignal226Async(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  Library.Save(new Preferences{Theme="graphite",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var w=new MainWindow(){Width=1140,Height=790,Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();w.Show();
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  Rect Bounds(FrameworkElement el,FrameworkElement relative)=>new(el.TranslatePoint(new Point(),relative),el.RenderSize);
  double Center(FrameworkElement el)=>el.TranslatePoint(new Point(0,el.ActualHeight/2),w.FooterSurface).Y;
  bool Hit(FrameworkElement el,Point point){var pt=el.TranslatePoint(point,w.RootSurface);for(var hit=w.RootSurface.InputHitTest(pt) as DependencyObject;hit is not null;hit=hit is Visual or System.Windows.Media.Media3D.Visual3D?VisualTreeHelper.GetParent(hit):hit is FrameworkContentElement content?content.Parent:LogicalTreeHelper.GetParent(hit))if(ReferenceEquals(hit,el))return true;return false;}
  void Capture(string name,double scale){var footer=w.FooterSurface;var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen())dc.DrawRectangle(new VisualBrush(footer),null,new Rect(0,0,footer.ActualWidth,footer.ActualHeight));var bmp=new RenderTargetBitmap((int)Math.Ceiling(footer.ActualWidth*scale),(int)Math.Ceiling(footer.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);bmp.Render(drawing);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(Path.Combine(directory,name+".png"));png.Save(fs);}
  try{
   w.StatusText.Text="Файл 16/44,1 → выход 32/44,1\nWASAPI Exclusive · Исходная частота сохранена\nГромкость 72% · EQ выключен";w.SeekBar.Maximum=180;w.SeekBar.Value=20;w.PositionText.Text="0:20";w.DurationText.Text="3:00";
   foreach(double width in new[]{850d,940d,1000d,1140d,1440d,1920d,2560d,940d,1440d}){
    w.Width=width;w.Height=width>1600?900:790;await Idle();
    foreach(bool lyrics in new[]{false,true}){
     w.FooterLyricButton.Visibility=lyrics?Visibility.Visible:Visibility.Collapsed;await Idle();
     double seek=Center(w.SeekBar),text=Center(w.StatusText),heart=Center(w.FavoriteHeart),arrow=Center(w.AudioPathArrow);
     double footerHeight=w.FooterSurface.ActualHeight;var textBounds=Bounds(w.StatusText,w.FooterSurface);var pathBounds=Bounds(w.AudioPathButton,w.FooterSurface);var favoriteBounds=Bounds(w.FavoriteButton,w.FooterSurface);
     string state=$"{width} lyric={lyrics}: footer={footerHeight:F1}; seek={seek:F1}; text={text:F1}; heart={heart:F1}; arrow={arrow:F1}; signalTop={pathBounds.Top:F1}; signalBottom={pathBounds.Bottom:F1}; move={w.FooterSignalShift.Y:F1}";
     Check(pathBounds.Top>=-.5&&pathBounds.Bottom<=footerHeight+.5&&favoriteBounds.Top>=-.5&&favoriteBounds.Bottom<=footerHeight+.5&&textBounds.Height>20,"buttons and multiline text stay in footer: "+state);
     Check(Math.Abs(arrow-text)<1.5,"arrow centered on info lines: "+state);
     Check(Hit(w.FavoriteButton,new Point(w.FavoriteButton.ActualWidth/2,w.FavoriteButton.ActualHeight/2))&&Hit(w.AudioPathButton,new Point(w.AudioPathButton.ActualWidth/2,w.AudioPathButton.ActualHeight/2))&&Hit(w.SeekBar,new Point(w.SeekBar.ActualWidth/2,w.SeekBar.ActualHeight-1)),"all three click targets remain usable: "+state);
     var a=Bounds(w.AudioPathButton,w.FooterSurface);a.Intersect(Bounds(w.SeekBar,w.FooterSurface));var b=Bounds(w.FavoriteButton,w.FooterSurface);b.Intersect(Bounds(w.SeekBar,w.FooterSurface));Check((a.IsEmpty||a.Width<1||a.Height<1)&&(b.IsEmpty||b.Width<1||b.Height<1),"no overlap with seek: "+state);
     if(width>=1000){Check(Math.Abs(heart-seek)<1.5,"favorite centered on seek: "+state);Check(Math.Abs(text-seek)<1.5||pathBounds.Bottom>=footerHeight-3.5,"signal centers on seek unless clamped to footer: "+state);}
     else Check(w.FooterSignalShift.Y==0&&w.FooterFavoriteShift.Y==0,"compact layout safely retains separate rows: "+state);
     if(!lyrics&&(width==940||width==1440||width==1920)){Capture($"footer-{width:0}-100",1);Capture($"footer-{width:0}-150",1.5);}
    }
   }
   w.Width=1000;w.FooterLyricButton.Visibility=Visibility.Visible;w.StatusText.Text="Файл 24/192 → выход 32/192 · 8 каналов\nWASAPI Exclusive · Очень длинное название режима вывода\nГромкость 72,34% · EQ включён · Стерео 120% · FIR";await Idle();
   Check(Bounds(w.AudioPathButton,w.FooterSurface).Bottom<=w.FooterSurface.ActualHeight+.5&&Math.Abs(Center(w.FavoriteHeart)-Center(w.SeekBar))<1.5&&Hit(w.AudioPathButton,new Point(w.AudioPathButton.ActualWidth/2,w.AudioPathButton.ActualHeight/2)),"very long metadata stays accessible at threshold");Capture("footer-1000-long-100",1);
   Check(w.SeekBar.Value==20&&w.PositionText.Text=="0:20"&&w.DurationText.Text=="3:00"&&!w.audio.IsPlaying,"geometry does not seek, change time or start audio");
   File.WriteAllLines(Path.Combine(directory,"footer-signal-226.txt"),checks);
  }finally{w.Close();w.DisposePlayer();}
 }
 internal static async Task VerifyPlaybackFlowAsync(string directory)
 {
  if(Environment.GetEnvironmentVariable("DAIR_QA_GALLERY_ICON")=="1"){await VerifyGalleryDensityIcon224Async(directory);return;}
  if(Environment.GetEnvironmentVariable("DAIR_QA_EXPLORER_ICON")=="1"){await VerifyExplorerIcon224Async(directory);return;}
  if(Environment.GetEnvironmentVariable("DAIR_QA_FOOTER_SIGNAL")=="1"){await VerifyFooterSignal226Async(directory);return;}
  if(Environment.GetEnvironmentVariable("DAIR_QA_TRACK_PRESENTATION")=="1"){await VerifyTrackPresentation227Async(directory);return;}
  var checks=new List<string>();void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);}
  string root=Path.Combine(directory,"Music");Directory.CreateDirectory(root);string seed=Path.Combine(root,"seed.wav");
  using(var writer=new WaveFileWriter(seed,new WaveFormat(44100,16,2)))writer.Write(new byte[44100*4],0,44100*4);
  var rows=new List<Track>();for(int i=0;i<120;i++){string path=Path.Combine(root,$"track-{i:000}.wav");File.Copy(seed,path);rows.Add(new Track{Path=path,Title=$"Track {i:000}",Artist="Flow fixture",Album=i<80?"Long album":$"Album {i:000}",TrackNumber=i<80?i+1:1,DurationSeconds=1,SampleRate=44100,Bits=16,Channels=2,Format="WAV"});}
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="test",Volume=.2,Gapless=false,LibraryMusicFolder=root});int slow=0,unavailable=0,probes=0,workerThread=0;
  List<OutputDevice> Devices(string mode)
  {
   if(Volatile.Read(ref slow)==1){Interlocked.Increment(ref probes);workerThread=Environment.CurrentManagedThreadId;Thread.Sleep(1100);}
   return Volatile.Read(ref unavailable)==1?[]:[new("test","Test output"),new("second","Other output")];
  }
  CollectionOutput? output=null;var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),source=>output=new(source));
  var window=new MainWindow(player,Devices){Opacity=0,ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.RootSurface.UpdateLayout();}
  bool Visible(FrameworkElement? item,FrameworkElement viewport)
  {
   if(item is null || !item.IsVisible)return false;var rect=item.TransformToAncestor(viewport).TransformBounds(new Rect(item.RenderSize));
   return rect.Top>=-.5 && rect.Bottom<=viewport.ActualHeight+.5;
  }
  try
  {
   window.Show();window.tracks.AddRange(rows);window.UpdateCounts();window.RenderPreview(Path.Combine(directory,"before-follow.png"),1140,790);await Idle();
   await window.StartTrackAsync(rows[119],true);await Idle();var tableViewport=FindVisual<ScrollViewer>(window.TrackGrid)!;
   var row=(DataGridRow)window.TrackGrid.ItemContainerGenerator.ContainerFromItem(rows[119]);
   Check(Visible(row,tableViewport) && ReferenceEquals(window.TrackGrid.SelectedItem,rows[119]),"starting a distant track reveals its complete row in Tracks");
   var wave=FindVisual<TrackActivity>(row)!;int uiThread=Environment.CurrentManagedThreadId;Volatile.Write(ref slow,1);var launch=Stopwatch.StartNew();window.BeginDeviceConnectionCheck();launch.Stop();
   var probe=window.deviceConnectionCheck!;Check(launch.ElapsedMilliseconds<250 && !probe.IsCompleted,"slow device enumeration starts without blocking the dispatcher");
   for(int i=0;i<8;i++)window.BeginDeviceConnectionCheck();
   var clock=Stopwatch.StartNew();long previous=0,maxGap=0;int frames=0;double[] last=wave.WavePositions;bool moved=false;
   while(clock.ElapsedMilliseconds<1350)
   {
    await Task.Delay(35);long now=clock.ElapsedMilliseconds;maxGap=Math.Max(maxGap,now-previous);previous=now;frames++;
    var next=wave.WavePositions;if(next.Length==9 && last.Length==9 && next.Zip(last,(a,b)=>Math.Abs(a-b)).Max()>.003)moved=true;last=next;
   }
   await probe;Check(workerThread!=uiThread && probes==1,"one device probe runs on a worker; repeated ticks never overlap it");
   Check(maxGap<400 && frames>=10 && (!SystemParameters.ClientAreaAnimation || moved),$"dispatcher and wave keep advancing through a 1100 ms driver response · maximum gap {maxGap} ms, frames {frames}");
   Check(player.IsPlaying && !window.deviceBlocked,"successful background device probe preserves playback");
   Volatile.Write(ref unavailable,1);window.BeginDeviceConnectionCheck();probe=window.deviceConnectionCheck!;window.preferences.Device="second";await probe;
   Check(!window.deviceBlocked && player.IsPlaying,"an unavailable result for an old profile cannot pause the newly selected profile");
   window.preferences.Device="test";Volatile.Write(ref slow,0);Volatile.Write(ref unavailable,0);
   var starts=output!.Starts;var stops=output.Stops;double position=player.Position;var initialOutput=output;
   window.Albums_Click(window,new());await Idle();var card=window.albumByTrack[rows[119].Identity];var galleryViewport=FindVisual<ScrollViewer>(window.AlbumList)!;
   Check(ReferenceEquals(window.AlbumList.SelectedItem,card) && Visible(window.AlbumList.ItemContainerGenerator.ContainerFromItem(card) as FrameworkElement,galleryViewport),"Albums opens with the currently playing cover fully in view");
   var coverWave=FindVisual<TrackActivity>((FrameworkElement)window.AlbumList.ItemContainerGenerator.ContainerFromItem(card))!;int coverGeneration=coverWave.AnimationGeneration;
   Volatile.Write(ref slow,1);clock.Restart();long coverLastMotion=0,coverMaxHold=0;last=coverWave.WavePositions;
   while(clock.ElapsedMilliseconds<2700)
   {
    window.BeginDeviceConnectionCheck();await Task.Delay(40);long now=clock.ElapsedMilliseconds;var next=coverWave.WavePositions;
    Check(next.Length==9,"playing cover retains its nine bars during the device probe");
    if(next.Zip(last,(a,b)=>Math.Abs(a-b)).Max()>.003){coverMaxHold=Math.Max(coverMaxHold,now-coverLastMotion);coverLastMotion=now;}last=next;
   }
   coverMaxHold=Math.Max(coverMaxHold,clock.ElapsedMilliseconds-coverLastMotion);await window.deviceConnectionCheck!;Volatile.Write(ref slow,0);
   Check(coverWave.AnimationGeneration==coverGeneration && (!SystemParameters.ClientAreaAnimation || coverMaxHold<220),$"large cover wave advances across multiple cycles and slow driver probes without a phase reset · maximum hold {coverMaxHold} ms");
   var panel=FindVisual<AlbumVirtualPanel>(window.AlbumList)!;panel.SetVerticalOffset(0);await Idle();double manual=panel.VerticalOffset;
   for(int i=0;i<12;i++)window.SetPlayIcon();await Idle();Check(panel.VerticalOffset==manual,"normal transport updates leave manual browsing alone");
   var galleryTransform=window.AlbumSurface.RenderTransform;int galleryMotion=window.albumMotionGeneration;
   for(int i=0;i<5;i++)window.AlbumsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   await Idle();
   Check(panel.VerticalOffset==manual && ReferenceEquals(galleryTransform,window.AlbumSurface.RenderTransform) && window.albumMotionGeneration==galleryMotion,"clicking Albums repeatedly preserves the scroll position and does not restart motion");
   window.ShowLibrarySnapshot(root,rows,true);await Idle();card=window.albumByTrack[rows[119].Identity];
   Check(window.librarySession && ReferenceEquals(window.AlbumList.SelectedItem,card) && Visible(window.AlbumList.ItemContainerGenerator.ContainerFromItem(card) as FrameworkElement,galleryViewport),"opening Library reveals the playing album when its track belongs to that root");
   var libraryTransform=window.AlbumSurface.RenderTransform;galleryMotion=window.albumMotionGeneration;
   for(int i=0;i<5;i++)window.LibraryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   await Idle();
   Check(ReferenceEquals(window.AlbumList.SelectedItem,card) && ReferenceEquals(libraryTransform,window.AlbumSurface.RenderTransform) && window.albumMotionGeneration==galleryMotion,"clicking Library repeatedly preserves the selected card without restarting motion");
   Check(ReferenceEquals(initialOutput,output) && output!.Starts==starts && output.Stops==stops,"gallery/library switching does not reopen the output");
   await window.StartTrackAsync(rows[75],false);await Idle();starts=output!.Starts;stops=output.Stops;position=player.Position;var followOutput=output;card=window.albumByTrack[rows[75].Identity];window.AlbumList.SelectedItem=card;window.OpenAlbumTracks();await Idle();
   var detailViewport=FindVisual<ScrollViewer>(window.AlbumTracks)!;
   Check(ReferenceEquals(window.AlbumTracks.SelectedItem,rows[75]) && Visible(window.AlbumTracks.ItemContainerGenerator.ContainerFromItem(rows[75]) as FrameworkElement,detailViewport),"opening the playing album reveals track 76 in its long track list");
   window.LibraryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(!window.compactAlbumTracks && ReferenceEquals(window.AlbumList.SelectedItem,card),"Library return selects and reveals the playing album");
   window.All_Click(window,new());await Idle();Check(Visible(window.TrackGrid.ItemContainerGenerator.ContainerFromItem(rows[75]) as FrameworkElement,tableViewport),"returning to Tracks reveals the playing row again");
   Check(ReferenceEquals(output,followOutput) && output.Starts==starts && output.Stops==stops && player.Position==position,"view changes and automatic reveal preserve renderer, queue position and sound state");
   window.SearchBox.Text="Track 001";window.ApplySearch();window.QueueRevealPlayingItem(true);await Idle();Check(window.SearchBox.Text=="Track 001" && window.view!.Cast<Track>().Count()==1,"reveal never clears a filter that excludes the current track");window.SearchBox.Clear();await Idle();
   string outside=Path.Combine(directory,"outside.wav");File.Copy(seed,outside);var external=new Track{Path=outside,Title="Outside",Album="Outside",DurationSeconds=1};
   window.ShowLibrarySnapshot(root,rows,true);await Idle();var selection=window.AlbumList.SelectedItem;await window.StartTrackAsync(external,false);await Idle();
   Check(ReferenceEquals(selection,window.AlbumList.SelectedItem) && !window.tracks.Contains(external) && window.displayedLibraryFolder==root,"outside playback is never imported or selected inside the configured library");
   window.Albums_Click(window,new());await Idle();window.AlbumList.SelectedItem=window.albums.First(a=>a.Tracks.Count==80);window.OpenAlbumTracks();await Idle();
   Check(window.AlbumTrackCoverSize==44 && window.AlbumTrackFontSize==14 && window.AlbumHeaderArtwork.Width==96 && window.AlbumTitle.FontSize==18,"ordinary Albums use enlarged covers and readable header/track typography");
   window.RenderPreview(Path.Combine(directory,"larger-album-details.png"),1140,790);
   window.VerifyScrollGrips(directory,Check);
   File.WriteAllText(Path.Combine(directory,"playback-flow.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,maxDispatcherGapMs=maxGap,coverWaveMaxHoldMs=coverMaxHold,deviceProbeLaunchMs=launch.ElapsedMilliseconds,slowDeviceResponseMs=1100,soundPlayed=false,scope="Actual small/large WPF waves during slow injected device enumeration, no-overlap/stale-profile guard, now-playing navigation and filter/root boundaries, enlarged ordinary Albums, finished scrollbar geometry. In-memory audio output."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{Volatile.Write(ref slow,0);window.Close();}
 }
}
