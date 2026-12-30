using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DAIRPro;

public partial class MainWindow
{
 Popup? themePicker;
 StudioCompositionHost? themePickerCompositionHost;
 Action? refreshThemePickerMaterial;
 System.Windows.Threading.DispatcherTimer? themeMotionTimer;
 internal static bool IsAnimatedThemePreview(string id)=>Appearance.IsLivingPalette(id)||Appearance.IsAmbientPalette(id)||id=="breath";
 internal static double ThemePreviewPhase(string id,double seconds)
 {
  // Same overall travel time and acceleration as the production WPF clocks.
  // Cinema pauses at the end of its production one-shot before replaying it.
  static double Ease(double t,double a,double d)
  {
   double speed=1/(1-(a+d)/2);
   return t<a?speed*t*t/(2*a):t>1-d?1-speed*(1-t)*(1-t)/(2*d):speed*(t-a/2);
  }
  if(id=="cinema")return Ease(Math.Min(1,seconds%(CinemaCueSeconds+1.25)/CinemaCueSeconds),.13,.15);
  if(id=="breath")return 0; // It has no oscillator; playback energy supplies its phase.
  double period=id switch{"live"=>LivingCycleSeconds,"live-pulse"=>LivingFastCycleSeconds,"aurora"=>AuroraTravelSeconds,_=>CinemaGlowSeconds};
  double pos=seconds%(2*period)/period;
  double ratio=Appearance.IsLivingPalette(id)?.15:.20;
  return Ease(pos<=1?pos:2-pos,ratio,ratio);
 }
 static bool HasVisibleArtwork(Image image,Visual surface)
 {
  return image.Source is BitmapSource && IsPickerVisualVisible(image,surface);
 }
 static bool IsPickerVisualVisible(FrameworkElement image,Visual surface)
 {
  if(!image.IsVisible||image.ActualWidth<8||image.ActualHeight<8)return false;
  var bounds=new Rect(image.RenderSize);
  for(Visual part=image;!ReferenceEquals(part,surface);)
  {
   if(VisualTreeHelper.GetParent(part) is not Visual parent)return false;
   bounds=part.TransformToAncestor(parent).TransformBounds(bounds);
   if(parent is FrameworkElement element&&(element.ClipToBounds||element is ScrollContentPresenter||ReferenceEquals(element,surface)))
   {
    bounds.Intersect(new Rect(element.RenderSize));
    if(bounds.IsEmpty||bounds.Width<6||bounds.Height<6)return false;
   }
   part=parent;
  }
  return true;
 }

 BitmapSource[] VisibleThemeArtwork(UIElement anchor)
 {
  if(Window.GetWindow(anchor) is MiniPlayerWindow mini)
   return HasVisibleArtwork(mini.Cover,mini)?[(BitmapSource)mini.Cover.Source]:[];
  var images=new List<BitmapSource>(3);
  void Add(Image image)
  {
   if(images.Count<3 && HasVisibleArtwork(image,MainContents) && image.Source is BitmapSource bitmap && !images.Contains(bitmap))images.Add(bitmap);
  }
  Add(CoverImage);
  Add(AlbumHeaderCover);
  foreach(var image in Children<Image>(MainContents))
  {
   if(images.Count==3)break;
   if(image.DataContext is Track or AlbumCard)Add(image);
  }
  return images.ToArray();
 }
 void ShowThemePicker(UIElement target)
 {
  if(themePicker is {IsOpen:true} open){open.IsOpen=false;return;}
  var popup=new Popup{PlacementTarget=target,Placement=PlacementMode.Bottom,AllowsTransparency=true,StaysOpen=false,PopupAnimation=PopupAnimation.None,VerticalOffset=5};
  var selected=preferences.Theme;
  var workArea=SystemParameters.WorkArea;
  var columns=workArea.Width<505?2:3;
  var root=new DockPanel{Width=Math.Clamp(workArea.Width-48,265,480),LastChildFill=true};
  var header=new TextBlock{Text=Localizer.Phrase("Темы оформления","Appearance themes"),FontWeight=FontWeights.SemiBold,FontSize=18,Margin=new(4,1,4,10)};
  DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  var settings=new Button{Content=Localizer.T("Настройки оформления…"),HorizontalContentAlignment=HorizontalAlignment.Left,Margin=new(0,5,0,0),Padding=new(4,8,4,8)};
  settings.SetResourceReference(Control.ForegroundProperty,"HaloInk");DockPanel.SetDock(settings,Dock.Bottom);root.Children.Add(settings);
  var gallery=new UniformGrid{Columns=columns};var scroll=new ScrollViewer{Content=gallery,MaxHeight=Math.Clamp(workArea.Height-170,180,520),HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  scroll.SetResourceReference(Control.ForegroundProperty,"HaloInk");root.Children.Add(scroll);
  var surface=new Border{Style=(Style)FindResource("HaloPopupSurface"),Padding=new(11),Child=root};header.SetResourceReference(TextBlock.ForegroundProperty,"HaloInk");
  System.Windows.Documents.TextElement.SetFontFamily(surface,new FontFamily("Segoe UI"));
  KeyboardNavigation.SetTabNavigation(surface,KeyboardNavigationMode.Cycle);
  HaloPopupGlass.SetEnabled(surface,false);popup.Child=surface;if(!SystemParameters.HighContrast)surface.Background=HaloSurface.Fill(HaloPaletteTint??HaloSurface.Tint(DialogBackdrop),.68*WindowBackdrop.PopupFactor(DialogWindowTransparency));
  StudioCompositionHost? material=null;bool attemptedMaterial=false;var clearMaterial=new SolidColorBrush(Color.FromArgb(1,0,0,0));clearMaterial.Freeze();
  void BackgroundForHost(){
   if(material?.Visible==true){if(!ReferenceEquals(surface.Background,clearMaterial))surface.Background=clearMaterial;}
   else if(!SystemParameters.HighContrast)surface.Background=HaloSurface.Fill(HaloPaletteTint??HaloSurface.Tint(DialogBackdrop),.68*WindowBackdrop.PopupFactor(DialogWindowTransparency));
  }
  void RefreshMaterial(){
   if(!popup.IsOpen||!ReferenceEquals(themePicker,popup))return;
   if(Window.GetWindow(target) is Window window&&window.Opacity<=.01)return;
   if(material==null&&!attemptedMaterial&&!SystemParameters.HighContrast){attemptedMaterial=true;material=StudioCompositionHost.TryCreatePopup(surface,()=>popup.IsOpen,BackgroundForHost);themePickerCompositionHost=material;}
   if(material!=null){
    var tint=HaloPaletteTint??HaloSurface.Tint(DialogBackdrop);
    double opacity=(DialogGlassEnabled?Math.Clamp(DialogGlassOpacity*.7,.58,.76):.66)*WindowBackdrop.PopupFactor(DialogWindowTransparency);
    material.SetPopupAppearance(HaloSurface.Mix(tint,17,.16,opacity),preferences.ThemePickerBlur,surface.CornerRadius.TopLeft,!SystemParameters.HighContrast);
    BackgroundForHost();
   }
  }
  // The actual Popup HWND appears only after Opened. The compositor material
  // is below that HWND; the normal WPF border still owns hit testing and UI.
  popup.Opened+=(_,_)=>Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(RefreshMaterial));
  refreshThemePickerMaterial=RefreshMaterial;
  void ClosePicker(){surface.Visibility=Visibility.Hidden;material?.Dispose();material=null;popup.IsOpen=false;target.Focus();}
  settings.Click+=(_,_)=>{ClosePicker();OpenAppearance();};
  Button? initial=null;
  var tiles=new List<Button>();
  var previews=new List<(string Id,Image Preview)>();
  BitmapSource[]? priorArtwork=null;
  BitmapSource? priorBackdrop=null;
  (Size Layout,Rect Cover,double Brightness,double Glass,double WindowTransparency,bool Motion,bool HighContrast) priorStyle=default;
  Dictionary<string,BitmapSource>? backdrops=null;
  var animations=new Dictionary<string,(Func<double,BitmapSource> Render,Dictionary<int,ImageSource> Frames)>();
  const int phaseSteps=32;
  var since=System.Diagnostics.Stopwatch.StartNew();
  var motion=new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(1000d/12)};
  bool CanMove(string id)=>IsAnimatedThemePreview(id)&&(priorBackdrop is not null||id is not ("live" or "live-pulse" or "breath"));
  ImageSource? visibleCover=null;
  ImageSource[] visibleOther=[];
  void DrawMotionFrames()
  {
   if(!popup.IsOpen || !InterfaceMotion.Enabled(preferences))return;
   var seconds=since.Elapsed.TotalSeconds;
   foreach(var (id,preview) in previews)
   {
    if(!CanMove(id) || !IsPickerVisualVisible(preview,scroll))continue;
    double energy=id=="breath"?ReadCoverBreathingEnergy(preferences.Theme=="breath"):ThemePreviewPhase(id,seconds);
    int frame=Math.Clamp((int)Math.Round(energy*phaseSteps),0,phaseSteps);
    if(!animations.TryGetValue(id,out var animation))
    {
     // Reuse the production shader and its configured surface. Only the time
     // uniform changes; a phase already rendered this opening is reused.
     animation=(CreateThemeBackdropRenderer(id,priorBackdrop,null,150,100,false),new Dictionary<int,ImageSource>());
     animations[id]=animation;
    }
    if(!animation.Frames.TryGetValue(frame,out var picture))
    {
     double phase=frame/(double)phaseSteps;
     picture=ThemePreview.Make(animation.Render(phase),visibleCover!,visibleOther,id=="breath"?BreathingCoverScale(phase):1);
     animation.Frames.Add(frame,picture);
    }
    if(!ReferenceEquals(preview.Source,picture))preview.Source=picture;
   }
  }
  void UpdateMotionClock()
  {
   bool allowed=popup.IsOpen && InterfaceMotion.Enabled(preferences);
   var visibleModes=allowed?previews.Where(item=>CanMove(item.Id)&&IsPickerVisualVisible(item.Preview,scroll)).ToArray():[];
   SetBassPreviewVisible(visibleModes.Any(item=>item.Id=="breath"));
   bool run=visibleModes.Length>0;
   if(run && !motion.IsEnabled){since.Start();motion.Start();}
   else if(!run && motion.IsEnabled){motion.Stop();since.Stop();}
  }
  motion.Tick+=(_,_)=>DrawMotionFrames();
  scroll.ScrollChanged+=(_,_)=>UpdateMotionClock();
  void RefreshArtwork()
  {
   var visible=VisibleThemeArtwork(target);
   // The applied window derives its background from the inspector artwork;
   // library thumbnails remain visible as content, but must not tint a theme
   // if no inspector artwork is actually selected.
   var actual=Window.GetWindow(target) is MiniPlayerWindow mini?mini.Cover.Source as BitmapSource:CoverImage.Source as BitmapSource;
   var layout=MainContents.RenderSize;
   var coverRect=CoverFrame.IsVisible?new Rect(CoverFrame.TranslatePoint(new Point(),MainContents),CoverFrame.RenderSize):Rect.Empty;
   var style=(layout,coverRect,preferences.BackgroundBrightness,preferences.GlassOpacity,preferences.WindowTransparency,InterfaceMotion.Enabled(preferences),SystemParameters.HighContrast);
   bool regenerate=backdrops is null||!ReferenceEquals(actual,priorBackdrop)||style!=priorStyle;
   if(!regenerate && priorArtwork is not null && priorArtwork.SequenceEqual(visible))return;
   priorArtwork=visible;priorBackdrop=actual;priorStyle=style;
   if(regenerate)
   {
    int w=192,h=128;
    var album=actual is not null && !style.Item7?new AlbumBackdrop(actual):null;
    backdrops=previews.ToDictionary(item=>item.Id,item=>RenderThemeBackdrop(item.Id,actual,album,w,h,style.Item6,style.Item7));
   }
   animations.Clear();
   if(regenerate){since.Restart();if(!motion.IsEnabled)since.Stop();}
   var cover=visibleCover=ThemePreview.TakeArtwork(visible.FirstOrDefault());
   var other=visibleOther=visible.Skip(1).Select(ThemePreview.TakeArtwork).ToArray();
   foreach(var (id,preview) in previews)preview.Source=ThemePreview.Make(backdrops![id],cover,other);
  }
  foreach(var theme in Appearance.Themes)
  {
   string label=Appearance.Label(theme.Id);bool active=selected==theme.Id;
   var tile=new Button{Margin=new(1),Padding=new(1),HorizontalContentAlignment=HorizontalAlignment.Stretch,Tag=theme.Id,ToolTip=theme.Id=="glass"?label+System.Environment.NewLine+Localizer.Phrase("Размытие под окном зависит от рабочего стола Windows","The blur behind the window depends on the Windows desktop"):label};
   AutomationProperties.SetName(tile,label);
   AutomationProperties.SetItemStatus(tile,active?Localizer.Phrase("Выбрана","Selected"):"");
      var preview=new Image{Height=100,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Stretch,IsHitTestVisible=false};
   previews.Add((theme.Id,preview));
   var caption=new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,FontSize=13,LineHeight=15,Margin=new(0,6,0,0)};
   caption.SetResourceReference(TextBlock.ForegroundProperty,"HaloInk");
   var stack=new StackPanel();stack.Children.Add(preview);stack.Children.Add(caption);
   var frame=new Border{Child=stack,CornerRadius=new(7),BorderThickness=active?new(2):new(1),Padding=new(4),MinHeight=148};
   frame.BorderBrush=Brushes.Transparent; // Keep existing tile geometry; selection is indicated by the check badge.
   if(active)
   {
    var imageFrame=new Grid();stack.Children.Remove(preview);stack.Children.Insert(0,imageFrame);imageFrame.Children.Add(preview);
    var mark=new TextBlock{Text="✓",Foreground=Brushes.Black,FontWeight=FontWeights.Bold,FontSize=11,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    var badge=new Border{Child=mark,CornerRadius=new(8),Width=16,Height=16,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new(4)};
    badge.SetResourceReference(Border.BackgroundProperty,"Accent");imageFrame.Children.Add(badge);initial=tile;
   }
   tile.Content=frame;tile.Click+=async(_,_)=>{ClosePicker();await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.Render);ThemeScreenCapture.FlushComposition();ChangeTheme(theme.Id);};
   tiles.Add(tile);gallery.Children.Add(tile);
  }
  surface.PreviewKeyDown+=(_,eventArgs)=>
  {
   if(eventArgs.Key==Key.Escape){eventArgs.Handled=true;ClosePicker();return;}
   int index=tiles.FindIndex(tile=>tile.IsKeyboardFocusWithin);
   if(index<0)return;
   int next=eventArgs.Key switch{Key.Left=>index-1,Key.Right=>index+1,Key.Up=>index-columns,Key.Down=>index+columns,Key.Home=>0,Key.End=>tiles.Count-1,_=>-1};
   if(next<0||next>=tiles.Count)return;
   eventArgs.Handled=true;tiles[next].Focus();tiles[next].BringIntoView();
  };
  popup.Opened+=(_,_)=>Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(()=>
  {
   if(!popup.IsOpen)return;
   var tile=initial??tiles[0];tile.Focus();tile.BringIntoView();
   UpdateMotionClock();
  }));
  var artworkRefresh=new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(250)};
  artworkRefresh.Tick+=(_,_)=>{RefreshArtwork();UpdateMotionClock();RefreshMaterial();};
  popup.Closed+=(_,_)=>{material?.Dispose();material=null;if(ReferenceEquals(themePicker,popup)){themePickerCompositionHost=null;refreshThemePickerMaterial=null;}artworkRefresh.Stop();motion.Stop();since.Stop();animations.Clear();SetBassPreviewVisible(false);if(ReferenceEquals(themePicker,popup)){themePicker=null;themeMotionTimer=null;}};
  themePicker=popup;themeMotionTimer=motion;since.Stop();RefreshArtwork();popup.IsOpen=true;artworkRefresh.Start();
 }
}

internal static class ThemePreview
{
 internal const double Width=96,Height=64;
 internal static readonly Rect MainArtworkRect=new(12,14,33,33);
 internal static Point ArtworkCenter=>new(MainArtworkRect.X+MainArtworkRect.Width/2,MainArtworkRect.Y+MainArtworkRect.Height/2);
 internal static Rect BreathingGlowRect(int width,int height,double relativeSpread)
 {
  var bounds=MainArtworkRect;
  bounds.Inflate(bounds.Width*relativeSpread,bounds.Height*relativeSpread);
  return new Rect(bounds.X*width/Width,bounds.Y*height/Height,bounds.Width*width/Width,bounds.Height*height/Height);
 }
 internal static ImageSource TakeArtwork(BitmapSource? source)
 {
  if(source is not null && source.PixelWidth>0 && source.PixelHeight>0)
  {
   double scale=180d/Math.Max(source.PixelWidth,source.PixelHeight);
   if(scale>=1)return source;
   var thumb=new TransformedBitmap(source,new ScaleTransform(scale,scale));thumb.Freeze();return thumb;
  }
  var art=new DrawingGroup();using(var d=art.Open())
  {
   d.DrawRectangle(new SolidColorBrush(Color.FromRgb(43,48,57)),null,new Rect(0,0,48,48));
   var ink=new SolidColorBrush(Color.FromRgb(164,172,184));var stroke=new Pen(ink,2.4);
   d.DrawLine(stroke,new Point(22,16),new Point(22,32));d.DrawLine(stroke,new Point(22,16),new Point(32,13));
   d.DrawEllipse(ink,null,new Point(19,33),4,3);
  }
  art.Freeze();return new DrawingImage(art);
 }

 internal static ImageSource Make(BitmapSource backdrop,ImageSource cover,IReadOnlyList<ImageSource> other,double coverScale=1)
 {
  var bounds=new Rect(0,0,Width,Height);
  var group=new DrawingGroup();using(var d=group.Open())
  {
   d.PushClip(new RectangleGeometry(bounds,8,8));
   d.DrawImage(backdrop,bounds);
   var art=MainArtworkRect;
   if(coverScale!=1)d.PushTransform(new ScaleTransform(coverScale,coverScale,ArtworkCenter.X,ArtworkCenter.Y));
   d.PushClip(new RectangleGeometry(art,3,3));
   d.DrawRectangle(new ImageBrush(cover){Stretch=Stretch.UniformToFill},null,art);d.Pop();
   if(coverScale!=1)d.Pop();
   var ink=SystemParameters.HighContrast?SystemColors.WindowTextBrush:new SolidColorBrush(Color.FromArgb(204,239,243,248));
   var line=SystemParameters.HighContrast?SystemColors.WindowTextBrush:new SolidColorBrush(Color.FromArgb(101,219,232,248));
   d.DrawRoundedRectangle(ink,null,new Rect(51,25,34,2),1,1);
   d.DrawRoundedRectangle(line,null,new Rect(51,31,25,2),1,1);
   d.DrawRoundedRectangle(line,null,new Rect(51,37,29,2),1,1);
   d.DrawRoundedRectangle(line,null,new Rect(51,47,34,1.4),.7,.7);
   d.DrawRoundedRectangle(ink,null,new Rect(51,47,14,1.4),.7,.7);
   d.DrawGeometry(ink,null,Geometry.Parse("M68,50 L68,57 L74,53.5 Z"));
   for(int i=0;i<other.Count;i++)
   {
    var tile=new Rect(51+i*16,10,12,12);
    d.PushClip(new RectangleGeometry(tile,2,2));
    d.DrawRectangle(new ImageBrush(other[i]){Stretch=Stretch.UniformToFill},null,tile);d.Pop();
   }
   d.Pop();
  }
  group.Freeze();var image=new DrawingImage(group);image.Freeze();return image;
 }
}