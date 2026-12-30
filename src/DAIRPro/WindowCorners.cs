using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
namespace DAIRPro;
internal static class WindowCorners
{
 internal static double Normalize(double amount)=>Math.Clamp(double.IsFinite(amount)?amount:.5,0,1);
 internal static void Migrate(Preferences p,System.Text.Json.JsonElement raw){if(!raw.TryGetProperty(nameof(Preferences.WindowRoundingVersion),out var version)||!version.TryGetInt32(out int v)||v<2)p.WindowRounding=raw.TryGetProperty(nameof(Preferences.WindowRounding),out _)?Normalize(p.WindowRounding)*.5:.5;p.WindowRoundingVersion=2;}
 internal static double Radius(double amount,double max)=>Math.Round(Normalize(amount)*max,2);
 internal static void Apply(Window window,double radius)
 {
  if(WindowChrome.GetWindowChrome(window) is not {} chrome)return;
  // WPF's non-glass WindowChrome uses the GDI ellipse diameter; the painted
  // window border uses a radius. Disable fixed DWM rounding so it cannot
  // override the exact per-window native region at a different scale.
  var value=new CornerRadius(radius*2);if(chrome.CornerRadius!=value)chrome.CornerRadius=value;
  var hwnd=new WindowInteropHelper(window).Handle;if(hwnd==IntPtr.Zero)return;
  try{int square=1,noBorder=unchecked((int)0xFFFFFFFE);DwmSetWindowAttribute(hwnd,33,ref square,sizeof(int));DwmSetWindowAttribute(hwnd,34,ref noBorder,sizeof(int));}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
  WatchChrome(window,hwnd);
  UpdateGlassRegion(window,radius);
 }
 // The WPF WindowChrome worker may clear its native region during activation,
 // frame changes or a DPI move, after our own layout event has already run.
 // Observe those messages and repair the mask once after the native worker;
 // comparing the region first makes the hook idempotent and avoids resize loops.
 sealed class ChromeWatch
 {
  internal bool Queued;
  internal HwndSource? Source;
  internal HwndSourceHook? Hook;
 }
 static readonly ConditionalWeakTable<Window,ChromeWatch> watches=new();
 static void WatchChrome(Window window,IntPtr hwnd)
 {
  if(watches.TryGetValue(window,out _))return;
  var source=HwndSource.FromHwnd(hwnd);if(source is null)return;
  var watch=new ChromeWatch{Source=source};watches.Add(window,watch);
  void Refresh()
  {
   if(watch.Queued||window.Dispatcher.HasShutdownStarted)return;watch.Queued=true;
   window.Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(()=>{
    watch.Queued=false;if(WindowChrome.GetWindowChrome(window) is {} chrome)
     UpdateGlassRegion(window,window.WindowState==WindowState.Normal?chrome.CornerRadius.TopLeft/2:0);
   }));
  }
  watch.Hook=(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled)=>{
   if(message is 0x0005 or 0x0006 or 0x0047 or 0x007D or 0x0086 or 0x02E0 or 0x031E or 0x0320)Refresh();
   return IntPtr.Zero;
  };
  source.AddHook(watch.Hook);window.Activated+=(_,_)=>Refresh();window.Deactivated+=(_,_)=>Refresh();
  window.Closed+=(_,_)=>{try{if(watch.Hook!=null)watch.Source?.RemoveHook(watch.Hook);}catch(ObjectDisposedException){}watch.Source=null;watch.Hook=null;watches.Remove(window);};
 }
 internal static void UpdateGlassRegion(Window window,double radius){
  if(WindowChrome.GetWindowChrome(window) is not {} chrome||chrome.GlassFrameThickness.Left>=0||window.WindowState==WindowState.Minimized)return;
  var hwnd=new WindowInteropHelper(window).Handle;if(hwnd==IntPtr.Zero||!GetWindowRect(hwnd,out var rect))return;
  // WPF's full-client glass mode normally removes its own GDI region. Reapply
  // the measured native mask only when it actually differs. USER32 owns the
  // region following a successful SetWindowRgn.
  var actual=CreateRectRgn(0,0,0,0);if(actual==IntPtr.Zero)return;
  try{
   int type=GetWindowRgn(hwnd,actual);
   if(radius<=0){if(type!=0)SetWindowRgn(hwnd,IntPtr.Zero,true);return;}
   double scale=Math.Max(1,GetDpiForWindow(hwnd)/96d);int diameter=(int)Math.Max(1,Math.Round(radius*2*scale));
   int width=rect.Right-rect.Left,height=rect.Bottom-rect.Top;if(width<=0||height<=0)return;
   var region=CreateRoundRectRgn(0,0,width+1,height+1,diameter,diameter);if(region==IntPtr.Zero)return;
   if(type!=0&&EqualRgn(actual,region)){DeleteObject(region);return;}
   if(SetWindowRgn(hwnd,region,true)==0)DeleteObject(region);
  }finally{DeleteObject(actual);}
 }
 [StructLayout(LayoutKind.Sequential)]struct Bounds{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Bounds rect);
 [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
 [DllImport("user32.dll")]static extern int SetWindowRgn(IntPtr hwnd,IntPtr region,bool redraw);
 [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int x1,int y1,int x2,int y2);
 [DllImport("user32.dll")]static extern int GetWindowRgn(IntPtr hwnd,IntPtr region);
 [DllImport("gdi32.dll")]static extern bool EqualRgn(IntPtr first,IntPtr second);
 [DllImport("gdi32.dll")]static extern IntPtr CreateRoundRectRgn(int x1,int y1,int x2,int y2,int w,int h);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
}
