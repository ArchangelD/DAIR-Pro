using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace DAIRPro;
public partial class MiniPlayerWindow : StudioDialog
{
 protected override bool FollowAlbumAppearance=>false;
 public static readonly DependencyProperty SegmentStartProperty=DependencyProperty.Register(nameof(SegmentStart),typeof(double),typeof(MiniPlayerWindow),new PropertyMetadata(double.NaN));
 public static readonly DependencyProperty SegmentEndProperty=DependencyProperty.Register(nameof(SegmentEnd),typeof(double),typeof(MiniPlayerWindow),new PropertyMetadata(double.NaN));
 public double SegmentStart{get=>(double)GetValue(SegmentStartProperty);set=>SetValue(SegmentStartProperty,value);}
 public double SegmentEnd{get=>(double)GetValue(SegmentEndProperty);set=>SetValue(SegmentEndProperty,value);}
 bool refreshing,seekPlaybackActive;internal bool SuppressExit,Seeking;WaveformPresenter? seekWave;
 ImageSource? coverSource;int coverPixelSize; ArtworkDissolve? miniDissolve; string miniArtIdentity="";
 readonly SeekGesture seekGesture;GlassWaterMotion? miniWordmarkMotion;string? displayedLogoStyle;
 readonly Preferences preferences;readonly Action<bool> pinned,seekState;readonly Action<double> seek,volume;readonly Action returnToMain,exit;readonly Func<Task> openCover;
 internal MiniPlayerWindow(Preferences p,Action play,Action previous,Action next,Action mute,Action<double> volume,Action<double> seek,Action<bool> seekState,Action<bool> pinned,Action returnToMain,Action exit,Func<Task> openCover,RoutedEventHandler themes,Action? audioPath=null,Action? stop=null)
 {
  preferences=p;this.volume=volume;this.seek=seek;this.seekState=seekState;this.pinned=pinned;this.returnToMain=returnToMain;this.exit=exit;this.openCover=openCover;
  InitializeComponent();miniWordmarkMotion=new(this,MiniWordmarkArt,()=>preferences);AudioPathButton.Click+=(_,_)=>{OptionsPopup.IsOpen=false;audioPath?.Invoke();};FormatText.Cursor=Cursors.Hand;FormatText.MouseLeftButtonUp+=(_,_)=>audioPath?.Invoke();WindowStartupLocation=WindowStartupLocation.Manual;
  WidgetContents.SizeChanged+=(_,_)=>{UpdateMiniClip();RendererRadius(Surface.CornerRadius.TopLeft);};
  WidgetPlacement.Attach(this,HeaderGrip);
  StopButton.Click+=(_,_)=>stop?.Invoke();PlayButton.Click+=(_,_)=>play();PreviousButton.Click+=(_,_)=>previous();NextButton.Click+=(_,_)=>next();MuteButton.Click+=(_,_)=>mute();ReturnButton.Click+=(_,_)=>returnToMain();ThemeButton.Click+=(_,e)=>{OptionsPopup.IsOpen=false;themes(OptionsButton,e);};
  Volume.ValueChanged+=(_,e)=>{if(!refreshing){volume(e.NewValue);VolumeText.Text=$"{e.NewValue/100:P0}";}};
  Volume.PreviewMouseWheel+=(_,e)=>{Volume.Value=Math.Clamp(Volume.Value+(e.Delta>0?3:-3),0,100);e.Handled=true;};
  var seekFeedback=new SeekFeedback(Seek,preferences);seekGesture=new(Seek,value=>{if(!refreshing)seek(value);},value=>{Seeking=value;seekState(value);SetSeekMotion(seekPlaybackActive&&!Seeking);seekFeedback.SetActive(value);});
  Seek.PreviewKeyUp+=(_,e)=>{if(e.Key is Key.Left or Key.Right or Key.Home or Key.End)seek(Seek.Value);};
  Deactivated+=(_,_)=>seekGesture.End();
  PreviewKeyDown+=(_,e)=>{if(e.Key==Key.M && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;returnToMain();}else if(e.Key==Key.Space && e.OriginalSource is not System.Windows.Controls.Button){e.Handled=true;play();}};
  Closing+=OnMiniClosing;SourceInitialized+=(_,_)=>{ApplyTheme(p);UpdateCover(coverSource,true);};DpiChanged+=(_,_)=>UpdateCover(coverSource,true);ApplyTheme(p);
 }
 void OnMiniClosing(object? sender,CancelEventArgs e){seekGesture.End();SetSeekMotion(false);if(!SuppressExit){e.Cancel=true;Dispatcher.BeginInvoke(exit);}}
 void SetSeekMotion(bool playing){Seek.ApplyTemplate();seekWave??=Seek.Template.FindName("WaveVisual",Seek) as WaveformPresenter;seekWave?.ApplyPlaybackMotion(playing,preferences);}
 void Exit_Click(object sender,RoutedEventArgs e)=>Close();
 void Options_Click(object sender,RoutedEventArgs e)=>OptionsPopup.IsOpen=!OptionsPopup.IsOpen;
 void Pin_Click(object sender,RoutedEventArgs e){Topmost=!Topmost;pinned(Topmost);UpdatePin();}
 void UpdatePin(){PinButton.Foreground=(Brush)FindResource(Topmost?"Accent":"Muted");PinButton.ToolTip=Topmost?Localizer.Phrase("Открепить от переднего плана","Unpin from top"):Localizer.T("Закрепить поверх окон");}
 async void Cover_MouseDown(object sender,MouseButtonEventArgs e){if(e.ClickCount==2){e.Handled=true;await openCover();}}
 void UpdateCover(ImageSource? source,bool force=false,string? identity=null)
 {
  int pixels=Math.Max(1,(int)Math.Round(CoverFrame.Width*VisualTreeHelper.GetDpi(this).DpiScaleX));
  if(!force && ReferenceEquals(source,coverSource) && pixels==coverPixelSize)return;
  bool changed=identity is not null && identity!=miniArtIdentity && !force; if(identity is not null)miniArtIdentity=identity;
  void Show(ImageSource? image)=>(miniDissolve??=new ArtworkDissolve(Cover,PreviousMiniCover,preferences,true)).Show(image,miniArtIdentity,changed);
  coverSource=source;coverPixelSize=pixels;
  if(source is not BitmapSource bitmap || bitmap.PixelWidth<=pixels && bitmap.PixelHeight<=pixels){Show(source);return;}
  // A widget-only thumbnail, filtered once at its actual screen size. The full cover stays untouched.
  double scale=Math.Min(1,(double)pixels/Math.Min(bitmap.PixelWidth,bitmap.PixelHeight));
  int width=Math.Max(1,(int)Math.Round(bitmap.PixelWidth*scale)),height=Math.Max(1,(int)Math.Round(bitmap.PixelHeight*scale));
  var drawing=new DrawingVisual();RenderOptions.SetBitmapScalingMode(drawing,BitmapScalingMode.HighQuality);
  using(var context=drawing.RenderOpen())context.DrawImage(bitmap,new Rect(0,0,width,height));
  var thumbnail=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);thumbnail.Render(drawing);thumbnail.Freeze();Show(thumbnail);
 }
 void UpdateMiniClip(){double r=Math.Max(0,Surface.CornerRadius.TopLeft-1);WidgetContents.Clip=r>0&&WidgetContents.ActualWidth>0&&WidgetContents.ActualHeight>0?new RectangleGeometry(new Rect(WidgetContents.RenderSize),r,r):null;}
 internal override void RefreshWindowCorners(){if(WindowState==WindowState.Minimized)return;double r=WindowState==WindowState.Normal?WindowCorners.Radius(preferences.WindowRounding,32):0;Surface.CornerRadius=new CornerRadius(r);UpdateMiniClip();RendererRadius(r);}
 bool miniBackdrop;
 void RefreshMiniBackgroundLayers(){
  var p=preferences;bool glass=p.Theme=="glass"&&!SystemParameters.HighContrast;
  bool active=miniBackdrop&&WindowBackdrop.Requested(Appearance.EffectiveWindowTransparency(p));double factor=active?WindowBackdrop.Factor(Appearance.EffectiveWindowTransparency(p)):1;
  bool layer=active&&(p.Theme=="album"&&AlbumBackground.Source!=null||PaletteSurface.Visibility==Visibility.Visible&&p.Theme!="breath");
  var baseColor=glass&&miniBackdrop?Color.FromArgb((byte)Math.Round(p.GlassOpacity*255),21,21,21):p.Theme=="graphite"?Color.FromRgb(24,25,28):Color.FromRgb(23,23,23);
  baseColor.A=(byte)Math.Round(baseColor.A*(layer?.10:factor));if(Surface.Background is not SolidColorBrush old||old.Color!=baseColor)Surface.Background=new SolidColorBrush(baseColor);
  PaletteSurface.Opacity=(p.Theme=="breath"?.36:1)*factor;AlbumBackground.Opacity=factor;AlbumShade.Opacity=factor;
  // Options popup uses the shared HaloPopupGlass dynamic material.
 }
 internal void ApplyTheme(Preferences p)
 {
  bool glass=p.Theme=="glass"&&!SystemParameters.HighContrast;bool want=glass||WindowBackdrop.Requested(Appearance.EffectiveWindowTransparency(p));var hwnd=new System.Windows.Interop.WindowInteropHelper(this).Handle;
  if(hwnd!=IntPtr.Zero)miniBackdrop=ApplyRendererBackdrop(want,Surface.CornerRadius.TopLeft,()=>{miniBackdrop=SpecializedCompositionHost?.Visible==true;RefreshMiniBackgroundLayers();});
  Background=Brushes.Transparent;
  AlbumBackground.Visibility=p.Theme=="album"&&!SystemParameters.HighContrast?Visibility.Visible:Visibility.Collapsed;
  AlbumShade.Visibility=p.Theme=="album"&&!SystemParameters.HighContrast?Visibility.Visible:Visibility.Collapsed;
  RefreshMiniBackgroundLayers();RefreshWindowCorners();Topmost=p.MiniAlwaysOnTop;UpdatePin();
 }
 internal void SyncWordmark(Point4D tint){
  var style=preferences.HeaderLogoStyle;
  if(displayedLogoStyle!=style){
   displayedLogoStyle=style;bool plain=style=="plain";
   MiniWordmarkArt.Source=plain?null:HeaderWordmarks.Get(style);
   MiniWordmarkArt.Visibility=plain?Visibility.Collapsed:Visibility.Visible;
   MiniPlainLogo.Visibility=plain?Visibility.Visible:Visibility.Collapsed;
  }
  MiniWordmark.Visibility=preferences.ShowHeaderLogo?Visibility.Visible:Visibility.Collapsed;
  miniWordmarkMotion?.SetTint(tint);miniWordmarkMotion?.Refresh();
 }
 Brush? miniPaletteBrush; Effect? miniPaletteEffect;string? miniPaletteTheme;
 internal void ApplyPalette(string theme,Brush? brush,Effect? effect){
  if(SystemParameters.HighContrast){brush=null;effect=null;theme="graphite";}
  if(theme==miniPaletteTheme&&ReferenceEquals(brush,miniPaletteBrush)&&ReferenceEquals(effect,miniPaletteEffect))return;
  miniPaletteTheme=theme;miniPaletteBrush=brush;miniPaletteEffect=effect;
  PaletteSurface.Effect=effect;
  if(brush is ImageBrush bitmap){var fill=new ImageBrush(bitmap.ImageSource){Stretch=Stretch.Fill};fill.Freeze();PaletteSurface.Background=fill;}
  else PaletteSurface.Background=brush??(effect is not null?Brushes.Black:null);
  PaletteSurface.Visibility=brush is not null||effect is not null?Visibility.Visible:Visibility.Collapsed;
  RefreshMiniBackgroundLayers();
 }
 internal void Refresh(Track? track,ImageSource? cover,ImageSource? background,WaveformData? wave,double position,double duration,bool playing,bool playEnabled,double level,bool? playbackReady=null)
 {
  refreshing=true;
  try
  {
   TrackTitle.Active=playing;StopButton.IsEnabled=track is not null;TrackTitle.Text=track?.Title??Localizer.T("Выбери музыку");TrackTitle.ToolTip=TrackTitle.Text;Artist.Text=track?.Artist??"";Artist.ToolTip=Artist.Text;FormatText.Text=track is null?"FLAC · WAV · Hi-Res":track.Resolution;FormatText.ToolTip=track is null?FormatText.Text:track.Format+" · "+track.Resolution;UpdateCover(cover,identity:track?.Identity);if(!ReferenceEquals(AlbumBackground.Source,background)){AlbumBackground.Source=background;RefreshMiniBackgroundLayers();}
   PlayButton.Content=playing?"\uE769":"\uE768";PlayButton.IsEnabled=playEnabled;
   seekPlaybackActive=playbackReady??playing;SetSeekMotion(seekPlaybackActive&&!Seeking);Seek.Maximum=Math.Max(1,duration);Seek.Tag=wave;if(!Seeking)Seek.Value=Math.Clamp(position,0,Seek.Maximum);
   PositionText.Text=Library.Time(Seeking?Seek.Value:position);DurationText.Text=Library.Time(duration);
   Volume.Value=level*100;VolumeText.Text=$"{level:P0}";MuteButton.Content=level==0?"\uE74F":"\uE767";
  }
  finally{refreshing=false;}
 }
}

