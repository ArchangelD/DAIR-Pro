using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyFooterGlassAsync(string directory)
 {
  var checks=new List<string>();
  void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  Library.Save(new Preferences{Theme="album",FooterTransparency=.35,InterfaceAnimations=false});
  var window=new MainWindow(){ShowActivated=false,ShowInTaskbar=false,Width=1140,Height=790};window.timer.Stop();
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();await Task.Delay(80);}
  RenderTargetBitmap Capture(string? filename=null)
  {
   var bitmap=new RenderTargetBitmap((int)window.RootSurface.ActualWidth,(int)window.RootSurface.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(window.RootSurface);
   if(filename is not null){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(System.IO.Path.Combine(directory,filename));png.Save(file);}return bitmap;
  }
  void SaveHwnd(string n){var frame=ThemeScreenCapture.CaptureTestHwnd(window);if(frame==null)throw new Exception("Test HWND unavailable");var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(frame));using var file=File.Create(System.IO.Path.Combine(directory,n+".png"));png.Save(file);}
  Color Pixel(RenderTargetBitmap image,Point point)
  {var b=new byte[4];image.CopyPixels(new Int32Rect((int)point.X,(int)point.Y,1,1),b,4,0);return Color.FromArgb(b[3],b[2],b[1],b[0]);}
  BitmapImage Cover(int index)
  {
   var visual=new DrawingVisual();using(var dc=visual.RenderOpen())
   {
    var colors=new[]{Colors.Coral,Colors.Teal,Colors.Gold,Colors.SlateBlue,Colors.Crimson};
    dc.DrawRectangle(new LinearGradientBrush(colors[index%5],Colors.MidnightBlue,60),null,new Rect(0,0,128,128));
    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(110,255,255,255)),null,new Point(85,40),45,45);
    dc.DrawRectangle(Brushes.White,null,new Rect(15,90,98,4));
   }
   var bitmap=new RenderTargetBitmap(128,128,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var stream=new MemoryStream();png.Save(stream);stream.Position=0;
   var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();image.Freeze();return image;
  }
  async Task LastVisible(ItemsControl owner,string name)
  {
   await Idle();var scroll=SmoothScrolling.Viewer(owner)!;scroll.ScrollToBottom();await Idle();scroll.ScrollToBottom();await Idle();
   var last=owner.ItemContainerGenerator.ContainerFromIndex(owner.Items.Count-1) as FrameworkElement;
   Check(last is not null,name+": final item realized");
   var bottom=last!.TranslatePoint(new Point(0,last.ActualHeight),window.FooterSurface).Y;
   Check(bottom<=1,name+": final item entirely above panel ("+bottom+")");
  }
  try
  {
   window.Show();
   if(Environment.GetEnvironmentVariable("AURA_QA_MATTE_SEAM")=="1"){await window.VerifyMatteFooterSeamAsync(directory);return;}
   if(Environment.GetEnvironmentVariable("AURA_QA_LIVE_TEXTURE")=="1"){
    window.preferences.Theme="live";window.ApplyTheme();await Idle();window.RefreshLiving(Cover(4));window.UpdateLivingMotion(false);window.livingEffect.Phase=.47;window.BodyGrid.Visibility=Visibility.Hidden;await Idle();
    var dpi=VisualTreeHelper.GetDpi(window);Point textureOrigin=window.FooterSurface.TranslatePoint(new Point(),window);
    var region=new Int32Rect((int)((textureOrigin.X+window.FooterSurface.ActualWidth*.72)*dpi.DpiScaleX),(int)((textureOrigin.Y+window.FooterSurface.ActualHeight*.32)*dpi.DpiScaleY),120,24);
    byte[] Native(string tag){var src=ThemeScreenCapture.CaptureTestHwnd(window)??throw new Exception("Test HWND unavailable");var img=new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0);var raw=new byte[region.Width*region.Height*4];img.CopyPixels(region,raw,region.Width*4,0);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(src));using var fs=File.Create(System.IO.Path.Combine(directory,tag+".png"));enc.Save(fs);return raw;}
    window.FooterBlur.Visibility=Visibility.Collapsed;await Idle();var reference=Native("static-no-glass");window.ApplyFooterGlass();await Idle();var actual=Native("static-with-glass");
    double Grain(byte[] raw){double total=0;int count=0;for(int y=0;y<region.Height;y++)for(int x=1;x<region.Width;x++){int i=(y*region.Width+x)*4;total+=Math.Abs(raw[i+2]-raw[i-2]);count++;}return total/count;}
    double neutral=Grain(reference),frosted=Grain(actual),delta=Enumerable.Range(0,actual.Length/4).Average(i=>Math.Abs(actual[4*i+2]-reference[4*i+2]));
    File.WriteAllText(System.IO.Path.Combine(directory,"static-texture.json"),JsonSerializer.Serialize(new{neutral,frosted,delta}));
    Check(neutral>.15&&frosted>=neutral*.72&&delta<2,"native footer retained static dither without visible color shift");return;
   }

   var rows=Enumerable.Range(0,320).Select(i=>new Track{Path=System.IO.Path.Combine(directory,"album"+i/8,"track"+i+".wav"),Title="Композиция "+(i+1),Artist="DAIRPro Studio",Album="Альбом "+(i/8+1),Format="FLAC",Bits=24,SampleRate=48000,DurationSeconds=200,TrackNumber=i%8+1}).ToArray();
   for(int i=0;i<rows.Length;i++)
   {
    var cover=Cover(i/8);
    typeof(Track).GetField("thumbnail",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(rows[i],cover);
    typeof(Track).GetField("thumbnailTask",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(rows[i],Task.FromResult<BitmapImage?>(cover));
   }
   window.tracks.AddRange(rows);window.Renumber();window.UpdateCounts();window.SetAlbumView(false,false);await Idle();
   window.AlbumBackground.Source=Cover(3);window.CoverImage.Source=Cover(3);window.backdropResize.Stop();
   window.DialogAppearanceChanged?.Invoke();await Idle();
   Check(window.MainOutline.Visibility==Visibility.Collapsed,"outer light border hidden");
   Check(window.BodyGrid.TranslatePoint(new Point(0,window.BodyGrid.ActualHeight),window.FooterSurface).Y>=window.FooterSurface.ActualHeight-1,"library extends behind the complete footer");
   await LastVisible(window.TrackGrid,"Tracks");
   SmoothScrolling.Viewer(window.TrackGrid)!.ScrollToVerticalOffset(120);await Idle();Capture("tracks-glass.png");
   window.SetAlbumView(true,false);await Idle();await LastVisible(window.AlbumList,"Albums");
   SmoothScrolling.Viewer(window.AlbumList)!.ScrollToVerticalOffset(190);await Idle();Capture("albums-glass.png");
   window.preferences.Theme="deep";window.ApplyTheme();window.RefreshDeepPalette(Cover(3));await Idle();window.FooterBlur.Visibility=Visibility.Collapsed;await Idle();SaveHwnd("tiles-off");window.ApplyFooterGlass();await Idle();SaveHwnd("tiles-on");window.preferences.Theme="album";window.ApplyTheme();await Idle();
   Check(FindFooterVisual<AlbumVirtualPanel>(window.AlbumList)!.RealizedCount<80,"gallery virtualization preserved");
   window.selectedAlbum=window.albums.First();window.ShowAlbum(false);window.compactAlbumTracks=true;window.SetAlbumView(true,false);await Idle();
   window.AlbumTracks.ItemsSource=rows;window.AlbumList.Visibility=Visibility.Collapsed;window.AlbumDetail.Visibility=Visibility.Visible;
   window.SetAlbumTrackView(false,false);await LastVisible(window.AlbumTracks,"Album track list");
   window.SetAlbumTrackView(true,false);await LastVisible(window.AlbumTracks,"Album track tiles");
   window.SetAlbumTrackView(false,false);SmoothScrolling.Viewer(window.AlbumTracks)!.ScrollToVerticalOffset(100);await Idle();Capture("album-detail-glass.png");
   // A changing marker beneath the glass must affect the rendered panel.
   var marker=new Border{Background=Brushes.Red,Width=160,Height=90,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,20)};
   Grid.SetColumn(marker,1);Panel.SetZIndex(marker,99);window.BodyGrid.Children.Add(marker);await Idle();
   var sample=marker.TranslatePoint(new Point(15,70),window.RootSurface);var red=Pixel(Capture(),sample);
   marker.Background=Brushes.Blue;await Idle();var blue=Pixel(Capture(),sample);
   Check(red.R>blue.R+20 && blue.B>red.B+20,"glass samples live underlying content");
   var edge=marker.TranslatePoint(new Point(159,70),window.RootSurface);var edgePixel=Pixel(Capture(),edge);
   Check(edgePixel.B<blue.B-5,"content edge is blurred, not just transparent");
   window.preferences.Theme="deep";window.ApplyTheme();window.RefreshDeepPalette(Cover(0));await Idle();window.preferences.FooterBlurAmount=0;window.ApplyFooterGlass();await Idle();edge=marker.TranslatePoint(new Point(marker.ActualWidth,70),window.RootSurface);var clearFrame=Capture("deep-unblurred.png");SaveHwnd("deep-native-off");window.preferences.FooterBlurAmount=1;window.ApplyFooterGlass();await Idle();var frostFrame=Capture("deep-blur.png");SaveHwnd("deep-native-on");double Edge(RenderTargetBitmap im){double peak=0;for(int dx=-6;dx<6;dx++){var l=Pixel(im,new Point(edge.X+dx,edge.Y));var r=Pixel(im,new Point(edge.X+dx+1,edge.Y));peak=Math.Max(peak,Math.Abs(l.B-r.B));}return peak;}var clearEdge=Edge(clearFrame);var blurEdge=Edge(frostFrame);Check(clearEdge>30&&blurEdge<clearEdge*.55,"Deep: real edge contrast "+clearEdge+" to "+blurEdge);Check(window.FooterBlur.IsHitTestVisible==false&&window.SeekBar.IsHitTestVisible,"Deep glass doesn't block seek");window.BodyGrid.Visibility=Visibility.Hidden;await Idle();var empty=Capture("deep-empty.png");var origin=window.FooterSurface.TranslatePoint(new Point(48,0),window.RootSurface);int seam=0;for(int y=-3;y<22;y++){var a=Pixel(empty,new Point(origin.X,origin.Y+y));var b=Pixel(empty,new Point(origin.X,origin.Y+y+1));seam=Math.Max(seam,Math.Max(Math.Abs(a.R-b.R),Math.Abs(a.B-b.B)));}Check(seam<5,"Deep empty gradient no hard line: "+seam);SaveHwnd("deep-empty-native");if(Environment.GetEnvironmentVariable("AURA_QA_DEEP_FOOTER")=="1"){File.WriteAllText(System.IO.Path.Combine(directory,"deep-glass.json"),JsonSerializer.Serialize(checks));return;}window.BodyGrid.Visibility=Visibility.Visible;window.preferences.Theme="album";
   window.preferences.FooterTransparency=0;window.ApplyTheme(false);await Idle();var opaqueBlue=Pixel(Capture(),sample);
   marker.Background=Brushes.Red;await Idle();var opaqueRed=Pixel(Capture(),sample);
   Check(opaqueBlue==opaqueRed,"zero transparency hides all underlying content");window.BodyGrid.Children.Remove(marker);
   window.UpdatePlayingPalette(Cover(0));var firstTint=((SolidColorBrush)window.FooterTint.Background).Color;
   window.UpdatePlayingPalette(Cover(3));var secondTint=((SolidColorBrush)window.FooterTint.Background).Color;
   Check(firstTint!=secondTint,"opaque footer follows artwork colors");
   window.preferences.MainCoverRounding=1;window.ApplyTheme(false);await Idle();
   Check(window.CoverFrame.Clip is RectangleGeometry {RadiusX:>0},"main artwork has rounded clipping");
   window.preferences.MainCoverRounding=0;window.ApplyTheme(false);await Idle();
   Check(window.CoverFrame.Clip is null,"zero rounding restores square artwork");
   window.preferences.MainCoverRounding=.35;window.ApplyTheme(false);
   window.OpenAppearance();await Idle();
   Slider? FindSlider(DependencyObject parent)
   {
    if(parent is Slider slider && System.Windows.Automation.AutomationProperties.GetName(slider).Contains("Прозрачность нижней панели"))return slider;
    for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)if(FindSlider(VisualTreeHelper.GetChild(parent,i)) is {} found)return found;
    return null;
   }
   var setting=FindSlider(window.appearanceWindow!);Check(setting is not null,"appearance dialog exposes an accessible transparency slider");
   setting!.Value=.38;await Task.Delay(650);await Idle();Check(Math.Abs(Library.Load().FooterTransparency-.38)<.001,"slider change is automatically persisted");
   window.appearanceWindow!.Close();await Idle();
   foreach(string theme in new[]{"graphite","glass","album"}){window.preferences.Theme=theme;window.ApplyTheme();await Idle();Capture(theme+"-footer.png");}
   foreach(var size in new[]{new Size(850,540),new Size(1140,790),new Size(1600,900)})
   {
    window.Width=size.Width;window.Height=size.Height;await Idle();
    Check(window.PlayButton.TranslatePoint(new Point(0,window.PlayButton.ActualHeight),window.FooterSurface).Y<=window.FooterSurface.ActualHeight,"play fits at "+size);
    Check(window.SeekBar.TranslatePoint(new Point(0,window.SeekBar.ActualHeight),window.FooterSurface).Y<=window.FooterSurface.ActualHeight,"seek fits at "+size);
    await LastVisible(window.AlbumTracks,"Album tracks at "+size);
   }
   window.preferences.Theme="graphite";window.ApplyTheme();window.Width=1140;window.Height=790;await Idle();
   window.SeekBar.Tag=new WaveformData(Enumerable.Range(0,512).Select(i=>(float)(.15+.8*Math.Abs(Math.Sin(i*.07)))).ToArray(),[]);
   window.SeekBar.Maximum=180;window.SeekBar.Value=30;window.PlayButton.Focus();await Idle();
   window.SetWaveMotion(true);var wave=window.seekWave!;
   if(InterfaceMotion.Enabled(window.preferences))Check(wave.SmoothMotion,"playback motion respects app and system settings");
   window.SeekBar.Value=30.2;await Idle();
   // Explicitly enable the presenter for interpolation check; no audio is opened.
   wave.SmoothMotion=true;window.SeekBar.Value=30.4;await Task.Delay(60);
   Check(wave.DisplayPosition>30.2 && wave.DisplayPosition<30.4,"playhead interpolates between position updates");
   window.SetWaveMotion(false);double paused=wave.DisplayPosition;await Task.Delay(250);
   Check(wave.DisplayPosition==paused && Math.Abs(paused-window.SeekBar.Value)<.001,"pause removes animation and freezes exact position");
   window.preferences.InterfaceAnimations=false;window.SetWaveMotion(true);
   Check(!wave.SmoothMotion,"disabled motion snaps directly to actual position");
   window.SeekBar.Value=90;await Idle();Check(wave.DisplayPosition==90,"seek jumps immediately without an animated sweep");
   int geometry=wave.GeometryBuilds;for(int i=0;i<8;i++){window.SeekBar.Value=90+i*.2;await Idle();}
   Check(wave.GeometryBuilds==geometry,"moving playhead reuses cached waveform geometry");
   Capture("quiet-graphite.png");
   async Task Hover(ItemsControl owner,string label)
   {
    SmoothScrolling.Viewer(owner)!.ScrollToTop();await Idle();
    var row=(FrameworkElement)owner.ItemContainerGenerator.ContainerFromIndex(0);
    var original=row.RenderTransform;var size=row.RenderSize;
    var neighbour=(FrameworkElement)owner.ItemContainerGenerator.ContainerFromIndex(1);var before=neighbour.TranslatePoint(new Point(),owner);
    void Enter()=>row.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseEnterEvent});
    void Leave()=>row.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseLeaveEvent});
    Capture(label+"-before.png");window.preferences.InterfaceAnimations=true;Enter();
    if(InterfaceMotion.Enabled(window.preferences))
    {
     await Task.Delay(220);Check(window.trackHovers.TryGetValue(row,out var state) && Math.Abs(state.Scale.ScaleX-1.2)<.001,label+": artwork and title grow twenty percent");
     Check(row.RenderSize==size && neighbour.TranslatePoint(new Point(),owner)==before,label+": hover never moves neighbours or changes layout");
     foreach(var visual in state!.Visuals.Where(v=>Equals(v.Target.Tag,"TrackHoverArtwork")))
     {
      Check(visual.Target is Grid && RoundedArtwork.GetRadius(visual.Target)>0,label+": entire rounded cover is the animation target");
      var bounds=visual.Target.TransformToAncestor(row).TransformBounds(new Rect(visual.Target.RenderSize));
      Check(Math.Abs(bounds.Width-visual.Target.ActualWidth*1.2)<.1,label+": complete cover frame grows 20 percent");
      if(owner==window.AlbumList || window.preferences.AlbumTrackTileView && owner==window.AlbumTracks)
       Check(bounds.Left>=-.1 && bounds.Top>=-.1 && bounds.Right<=row.ActualWidth+.1,label+": enlarged frame fits inside its card");
     }
     Capture(label+"-hover20.png");
     Leave();await Task.Delay(40);Enter();await Task.Delay(220);Check(window.trackHovers.ContainsKey(row),label+": fast re-entry cancels shrink safely");
     Leave();await Task.Delay(240);Check(!window.trackHovers.ContainsKey(row) && ReferenceEquals(row.RenderTransform,original),label+": leaving restores original transform");
     Enter();row.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));Check(!window.trackHovers.ContainsKey(row),label+": recycled row retains no hover transform");
    }
    window.preferences.InterfaceAnimations=false;Enter();Check(!window.trackHovers.ContainsKey(row),label+": disabled motion does not scale");Leave();
   }
   window.compactAlbumTracks=false;window.SetAlbumView(true,false);window.LayoutAlbums(window.albumWidth);await Idle();await Hover(window.AlbumList,"Album gallery");
   window.SetAlbumView(false,false);await Idle();await Hover(window.TrackGrid,"Library");
   window.SetAlbumView(true,false);window.AlbumList.Visibility=Visibility.Collapsed;window.AlbumDetail.Visibility=Visibility.Visible;await Idle();await Hover(window.AlbumTracks,"Album");
   window.SetAlbumTrackView(true,false);await Idle();await Hover(window.AlbumTracks,"Album tiles");
   if(Environment.GetEnvironmentVariable("AURA_HOVER_LIVE")=="1")
   {
    window.preferences.InterfaceAnimations=true;window.compactAlbumTracks=false;window.SetAlbumView(true,false);window.LayoutAlbums(window.albumWidth);await Idle();
    SmoothScrolling.Viewer(window.AlbumList)!.ScrollToTop();window.Title="DAIRPro — hover live test";window.ShowInTaskbar=true;window.ShowActivated=true;window.Activate();await Idle();
    Capture("pointer-before.png");File.WriteAllText(System.IO.Path.Combine(directory,"pointer-ready.txt"),"ready");
    bool realHover=false;var limit=DateTime.UtcNow.AddSeconds(90);
    while(DateTime.UtcNow<limit)
    {
     await Task.Delay(100);
     if(window.trackHovers.Any(pair=>pair.Key.IsMouseOver && pair.Value.Scale.ScaleX>1.19)){realHover=true;Capture("pointer-hover.png");break;}
    }
    Check(realHover,"real pointer activates gallery hover");
    File.WriteAllText(System.IO.Path.Combine(directory,"pointer-result.json"),JsonSerializer.Serialize(new{passed=realHover,soundPlayed=false}));
   }
   File.WriteAllText(System.IO.Path.Combine(directory,"footer-glass.json"),JsonSerializer.Serialize(new{passed=true,checks,soundPlayed=false},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{window.Close();}
 }
}

