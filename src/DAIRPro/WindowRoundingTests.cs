using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 [System.Runtime.InteropServices.DllImport("gdi32.dll")]static extern int GetRgnBox(IntPtr region,out NativeRect bounds);
 internal static async Task VerifyWindowRoundingAsync(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();void Check(bool ok,string s){if(!ok)throw new InvalidOperationException(s);checks.Add(s);}
  Check(new Preferences().WindowRounding==.5&&Library.Load().WindowRounding==.5,"Default/missing preference is exactly 50 percent");Check(WindowCorners.Normalize(double.NaN)==.5&&WindowCorners.Normalize(-1)==0&&WindowCorners.Normalize(3)==1,"Invalid imports normalized");
  Library.Save(new Preferences{Theme="graphite",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var w=new MainWindow(){Width=1100,Height=760,ShowActivated=false,ShowInTaskbar=false};var windows=new List<Window>();
  async Task Idle(Window owner){await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(180);owner.UpdateLayout();}
  IEnumerable<DependencyObject> Desc(DependencyObject a){yield return a;for(int i=0;i<VisualTreeHelper.GetChildrenCount(a);i++)foreach(var b in Desc(VisualTreeHelper.GetChild(a,i)))yield return b;}
  Slider RoundSlider(StudioDialog a)=>Desc(a).OfType<Slider>().Single(s=>AutomationProperties.GetName(s) is "Скругление окон" or "Window rounding");
  int Cut(Window window){
   var region=CreateRectRgn(0,0,0,0);
   try{int type=GetWindowRgn(new WindowInteropHelper(window).Handle,region);if(type==0)return 0;if(GetRgnBox(region,out var bounds)==0)return 0;int count=0;for(int x=0;x<32;x++)for(int y=0;y<32;y++)if(!PtInRegion(region,bounds.Left+x,bounds.Top+y))count++;return count;}
   finally{DeleteObject(region);}
  }
  int Native(Window target,double radius,string tag){var chrome=WindowChrome.GetWindowChrome(target)!;if(target is StudioDialog {SettingsStudio:true} studio){
   var host=studio.CompositionHost;Check(host?.Active==true&&studio.AllowsTransparency,tag+" AA compositor host active");Check((radius==0?((FrameworkElement)studio.Content).Clip is null:((FrameworkElement)studio.Content).Clip is RectangleGeometry clip&&Math.Abs(clip.RadiusX-radius)<.05),tag+" layered WPF clip "+radius);
   Check(radius==0?host!.RadiusPixels==0:host!.RadiusPixels>=radius,tag+" actual composition radius pixels "+host.RadiusPixels);Check(chrome.CornerRadius.TopLeft==0,tag+" no hard native region rounding");return (int)Math.Round(host.RadiusPixels);
   }Check(target.AllowsTransparency&&chrome.CornerRadius.TopLeft==0,tag+" layered exterior without a hard native mask");double actual=target is MainWindow m?m.RootSurface.CornerRadius.TopLeft:target is MiniPlayerWindow mini?mini.Surface.CornerRadius.TopLeft:((FrameworkElement)target.Content).Clip is RectangleGeometry geometry?geometry.RadiusX:0;
   Check(Math.Abs(actual-radius)<.05,tag+" actual exterior radius "+actual);return (int)Math.Round(actual*100);}

  void SaveBitmap(BitmapSource b,string path){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(b));using var fs=File.Create(Path.Combine(directory,path));png.Save(fs);}
  void Capture(Window win,FrameworkElement visual,string tag){
   if(ThemeScreenCapture.CaptureTestHwnd(win) is BitmapSource native)SaveBitmap(native,tag+"-hwnd.png");
   foreach(double scale in new[]{1d,1.5}){
    var b=new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth*scale),(int)Math.Ceiling(visual.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);b.Render(visual);SaveBitmap(b,tag+"-"+(int)(scale*100)+".png");
   }
  }
  try{
   w.Show();await Idle(w);w.OpenAppearance();var a=w.appearanceWindow!;await Idle(a);var slider=RoundSlider(a);Check(slider.Value==.5&&slider.Focusable&&slider.ToolTip is ToolTip,"Live Hi-Fi control defaults to 50% and has tooltip");
   int previousMain=-1,previousDialog=-1;
   foreach(double value in new[]{0d,.5,1d}){
    slider.Value=value;await Idle(a);await Idle(w);
    Check(w.preferences.WindowRounding==value&&w.RootSurface.CornerRadius.TopLeft==24*value&&w.MainOutline.Visibility==Visibility.Collapsed&&w.RootSurface.BorderThickness.Left==0,"Painted rim tracks slider");
    int m=Native(w,24*value,"main-"+(int)(value*100));int d=Native(a,32*value,"settings-"+(int)(value*100));Check(m>previousMain&&d>previousDialog,"Increasing percent changes native geometry monotonically");previousMain=m;previousDialog=d;
    Capture(w,w.RootSurface,"main-"+(int)(value*100));a.RenderPreview(Path.Combine(directory,"settings-"+(int)(value*100)+"-100.png"),1);a.RenderPreview(Path.Combine(directory,"settings-"+(int)(value*100)+"-150.png"),1.5);if(ThemeScreenCapture.CaptureTestHwnd(a) is BitmapSource cap)SaveBitmap(cap,"settings-"+(int)(value*100)+"-hwnd.png");
   }
   a.Width=a.MinWidth;await Idle(a);slider.BringIntoView();await Idle(a);Check(slider.ActualWidth>40,"Window rounding accessible in narrow settings");
   a.WindowState=WindowState.Maximized;await Idle(a);Native(a,0,"maximized settings");a.WindowState=WindowState.Normal;await Idle(a);Native(a,32,"restored settings");
   a.WindowState=WindowState.Minimized;await Idle(a);a.WindowState=WindowState.Normal;await Idle(a);Native(a,32,"settings minimize and restore");
   w.SavePreferences();Check(Library.Load().WindowRounding==1,"Window rounding persists on disk");a.Close();
   w.WindowState=WindowState.Maximized;await Idle(w);Native(w,0,"maximized main");Check(w.RootSurface.CornerRadius.TopLeft==0&&w.MainContents.Clip is null,"Maximized main square rim and no clip");w.WindowState=WindowState.Normal;await Idle(w);Native(w,24,"restored main");
   w.WindowState=WindowState.Minimized;await Idle(w);w.WindowState=WindowState.Normal;await Idle(w);Native(w,24,"main minimized/restored");
   w.EnterFullscreenCore();await Idle(w);Native(w,0,"fullscreen main");Check(w.RootSurface.CornerRadius.TopLeft==0&&w.MainContents.Clip is null,"Fullscreen always square");w.ExitFullscreenCore();await Idle(w);Native(w,24,"exit fullscreen");
   w.EnterMiniPlayer();await Idle(w.miniPlayer!);var mini=w.miniPlayer!;w.OpenAppearance();a=w.appearanceWindow!;await Idle(a);slider=RoundSlider(a);int last=-1;
   foreach(double value in new[]{0d,.5,1d}){slider.Value=value;await Idle(a);await Idle(mini);Check(mini.Surface.CornerRadius.TopLeft==32*value,"Mini painted boundary follows global rounding");int cut=Native(mini,32*value,"mini-"+(int)(value*100));Check(cut>last,"Mini native cutout increases");last=cut;Capture(mini,mini.Surface,"mini-"+(int)(value*100));}
   a.Close();w.ReturnFromMini();await Idle(w);
   var p=new OutputSettings(w.preferences){Owner=w,ShowActivated=false,ShowInTaskbar=false};windows.Add(p);p.Show();await Idle(p);Native(p,32,"output settings inherits new 100%");
   var browser=new FileBrowserWindow(directory,[],_=>Task.FromResult(false),_=>{},_=>{},false,120,(_,_)=>{}){Owner=w,ShowActivated=false,ShowInTaskbar=false};windows.Add(browser);browser.Show();await Idle(browser);Native(browser,32,"file browser inherits new 100%");
   browser.ToggleBrowserFullscreen();await Idle(browser);Native(browser,0,"file browser fullscreen square");browser.ToggleBrowserFullscreen();await Idle(browser);Native(browser,32,"file browser exits fullscreen rounded");
   foreach(var dialog in windows)dialog.Close();windows.Clear();
   File.WriteAllLines(Path.Combine(directory,"result.txt"),checks);
  }finally{foreach(var dialog in windows)dialog.Close();w.appearanceWindow?.Close();if(w.miniPlayer!=null)w.ReturnFromMini();w.Close();w.DisposePlayer();}
 }
}
