using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;

// Shared exterior policy: the layered HWND contains the actual antialiased
// visual; no additional native frame, rectangular Acrylic or second outline.
internal static class OuterWindowMaterial
{
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 internal static void DisableNativeFrame(Window window)=>DisableNativeFrame(new WindowInteropHelper(window).Handle);
 internal static void DisableNativeFrame(IntPtr hwnd){
  if(hwnd==IntPtr.Zero)return;try{int disable=1,none=unchecked((int)0xfffffffe);DwmSetWindowAttribute(hwnd,2,ref disable,4);DwmSetWindowAttribute(hwnd,33,ref disable,4);DwmSetWindowAttribute(hwnd,34,ref none,4);DwmSetWindowAttribute(hwnd,38,ref disable,4);}catch{}
 }
 internal static void Clip(FrameworkElement? visual,double radius){
  if(visual==null)return;if(radius<=0){visual.Clip=null;return;}
  double w=visual.ActualWidth,h=visual.ActualHeight;if(w>0&&h>0)visual.Clip=new RectangleGeometry(new Rect(0,0,w,h),radius,radius);
 }
}
// Main and the renderer-specific windows retain their original WPF material
// layers; the optional host supplies only the live blurred desktop beneath.
internal sealed class RendererBackdrop:IDisposable
{
 readonly Window window;readonly Action changed;
 bool attempted,requested;double radius;
 internal StudioCompositionHost? Host{get;private set;}
 internal bool Visible=>requested&&Host?.Visible==true;
 public RendererBackdrop(Window window,Action changed){this.window=window;this.changed=changed;window.Closed+=(_,_)=>Dispose();}
 internal bool Apply(bool want,double rounding,Color? tint=null){
  requested=want&&!SystemParameters.HighContrast;radius=rounding;
  if(requested&&!attempted&&new WindowInteropHelper(window).Handle!=IntPtr.Zero){attempted=true;Host=StudioCompositionHost.TryCreate(window,changed);}
  Host?.SetAppearance(tint??Color.FromArgb(0,17,17,17),1,radius,requested);
  return Visible;
 }
 internal void Radius(double r){radius=r;Host?.SetRadius(r);}
 public void Dispose(){requested=false;Host?.Dispose();Host=null;}
}
// WPF's popup HWND is already per-pixel alpha. Suppress any separate DWM
// caption/border on that actual popup HWND, not on the owner window.
public static class CleanPopupChrome
{
 public static readonly DependencyProperty EnabledProperty=DependencyProperty.RegisterAttached("Enabled",typeof(bool),typeof(CleanPopupChrome),new PropertyMetadata(false,Changed));
 public static bool GetEnabled(DependencyObject o)=>(bool)o.GetValue(EnabledProperty);
 public static void SetEnabled(DependencyObject o,bool v)=>o.SetValue(EnabledProperty,v);
 static void Changed(DependencyObject o,DependencyPropertyChangedEventArgs e){if(o is FrameworkElement f){f.Loaded-=Loaded;if(e.NewValue is true){f.Loaded+=Loaded;if(f.IsLoaded)Apply(f);}}}
 static void Loaded(object sender,RoutedEventArgs e){if(sender is FrameworkElement f)Apply(f);}
 static void Apply(FrameworkElement f){f.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
   if(PresentationSource.FromVisual(f) is HwndSource source && source.RootVisual?.GetType().Name=="PopupRoot")OuterWindowMaterial.DisableNativeFrame(source.Handle);
  }));}
}
