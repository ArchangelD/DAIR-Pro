using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
// Only two frames of this player are rendered; the desktop is never captured.
internal sealed class FullscreenMotionWindow : Window,IDisposable
{
 internal readonly Canvas Surface=new(){ClipToBounds=true,IsHitTestVisible=false};
 internal readonly Image Before=new(){Stretch=Stretch.Fill},After=new(){Stretch=Stretch.Fill,Opacity=0};
 readonly Rect source,destination,bounds;double dpiX=1,dpiY=1;bool disposed;
 internal bool Moving {get;private set;}
 internal Rect SourceVisualBounds=>new(bounds.Left+Canvas.GetLeft(Before)*dpiX,bounds.Top+Canvas.GetTop(Before)*dpiY,Before.Width*dpiX,Before.Height*dpiY);
 internal Rect DestinationVisualBounds=>new(bounds.Left+Canvas.GetLeft(After)*dpiX,bounds.Top+Canvas.GetTop(After)*dpiY,After.Width*dpiX,After.Height*dpiY);
 internal int NativeExtendedStyle=>GetWindowLong(new WindowInteropHelper(this).Handle,-20);
 internal FullscreenMotionWindow(Window owner,BitmapSource image,Rect source,Rect destination,double opacity)
 {
  this.source=source;this.destination=destination;bounds=Rect.Union(source,destination);
  // Keep this snapshot independent: Windows can move owned windows when the
  // player changes its native rectangle, exposing stale fullscreen pixels.
  Title="Переход полного экрана — D’AIR Pro";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
  AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=false;ShowActivated=false;Topmost=owner.IsActive;Opacity=opacity;IsHitTestVisible=false;WindowStartupLocation=WindowStartupLocation.Manual;
  var dpi=VisualTreeHelper.GetDpi(owner);Left=bounds.Left/dpi.DpiScaleX;Top=bounds.Top/dpi.DpiScaleY;Width=bounds.Width/dpi.DpiScaleX;Height=bounds.Height/dpi.DpiScaleY;
  Before.Source=image;Surface.Children.Add(Before);Surface.Children.Add(After);Content=Surface;
  SourceInitialized+=(_,_)=>
  {
   var hwnd=new WindowInteropHelper(this).Handle;SetWindowLong(hwnd,-20,(GetWindowLong(hwnd,-20)|0x080000A0)&~0x00040000);
   SetProp(hwnd,"NonRudeHWND",new IntPtr(1));int disabled=1;DwmSetWindowAttribute(hwnd,3,ref disabled,4);
  };
  Loaded+=(_,_)=>
  {
   var hwnd=new WindowInteropHelper(this).Handle;SetWindowPos(hwnd,IntPtr.Zero,(int)bounds.Left,(int)bounds.Top,(int)bounds.Width,(int)bounds.Height,0x0014);
   var actualDpi=VisualTreeHelper.GetDpi(Surface);dpiX=actualDpi.DpiScaleX;dpiY=actualDpi.DpiScaleY;
   Before.Width=source.Width/dpiX;Before.Height=source.Height/dpiY;
   Canvas.SetLeft(Before,(source.Left-bounds.Left)/dpiX);Canvas.SetTop(Before,(source.Top-bounds.Top)/dpiY);
   After.Width=destination.Width/dpiX;After.Height=destination.Height/dpiY;
   Canvas.SetLeft(After,(destination.Left-bounds.Left)/dpiX);Canvas.SetTop(After,(destination.Top-bounds.Top)/dpiY);UpdateLayout();
  };
 }
 internal async Task PresentAsync(CancellationToken token)
 {
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Loaded);token.ThrowIfCancellationRequested();
  var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);int frames=0;TimeSpan last=TimeSpan.MinValue;
  EventHandler handler=(_,args)=>{if(args is RenderingEventArgs frame && frame.RenderingTime!=last){last=frame.RenderingTime;if(++frames>=2)ready.TrySetResult();}};CompositionTarget.Rendering+=handler;
  try{await ready.Task.WaitAsync(TimeSpan.FromMilliseconds(500),token);}
  catch(TimeoutException){token.ThrowIfCancellationRequested();}
  finally{CompositionTarget.Rendering-=handler;}
 }
 static Task AnimateAsync(UIElement target,DependencyProperty property,double to,int milliseconds,CancellationToken token)
 {
  var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  var animation=new DoubleAnimation(to,TimeSpan.FromMilliseconds(milliseconds)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseInOut}};
  animation.Completed+=(_,_)=>ready.TrySetResult();target.BeginAnimation(property,animation,HandoffBehavior.SnapshotAndReplace);return ready.Task.WaitAsync(token);
 }
 internal async Task MoveAsync(CancellationToken token)
 {
  Moving=true;
  try{await Task.WhenAll(AnimateAsync(Before,OpacityProperty,0,360,token),AnimateAsync(After,OpacityProperty,1,360,token));}
  finally{Moving=false;}
 }
 internal void PrepareAfter(BitmapSource image,Rect actual,CancellationToken token)
 {
  token.ThrowIfCancellationRequested();
  if(Math.Abs(actual.Left-destination.Left)>2 || Math.Abs(actual.Top-destination.Top)>2 || Math.Abs(actual.Width-destination.Width)>2 || Math.Abs(actual.Height-destination.Height)>2)throw new OperationCanceledException("Fullscreen monitor changed",token);
  After.Source=image;
 }
 internal async Task DismissAsync(CancellationToken token)
 {
  var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(60));fade.Completed+=(_,_)=>ready.TrySetResult();Surface.BeginAnimation(OpacityProperty,fade);await ready.Task.WaitAsync(token);
 }
 public void Dispose()
 {
  if(disposed)return;disposed=true;
  Close();
 }
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetWindowLong(IntPtr hwnd,int index);
 [DllImport("user32.dll",EntryPoint="SetWindowLongW")]static extern int SetWindowLong(IntPtr hwnd,int index,int value);
 [DllImport("user32.dll",EntryPoint="SetPropW",CharSet=CharSet.Unicode)]static extern bool SetProp(IntPtr hwnd,string name,IntPtr value);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
}
