using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;

// Measure only actual scroll animation callbacks, never continuously in idle.
// Two low-rate windows are required; once simplified, retain the decision
// for the gallery until its theme, display, or manual setting changes.
internal sealed class FooterCadencePolicy
{
 double seconds;int frames,slow;
 internal bool Fast{get;private set;}
 internal static double Target(int refresh)=>Math.Min(100,Math.Clamp(refresh,30,360)*.90);
 internal void Reset(){seconds=0;frames=slow=0;Fast=false;}
 internal bool Observe(double elapsed,int refresh)
 {
  if(Fast)return false;
  if(!double.IsFinite(elapsed)||elapsed<=0||elapsed>.25){seconds=0;frames=0;return false;}
  seconds+=elapsed;frames++;
  if(seconds<1)return false;
  slow=frames/seconds<Target(refresh)?slow+1:0;seconds=0;frames=0;
  if(slow<2)return false;Fast=true;return true;
 }
}
internal static class GalleryRenderCache
{
 static bool initialized;
 internal static void Initialize()
 {
  if(initialized)return;initialized=true;
  EventManager.RegisterClassHandler(typeof(StackPanel),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,_)=>{
   if(sender is StackPanel p&&Equals(p.Tag,"TrackHoverGallery")&&Window.GetWindow(p) is MainWindow)Apply(p);
  }));
 }
 static void Apply(FrameworkElement p)
 {
  double scale=Math.Clamp(VisualTreeHelper.GetDpi(p).DpiScaleX,1,2);
  if(p.CacheMode is not BitmapCache c||Math.Abs(c.RenderAtScale-scale)>.01)p.CacheMode=new BitmapCache(scale);
 }
 internal static void Refresh(DependencyObject node)
 {
  if(node is StackPanel p&&Equals(p.Tag,"TrackHoverGallery"))Apply(p);
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)Refresh(VisualTreeHelper.GetChild(node,i));
 }
}
public partial class MainWindow
{
 readonly FooterCadencePolicy footerCadence=new();
 string? footerQualityTheme;int footerQualityMode=-1,footerRefresh=60;IntPtr footerMonitor;
 bool galleryFooterActive;
 [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="GetMonitorInfoW")]static extern bool FooterGetMonitorInfo(IntPtr monitor,IntPtr info);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="EnumDisplaySettingsW")]static extern bool FooterEnumDisplaySettings(string device,int mode,IntPtr settings);
 static int FooterRefreshRate(IntPtr monitor)
 {
  IntPtr info=Marshal.AllocHGlobal(104),mode=Marshal.AllocHGlobal(220);
  try{
   Marshal.Copy(new byte[104],0,info,104);Marshal.Copy(new byte[220],0,mode,220);Marshal.WriteInt32(info,104);Marshal.WriteInt16(mode,68,220);
   if(!FooterGetMonitorInfo(monitor,info))return 60;var device=Marshal.PtrToStringUni(info+40)??"";
   if(!FooterEnumDisplaySettings(device,-1,mode))return 60;int hz=Marshal.ReadInt32(mode,184);return hz is >=30 and <=360?hz:60;
  }finally{Marshal.FreeHGlobal(info);Marshal.FreeHGlobal(mode);}
 }
 bool EffectiveFooterFastMode
 {
  get{
   if(footerQualityTheme!=preferences.Theme||footerQualityMode!=preferences.FooterRenderQuality){footerQualityTheme=preferences.Theme;footerQualityMode=preferences.FooterRenderQuality;footerCadence.Reset();}
   return preferences.FooterRenderQuality==2||preferences.FooterRenderQuality==0&&galleryFooterActive&&footerCadence.Fast;
  }
 }
 void InitializeFooterRenderQuality()
 {
  GalleryRenderCache.Initialize();
  Loaded+=(_,_)=>{RefreshFooterMonitor();GalleryRenderCache.Refresh(this);};
  LocationChanged+=(_,_)=>RefreshFooterMonitor();
  DpiChanged+=(_,_)=>Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>GalleryRenderCache.Refresh(this));
  foreach(var gallery in new[]{AlbumList,TrackCards})gallery.IsVisibleChanged+=(_,_)=>{if(galleryFooterActive&&!AlbumList.IsVisible&&!TrackCards.IsVisible){galleryFooterActive=false;ApplyFooterGlass();}};
 }
 void RefreshFooterMonitor()
 {
  var hwnd=new WindowInteropHelper(this).Handle;if(hwnd==IntPtr.Zero)return;var monitor=MonitorFromWindow(hwnd,2);
  if(monitor==footerMonitor)return;footerMonitor=monitor;footerRefresh=FooterRefreshRate(monitor);footerCadence.Reset();ApplyFooterGlass();
 }
 internal void ObserveFooterCadence(FrameworkElement owner,double elapsed)
 {
  if(preferences.FooterRenderQuality!=0||preferences.FooterBlurAmount<=0||preferences.FooterTransparency<=0||SystemParameters.HighContrast)return;
  bool gallery=(ReferenceEquals(owner,AlbumList)||ReferenceEquals(owner,TrackCards))&&owner.IsVisible;
  if(!gallery)return;
  if(!galleryFooterActive){galleryFooterActive=true;if(footerCadence.Fast)ApplyFooterGlass();}
  if(footerCadence.Observe(elapsed,footerRefresh))ApplyFooterGlass();
 }
}
