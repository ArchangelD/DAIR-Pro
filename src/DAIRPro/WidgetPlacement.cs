using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace DAIRPro;
// Move in physical pixels: no native caption drag, Aero Snap or off-screen corners.
internal sealed class WidgetPlacement
{
 [StructLayout(LayoutKind.Sequential)]internal struct Point {public int X,Y;}
 [StructLayout(LayoutKind.Sequential)]internal struct Rect {public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)]struct MonitorInfo {public int Size;public Rect Monitor,Work;public int Flags;}
 [StructLayout(LayoutKind.Sequential)]struct WindowPosition {public IntPtr Window,After;public int X,Y,Width,Height;public uint Flags;}
 [DllImport("user32.dll")]static extern bool GetCursorPos(out Point point);
 [DllImport("user32.dll")]internal static extern bool GetWindowRect(IntPtr window,out Rect rect);
 [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(Point point,uint flags);
 [DllImport("user32.dll",CharSet=CharSet.Auto)]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
 [DllImport("user32.dll")]internal static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
 readonly Window window;readonly FrameworkElement grip;IntPtr handle;bool dragging;int offsetX,offsetY;
 WidgetPlacement(Window window,FrameworkElement grip)
 {
  this.window=window;this.grip=grip;
  window.SourceInitialized+=(_,_)=>{
   handle=new WindowInteropHelper(window).Handle;HwndSource.FromHwnd(handle)?.AddHook(Hook);
   // The app-owned mini-player sets its actual native region using WindowCorners.
  };
  window.Loaded+=(_,_)=>KeepVisible();
  grip.MouseLeftButtonDown+=(_,e)=>{
   if(handle==IntPtr.Zero || !GetCursorPos(out var cursor) || !GetWindowRect(handle,out var rect))return;
   offsetX=cursor.X-rect.Left;offsetY=cursor.Y-rect.Top;dragging=grip.CaptureMouse();e.Handled=true;
  };
  grip.MouseMove+=(_,e)=>{
   if(!dragging)return;
   if(e.LeftButton!=MouseButtonState.Pressed){End();return;}
   if(GetCursorPos(out var cursor) && GetWindowRect(handle,out var rect)){
    var point=Clamp(cursor.X-offsetX,cursor.Y-offsetY,rect.Right-rect.Left,rect.Bottom-rect.Top,WorkArea(cursor));
    SetWindowPos(handle,IntPtr.Zero,point.X,point.Y,0,0,0x0015);
   }
   e.Handled=true;
  };
  grip.MouseLeftButtonUp+=(_,e)=>{if(dragging){End();e.Handled=true;}};
  grip.LostMouseCapture+=(_,_)=>dragging=false;
  window.Deactivated+=(_,_)=>End();
 }
 internal static void Attach(Window window,FrameworkElement grip)=>_=new WidgetPlacement(window,grip);
 void End(){dragging=false;if(grip.IsMouseCaptured)grip.ReleaseMouseCapture();}
 internal static Point Clamp(int x,int y,int width,int height,Rect work)=>new(){X=Math.Clamp(x,work.Left,Math.Max(work.Left,work.Right-width)),Y=Math.Clamp(y,work.Top,Math.Max(work.Top,work.Bottom-height))};
 internal static Rect WorkArea(Point point)
 {
  var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
  if(GetMonitorInfo(MonitorFromPoint(point,2),ref info))return info.Work;
  throw new InvalidOperationException("Cannot read the widget monitor work area.");
 }
 void KeepVisible(){if(GetWindowRect(handle,out var rect)){var point=Clamp(rect.Left,rect.Top,rect.Right-rect.Left,rect.Bottom-rect.Top,WorkArea(new(){X=(rect.Left+rect.Right)/2,Y=(rect.Top+rect.Bottom)/2}));SetWindowPos(handle,IntPtr.Zero,point.X,point.Y,0,0,0x0015);}}
 IntPtr Hook(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam,ref bool handled)
 {
  if(message==0x0112 && ((wparam.ToInt64()&0xFFF0)==0xF030 || (wparam.ToInt64()&0xFFF0)==0xF000) || message==0x00A3){handled=true;return IntPtr.Zero;}
  if(message==0x0046 && lparam!=IntPtr.Zero){
   var pos=Marshal.PtrToStructure<WindowPosition>(lparam);
   if((pos.Flags&2)==0 && GetWindowRect(hwnd,out var rect)){
    int width=(pos.Flags&1)!=0?rect.Right-rect.Left:pos.Width,height=(pos.Flags&1)!=0?rect.Bottom-rect.Top:pos.Height;
    var point=Clamp(pos.X,pos.Y,width,height,WorkArea(new(){X=pos.X,Y=pos.Y}));pos.X=point.X;pos.Y=point.Y;Marshal.StructureToPtr(pos,lparam,false);
   }
  }
  return IntPtr.Zero;
 }
}
