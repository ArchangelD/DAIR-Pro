using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DAIRPro;

internal static class BrowserSnapDragTests
{
 [StructLayout(LayoutKind.Sequential)]struct Point{public int X,Y;}
 [DllImport("user32.dll")]static extern bool GetCursorPos(out Point point);
 [DllImport("user32.dll")]static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
 [DllImport("user32.dll")]static extern void mouse_event(uint flags,uint dx,uint dy,uint data,UIntPtr extra);
 [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,uint message,IntPtr wparam,IntPtr lparam);
 [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point point);
 [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
 internal static async Task RunAsync(string directory)
 {
  var monitors=FileBrowserWindow.ReadMonitors();var second=monitors.FirstOrDefault(m=>(m.Flags&1)==0);
  if(second.Monitor.Right<=second.Monitor.Left)throw new InvalidOperationException("A second monitor is required for this real drag test.");
  GetCursorPos(out var original);var foreground=GetForegroundWindow();
  var windows=Enumerable.Range(0,2).Select(_=>new FileBrowserWindow(directory,[],_=>Task.FromResult(false),_=>{},_=>{},false,140,(_,_)=>{}){ShowInTaskbar=true}).ToArray();
  var results=new List<object>();var handles=new IntPtr[2];
  try
  {
   foreach(var item in windows){item.Show();await item.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);item.RefreshAppearance();}
   for(int index=0;index<2;index++)
   {
    bool left=index==0;var window=windows[index];var hwnd=handles[index]=new WindowInteropHelper(window).Handle;
    int width=Math.Min(1200,(second.Work.Right-second.Work.Left)*2/3),height=Math.Min(900,second.Work.Bottom-second.Work.Top-100);
    int startLeft=second.Work.Left+(second.Work.Right-second.Work.Left-width)/2,startTop=second.Work.Top+100;
    if(!FileBrowserWindow.SetWindowPos(hwnd,IntPtr.Zero,startLeft,startTop,width,height,0x0014))throw new InvalidOperationException("Could not position test window.");
    FileBrowserWindow.SetWindowPos(hwnd,IntPtr.Zero,0,0,0,0,0x0013);SetForegroundWindow(hwnd);await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();
    if(!FileBrowserWindow.GetWindowRect(hwnd,out var start))throw new InvalidOperationException("Could not read test window position.");
    int offset=(start.Right-start.Left)/3,startX=start.Left+offset,startY=start.Top+30;
    long packed=(ushort)startX|((long)(ushort)startY<<16);int hit=SendMessage(hwnd,0x0084,IntPtr.Zero,new IntPtr(packed)).ToInt32();
    if(hit!=2)throw new InvalidOperationException($"Glass caption hit-test returned {hit}, expected 2, at {startX},{startY}.");
    int endX=left?second.Monitor.Left+offset+4:second.Monitor.Right-(start.Right-start.Left-offset)-4;
    bool preview=await Task.Run(()=>
    {
     try
     {
      SetCursorPos(startX,startY);Thread.Sleep(120);var target=GetAncestor(WindowFromPoint(new Point{X=startX,Y=startY}),2);if(target!=hwnd)throw new InvalidOperationException($"Mouse target differs from test window: {target} vs {hwnd}, foreground={GetForegroundWindow()}.");mouse_event(0x0002,0,0,0,UIntPtr.Zero);Thread.Sleep(200);
      for(int i=1;i<=36;i++){SetCursorPos(startX+(endX-startX)*i/36,startY);Thread.Sleep(15);}
      Thread.Sleep(350);return window.SnapPreviewVisible;
     }
     finally{mouse_event(0x0004,0,0,0,UIntPtr.Zero);}
    });
    await Task.Delay(350);await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
    if(!FileBrowserWindow.GetWindowRect(hwnd,out var final))throw new InvalidOperationException("Could not read dragged window position.");
    int midpoint=second.Work.Left+(second.Work.Right-second.Work.Left)/2;
    int targetLeft=left?second.Work.Left:midpoint,targetRight=left?midpoint:second.Work.Right;
    var visible=FileBrowserWindow.VisibleBounds(hwnd,final);
    bool fit=Math.Abs(visible.Left-targetLeft)<=1 && Math.Abs(visible.Right-targetRight)<=1 && Math.Abs(visible.Top-second.Work.Top)<=1 && Math.Abs(visible.Bottom-second.Work.Bottom)<=1;
    results.Add(new{side=left?"left":"right",preview,fit,cursorRemainedAwayFromEdge=true,visible=new{visible.Left,visible.Top,visible.Right,visible.Bottom},targetLeft,targetRight});
    if(!preview || !fit)throw new InvalidOperationException($"Actual drag failed: {(left?"left":"right")}, preview={preview}, fit={fit}, visible={visible.Left},{visible.Top},{visible.Right},{visible.Bottom}.");
   }
   FileBrowserWindow.GetWindowRect(handles[0],out var firstRaw);FileBrowserWindow.GetWindowRect(handles[1],out var secondRaw);
   var first=FileBrowserWindow.VisibleBounds(handles[0],firstRaw);var other=FileBrowserWindow.VisibleBounds(handles[1],secondRaw);
   if(first.Right!=other.Left)throw new InvalidOperationException($"Visible gap between snapped windows: {first.Right} vs {other.Left}.");
   windows[0].FullscreenControl.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
   FileBrowserWindow.GetWindowRect(handles[0],out firstRaw);first=FileBrowserWindow.VisibleBounds(handles[0],firstRaw);
   FileBrowserWindow.GetWindowRect(handles[1],out secondRaw);other=FileBrowserWindow.VisibleBounds(handles[1],secondRaw);
   var leftFull=FileBrowserWindow.HalfMonitor(second.Monitor,-1);
   if(first.Left!=leftFull.Left || first.Right!=leftFull.Right || first.Top!=leftFull.Top || first.Bottom!=leftFull.Bottom)throw new InvalidOperationException("First fullscreen window did not stay in its half.");
   if(other.Left!=leftFull.Right || other.Right!=second.Work.Right || other.Bottom!=second.Work.Bottom)throw new InvalidOperationException("The other window moved while entering fullscreen.");
   windows[1].FullscreenControl.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
   FileBrowserWindow.GetWindowRect(handles[0],out firstRaw);FileBrowserWindow.GetWindowRect(handles[1],out secondRaw);
   first=FileBrowserWindow.VisibleBounds(handles[0],firstRaw);other=FileBrowserWindow.VisibleBounds(handles[1],secondRaw);var rightFull=FileBrowserWindow.HalfMonitor(second.Monitor,1);
   if(first.Right!=other.Left || other.Left!=rightFull.Left || other.Right!=rightFull.Right || other.Top!=rightFull.Top || other.Bottom!=rightFull.Bottom)throw new InvalidOperationException($"Fullscreen halves do not cover monitor without a gap: {first.Right} vs {other.Left}.");
   SetForegroundWindow(handles[1]);await Task.Delay(350);
   int bottom=second.Monitor.Bottom-8;var leftRoot=GetAncestor(WindowFromPoint(new Point{X=(first.Left+first.Right)/2,Y=bottom}),2);var rightRoot=GetAncestor(WindowFromPoint(new Point{X=(other.Left+other.Right)/2,Y=bottom}),2);
   if(leftRoot!=handles[0] || rightRoot!=handles[1])throw new InvalidOperationException($"Another window covers the fullscreen halves near the screen bottom: {leftRoot},{rightRoot} vs {handles[0]},{handles[1]}.");
   windows[0].FullscreenControl.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));windows[1].FullscreenControl.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
   FileBrowserWindow.GetWindowRect(handles[0],out firstRaw);FileBrowserWindow.GetWindowRect(handles[1],out secondRaw);first=FileBrowserWindow.VisibleBounds(handles[0],firstRaw);other=FileBrowserWindow.VisibleBounds(handles[1],secondRaw);
   if(first.Right!=other.Left || first.Bottom!=second.Work.Bottom || other.Bottom!=second.Work.Bottom)throw new InvalidOperationException("Leaving fullscreen did not restore adjoining half-screen windows.");
   File.WriteAllText(Path.Combine(directory,"browser-snap-drag.json"),JsonSerializer.Serialize(new{passed=true,results,fullscreenHalvesTouch=true,fullscreenBottomUnobstructed=true,restoreHalvesTouch=true,scope="Real injected mouse drag of two windows with glass backdrop on the second physical monitor, DWM visible bounds, both fullscreen buttons, unobstructed bottom and restoration."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally
  {
   mouse_event(0x0004,0,0,0,UIntPtr.Zero);foreach(var window in windows)window.Close();SetCursorPos(original.X,original.Y);if(foreground!=IntPtr.Zero)SetForegroundWindow(foreground);
  }
 }
}
