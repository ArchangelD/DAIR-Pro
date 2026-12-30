using System.Windows;
using System.Windows.Input;
using System.Windows.Shell;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
namespace DAIRPro;

public partial class MainWindow
{
 bool fullscreen,fullscreenTransition,fullscreenBoundsPending;WindowState fullscreenRestoreState;Rect fullscreenRestoreBounds;
 ResizeMode fullscreenRestoreResize;bool fullscreenRestoreTopmost;Thickness fullscreenRestoreBorder;double fullscreenRestoreCaption;
 NativeRect fullscreenRestoreNativeBounds;
 NativeWindowPlacement fullscreenRestorePlacement;
 bool fullscreenRestorePlacementValid;
 // WINDOWPLACEMENT uses workspace coordinates except for tool windows.
 [StructLayout(LayoutKind.Sequential)]struct NativeWindowPlacement
 {
  public int Length,Flags,ShowCmd;
  public NativePoint MinPosition,MaxPosition;
  public NativeRect NormalPosition;
 }
 [DllImport("user32.dll",SetLastError=true)]static extern bool GetWindowPlacement(IntPtr hwnd,ref NativeWindowPlacement placement);
 [DllImport("user32.dll",SetLastError=true)]static extern bool SetWindowPlacement(IntPtr hwnd,ref NativeWindowPlacement placement);
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetFullscreenWindowLong(IntPtr hwnd,int index);
 static NativeRect FullscreenPlacementRect(NativeRect monitor,NativeRect work,bool toolWindow)
 {
  if(toolWindow)return monitor;
  int dx=work.Left-monitor.Left,dy=work.Top-monitor.Top;
  return new NativeRect{Left=monitor.Left-dx,Top=monitor.Top-dy,Right=monitor.Right-dx,Bottom=monitor.Bottom-dy};
 }
 bool NormalizeFullscreenAtMonitor(IntPtr hwnd,MonitorInfo info)
 {
  if(WindowState==WindowState.Normal)return true;
  var placement=new NativeWindowPlacement{Length=Marshal.SizeOf<NativeWindowPlacement>()};
  if(GetWindowPlacement(hwnd,ref placement))
  {
   placement.Flags=0;placement.ShowCmd=1; // SW_SHOWNORMAL, with destination in the same call
   placement.NormalPosition=FullscreenPlacementRect(info.Monitor,info.Work,(GetFullscreenWindowLong(hwnd,-20)&0x80)!=0);
   if(SetWindowPlacement(hwnd,ref placement) && WindowState==WindowState.Normal)return true;
  }
  WindowState=WindowState.Normal;
  return false;
 }
 void InitializeFullscreen()
 {
  Activated+=(_,_)=>FullscreenActivation(true);

  InitializeFullscreenMotion();StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized)CancelFullscreenVisual();else RecoverFullscreenAfterVisibility();};
  IsVisibleChanged+=(_,_)=>{if(!IsVisible)CancelFullscreenVisual();else RecoverFullscreenAfterVisibility();};
  Closed+=(_,_)=>{CancelFullscreenVisual();if(fullscreen)ShellFullscreen.Mark(new WindowInteropHelper(this).Handle,false);};
 }
 void FullscreenActivation(bool active){if(fullscreen && active && !fullscreenTransition){ShellFullscreen.Mark(new WindowInteropHelper(this).Handle,true);QueueFullscreenBounds();}}
 void QueueFullscreenBounds()
 {
  if(!fullscreen || fullscreenBoundsPending || closing || fullscreenTransition)return;fullscreenBoundsPending=true;
  Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{fullscreenBoundsPending=false;if(fullscreen && !closing && !fullscreenTransition && WindowState!=WindowState.Minimized)FitFullscreenMonitor();}));
 }
 [DllImport("user32.dll",EntryPoint="SetWindowPos",SetLastError=true)]static extern bool SetFullscreenPosition(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
 void FitFullscreenMonitor(bool force=false)
 {
  var hwnd=new WindowInteropHelper(this).Handle;var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
  if(hwnd==IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(hwnd,2),ref info))return;
  // A normal borderless window avoids maximization's work-area clamp. Use
  // physical coordinates, including negative origins and per-monitor DPI.
  if(WindowState!=WindowState.Normal){bool pending=fullscreenTransition;fullscreenTransition=true;try{NormalizeFullscreenAtMonitor(hwnd,info);}finally{fullscreenTransition=pending;}}
  var rect=info.Monitor;
  if(!force && GetWindowRect(hwnd,out var currentRect) && currentRect.Left==rect.Left && currentRect.Top==rect.Top && currentRect.Right==rect.Right && currentRect.Bottom==rect.Bottom)return;
  if(!SetFullscreenPosition(hwnd,IntPtr.Zero,rect.Left,rect.Top,rect.Right-rect.Left,rect.Bottom-rect.Top,0x0034))App.Log(new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
  ShellFullscreen.Mark(hwnd,true);
 }
 void Fullscreen_Click(object sender,RoutedEventArgs e)=>ToggleFullscreen();
 void ToggleFullscreen()=>RequestFullscreen(!(fullscreenMotionTarget??fullscreen));
 void EnterFullscreen()=>RequestFullscreen(true);
 void ExitFullscreen()=>RequestFullscreen(false);
 void CaptureFullscreenRestore(IntPtr hwnd)
 {
  GetWindowRect(hwnd,out fullscreenRestoreNativeBounds);
  fullscreenRestorePlacement=new NativeWindowPlacement{Length=Marshal.SizeOf<NativeWindowPlacement>()};
  fullscreenRestorePlacementValid=GetWindowPlacement(hwnd,ref fullscreenRestorePlacement);
  var chrome=WindowChrome.GetWindowChrome(this);fullscreenRestoreState=WindowState==WindowState.Maximized?WindowState.Maximized:WindowState.Normal;
  fullscreenRestoreBounds=RestoreBounds;fullscreenRestoreResize=ResizeMode;fullscreenRestoreTopmost=Topmost;
  fullscreenRestoreBorder=chrome.ResizeBorderThickness;fullscreenRestoreCaption=chrome.CaptionHeight;
 }
 void EnterFullscreenCore()
 {
  if(fullscreen || fullscreenTransition || closing)return;
  var hwnd=new WindowInteropHelper(this).Handle;
  CaptureFullscreenRestore(hwnd);var chrome=WindowChrome.GetWindowChrome(this);
  fullscreenTransition=true;fullscreen=true;
  try
  {
   // Do not restore to the pre-maximized rectangle even for a single compositor frame.
   // Change the native placement first, with the final monitor bounds, in one call.
   if(WindowState!=WindowState.Normal)
   {
    var monitor=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
    if(GetMonitorInfo(MonitorFromWindow(hwnd,2),ref monitor))NormalizeFullscreenAtMonitor(hwnd,monitor);
    else WindowState=WindowState.Normal;
   }
   ResizeMode=ResizeMode.NoResize;chrome.CaptionHeight=0;chrome.ResizeBorderThickness=new Thickness(0);
   FitFullscreenMonitor();ShellFullscreen.Mark(hwnd,true);QueueFullscreenBounds();
  }
  finally{try{RefreshFullscreenFrame();}finally{fullscreenTransition=false;}}
 }
 static NativeRect FitRestoredWindow(NativeRect window,NativeRect work)
 {
  int width=window.Right-window.Left,height=window.Bottom-window.Top;
  int availableWidth=work.Right-work.Left,availableHeight=work.Bottom-work.Top;
  if(width<=0 || height<=0 || availableWidth<=0 || availableHeight<=0)return window;
  int left=width<=availableWidth?Math.Clamp(window.Left,work.Left,work.Right-width):work.Left;
  int top=height<=availableHeight?Math.Clamp(window.Top,work.Top,work.Bottom-height):work.Top;
  return new NativeRect{Left=left,Top=top,Right=left+Math.Min(width,availableWidth),Bottom=top+Math.Min(height,availableHeight)};
 }
 void EnsureRestoredWindowVisible()
 {
  var hwnd=new WindowInteropHelper(this).Handle;var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
  if(hwnd==IntPtr.Zero || !GetWindowRect(hwnd,out var current) || !GetMonitorInfo(MonitorFromWindow(hwnd,2),ref info))return;
  var fitted=FitRestoredWindow(current,info.Work);
  if(current.Left!=fitted.Left || current.Top!=fitted.Top || current.Right!=fitted.Right || current.Bottom!=fitted.Bottom)
   if(!SetFullscreenPosition(hwnd,IntPtr.Zero,fitted.Left,fitted.Top,fitted.Right-fitted.Left,fitted.Bottom-fitted.Top,0x0014))App.Log(new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
 }
 void ExitFullscreenCore()
 {
  if(!fullscreen || fullscreenTransition)return;
  fullscreenTransition=true;fullscreen=false;
  try
  {
   ShellFullscreen.Mark(new WindowInteropHelper(this).Handle,false);
   Topmost=fullscreenRestoreTopmost;ResizeMode=fullscreenRestoreResize;
   var chrome=WindowChrome.GetWindowChrome(this);chrome.CaptionHeight=fullscreenRestoreCaption;chrome.ResizeBorderThickness=fullscreenRestoreBorder;
   var restoreHwnd=new WindowInteropHelper(this).Handle;
   // For a maximized origin, restore its original placement and state together;
   // setting the old restored Width and Height first briefly displays that window.
   bool placementRestored=false;
   if(fullscreenRestoreState==WindowState.Maximized && fullscreenRestorePlacementValid)
   {
    // First maximize while the current normal bounds already equal the full
    // monitor. Only then change the restore rectangle of the maximized window.
    var currentPlacement=new NativeWindowPlacement{Length=Marshal.SizeOf<NativeWindowPlacement>()};
    if(GetWindowPlacement(restoreHwnd,ref currentPlacement))
    {
     currentPlacement.Flags=0;currentPlacement.ShowCmd=3;
     SetWindowPlacement(restoreHwnd,ref currentPlacement);
    }
    var placement=fullscreenRestorePlacement;placement.Flags=0;placement.ShowCmd=3; // SW_SHOWMAXIMIZED
    placementRestored=SetWindowPlacement(restoreHwnd,ref placement) && WindowState==WindowState.Maximized;
   }
   if(!placementRestored && fullscreenRestoreState==WindowState.Normal && fullscreenRestoreNativeBounds.Right>fullscreenRestoreNativeBounds.Left && fullscreenRestoreNativeBounds.Bottom>fullscreenRestoreNativeBounds.Top)
   {
    var hwnd=new WindowInteropHelper(this).Handle;var rect=fullscreenRestoreNativeBounds;
    SetFullscreenPosition(hwnd,IntPtr.Zero,rect.Left,rect.Top,rect.Right-rect.Left,rect.Bottom-rect.Top,0x0014);
   }
   else if(!placementRestored && !fullscreenRestoreBounds.IsEmpty && double.IsFinite(fullscreenRestoreBounds.Left) && double.IsFinite(fullscreenRestoreBounds.Top) && fullscreenRestoreBounds.Width>0 && fullscreenRestoreBounds.Height>0)
   {Left=fullscreenRestoreBounds.Left;Top=fullscreenRestoreBounds.Top;Width=fullscreenRestoreBounds.Width;Height=fullscreenRestoreBounds.Height;}
   if(!placementRestored)WindowState=fullscreenRestoreState;
   if(fullscreenRestoreState==WindowState.Normal)EnsureRestoredWindowVisible();
  }
  finally{try{RefreshFullscreenFrame();}finally{fullscreenTransition=false;}}
 }
 void RefreshFullscreenFrame()
 {
  FullscreenButton.Content=fullscreen?"\uE73F":"\uE740";
  FullscreenButton.ToolTip=fullscreen?Localizer.Phrase("Выйти из полного экрана (Esc)","Exit fullscreen (Esc)"):Localizer.T("Полный экран — скрыть панель задач (F11)");
  System.Windows.Automation.AutomationProperties.SetName(FullscreenButton,fullscreen?"Выйти из полного экрана":"Полный экран");
  UpdateMainFrame();
  ApplyResponsiveLayout(NativeClientWidth());
  RootSurface.UpdateLayout();FitTrackColumns();RootSurface.UpdateLayout();
 }
 bool HandleFullscreenKey(Key key)
 {
  if(key==Key.Escape && fullscreen){ExitFullscreen();return true;}
  if(key==Key.F11 && Keyboard.Modifiers==ModifierKeys.None){ToggleFullscreen();return true;}
  return false;
 }
 static void ApplyMonitorBounds(ref MinMaxInfo size,NativeRect monitor,NativeRect work,bool fullscreen)=>ApplyWorkArea(ref size,monitor,fullscreen?monitor:work);
}
