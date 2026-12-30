using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;
public partial class MainWindow{
 async Task VerifyGalleryComet(Track fixture){
  foreach(Control button in new Control[]{GaplessToggle,ComparisonButton}){
   button.ApplyTemplate();var chip=(Border)button.Template.FindName("Chip",button);
   if(chip.BorderBrush is not SolidColorBrush {Color.A:0}||chip.Background is not SolidColorBrush {Color.A:0}||button.FocusVisualStyle is null)
    throw new Exception("Footer action has a persistent frame or no keyboard focus: "+button.Name);
  }
  var originalGapless=GaplessToggle.IsChecked;
  var mark=(TextBlock)GaplessToggle.Template.FindName("Mark",GaplessToggle);
  GaplessToggle.IsChecked=false;var inactive=mark.Foreground;
  GaplessToggle.IsChecked=true;
  if(inactive is not SolidColorBrush a0||mark.Foreground is not SolidColorBrush a1||a0.Color==a1.Color)throw new Exception("Gapless state no longer visible");
  GaplessToggle.IsChecked=originalGapless;
  var comet=(WaveformPresenter)SeekBar.Template.FindName("WaveVisual",SeekBar);if(!comet.HaloComet||SeekBar.ActualHeight!=36)throw new Exception("Wrong seek template");
  byte[] Capture(FrameworkElement el,string name){el.UpdateLayout();int w=Math.Max(1,(int)Math.Ceiling(el.ActualWidth)),h=Math.Max(1,(int)Math.Ceiling(el.ActualHeight));var visual=new DrawingVisual();using(var dc=visual.RenderOpen()){dc.DrawRectangle(new VisualBrush(el),null,new Rect(0,0,w,h));}var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(visual);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using var f=File.Create(Path.Combine(App.DataDirectory,name+".png"));png.Save(f);var raw=new byte[w*h*4];bmp.CopyPixels(raw,w*4,0);return raw;}
  comet.SmoothMotion=false;comet.Duration=100;comet.Position=0;comet.SetCometState(true,false);var start=Capture(comet,"halo-start");comet.Position=50;var middle=Capture(comet,"halo-middle");comet.SetCometState(false,false);var paused=Capture(comet,"halo-paused");comet.SetCometState(true,false);comet.Position=100;var end=Capture(comet,"halo-end");if(start.SequenceEqual(middle)||middle.SequenceEqual(paused)||end.SequenceEqual(middle))throw new Exception("Comet pixels did not respond");
  var folder=Path.Combine(App.DataDirectory,"gallery-fixture");Directory.CreateDirectory(folder);File.Copy(Path.Combine(App.DataDirectory,"fixture-44100-16.flac"),Path.Combine(folder,"gallery.flac"));using(var art=TagLib.File.Create(Path.Combine(folder,"gallery.flac"))){art.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(EmbeddedArtworkTests.Picture(160)))];art.Tag.Album="Synthetic title";art.Tag.Performers=["Synthetic artist"];art.Save();}await OpenLibraryFolderAsync(folder,true);await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);watchDebounce.Stop();compactAlbumTracks=false;LayoutAlbums(albumWidth);if(albums.Count!=1)throw new Exception("Synthetic album missing");var appearance=new AppearanceWindow(preferences,()=>{},()=>LayoutAlbums(albumWidth)){Owner=this};appearance.Show();var boxes=Children<ComboBox>(appearance).ToArray();ComboBox Find(string part)=>boxes.Single(c=>System.Windows.Automation.AutomationProperties.GetName(c).Contains(part));
  try{int albumGap=preferences.GalleryGap,albumLabels=preferences.GalleryLabels;var gap=Find(Localizer.Phrase("Библиотека · интервалы обложек","Library · cover spacing"));var mode=Find(Localizer.Phrase("Библиотека · подписи обложек","Library · cover captions"));foreach(var w in new[]{640d,920d}){LayoutAlbums(w);gap.SelectedIndex=0;LayoutAlbums(w);var slot=AlbumTileSize+GallerySlot;gap.SelectedIndex=2;LayoutAlbums(w);if(Math.Abs(AlbumTileSize+GallerySlot-slot)>1||GalleryInset.Value!=0)throw new Exception("Gallery columns changed");}
   foreach(int m in new[]{0,1,2}){mode.SelectedIndex=m;LayoutAlbums(920);AlbumList.UpdateLayout();await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);var card=AlbumList.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem??throw new Exception("Gallery not realized");var label=Children<TextBlock>(card).First(x=>Equals(x.Tag,"TrackHoverTitle"));var artist=Children<TextBlock>(card).First(x=>System.Windows.Data.BindingOperations.GetBinding(x,TextBlock.TextProperty)?.Path.Path=="GalleryCaption");if(label.IsVisible!=(m==0)||artist.IsVisible!=(m!=2))throw new Exception("Wrong caption visibility");Capture(card,"gallery-"+m);}
   SavePreferences();var reload=Library.Load();if(reload.LibraryGalleryGap!=2||reload.LibraryGalleryLabels!=2||reload.GalleryGap!=albumGap||reload.GalleryLabels!=albumLabels)throw new Exception("Gallery options not persisted");
   foreach(string theme in new[]{"graphite","album"}){preferences.Theme=theme;ApplyTheme();UpdateMainDividers();UpdateLayout();
    if(!SystemParameters.HighContrast){foreach(var brush in new Brush[]{TitleBar.BorderBrush,InspectorPanel.BorderBrush,InspectorSeparator.Background,TrackGrid.HorizontalGridLinesBrush,HistoryGrid.HorizontalGridLinesBrush,FooterTint.BorderBrush})if(brush is not SolidColorBrush {Color.A:0})throw new Exception("Visible decorative divider: "+theme);}
    if(new Brush[]{ProfileButton.Background,AddButton.Background,SearchFrame.Background,SearchBox.Background}.Any(x=>x is not SolidColorBrush {Color.A:0}))throw new Exception("Header backgrounds: "+theme);if(theme=="album"){var bm=new BitmapImage();using(var stream=new MemoryStream(EmbeddedArtworkTests.Picture(160))){bm.BeginInit();bm.CacheOption=BitmapCacheOption.OnLoad;bm.StreamSource=stream;bm.EndInit();}bm.Freeze();AlbumBackground.Source=bm;AlbumBackground.Opacity=1;UpdateLayout();}Capture(RootSurface,"no-dividers-"+theme);}
   var priorTheme=preferences.Theme;ChangeTheme("live");await Task.Delay(900);
  var dual=BitmapSource.Create(2,1,96,96,PixelFormats.Bgra32,null,new byte[]{20,40,220,255,190,130,10,255},8);RefreshLiving(dual);
  // Compare old and new rasterization through WPF at two render scales. Measure 2s of a normal play cycle.
  foreach(var scale in new[]{1d,1.5}){
   const int dipW=640,dipH=320;int width=(int)(dipW*scale),height=(int)(dipH*scale);var ca=DeepTint(dual);var cb=DeepTint(dual,true);
   var a=LivingField(ca,cb,width,height,false);var b=LivingField(ca,cb,width,height,true);
   LinearGradientBrush Old(Color x,Color y){var z=new LinearGradientBrush{StartPoint=new(.03,.07),EndPoint=new(.94,.96),ColorInterpolationMode=ColorInterpolationMode.ScRgbLinearInterpolation};z.GradientStops.Add(new(x,0));z.GradientStops.Add(new(Color.FromRgb(14,15,20),.52));z.GradientStops.Add(new(y,1));return z;}
   byte[] Frame(Brush back,Brush front,double mix,string label){var dv=new DrawingVisual();using(var dc=dv.RenderOpen()){dc.DrawRectangle(back,null,new Rect(0,0,dipW,dipH));dc.PushOpacity(mix);dc.DrawRectangle(front,null,new Rect(0,0,dipW,dipH));dc.Pop();}var im=new RenderTargetBitmap(width,height,96*scale,96*scale,PixelFormats.Pbgra32);im.Render(dv);var raw=new byte[width*height*4];im.CopyPixels(raw,width*4,0);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(im));using var fs=File.Create(Path.Combine(App.DataDirectory,$"live-{width}-{label}.png"));enc.Save(fs);return raw;}
   var oldA=Old(ca,cb);var oldB=Old(cb,ca);
   var old0=Frame(oldA,oldB,0,"old0");var old2=Frame(oldA,oldB,(1-Math.Cos(Math.PI*2/17))/2,"old2");
   var now0=Frame(a,b,0,"start");var now2=Frame(a,b,(2d/6.5-.075)/.85,"two-sec");
   double Change(byte[] before,byte[] after)=>Enumerable.Range(0,width*height).Average(i=>Math.Max(Math.Abs(before[4*i]-after[4*i]),Math.Abs(before[4*i+2]-after[4*i+2])));
   var oldDelta=Change(old0,old2);var newDelta=Change(now0,now2);
   var band=Enumerable.Range(0,height-1).Select(y=>Math.Abs(Enumerable.Range(0,width).Average(x=>(int)now0[4*(y*width+x)])-Enumerable.Range(0,width).Average(x=>(int)now0[4*((y+1)*width+x)]))).Max();
   File.AppendAllText(Path.Combine(App.DataDirectory,"live-motion.txt"),$"{scale}: old/new difference at 2s {oldDelta:F2}/{newDelta:F2}; max adjacent mean row step {band:F2}\n");
   if(newDelta<2||newDelta<oldDelta*2||band>1.3)throw new Exception("Insufficient flow or visible row discontinuity");
  }
  if(!LiveField.IsVisible||DeepTint(dual)==DeepTint(dual,true))throw new Exception("Living palette not selected or colors collapsed");
  var priorMotion=preferences.InterfaceAnimations;preferences.InterfaceAnimations=true;if(SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast){UpdateLivingMotion(true);await Task.Delay(400);if(livingEffect.Phase<=0)throw new Exception("Live field did not animate");UpdateLivingMotion(false);await Task.Delay(150);double fixedOpacity=livingEffect.Phase;await Task.Delay(200);if(Math.Abs(livingEffect.Phase-fixedOpacity)>.00001)throw new Exception("Paused field drifted");UpdateLivingMotion(true);preferences.InterfaceAnimations=false;UpdateLivingMotion(true);if(livingRunning)throw new Exception("Motion preference ignored");}preferences.InterfaceAnimations=priorMotion;
  var liveFrame=Capture(RootSurface,"live-paused");
  int frameWidth=(int)Math.Ceiling(RootSurface.ActualWidth),sampleX=(int)(frameWidth*.52),seam=(int)TitleBar.ActualHeight+1;
  int Pixel(int y,int c)=>liveFrame[(y*frameWidth+sampleX)*4+c];
  if(LiveField.TranslatePoint(new Point(),TitleBar).Y!=0||LiveField.ActualHeight<=TitleBar.ActualHeight||Enumerable.Range(0,3).Max(c=>Math.Abs(Pixel(seam-4,c)-Pixel(seam+4,c)))>8)
   throw new Exception("Living palette breaks at main window title bar");
  if(!SystemParameters.HighContrast){
   double priorTransparency=preferences.FooterTransparency;preferences.FooterTransparency=.35;ApplyFooterGlass();
   var marker=new Border{Background=Brushes.White,Width=110,Height=88,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(80,0,0,12),IsHitTestVisible=false};
   Panel.SetZIndex(marker,99);BodyGrid.Children.Add(marker);UpdateLayout();
   var p=marker.TranslatePoint(new Point(marker.Width,marker.Height/2),RootSurface);
   int FootPixel(byte[] frame,int offset,int c)=>frame[((int)p.Y*frameWidth+(int)p.X+offset)*4+c];
   livingEffect.ApplyAnimationClock(LivingPaletteEffect.PhaseProperty,null);livingEffect.Phase=0;
   var warmFooter=Capture(RootSurface,"live-footer-start");
   livingEffect.Phase=1;var coolFooter=Capture(RootSurface,"live-footer-end");
   int shadeRow=(int)FooterSurface.TranslatePoint(new Point(0,FooterSurface.ActualHeight-12),RootSurface).Y;
   int TintChange(int x)=>Enumerable.Range(0,3).Max(c=>Math.Abs(warmFooter[(shadeRow*frameWidth+x)*4+c]-coolFooter[(shadeRow*frameWidth+x)*4+c]));
   if(Enumerable.Range(5,(frameWidth-80)/8).Max(i=>TintChange(i*8))<6||FooterTint.Background!=Brushes.Transparent||FooterBlur.Effect is not System.Windows.Media.Effects.BlurEffect)
    throw new Exception("Living footer ignores the moving palette");
   var priorBlur=preferences.FooterBlurAmount;preferences.FooterBlurAmount=0;ApplyFooterGlass();var clearFooter=Capture(RootSurface,"live-footer-clear");preferences.FooterBlurAmount=priorBlur;ApplyFooterGlass();
   int Edge(byte[] frame)=>Enumerable.Range(-5,10).Max(x=>Math.Abs(FootPixel(frame,x,0)-FootPixel(frame,x+1,0)));
   if(Edge(clearFooter)<70||Edge(coolFooter)>=Edge(clearFooter)/2)throw new Exception("Living footer does not blur the edge beneath it");
   BodyGrid.Children.Remove(marker);preferences.FooterTransparency=priorTransparency;livingEffect.Phase=0;ApplyFooterGlass();
  }
  RefreshLiving(null);UpdateLivingMotion(true);if(livingRunning)throw new Exception("No cover fallback animated");
  ShowThemePicker(ThemeButton);var dynamicChoice=Children<Button>(themePicker!.Child).Single(i=>Equals(i.Tag,"live-pulse"));
  dynamicChoice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(900);
  if(preferences.Theme!="live-pulse"||Library.Load().Theme!="live-pulse")throw new Exception("Dynamic palette is not selectable and persistent");
  if(!SystemParameters.HighContrast){
   RefreshLiving(dual);UpdateLayout();var dynamicStart=Capture(RootSurface,"live-dynamic-start");
   if(!LiveField.IsVisible||FooterTint.Background!=Brushes.Transparent)throw new Exception("Dynamic palette did not reach both bars");
   bool savedMotion=preferences.InterfaceAnimations,timerWasEnabled=timer.IsEnabled;timer.Stop();backdropResize.Stop();preferences.InterfaceAnimations=true;
   if(SystemParameters.ClientAreaAnimation){
    UpdateLivingMotion(true);await Task.Delay(1000);
    if(livingClock?.Timeline.Duration.TimeSpan.TotalSeconds!=3.2||livingEffect.Phase<.23)throw new Exception($"Dynamic palette is not noticeably faster: {livingClock?.Timeline.Duration.TimeSpan} / {livingEffect.Phase:F3}");
    Capture(RootSurface,"live-dynamic-moving");
    UpdateLivingMotion(false);await Task.Delay(125);double stopped=livingEffect.Phase;await Task.Delay(210);
    if(Math.Abs(livingEffect.Phase-stopped)>.00001)throw new Exception("Dynamic palette must freeze on pause");
    preferences.InterfaceAnimations=false;UpdateLivingMotion(true);if(livingRunning)throw new Exception("Dynamic palette ignored reduced motion");
   }
   preferences.InterfaceAnimations=savedMotion;if(timerWasEnabled)timer.Start();
  }
  var motionWasEnabled=preferences.InterfaceAnimations;
  var transportTimerWasEnabled=timer.IsEnabled;timer.Stop();preferences.InterfaceAnimations=true;
  async Task SelectAtmosphere(string id)
  {
   ShowThemePicker(ThemeButton);var item=Children<Button>(themePicker!.Child).Single(i=>Equals(i.Tag,id));
   item.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(900);UpdateLayout();backdropResize.Stop();
   if(preferences.Theme!=id||Library.Load().Theme!=id)throw new Exception("New theme was not selected and saved: "+id);
  }
  await SelectAtmosphere("aurora");
  if(!SystemParameters.HighContrast)
  {
   RefreshAmbient(dual,true);UpdateLayout();
   var firstAurora=Capture(AmbientField,"aurora-start");
   if(!AmbientField.IsVisible||FooterTint.Background!=Brushes.Transparent)throw new Exception("Aurora must extend behind both window bars");
   if(SystemParameters.ClientAreaAnimation){
    await Task.Delay(790);if(ambientEffect!.Phase<=.07||ambientClock?.Timeline.Duration.TimeSpan.TotalSeconds!=AuroraTravelSeconds)throw new Exception("Aurora ribbon not moving");
    var movingAurora=Capture(AmbientField,"aurora-moving");if(firstAurora.SequenceEqual(movingAurora))throw new Exception("Aurora phase did not change the displayed colors");
    UpdateAmbientPlayback(false);await Task.Delay(120);double still=ambientEffect.Phase;await Task.Delay(200);
    if(Math.Abs(ambientEffect.Phase-still)>.00001)throw new Exception("Aurora must freeze on pause");
   }
  }
  await SelectAtmosphere("cinema-pulse");
  if(!SystemParameters.HighContrast){
   RefreshAmbient(null,false);if(ambientClock is not null){StopAmbientClock();ambientEffect!.Phase=1;}
   Capture(AmbientField,"cinema-off");
   if(SystemParameters.ClientAreaAnimation){
    RefreshAmbient(dual,true);if(ambientClock is null||ambientClock.Timeline.AutoReverse)throw new Exception("Cinema must have a one-shot transition");
    await Task.Delay(900);var peak=Capture(AmbientField,"cinema-cue");await Task.Delay(1580);var settled=Capture(AmbientField,"cinema-lit");if(peak.SequenceEqual(settled))throw new Exception("Cinema light needs a visible cue");
    if(ambientEffect!.Phase<.99)throw new Exception("Cinema light did not settle");
    await Task.Delay(180);if(!settled.SequenceEqual(Capture(AmbientField,"cinema-still")))throw new Exception("Cinema light must not loop");
   }
  }
  await SelectAtmosphere("cinema-pulse");
  if(!SystemParameters.HighContrast&&SystemParameters.ClientAreaAnimation){
   RefreshAmbient(dual,true);UpdateLayout();var stillFrame=Capture(AmbientField,"cinema-dynamic-start");
   await Task.Delay(890);
   if(ambientClock?.Timeline.Duration.TimeSpan.TotalSeconds!=CinemaGlowSeconds||ambientEffect!.Phase<.15||
      stillFrame.SequenceEqual(Capture(AmbientField,"cinema-dynamic-moving")))throw new Exception("Dynamic cinema glow does not visibly increase");
   UpdateAmbientPlayback(false);await Task.Delay(90);var phase=ambientEffect.Phase;await Task.Delay(230);
   if(Math.Abs(ambientEffect.Phase-phase)>.00001)throw new Exception("Dynamic cinema moves during pause");
   StopAmbientClock();ambientEffect.Phase=0;
   var resting=Capture(AmbientField,"cinema-glow-rest");
   ambientEffect.Phase=1;
   var glowing=Capture(AmbientField,"cinema-glow-peak");
   int glowWidth=(int)Math.Ceiling(AmbientField.ActualWidth),glowHeight=(int)Math.Ceiling(AmbientField.ActualHeight);
   var coverCenter=CoverFrame.TranslatePoint(new Point(CoverFrame.ActualWidth*.5,CoverFrame.ActualHeight*.5),AmbientField);
   int cx=(int)coverCenter.X,cy=(int)coverCenter.Y,dx=(int)(CoverFrame.ActualWidth*.57),dy=(int)(CoverFrame.ActualHeight*.57);
   int Gain(int x,int y)=>Enumerable.Range(0,3).Max(c=>glowing[(y*glowWidth+x)*4+c]-resting[(y*glowWidth+x)*4+c]);
   int beside=Gain(cx+dx,cy),below=Gain(cx,cy+dy),far=Gain(glowWidth-24,glowHeight-24);
   if(Math.Min(beside,below)<24||Math.Abs(beside-below)>8||far>=beside/3)
    throw new Exception($"Dynamic cinema must expand from the cover, not sweep the window: {beside}/{below}/{far}");
   ambientEffect.Phase=0;
   if(!resting.SequenceEqual(Capture(AmbientField,"cinema-glow-faded")))throw new Exception("Cinema glow does not return to rest");
  }
  await SelectAtmosphere("breath");
  if(AmbientField.IsVisible||LiveField.IsVisible)throw new Exception("Artwork breathing must leave the main background still");
  preferences.InterfaceAnimations=motionWasEnabled;if(transportTimerWasEnabled)timer.Start();
  ChangeTheme("deep");await Task.Delay(900);if(preferences.Theme!="deep")throw new Exception("Theme switch");foreach(var red in new byte[]{200,20}){var pix=new byte[]{(byte)(255-red),0,red,255};var sample=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,pix,4);RefreshDeepPalette(sample);await Task.Delay(510);var brush=(ImageBrush)DeepSurface.Background;var tint=DeepTint(sample);if(red==200?tint.R<=tint.B:tint.B<=tint.R)throw new Exception("Wrong palette hue");var band=(BitmapSource)brush.ImageSource;var bottom=new byte[4];band.CopyPixels(new Int32Rect(0,band.PixelHeight-1,1,1),bottom,4,0);if(!bottom.SequenceEqual(new byte[]{8,6,5,255}))throw new Exception("Wrong deep night");Capture(RootSurface,"deep-hue-"+red);}RefreshDeepPalette(null);if(DeepSurface.Background==null)throw new Exception("No-cover deep fallback");Capture(RootSurface,"deep-nocover");ChangeTheme(priorTheme);await Task.Delay(900);if(DeepSurface.Background!=null)throw new Exception("Deep layer leaked into old theme");
   async Task Bounds(ListBox list,string name){list.UpdateLayout();await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);var tile=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);var image=Children<Grid>(tile).Single(el=>el.Name=="GalleryImageBounds");var caption=Children<StackPanel>(tile).Single(el=>el.Name=="GalleryCaptionBounds");void Aligned(){foreach(var dx in new[]{0d,1d})if(Math.Abs(image.TranslatePoint(new Point(dx*image.ActualWidth,0),tile).X-caption.TranslatePoint(new Point(dx*caption.ActualWidth,0),tile).X)>1)throw new Exception("Misaligned album caption "+name);}Aligned();Capture(tile,"align-"+name);TrackHover_Enter(tile,new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0));await Task.Delay(260);Aligned();Capture(tile,"align-hover-"+name);ResetTrackHovers();}
   foreach(var width in new[]{620d,860d})foreach(var m in new[]{0,1}){mode.SelectedIndex=m;gap.SelectedIndex=m;LayoutAlbums(width);await Bounds(AlbumList,width+"-"+m);}
   await VerifyBulkCoverAndQuickMenu();OpenAlbumTracks();
   if(InterfaceMotion.Enabled(preferences)){
    foreach(var (id,_) in AlbumModes){
     SetAlbumMode(id,false);UpdateLayout();await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
     var row=AlbumTracks.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem??throw new Exception("Track row missing: "+id);
     var mouse=new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0);
     row.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=MouseEnterEvent});
     await Task.Delay((int)(220/InterfaceMotion.Speed(preferences)));
     double expected=id switch {"tiles"=>1.035,"columns" or "groups"=>1.08,_=>1.2};
     if(!trackHovers.TryGetValue(row,out var hover)||hover.Visuals.Any(v=>Math.Abs(v.Scale.ScaleX-expected)>.01||Math.Abs(v.Scale.ScaleY-expected)>.01))throw new Exception("Track hover scale: "+id);
     mouse.RoutedEvent=MouseLeaveEvent;row.RaiseEvent(mouse);
     await Task.Delay((int)(180/InterfaceMotion.Speed(preferences)));if(trackHovers.ContainsKey(row))throw new Exception("Track hover did not reset: "+id);
    }
    File.WriteAllText(Path.Combine(App.DataDirectory,"album-hover.txt"),"Verified hover and reset in all five album modes.");
   }
   SetAlbumMode("list",false);UpdateLayout();
   var initialWidth=Width;var initialBar=ScrollViewer.GetVerticalScrollBarVisibility(AlbumTracks);var geometryReport=new List<string>();
   foreach(double width in new[]{940d,1440d,1920d}){
    Width=width;SetAlbumTrackView(false,false);UpdateLayout();await Task.Delay(120);
    foreach(var barMode in new[]{ScrollBarVisibility.Visible,ScrollBarVisibility.Hidden}){
     ScrollViewer.SetVerticalScrollBarVisibility(AlbumTracks,barMode);UpdateLayout();await Task.Delay(120);UpdateLayout();
     var host=(Grid)AlbumTracks.Parent;var row=(ListBoxItem)AlbumTracks.ItemContainerGenerator.ContainerFromIndex(0);var time=Children<TextBlock>(row).Single(t=>System.Windows.Data.BindingOperations.GetBinding(t,TextBlock.TextProperty)?.Path.Path=="Duration");
     double rx(FrameworkElement e)=>e.TranslatePoint(new Point(e.ActualWidth,0),host).X;double diff=Math.Abs(rx(time)-rx(AlbumTimeLabel));
     geometryReport.Add($"{width} {barMode} host={host.ActualWidth} list={AlbumTracks.ActualWidth} labelDelta={diff}");File.WriteAllLines(Path.Combine(App.DataDirectory,"track-layout.txt"),geometryReport);
     if(Math.Abs(AlbumTracks.ActualWidth-host.ActualWidth)>2||AlbumTimeLabel.IsVisible&&diff>2)throw new Exception("Album list full width or time alignment: "+geometryReport.Last());
     if(barMode==ScrollBarVisibility.Visible){var scroll=SmoothScrolling.Viewer(AlbumTracks)!;var bar=(System.Windows.Controls.Primitives.ScrollBar)scroll.Template.FindName("PART_VerticalScrollBar",scroll);if(bar.IsVisible){var center=bar.TranslatePoint(new Point(bar.ActualWidth/2,0),host).X;var buttonCenter=albumTrackViewButton.TranslatePoint(new Point(albumTrackViewButton.ActualWidth/2,0),host).X;if(Math.Abs(center-buttonCenter)>2)throw new Exception("Toggle misaligned "+center+"/"+buttonCenter);}}
    }
    albumTrackViewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ChooseAlbumModeForTest("tiles");UpdateLayout();await Task.Delay(80);if(!preferences.AlbumTrackTileView||Math.Abs(AlbumTracks.ActualWidth-((Grid)AlbumTracks.Parent).ActualWidth)>2)throw new Exception("Tiles incorrectly capped");
   }
   ScrollViewer.SetVerticalScrollBarVisibility(AlbumTracks,initialBar);Width=initialWidth;SetAlbumTrackView(true,false);await Bounds(AlbumTracks,"tracks");for(int variant=0;variant<3;variant++){
    mode.SelectedIndex=variant;gap.SelectedIndex=variant;LayoutAlbums(920);AlbumTracks.UpdateLayout();await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    var tile=(ListBoxItem)AlbumTracks.ItemContainerGenerator.ContainerFromIndex(0);var artistLabel=Children<TextBlock>(tile).First(x=>System.Windows.Data.BindingOperations.GetBinding(x,TextBlock.TextProperty)?.Path.Path=="Artist");var titleLabel=Children<TextBlock>(tile).First(x=>Equals(x.Tag,"TrackHoverTitle"));
    if(titleLabel.IsVisible!=(variant==0)||artistLabel.IsVisible!=(variant!=2)||Children<TextBlock>(tile).Any(x=>System.Windows.Data.BindingOperations.GetBinding(x,TextBlock.TextProperty)?.Path.Path=="Duration"))throw new Exception("Album tracks density/caption regression");
    tile.IsSelected=true;var face=(Border)tile.Template.FindName("TileSurface",tile);if(face.BorderBrush is not SolidColorBrush {Color.A:0}||face.Background is not SolidColorBrush {Color.A:0}||tile.FocusVisualStyle==null)throw new Exception("Track selection/focus treatment");Capture(tile,"track-density-"+variant);
   }
  }finally{appearance.Close();}
 }
 static IEnumerable<T> Children<T>(DependencyObject node)where T:DependencyObject{for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){var child=VisualTreeHelper.GetChild(node,i);if(child is T hit)yield return hit;foreach(var sub in Children<T>(child))yield return sub;}}
}