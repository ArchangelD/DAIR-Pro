using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;
public partial class StudioDialog : Window
{
 MainWindow? appearanceOwner;
 static readonly DependencyProperty PanelTintProperty=DependencyProperty.Register("PanelTint",typeof(Color),typeof(StudioDialog),new PropertyMetadata(Color.FromRgb(27,27,27)));
 static readonly DependencyProperty LineTintProperty=DependencyProperty.Register("LineTint",typeof(Color),typeof(StudioDialog),new PropertyMetadata(Color.FromRgb(48,48,48)));
 readonly SolidColorBrush panel=new(Color.FromRgb(27,27,27)),line=new(Color.FromRgb(48,48,48));
 readonly ImageBrush albumFill=new(){Stretch=Stretch.Fill};
 bool appearanceClosed;
 protected virtual bool FollowAlbumAppearance=>true;
 internal MainWindow? AppearanceOwner=>appearanceOwner;
 internal ImageSource? SharedAlbumVisual=>albumFill.ImageSource;
 public StudioDialog()
 {
  // Implicit Window styles do not apply to subclasses such as these code-built dialogs.
  Style=(Style)Application.Current.FindResource(typeof(Window));
  Background=(Brush)Application.Current.FindResource("Bg");Foreground=(Brush)Application.Current.FindResource("Ink");
  // Dialog roots must let the shared window backdrop through. Keep per-window
  // mutable card brushes so existing cards also change without rebuilding UI.
  if(FollowAlbumAppearance)
  {
   // Header styles may freeze constant brush resources. Expressions keep these
   // shared card brushes live even when a DataGrid header seals its style.
   BindingOperations.SetBinding(panel,SolidColorBrush.ColorProperty,new Binding{Source=this,Path=new PropertyPath(PanelTintProperty)});
   BindingOperations.SetBinding(line,SolidColorBrush.ColorProperty,new Binding{Source=this,Path=new PropertyPath(LineTintProperty)});
   Resources["Bg"]=Brushes.Transparent;Resources["Panel"]=panel;Resources["Line"]=line;
  }
  // Ordinary studio dialogs use a real per-pixel WPF overlay over a separate live compositor material.
  WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
  FontFamily=new FontFamily("Segoe UI");FontSize=13;WindowStartupLocation=WindowStartupLocation.CenterOwner;
  Icon=new BitmapImage(new Uri("pack://application:,,,/Assets/DAIRPro.ico",UriKind.Absolute));
  SourceInitialized+=(_,_)=>{try{int dark=1;DwmSetWindowAttribute(new WindowInteropHelper(this).Handle,20,ref dark,sizeof(int));}catch{}OuterWindowMaterial.DisableNativeFrame(this);if(!SettingsStudio&&WindowStyle==WindowStyle.None)RefreshAppearance();};
  Loaded+=(_,_)=>{EnsureUnifiedCaption();RefreshAppearance();RefreshWindowCorners();};
  StateChanged+=(_,_)=>RefreshWindowCorners();DpiChanged+=(_,_)=>RefreshWindowCorners();SizeChanged+=(_,_)=>{if(this is not MiniPlayerWindow){ClipStudioCornerSurface(StudioRadius);compositionHost?.SetRadius(StudioRadius);rendererBackdrop?.Radius(StudioRadius);}};
  Closed+=(_,_)=>{appearanceClosed=true;compositionHost?.Dispose();compositionHost=null;DetachAppearance();albumFill.ImageSource=null;};
 }
 // Explicitly present an owned modeless window after the layered glass host
 // has been initialized. Keep ordinary stacking, never permanent Topmost.
 internal void PresentModeless()
 {
  if(!IsVisible)Show();
  if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
  var hwnd=new WindowInteropHelper(this).Handle;
  if(hwnd!=IntPtr.Zero)SetModelessWindowPosition(hwnd,IntPtr.Zero,0,0,0,0,0x0243); // SHOWWINDOW | NOOWNERZORDER | NOSIZE | NOMOVE
  Activate();
  compositionHost?.Synchronize();
 }
 [DllImport("user32.dll",EntryPoint="SetWindowPos")] static extern bool SetModelessWindowPosition(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
 internal void RefreshAppearance()
 {
  if(!FollowAlbumAppearance || appearanceClosed)return;
  Window? owner=Owner;while(owner is not null && owner is not MainWindow)owner=owner.Owner;
  var main=owner as MainWindow ?? Application.Current.MainWindow as MainWindow;
  if(!ReferenceEquals(main,appearanceOwner))
  {
   DetachAppearance();appearanceOwner=main;
   if(main is not null){main.DialogAppearanceChanged+=ApplyAppearance;main.Closed+=OwnerClosed;}
  }
  ApplyAppearance();
 }
 void OwnerClosed(object? sender,EventArgs e){DetachAppearance();albumFill.ImageSource=null;}
 void DetachAppearance()
 {
  if(appearanceOwner is not {} main)return;
  main.DialogAppearanceChanged-=ApplyAppearance;main.Closed-=OwnerClosed;appearanceOwner=null;
 }
 internal bool UsesHaloMaterial=>SettingsStudio||this is AppearanceWindow or OutputSettings or DeviceProfilesWindow or EqualizerWindow or EqComparisonWindow or PresetCatalogWindow or AudioPathWindow or TrackPassportWindow or PlaybackDiagnosticsWindow or MissingCoverWindow or ArtworkWindow;
 System.Windows.Controls.Grid? materialFrame;bool nativeGlass,requestedGlass;
 internal bool SettingsStudio=>this is not (MiniPlayerWindow or FileBrowserWindow or AudioPathWindow);
 StudioCompositionHost? compositionHost;
 bool hostAttempted;RendererBackdrop? rendererBackdrop;
 internal StudioCompositionHost? SpecializedCompositionHost=>rendererBackdrop?.Host;
 protected bool ApplyRendererBackdrop(bool wanted,double radius,Action onChanged,Color? tint=null){if(new WindowInteropHelper(this).Handle==IntPtr.Zero)return false;rendererBackdrop??=new RendererBackdrop(this,onChanged);return rendererBackdrop.Apply(wanted,radius,tint);}
 protected void RendererRadius(double radius)=>rendererBackdrop?.Radius(radius);
 internal StudioCompositionHost? CompositionHost=>compositionHost;
 internal LinearGradientBrush? StudioTintBrush{get;private set;}
 double StudioRadius=>WindowState==WindowState.Normal&&!ForceSquareWindowCorners?WindowCorners.Radius(appearanceOwner?.DialogWindowRounding??(Application.Current.MainWindow as MainWindow)?.DialogWindowRounding??.5,32):0;
 void DisableOverlayNativeFrame(){
  var hwnd=new WindowInteropHelper(this).Handle;if(hwnd==IntPtr.Zero)return;
  try{int disable=1,none=unchecked((int)0xfffffffe);DwmSetWindowAttribute(hwnd,2,ref disable,4);DwmSetWindowAttribute(hwnd,33,ref disable,4);DwmSetWindowAttribute(hwnd,34,ref none,4);DwmSetWindowAttribute(hwnd,38,ref disable,4);}catch{}
 }
 void ApplyStudioSurface(){
  if(!SettingsStudio||materialFrame==null)return;
  Background=Brushes.Transparent;
  if(SystemParameters.HighContrast){materialFrame.Background=SystemColors.WindowBrush;return;}
  // Tiny alpha makes the interior interactive while the outside rounded
  // corner remains per-pixel transparent. The backdrop itself is ONLY on the host.
  materialFrame.Background=compositionHost?.Visible==true?new SolidColorBrush(Color.FromArgb(1,0,0,0)):new SolidColorBrush(StudioTintBrush?.GradientStops[0].Color is Color c?Color.FromRgb(c.R,c.G,c.B):Color.FromRgb(23,25,29));
 }

 void ApplyHaloMaterial(BitmapSource? image,Color tint,Brush baseFill){
  if(!UsesHaloMaterial){ApplyPlainBackdrop();return;}
  if(materialFrame==null && Content is FrameworkElement body){Content=null;materialFrame=new System.Windows.Controls.Grid();materialFrame.Children.Add(body);Content=materialFrame;materialFrame.SizeChanged+=(_,_)=>ClipStudioCornerSurface(StudioRadius);}
  if(materialFrame==null)return;
  bool hc=SystemParameters.HighContrast,wantGlass=!hc&&appearanceOwner?.DialogGlassEnabled==true;double amount=appearanceOwner?.DialogWindowTransparency??0;bool transparent=WindowBackdrop.Requested(amount),wantNative=wantGlass||transparent||SettingsStudio&&!hc;
  if(SettingsStudio){
   bool studioDense=this is MissingCoverWindow or ArtworkWindow;
   var studioTint=appearanceOwner?.HaloPaletteTint??tint;
   StudioTintBrush=HaloSurface.StudioTint(studioTint,studioDense?.86:Math.Clamp(.63+((appearanceOwner?.DialogGlassOpacity??.6)-.6)*.2,.54,.71));
   if(!hc&&!hostAttempted&&new WindowInteropHelper(this).Handle!=IntPtr.Zero){hostAttempted=true;compositionHost=StudioCompositionHost.TryCreate(this,ApplyStudioSurface);}
   compositionHost?.SetAppearance(StudioTintBrush.GradientStops[0].Color,WindowBackdrop.Factor(amount),StudioRadius,!hc);
   nativeGlass=compositionHost?.Active==true;
   ApplyStudioSurface();
   SetValue(PanelTintProperty,hc?SystemColors.WindowColor:HaloSurface.Mix(studioTint,31,.42,studioDense?.96:wantGlass?.73:.84));SetValue(LineTintProperty,hc?SystemColors.WindowTextColor:HaloSurface.Outline);
   return;
  }
  nativeGlass=ApplyRendererBackdrop(wantNative,StudioRadius,RefreshAppearance);
  if(hc){Background=Brushes.Transparent;materialFrame.Background=SystemColors.WindowBrush;SetValue(PanelTintProperty,SystemColors.WindowColor);SetValue(LineTintProperty,SystemColors.WindowTextColor);return;}
  bool dense=this is MissingCoverWindow or ArtworkWindow;double opacity=dense?.94:wantGlass?Math.Clamp(appearanceOwner!.DialogGlassOpacity,.55,.88):image!=null?.70:.79;
  var deep=appearanceOwner?.HaloPaletteTint;if(deep.HasValue && image==null)tint=deep.Value;
  if(nativeGlass && wantGlass)baseFill=Brushes.Transparent;
  else if(deep.HasValue)baseFill=new SolidColorBrush(deep.Value);
  materialFrame.Background=HaloSurface.Fill(tint,opacity);
  if(this is AppearanceWindow or OutputSettings or DeviceProfilesWindow && appearanceOwner?.HiFiAuroraTint is Color aurora){var cool=new LinearGradientBrush(HaloSurface.Mix(aurora,32,.72),HaloSurface.Mix(aurora,13,.44),65);cool.Freeze();materialFrame.Background=cool;}

  materialFrame.Background=WindowBackdrop.Combine(baseFill,materialFrame.Background,transparent&&nativeGlass?WindowBackdrop.Factor(amount):1);Background=Brushes.Transparent;
  SetValue(PanelTintProperty,HaloSurface.Mix(tint,31,.42,dense?.96:wantGlass?.73:.84));SetValue(LineTintProperty,HaloSurface.Outline);
 }
 void ApplyPlainBackdrop(){
  if(this is FileBrowserWindow)return; // its independently hosted palette visual has its own layer handling.
  double amount=appearanceOwner?.DialogWindowTransparency??0;bool want=WindowBackdrop.Requested(amount);
  if(new WindowInteropHelper(this).Handle!=IntPtr.Zero&&want!=requestedGlass){nativeGlass=Appearance.NativeGlass(this,want);requestedGlass=want;}
  if(want&&nativeGlass)Background=WindowBackdrop.Attenuate(Background,WindowBackdrop.Factor(amount));
 }
 void ApplyAppearance()
 {
  var image=appearanceOwner?.DialogBackdrop;
  albumFill.ImageSource=image;Brush baseFill=image is null?(Brush)Application.Current.FindResource("Bg"):albumFill;Background=Brushes.Transparent;
  var tint=HaloSurface.Tint(image);
  SetValue(PanelTintProperty,tint);SetValue(LineTintProperty,Color.FromRgb((byte)(tint.R+21),(byte)(tint.G+21),(byte)(tint.B+21)));
  ApplyHaloMaterial(image,tint,baseFill);OnBackdropAppearanceChanged(image);
  UpdateUnifiedCaptionInk(image);RefreshWindowCorners();
 }
 protected virtual bool ForceSquareWindowCorners=>false;
 internal virtual void RefreshWindowCorners(){if(WindowState==WindowState.Minimized)return;var amount=appearanceOwner?.DialogWindowRounding??(Application.Current.MainWindow as MainWindow)?.DialogWindowRounding??.5;var radius=ForceSquareWindowCorners||WindowState!=WindowState.Normal?0:WindowCorners.Radius(amount,32);ClipStudioCornerSurface(radius);compositionHost?.SetRadius(radius);rendererBackdrop?.Radius(radius);}
 void ClipStudioCornerSurface(double radius){if(SettingsStudio&&materialFrame==null)return;OuterWindowMaterial.Clip(materialFrame??Content as FrameworkElement,radius);}
 protected virtual void OnBackdropAppearanceChanged(BitmapSource? image){}
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
 public void RenderPreview(string path,double scale=1)
 {
  RefreshAppearance();
  double height=Height-(WindowStyle==WindowStyle.None?0:32);
  var surface=(FrameworkElement)Content;surface.Measure(new Size(Width,height));surface.Arrange(new Rect(0,0,Width,height));surface.UpdateLayout();
  var bitmap=new RenderTargetBitmap((int)Math.Round(Width*scale),(int)Math.Round(height*scale),96*scale,96*scale,PixelFormats.Pbgra32);
  // Native Window.Background is outside Content; include it in dialog previews.
  // Mini-player owns its transparent rounded surface and renders it unchanged.
  if(FollowAlbumAppearance){var background=new DrawingVisual();using(var drawing=background.RenderOpen()){if(SettingsStudio&&StudioTintBrush is {} tint){var r=new RectangleGeometry(new Rect(0,0,Width,height),StudioRadius,StudioRadius);drawing.DrawGeometry(new SolidColorBrush(Color.FromRgb(23,25,29)),null,r);drawing.DrawGeometry(tint,null,r);}else drawing.DrawRectangle(Background,null,new Rect(0,0,Width,height));}bitmap.Render(background);}
  bitmap.Render(surface);
  var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(path);png.Save(stream);
 }
}
