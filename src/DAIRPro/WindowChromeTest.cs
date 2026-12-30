using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,uint message,IntPtr wparam,IntPtr lparam);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
 [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr hwnd,int index);
 public async Task VerifyWindowChromeAsync(string directory)
 {
  var previousForeground=GetForegroundWindow();var checks=new List<object>();bool activeVerified=false;
  ShowInTaskbar=false;ShowActivated=false;Left=-4000;Top=-4000;
  try
  {
   Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);UpdateLayout();
   var handle=new WindowInteropHelper(this).Handle;
   VerifySliderHitAreas(directory);
   int Hit(Point point)
   {
    int x=(int)Math.Round(point.X),y=(int)Math.Round(point.Y);long packed=(ushort)x|((long)(ushort)y<<16);
    return SendMessage(handle,0x0084,IntPtr.Zero,new IntPtr(packed)).ToInt32();
   }
   void Verify(string state)
   {
    foreach(var (name,point) in new[]{("logo",new Point(70,25)),("title",new Point(270,25)),("emptyCaption",new Point(455,25))})
    {int hit=Hit(PointToScreen(point));if(hit!=2)throw new Exception($"Title bar {name} returned {hit}, expected native HTCAPTION, state={state}");checks.Add(new{state,area=name,hit});}
    foreach(var element in new FrameworkElement[]{ThemeButton,MiniButton,VolumeSlider,MuteButton,MinimizeButton,MaximizeButton,CloseButton})
    {int hit=Hit(element.PointToScreen(new Point(element.ActualWidth/2,element.ActualHeight/2)));if(hit!=1)throw new Exception($"Header control {element.Name} returned {hit}, expected HTCLIENT, state={state}");checks.Add(new{state,area=element.Name,hit});}
    foreach(double y in new[]{2d,VolumeSlider.ActualHeight-2})
    {int hit=Hit(VolumeSlider.PointToScreen(new Point(VolumeSlider.ActualWidth/2,y)));if(hit!=1)throw new Exception("Expanded volume area treated as caption");checks.Add(new{state,area="VolumeSlider expanded",y,hit});}
    if(Hit(PointToScreen(new Point(650,250)))!=1)throw new Exception("Library unexpectedly treated as caption");
    foreach(var (name,point,expected) in new[]{("leftResize",new Point(2,RootSurface.ActualHeight/2),10),("rightResize",new Point(RootSurface.ActualWidth-2,RootSurface.ActualHeight/2),11),("bottomResize",new Point(RootSurface.ActualWidth/2,RootSurface.ActualHeight-2),15),("cornerResize",new Point(2,2),13)})
    {int hit=Hit(PointToScreen(point));if(hit!=expected)throw new Exception($"Borderless resize {name} returned {hit}, expected {expected}");checks.Add(new{state,area=name,hit});}
   }
   Verify("inactive");
   Activate();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);activeVerified=IsActive;Verify(activeVerified?"active":"activationRequested");
   SendMessage(handle,0x0086,IntPtr.Zero,new IntPtr(-1));Verify("inactiveCaption");
   bool layeredWindow=(GetWindowLong(handle,-20)&0x80000)!=0;
   RenderPreview(Path.Combine(directory,"background.png"));
   var bitmap=new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.GetFullPath(Path.Combine(directory,"background.png"))));
   var pixel=new byte[4];bitmap.CopyPixels(new Int32Rect(900,400,1,1),pixel,4,0);int renderedBackgroundAlpha=pixel[3];
   if(AllowsTransparency || layeredWindow || Opacity!=1 || RootSurface.Opacity!=1 || renderedBackgroundAlpha!=255)throw new Exception("Album background must hide the desktop and preserve opaque foreground");
   File.WriteAllText(Path.Combine(directory,"window-chrome.json"),JsonSerializer.Serialize(new{passed=true,activeVerified,checks,layeredWindow,allowsTransparency=AllowsTransparency,windowOpacity=Opacity,backgroundAlpha=((System.Windows.Media.SolidColorBrush)Resources["MainBg"]).Color.A,renderedBackgroundAlpha,foregroundOpacity=RootSurface.Opacity,scope="Native caption/control hit tests and opaque album-background pixel alpha. No synthetic mouse movement or desktop capture."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{Close();if(previousForeground!=IntPtr.Zero)SetForegroundWindow(previousForeground);}
 }
 void VerifySliderHitAreas(string directory)
 {
  var checks=new List<object>();
  foreach(var slider in new[]{VolumeSlider,SeekBar})
  {
   double oldValue=slider.Value,oldMaximum=slider.Maximum;
   try
   {
    slider.Maximum=100;slider.Value=50;UpdateLayout();
    var track=(System.Windows.Controls.Primitives.Track)slider.Template.FindName("PART_Track",slider);
    if(slider.ActualHeight<35.9 || track.ActualHeight<35.9 || !slider.IsMoveToPointEnabled)throw new Exception($"Slider target too small: {slider.Name}, slider={slider.ActualHeight}, track={track.ActualHeight}, moveToPoint={slider.IsMoveToPointEnabled}");
    foreach(double x in new[]{1d,slider.ActualWidth*.25,slider.ActualWidth*.5,slider.ActualWidth*.75,slider.ActualWidth-1})
    foreach(double y in new[]{2d,slider.ActualHeight*.5,slider.ActualHeight-2})
    {
     DependencyObject? hit=slider.InputHitTest(new Point(x,y)) as DependencyObject;
     string? target=null;
     for(var node=hit;node is not null && node!=slider;node=VisualTreeHelper.GetParent(node))
     {if(node is Thumb){target="thumb";break;}if(node is RepeatButton){target="track";break;}}
     if(target is null)throw new Exception($"Slider has dead click area: {slider.Name} ({x},{y})");
     var point=slider.TranslatePoint(new Point(x,y),track);double value=track.ValueFromPoint(point);
     var centre=slider.TranslatePoint(new Point(x,slider.ActualHeight*.5),track);
     if(!double.IsFinite(value) || Math.Abs(value-track.ValueFromPoint(centre))>1e-8)throw new Exception("Slider value depends on vertical click position");
     checks.Add(new{slider=slider.Name,x,y,target,value});
    }
   }
   finally{slider.Maximum=oldMaximum;slider.Value=oldValue;}
  }
  File.WriteAllText(Path.Combine(directory,"slider-hit-areas.json"),JsonSerializer.Serialize(new{passed=true,volumeHeightDip=36,seekHeightDip=48,waveHeightDip=16,checks,scope="WPF hit tests above/below the visual line and at the thumb, plus vertical-independent value mapping. No sound or synthetic mouse movement."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
