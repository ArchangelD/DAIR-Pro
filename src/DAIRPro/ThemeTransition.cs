using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DAIRPro;

public partial class MainWindow
{
 Border? themeTransition;
 FullscreenMotionWindow? themeFreeze;
 int themeTransitionGeneration;
 bool themeTransitionPendingApply;
 internal bool forceThemeAnimationForTests;
 // Only a test with its own verified foreground fixture can opt into this.
 internal bool forceThemeScreenCaptureForTests;

 void ClearThemeTransition()
 {
  var freeze=themeFreeze;themeFreeze=null;freeze?.Dispose();
  if(themeTransition is not null && RootSurface.Child is Panel panel)panel.Children.Remove(themeTransition);
  themeTransition=null;
 }

 // The visual actually on screen is authoritative. The next preference may
 // already have been changed by a rapid click, and Graphite, Deep and Album
 // can all have a native transparent backdrop independently of their names.
 bool ThemeNeedsCompositedFrame()=>windowNativeBackdrop||themeFreeze is not null||
  RootSurface.Background is null||RootSurface.Background.Opacity<.999||
  RootSurface.Background is SolidColorBrush solid&&solid.Color.A<255;
 bool ThemeRequestsBackdrop(string id)=>!SystemParameters.HighContrast&&(id=="glass"||WindowBackdrop.Requested(Appearance.EffectiveWindowTransparency(id,preferences.WindowTransparency)));

 // The old frame remains as a non-interactive overlay while a circular opening
 // exposes the new theme. RenderTargetBitmap is suitable only for opaque WPF
 // materials; transparent ones must include the already composed native host.
 Border? CaptureThemeTransition(bool composited)
 {
  if(!IsVisible || WindowState==WindowState.Minimized || SystemParameters.HighContrast || (!SystemParameters.ClientAreaAnimation && !forceThemeAnimationForTests) || RootSurface.ActualWidth<1 || RootSurface.ActualHeight<1 || RootSurface.Child is not Panel panel)return null;
  try
  {
   double width=RootSurface.ActualWidth,height=RootSurface.ActualHeight;
   var dpi=VisualTreeHelper.GetDpi(RootSurface);
   int pixelWidth=(int)Math.Ceiling(width*dpi.DpiScaleX),pixelHeight=(int)Math.Ceiling(height*dpi.DpiScaleY);
   if(pixelWidth<=0 || pixelHeight<=0 || (long)pixelWidth*pixelHeight>16000000)return null;
   BitmapSource? snapshot=composited?ThemeScreenCapture.Capture(this,RootSurface,pixelWidth,pixelHeight,dpi,forceThemeScreenCaptureForTests):null;
   // An off-screen/obscured/unsupported transparent capture must not produce a
   // synthetic opaque dark frame. Prefer an immediate correct theme instead.
   if(composited && snapshot is null)return null;
   if(snapshot is null){var rendered=new RenderTargetBitmap(pixelWidth,pixelHeight,96*dpi.DpiScaleX,96*dpi.DpiScaleY,PixelFormats.Pbgra32);rendered.Render(RootSurface);rendered.Freeze();snapshot=rendered;}
   // RootSurface has a one-DIP inset. The snapshot includes that inset, so
   // fill the actual root rather than shrinking it to the inner panel.
   Point inset=panel.TranslatePoint(new Point(),RootSurface);
   var margin=new Thickness(-inset.X,-inset.Y,-(width-inset.X-panel.ActualWidth),-(height-inset.Y-panel.ActualHeight));
   var image=new Image{Source=snapshot,Stretch=Stretch.Fill,IsHitTestVisible=false,SnapsToDevicePixels=true,UseLayoutRounding=true};
   var overlay=new Border{Child=image,Margin=margin,IsHitTestVisible=false,SnapsToDevicePixels=true,UseLayoutRounding=true,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch};
   // Install the replacement before dropping the previous circular overlay.
   // Keep any already-present native guard until the new frame is ready.
   var previous=themeTransition;
   Panel.SetZIndex(overlay,10000);panel.Children.Add(overlay);themeTransition=overlay;
   if(previous is not null)panel.Children.Remove(previous);
   return overlay;
  }
  catch(Exception ex){App.Log(ex);return null;}
 }

 async void ChangeTheme(string id)
 {
  id=Appearance.NormalizeTheme(id);if(preferences.Theme==id)return;
  int generation=++themeTransitionGeneration;
  bool composited=ThemeNeedsCompositedFrame(),needsGuard=composited||ThemeRequestsBackdrop(id);
  var overlay=CaptureThemeTransition(composited);
  if(overlay is null)ClearThemeTransition();
  preferences.Theme=id;
  appearanceWindow?.SyncTheme(id);
  themeTransitionPendingApply=overlay is not null;
  try
  {
   if(overlay is not null)
   {
    // Present the complete old frame before changing any native composition
    // state, regardless of which named theme owns the transparent material.
    await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Render);
    await Task.Delay(40);
    if(generation!=themeTransitionGeneration || !ReferenceEquals(themeTransition,overlay))return;
    if(needsGuard&&(IsActive||Topmost||forceThemeAnimationForTests)&&overlay.Child is Image{Source:BitmapSource before})
    {
     if(themeFreeze is null)
     {
      var dpi=VisualTreeHelper.GetDpi(RootSurface);var origin=RootSurface.PointToScreen(new Point());
      var rect=new Rect(origin,new Size(RootSurface.ActualWidth*dpi.DpiScaleX,RootSurface.ActualHeight*dpi.DpiScaleY));
      var freeze=new FullscreenMotionWindow(this,before,rect,rect,Opacity){Topmost=IsActive||Topmost};
      themeFreeze=freeze;freeze.Show();
     }
     // On a rapid selection the existing guard is the very frame which we
     // just captured. Reuse it instead of briefly exposing an unguarded HWND.
     await themeFreeze.PresentAsync(CancellationToken.None);
     if(generation!=themeTransitionGeneration || !ReferenceEquals(themeTransition,overlay))return;
    }
    else if(themeFreeze is { } stale){themeFreeze=null;stale.Dispose();}
    ThemeScreenCapture.FlushComposition();
   }
   themeTransitionPendingApply=false;ApplyTheme();saveTimer.Stop();saveTimer.Start();
   if(overlay is null)return;
   await BackdropReady;
   await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Render);
   if(generation!=themeTransitionGeneration || !ReferenceEquals(themeTransition,overlay))return;
   double width=RootSurface.ActualWidth,height=RootSurface.ActualHeight;
   if(width<1 || height<1){ClearThemeTransition();return;}
   Point center=ThemeButton.TranslatePoint(new Point(ThemeButton.ActualWidth/2,ThemeButton.ActualHeight/2),RootSurface);
   center.X=Math.Clamp(center.X,0,width);center.Y=Math.Clamp(center.Y,0,height);
   double radius=Math.Max(Math.Max((center-new Point(0,0)).Length,(center-new Point(width,0)).Length),Math.Max((center-new Point(0,height)).Length,(center-new Point(width,height)).Length))+2;
   var circle=new EllipseGeometry(center,0,0);
   overlay.Clip=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(new Rect(0,0,width,height)),circle);
   if(themeFreeze is { } guard)
   {
    await guard.PresentAsync(CancellationToken.None);
    if(generation!=themeTransitionGeneration || !ReferenceEquals(themeTransition,overlay))return;
    ThemeScreenCapture.FlushComposition();
   }
   var animation=new DoubleAnimation(0,radius,TimeSpan.FromMilliseconds(620)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseInOut}};
   animation.Completed+=(_,_)=>{if(generation==themeTransitionGeneration && ReferenceEquals(themeTransition,overlay))ClearThemeTransition();};
   circle.BeginAnimation(EllipseGeometry.RadiusXProperty,animation);
   circle.BeginAnimation(EllipseGeometry.RadiusYProperty,animation.Clone());
   var readyFreeze=themeFreeze;themeFreeze=null;readyFreeze?.Dispose();
  }
  catch(Exception ex){if(!closing)App.Log(ex);if(generation==themeTransitionGeneration){bool pending=themeTransitionPendingApply;themeTransitionPendingApply=false;ClearThemeTransition();if(pending && !closing){ApplyTheme();saveTimer.Stop();saveTimer.Start();}}}
 }
}