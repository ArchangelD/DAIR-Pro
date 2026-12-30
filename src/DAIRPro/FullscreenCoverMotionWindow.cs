using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
// A transparent, click-through window containing the cover alone; no text or desktop is captured.
internal sealed class FullscreenCoverMotionWindow:Window,IDisposable
{
 readonly Rect source;Rect destination,bounds;double dpiX=1,dpiY=1;readonly Canvas surface=new(){IsHitTestVisible=false};
 readonly Image cover=new(){Stretch=Stretch.Fill,IsHitTestVisible=false};
 readonly ScaleTransform scale=new();readonly TranslateTransform offset=new();bool disposed;
 internal readonly TransformGroup Transform=new();
 internal Rect VisualBounds=>new(bounds.Left+(Canvas.GetLeft(cover)+offset.X)*dpiX,bounds.Top+(Canvas.GetTop(cover)+offset.Y)*dpiY,cover.Width*scale.ScaleX*dpiX,cover.Height*scale.ScaleY*dpiY);
 internal FullscreenCoverMotionWindow(Window owner,BitmapSource image,Rect from,Rect to,double opacity)
 {
  source=from;destination=to;bounds=Rect.Union(from,to);Owner=owner;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
  AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=false;ShowActivated=false;IsHitTestVisible=false;Topmost=owner.IsActive;Opacity=opacity;
  WindowStartupLocation=WindowStartupLocation.Manual;var dpi=VisualTreeHelper.GetDpi(owner);
  Left=bounds.Left/dpi.DpiScaleX;Top=bounds.Top/dpi.DpiScaleY;Width=bounds.Width/dpi.DpiScaleX;Height=bounds.Height/dpi.DpiScaleY;
  cover.Source=image;Transform.Children.Add(scale);Transform.Children.Add(offset);cover.RenderTransform=Transform;surface.Children.Add(cover);Content=surface;
  SourceInitialized+=(_,_)=>{var hwnd=new WindowInteropHelper(this).Handle;SetWindowLong(hwnd,-20,(GetWindowLong(hwnd,-20)|0x080000A0)&~0x00040000);SetProp(hwnd,"NonRudeHWND",new IntPtr(1));int disabled=1;DwmSetWindowAttribute(hwnd,3,ref disabled,4);};
  Loaded+=(_,_)=>ApplyDestination(destination);
 }
 internal void Retarget(Rect target)
 {
  if(disposed || target.IsEmpty)throw new InvalidOperationException("Invalid cover destination");
  destination=target;ApplyDestination(target);
 }
 void ApplyDestination(Rect target)
 {
  destination=target;bounds=Rect.Union(source,target);
  SetWindowPos(new WindowInteropHelper(this).Handle,IntPtr.Zero,(int)Math.Floor(bounds.Left),(int)Math.Floor(bounds.Top),(int)Math.Ceiling(bounds.Width),(int)Math.Ceiling(bounds.Height),0x0014);
  var d=VisualTreeHelper.GetDpi(surface);dpiX=d.DpiScaleX;dpiY=d.DpiScaleY;
  cover.Width=destination.Width/dpiX;cover.Height=destination.Height/dpiY;
  Canvas.SetLeft(cover,(destination.Left-bounds.Left)/dpiX);Canvas.SetTop(cover,(destination.Top-bounds.Top)/dpiY);
  scale.ScaleX=source.Width/destination.Width;scale.ScaleY=source.Height/destination.Height;
  offset.X=(source.Left-destination.Left)/dpiX;offset.Y=(source.Top-destination.Top)/dpiY;UpdateLayout();
 }
 internal async Task PresentAsync(CancellationToken token)
 {
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Loaded);token.ThrowIfCancellationRequested();
  var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);int frames=0;TimeSpan last=TimeSpan.MinValue;
  EventHandler handler=(_,args)=>{if(args is RenderingEventArgs frame && frame.RenderingTime!=last){last=frame.RenderingTime;if(++frames>=2)done.TrySetResult();}};CompositionTarget.Rendering+=handler;
  try{await done.Task.WaitAsync(TimeSpan.FromMilliseconds(500),token);}catch(TimeoutException){token.ThrowIfCancellationRequested();}finally{CompositionTarget.Rendering-=handler;}
 }
 internal async Task AnimateAsync(CancellationToken token)
 {
  Task Animate(Animatable target,DependencyProperty property,double end)
  {
   var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   var animation=new DoubleAnimation(end,TimeSpan.FromMilliseconds(340)){EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
   animation.Completed+=(_,_)=>done.TrySetResult();target.BeginAnimation(property,animation);return done.Task.WaitAsync(token);
  }
  await Task.WhenAll(Animate(scale,ScaleTransform.ScaleXProperty,1),Animate(scale,ScaleTransform.ScaleYProperty,1),Animate(offset,TranslateTransform.XProperty,0),Animate(offset,TranslateTransform.YProperty,0));
 }
 public void Dispose(){if(disposed)return;disposed=true;Close();}
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetWindowLong(IntPtr h,int i);
 [DllImport("user32.dll",EntryPoint="SetWindowLongW")]static extern int SetWindowLong(IntPtr h,int i,int v);
 [DllImport("user32.dll",EntryPoint="SetPropW",CharSet=CharSet.Unicode)]static extern bool SetProp(IntPtr h,string n,IntPtr v);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int hgt,uint flags);
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
}
