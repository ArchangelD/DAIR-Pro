using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Runtime.InteropServices;
namespace DAIRPro;
public partial class MainWindow
{
 internal Task FullscreenReady {get;private set;}=Task.CompletedTask;
 bool fullscreenDwmHeld,fullscreenExitAfterRestore,fullscreenFrameAfterRestore;
 bool? fullscreenMotionTarget;
 readonly DispatcherTimer fullscreenMotionTimer=new(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(80)};
 readonly Stopwatch fullscreenMotionClock=new();
 TaskCompletionSource? fullscreenMotionCompletion;
 NativeRect fullscreenMotionFrom,fullscreenMotionTo,fullscreenMotionMonitor;
 double fullscreenMotionDuration,motionInspectorStart,motionInspectorEnd,motionTransportStart,motionTransportEnd;
 TimeSpan fullscreenLastRenderTime=TimeSpan.MinValue;long fullscreenLastRenderMs;bool fullscreenTickActive;
 Thickness motionLibraryStart,motionLibraryEnd;
 [DllImport("user32.dll",EntryPoint="GetClientRect")]static extern bool GetFullscreenClientRect(IntPtr hwnd,out NativeRect rect);
 double NativeClientWidth()
 {
  var hwnd=new WindowInteropHelper(this).Handle;
  if(hwnd!=IntPtr.Zero && GetFullscreenClientRect(hwnd,out var rect) && rect.Right>rect.Left)
   return (rect.Right-rect.Left)/VisualTreeHelper.GetDpi(this).DpiScaleX;
  return RootSurface.ActualWidth>0?RootSurface.ActualWidth:Width;
 }
 void InitializeFullscreenMotion()=>fullscreenMotionTimer.Tick+=(_,_)=>{if(fullscreenMotionClock.ElapsedMilliseconds-fullscreenLastRenderMs>=60)ProcessFullscreenTick();};
 void FullscreenMotionRendering(object? sender,EventArgs args)
 {
  if(args is not RenderingEventArgs frame||frame.RenderingTime==fullscreenLastRenderTime)return;
  fullscreenLastRenderTime=frame.RenderingTime;fullscreenLastRenderMs=fullscreenMotionClock.ElapsedMilliseconds;ProcessFullscreenTick();
 }
 void ProcessFullscreenTick()
 {
  if(fullscreenTickActive)return;fullscreenTickActive=true;
  try{TickFullscreenMotion();}finally{fullscreenTickActive=false;}
 }
 bool CanAnimateFullscreen()=>InterfaceMotion.Enabled(preferences)&&preferences.AnimateControls&&RenderCapability.Tier!=0&&IsVisible&&Opacity>.01&&WindowState!=WindowState.Minimized&&!closing;
 static bool EqualFullscreenRect(NativeRect a,NativeRect b)=>a.Left==b.Left&&a.Top==b.Top&&a.Right==b.Right&&a.Bottom==b.Bottom;
 static bool InsideFullscreenRect(NativeRect rect,NativeRect outer)=>rect.Right>rect.Left&&rect.Bottom>rect.Top&&rect.Left>=outer.Left&&rect.Top>=outer.Top&&rect.Right<=outer.Right&&rect.Bottom<=outer.Bottom;
 static NativeRect InterpolateFullscreenRect(NativeRect a,NativeRect b,double progress)
 {
  double t=Math.Clamp(progress,0,1);t=t*t*(3-2*t);
  int Lerp(int x,int y)=>(int)Math.Round(x+(y-x)*t);
  return new(){Left=Lerp(a.Left,b.Left),Top=Lerp(a.Top,b.Top),Right=Lerp(a.Right,b.Right),Bottom=Lerp(a.Bottom,b.Bottom)};
 }
 void HoldFullscreenDwm()
 {
  if(fullscreenDwmHeld)return;var hwnd=new WindowInteropHelper(this).Handle;int disabled=1;
  if(hwnd!=IntPtr.Zero)fullscreenDwmHeld=DwmSetWindowAttribute(hwnd,3,ref disabled,sizeof(int))==0;
 }
 void ReleaseFullscreenDwm()
 {
  if(!fullscreenDwmHeld)return;fullscreenDwmHeld=false;
  int enabled=0;var hwnd=new WindowInteropHelper(this).Handle;if(hwnd!=IntPtr.Zero)DwmSetWindowAttribute(hwnd,3,ref enabled,sizeof(int));
 }
 void CompleteFullscreenMotion()
 {
  fullscreenMotionTimer.Stop();CompositionTarget.Rendering-=FullscreenMotionRendering;fullscreenMotionClock.Stop();fullscreenMotionTarget=null;fullscreenTransition=false;
  var completion=fullscreenMotionCompletion;fullscreenMotionCompletion=null;ReleaseFullscreenDwm();completion?.TrySetResult();
 }
 void CancelFullscreenVisual()
 {
  if(fullscreenMotionTarget.HasValue)
  {
   // Minimize keeps the native window hidden, never resize/show it from a timer.
   if(!closing&&(WindowState==WindowState.Minimized||!IsVisible)){fullscreenExitAfterRestore=fullscreenMotionTarget==false;fullscreenFrameAfterRestore=fullscreenMotionTarget==true;}
   CompleteFullscreenMotion();
  }
  else ReleaseFullscreenDwm();
 }
 void RecoverFullscreenAfterVisibility()
 {
  if(closing||!IsVisible||WindowState==WindowState.Minimized)return;
  if(fullscreenExitAfterRestore){fullscreenExitAfterRestore=false;ExitFullscreenImmediately();return;}
  if(fullscreenFrameAfterRestore&&fullscreen&&!fullscreenTransition)
  {
   fullscreenFrameAfterRestore=false;fullscreenTransition=true;
   try{ChangeWindowGeometry(()=>{FitFullscreenMonitor();RefreshFullscreenFrame();MainCompositionHost?.Synchronize();});}
   finally{fullscreenTransition=false;}
  }
  else if(fullscreen&&!fullscreenTransition)QueueFullscreenBounds();
 }
 void ChangeWindowGeometry(Action change)
 {
  HoldFullscreenDwm();try{change();}finally{ReleaseFullscreenDwm();}
 }
 bool MotionGeometry(out IntPtr hwnd,out NativeRect current,out MonitorInfo info)
 {
  hwnd=new WindowInteropHelper(this).Handle;current=default;info=new(){Size=Marshal.SizeOf<MonitorInfo>()};
  return hwnd!=IntPtr.Zero&&GetWindowRect(hwnd,out current)&&GetMonitorInfo(MonitorFromWindow(hwnd,2),ref info);
 }
 bool TryMotionDestination(bool desired,NativeRect current,MonitorInfo info,out NativeRect target)
 {
  target=desired?info.Monitor:fullscreenRestoreNativeBounds;
  if(!InsideFullscreenRect(current,info.Monitor))return false;
  // Do not interpolate a window across different monitors / DPI or through a
  // stale pre-maximized rectangle; the unchanged direct path handles those.
  if(!desired)
  {
   if(fullscreenRestoreState==WindowState.Maximized)return EqualFullscreenRect(target,info.Work)&&!EqualFullscreenRect(current,target);
   if(fullscreenRestoreState!=WindowState.Normal||!InsideFullscreenRect(target,info.Work))return false;
  }
  return !EqualFullscreenRect(current,target);
 }
 bool PrepareAnimatedFullscreen(IntPtr hwnd,NativeRect start,MonitorInfo info)
 {
  CaptureFullscreenRestore(hwnd);fullscreen=true;fullscreenTransition=true;
  var chrome=WindowChrome.GetWindowChrome(this);
  // A maximized window is normalized at its *current* physical bounds, not
  // the old ordinary restore rectangle, before the real geometry moves.
  if(WindowState!=WindowState.Normal)
  {
   var placement=new NativeWindowPlacement{Length=Marshal.SizeOf<NativeWindowPlacement>()};
   if(!GetWindowPlacement(hwnd,ref placement))return false;
   int dx=(GetFullscreenWindowLong(hwnd,-20)&0x80)!=0?0:info.Work.Left-info.Monitor.Left;
   int dy=(GetFullscreenWindowLong(hwnd,-20)&0x80)!=0?0:info.Work.Top-info.Monitor.Top;
   placement.Flags=0;placement.ShowCmd=1;
   placement.NormalPosition=new(){Left=start.Left-dx,Top=start.Top-dy,Right=start.Right-dx,Bottom=start.Bottom-dy};
   if(!SetWindowPlacement(hwnd,ref placement)||WindowState!=WindowState.Normal||!GetWindowRect(hwnd,out var actual)||!EqualFullscreenRect(actual,start))return false;
  }
  ResizeMode=ResizeMode.NoResize;chrome.CaptionHeight=0;chrome.ResizeBorderThickness=new Thickness(0);
  UpdateMainFrame();return true;
 }
 void BeginFullscreenMotion(bool desired,NativeRect from,NativeRect to,NativeRect monitor)
 {
  fullscreenMotionTarget=desired;fullscreenTransition=true;
  fullscreenMotionFrom=from;fullscreenMotionTo=to;fullscreenMotionMonitor=monitor;
  fullscreenMotionDuration=Math.Clamp(300/InterfaceMotion.Speed(preferences),180,420);
  PrepareFullscreenMotionLayout(desired,to);
  if(fullscreenMotionCompletion is null){fullscreenMotionCompletion=new(TaskCreationOptions.RunContinuationsAsynchronously);FullscreenReady=fullscreenMotionCompletion.Task;CompositionTarget.Rendering+=FullscreenMotionRendering;}
  fullscreenLastRenderTime=TimeSpan.MinValue;fullscreenLastRenderMs=0;fullscreenMotionClock.Restart();fullscreenMotionTimer.Start();
 }
 void PrepareFullscreenMotionLayout(bool desired,NativeRect destination)
 {
  // Native resize already invalidates WPF layout. Avoid rebuilding gallery,
  // responsive rows and search parents for every compositor tick; interpolate
  // only the two major columns and library margin, then apply full layout once.
  double width=(destination.Right-destination.Left)/VisualTreeHelper.GetDpi(this).DpiScaleX;
  bool compact=width<1000,expanded=desired||fullscreenRestoreState==WindowState.Maximized;
  bool enlarged=!compact&&!preferences.ShowHeaderLogo&&!expanded,alignTop=!compact&&!preferences.ShowHeaderLogo;
  double min=compact?205:280,max=enlarged?760:520,share=enlarged?.415:compact?.29:.28;
  motionInspectorStart=InspectorColumn.ActualWidth;motionInspectorEnd=Math.Clamp(width*share,min,max);
  if(motionInspectorStart<=0)motionInspectorStart=motionInspectorEnd;
  InspectorColumn.MinWidth=Math.Min(motionInspectorStart,min);InspectorColumn.MaxWidth=Math.Max(motionInspectorStart,max);
  motionTransportStart=TransportColumn.ActualWidth;motionTransportEnd=Math.Clamp((width-34)*.42,280,720);
  if(motionTransportStart<=0)motionTransportStart=motionTransportEnd;
  motionLibraryStart=LibraryPanel.Margin;
  double inset=compact?20:expanded?56:enlarged?30:18;
  motionLibraryEnd=new Thickness(inset,(compact?20:12)+(alignTop?TitleBarRow.Height.Value:0),compact?20:18,14);
 }
 void UpdateFullscreenMotionLayout(double progress)
 {
  double t=Math.Clamp(progress,0,1);t=t*t*(3-2*t);
  double Lerp(double a,double b)=>a+(b-a)*t;
  // Do not change the compact/stacked layout structure during the short resize;
  // widths move with the actual client rectangle, not a stale snapshot.
  InspectorColumn.Width=new GridLength(Lerp(motionInspectorStart,motionInspectorEnd));
  if(!TransportColumn.Width.IsStar)TransportColumn.Width=new GridLength(Lerp(motionTransportStart,motionTransportEnd));
  LibraryPanel.Margin=new Thickness(Lerp(motionLibraryStart.Left,motionLibraryEnd.Left),Lerp(motionLibraryStart.Top,motionLibraryEnd.Top),Lerp(motionLibraryStart.Right,motionLibraryEnd.Right),Lerp(motionLibraryStart.Bottom,motionLibraryEnd.Bottom));
 }
 void TickFullscreenMotion()
 {
  if(fullscreenMotionTarget is not bool desired)return;
  if(closing||!IsVisible||WindowState==WindowState.Minimized){CancelFullscreenVisual();return;}
  if(!CanAnimateFullscreen()||WindowState!=WindowState.Normal||!MotionGeometry(out var hwnd,out var current,out var info)||!EqualFullscreenRect(info.Monitor,fullscreenMotionMonitor)){FinishFullscreenMotion(desired);return;}
  double progress=fullscreenMotionClock.Elapsed.TotalMilliseconds/fullscreenMotionDuration;
  if(progress>=1){FinishFullscreenMotion(desired);return;}
  var rect=InterpolateFullscreenRect(fullscreenMotionFrom,fullscreenMotionTo,progress);
  if(EqualFullscreenRect(current,rect))return;
  try
  {
   UpdateFullscreenMotionLayout(progress);
   if(!SetFullscreenPosition(hwnd,IntPtr.Zero,rect.Left,rect.Top,rect.Right-rect.Left,rect.Bottom-rect.Top,0x0214)){FinishFullscreenMotion(desired);return;}
   // Layout and live glass track the same native rectangle. No second window
   // of the player, no capture, no hiding or fading the real controls.
   MainCompositionHost?.Synchronize();
  }
  catch(Exception ex){App.Log(ex);FinishFullscreenMotion(desired);}
 }
 void FinishFullscreenMotion(bool desired)
 {
  fullscreenMotionTimer.Stop();CompositionTarget.Rendering-=FullscreenMotionRendering;fullscreenMotionClock.Stop();fullscreenMotionTarget=null;fullscreenTransition=false;
  try
  {
   if(closing||!IsVisible||WindowState==WindowState.Minimized)return;
   if(desired&&fullscreen)
   {
    fullscreenTransition=true;
    try
    {
     var chrome=WindowChrome.GetWindowChrome(this);ResizeMode=ResizeMode.NoResize;chrome.CaptionHeight=0;chrome.ResizeBorderThickness=new Thickness(0);
     FitFullscreenMonitor();ShellFullscreen.Mark(new WindowInteropHelper(this).Handle,true);RefreshFullscreenFrame();MainCompositionHost?.Synchronize();
    }
    finally{fullscreenTransition=false;}
   }
   else if(desired)EnterFullscreenCore();
   else if(fullscreen){ExitFullscreenCore();MainCompositionHost?.Synchronize();}
  }
  finally{CompleteFullscreenMotion();}
 }
 void RequestFullscreen(bool desired)
 {
  if(closing||WindowState==WindowState.Minimized)return;
  if(fullscreenMotionTarget is bool target){if(target==desired)return;}
  else if(desired==fullscreen)return;
  if(!CanAnimateFullscreen()||!MotionGeometry(out var hwnd,out var current,out var info)||!TryMotionDestination(desired,current,info,out var destination))
  {
   if(fullscreenMotionTarget.HasValue){FinishFullscreenMotion(desired);return;}
   ChangeWindowGeometry(()=>{if(desired)EnterFullscreenCore();else ExitFullscreenCore();});FullscreenReady=Task.CompletedTask;return;
  }
  HoldFullscreenDwm();
  if(desired&&!fullscreen)
  {
   try{if(!PrepareAnimatedFullscreen(hwnd,current,info)){FinishFullscreenMotion(true);return;}}
   catch(Exception ex){App.Log(ex);FinishFullscreenMotion(true);return;}
  }
  // Opposite requests reverse from the current real rectangle, not from either
  // previous endpoint. A single completion/clock controls every motion.
  BeginFullscreenMotion(desired,current,destination,info.Monitor);
 }
 void ExitFullscreenImmediately(){fullscreenExitAfterRestore=false;fullscreenFrameAfterRestore=false;CancelFullscreenVisual();ChangeWindowGeometry(ExitFullscreenCore);}
}