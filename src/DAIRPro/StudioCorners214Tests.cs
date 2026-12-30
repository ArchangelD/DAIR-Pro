using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
 [StructLayout(LayoutKind.Sequential)]struct ProbePoint215{public int X,Y;}
 [DllImport("user32.dll",EntryPoint="WindowFromPoint")]static extern IntPtr CornerWindow215(ProbePoint215 point);
 [DllImport("user32.dll",EntryPoint="IsWindow")]static extern bool CornerIsWindow215(IntPtr h);
 [DllImport("user32.dll",EntryPoint="IsWindowEnabled")]static extern bool CornerEnabled215(IntPtr h);
 [DllImport("user32.dll",EntryPoint="IsWindowVisible")]static extern bool CornerVisible215(IntPtr h);
 [DllImport("user32.dll",EntryPoint="GetWindowTextLengthW")]static extern int CornerTitleLength215(IntPtr h);
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int CornerStyle215(IntPtr h,int index);
 [DllImport("user32.dll",EntryPoint="SendMessageW")]static extern IntPtr CornerMessage215(IntPtr h,uint msg,IntPtr wp,IntPtr lp);
 static IntPtr Pack215(int x,int y)=>new IntPtr(((long)(ushort)y<<16)|(ushort)x);
 internal static async Task VerifyStudioCorners214Async(string directory)
 {
  Directory.CreateDirectory(directory);Library.Save(new Preferences{Theme="aurora",Mode="WASAPI Shared",AutoFindLyrics=false,RestoreQueue=false,InterfaceAnimations=false});
  var checks=new List<string>();void Check(bool yes,string s){if(!yes)throw new Exception(s);checks.Add(s);}
  var w=new MainWindow(){WindowStartupLocation=WindowStartupLocation.Manual,Left=-28000,Top=-28000,ShowActivated=false,ShowInTaskbar=false};
  var work=SystemParameters.WorkArea;double bw=Math.Min(1100,work.Width-40),bh=Math.Min(820,work.Height-40);
  var magenta=new SolidColorBrush(Color.FromRgb(235,5,215));var aqua=new SolidColorBrush(Color.FromRgb(0,220,220));
  var backCanvas=new Canvas{Background=magenta};
  // Central stripe region tests real live blur; the outside perimeter is a
  // contrasting steady color so the subpixel curve can be measured precisely.
  for(int x=80;x<bw-80;x+=14){var stripe=new Border{Width=7,Height=Math.Max(0,bh*.38),Background=aqua};Canvas.SetLeft(stripe,x);Canvas.SetTop(stripe,bh*.46);backCanvas.Children.Add(stripe);}
  var back=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,Left=work.Left+(work.Width-bw)/2,Top=work.Top+(work.Height-bh)/2,Width=bw,Height=bh,ShowInTaskbar=false,Topmost=true,Background=magenta,Content=backCanvas};
  var screens=new List<StudioDialog>();
  async Task Idle(Window owner,int ms=220){await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(ms);owner.UpdateLayout();}
  void Save(BitmapSource b,string path){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(b));using var fs=File.Create(Path.Combine(directory,path));png.Save(fs);}
  StudioCompositionHost Native(StudioDialog win,double amount,string tag,bool visible=true){
   var host=win.CompositionHost;Check(host?.Active==true&&win.AllowsTransparency,tag+" live native Composition host and per-pixel WPF");
   var h=host!.NativeHandle;var hwnd=new WindowInteropHelper(win).Handle;
   Check(!CornerEnabled215(h)&&CornerTitleLength215(h)==0,tag+" composition HWND disabled and untitled");
   int ex=CornerStyle215(h,-20);Check((ex&(0x80|0x08000000|0x00200000))==(0x80|0x08000000|0x00200000)&&(ex&0x40000)==0,tag+" noactivate tool-window, no taskbar/Alt-Tab app window flag");
   Check(CornerMessage215(h,0x84,IntPtr.Zero,IntPtr.Zero).ToInt64()==-1,tag+" host explicitly HTTRANSPARENT");
   Check(GetWindowRect(hwnd,out var rect),tag+" actual WPF bounds");Check(GetWindowRect(h,out var hb),tag+" actual host bounds");
   if(visible){Check(host.Visible&&host.ImmediatelyBelow,tag+" host visible directly behind overlay");Check(rect.Left==hb.Left&&rect.Top==hb.Top&&rect.Right==hb.Right&&rect.Bottom==hb.Bottom,tag+" bounds exactly align");}
   double expected=amount*32*GetDpiForWindow(hwnd)/96d;
   Check(Math.Abs(host.RadiusPixels-expected)<1,tag+" genuine variable compositor clip radius "+host.RadiusPixels+" px");
   var content=(FrameworkElement)win.Content;
   if(amount>0){Check(content.Clip is RectangleGeometry geometry&&Math.Abs(geometry.RadiusX-32*amount)<.05,tag+" WPF UI clip same radius");
    if(visible){foreach(var (x,y) in new[]{(rect.Left+1,rect.Top+1),(rect.Right-2,rect.Top+1),(rect.Left+1,rect.Bottom-2),(rect.Right-2,rect.Bottom-2)})Check(CornerWindow215(new ProbePoint215{X=x,Y=y})!=hwnd,tag+" exterior corner not interactive WPF");}}
   else Check(content.Clip==null,tag+" no unnecessary clipping maximized/square");
   Check(win.StudioTintBrush?.GradientStops.Select(x=>x.Color).Distinct().Count()==1,tag+" no added diagonal gradient");
   Check(System.Windows.Shell.WindowChrome.GetWindowChrome(win)?.CornerRadius.TopLeft==0,tag+" no binary GDI rounding from WindowChrome");
   checks.Add(tag+" actual DPI "+GetDpiForWindow(hwnd));
   return host;
  }
  BitmapSource? actualCapture(StudioDialog win){
   var visual=(FrameworkElement)win.Content;var dpi=VisualTreeHelper.GetDpi(visual);
   int width=(int)Math.Round(visual.ActualWidth*dpi.DpiScaleX),height=(int)Math.Round(visual.ActualHeight*dpi.DpiScaleY);
   var hwnd=new WindowInteropHelper(win).Handle;var bg=new WindowInteropHelper(back).Handle;var host=win.CompositionHost?.NativeHandle??IntPtr.Zero;
   // Only the known synthetic topmost fixture may bypass foreground capture
   // protection: the full crop lies over the test background, and five
   // physical probes verify that no unrelated window covers the crop.
   bool fixture=false;if(GetWindowRect(hwnd,out var rc)&&GetWindowRect(bg,out var br)&&rc.Left>=br.Left&&rc.Top>=br.Top&&rc.Right<=br.Right&&rc.Bottom<=br.Bottom){
    var points=new[]{(rc.Left+1,rc.Top+1),(rc.Right-2,rc.Top+1),(rc.Left+1,rc.Bottom-2),(rc.Right-2,rc.Bottom-2),((rc.Left+rc.Right)/2,(rc.Top+rc.Bottom)/2)};
    fixture=points.All(pt=>{var h=CornerWindow215(new ProbePoint215{X=pt.Item1,Y=pt.Item2});return h==hwnd||h==host||h==bg;})&&CornerWindow215(new ProbePoint215{X=points[4].Item1,Y=points[4].Item2})==hwnd;
   }
   return ThemeScreenCapture.Capture(win,visual,width,height,dpi,fixture);
  }
  byte[] pixels(BitmapSource b){var px=new byte[b.PixelWidth*b.PixelHeight*4];new FormatConvertedBitmap(b,PixelFormats.Bgra32,null,0).CopyPixels(px,b.PixelWidth*4,0);return px;}
  async Task<BitmapSource?> Screen(StudioDialog win,string name,double rounding){
   win.Activate();await Idle(win);
   var bmp=actualCapture(win);
   if(bmp!=null){
    Save(bmp,name+"-composited.png");checks.Add(name+" actual desktop composite captured");var px=pixels(bmp);
    if(rounding>=.5){
     double rr=32*rounding*VisualTreeHelper.GetDpi(win).DpiScaleX;
     for(int corner=0;corner<4;corner++){
      int X(int x)=>corner%2==0?x:bmp.PixelWidth-1-x;
      int Y(int y)=>corner<2?y:bmp.PixelHeight-1-y;
      Color At(int x,int y){int i=(Y(y)*bmp.PixelWidth+X(x))*4;return Color.FromRgb(px[i+2],px[i+1],px[i]);}
      var exterior=At(1,1);Check(exterior.R>150&&exterior.B>150&&exterior.R-exterior.G>100,name+" corner "+corner+" reveals synthetic background, not gray plate");
      int intermediate=0;
      for(int y=(int)(rr*.13);y<(int)(rr*.72);y++){
       double crossing=rr-Math.Sqrt(rr*rr-(rr-y-.5)*(rr-y-.5));int start=Math.Max(0,(int)Math.Floor(crossing)-2),finish=(int)Math.Ceiling(crossing)+4;
       var outside=At(start,y);var inside=At(finish+2,y);double span=outside.R-inside.R;if(span<45)continue;
       for(int x=start+1;x<finish;x++){var c=At(x,y);double coverage=(outside.R-c.R)/span;if(coverage>.06&&coverage<.94&&c.B>15&&c.R>inside.R&&c.R<outside.R)intermediate++;}
      }
      Check(intermediate>=3,name+" corner "+corner+" has "+intermediate+" real intermediate signed coverage pixels");
     }
    }
   }else checks.Add(name+" foreground screen capture unavailable");
   foreach(double scale in new[]{1d,1.5})win.RenderPreview(Path.Combine(directory,name+"-"+(int)(scale*100)+".png"),scale);
   return bmp;
  }
  try{
   w.Show();back.Owner=w;back.Show();await Idle(back);
   screens.Add(new AppearanceWindow(w.preferences,w.AppearanceChanged));screens.Add(new OutputSettings(w.preferences));screens.Add(new DeviceProfilesWindow(w.preferences,()=>{},()=>{},_=>[new OutputDevice("qa","Fixture")]));
   foreach(var d in screens){
    d.Owner=back;d.WindowStartupLocation=WindowStartupLocation.Manual;d.Width=Math.Min(d.Width,bw-70);d.Height=Math.Min(d.Height,bh-60);d.Left=back.Left+35;d.Top=back.Top+30;d.ShowInTaskbar=false;d.Topmost=true;d.Show();await Idle(d);
    if(d is OutputSettings){var tabs=FindTab(d);var updates=tabs?.Items.OfType<TabItem>().FirstOrDefault(t=>Equals(t.Header,"Обновления"));if(updates!=null)tabs!.SelectedItem=updates;}
    foreach(double amount in new[]{0d,.5,.5230607966457023,1d}){w.preferences.WindowRounding=amount;w.AppearanceChanged();await Idle(d);d.Activate();await Idle(d);string tag=d.GetType().Name+"-"+(int)Math.Round(amount*100);Native(d,amount,tag);await Screen(d,tag,amount);}
    var host=d.CompositionHost!;var handle=host.NativeHandle;
    if(d is OutputSettings){
      // A blank part of the actual Updates tab lies over alternating cyan /
      // magenta desktop stripes. A live backdrop must remove their sharp
      // transitions and must respond when those stripes change color.
      var before=actualCapture(d);if(before!=null){
       var px=pixels(before);var dpi=VisualTreeHelper.GetDpi(d);int y=(int)Math.Round((back.Top+bh*.63-d.Top)*dpi.DpiScaleY);
       int x0=(int)(before.PixelWidth*.58),x1=(int)(before.PixelWidth*.79);y=Math.Clamp(y,0,before.PixelHeight-1);
       var values=Enumerable.Range(x0,x1-x0).Select(x=>px[(y*before.PixelWidth+x)*4+2]).ToArray();
       Check(values.Max()-values.Min()<12,"actual central stripe edges are blurred, not sharp");double mean=values.Average(v=>(double)v);
       foreach(var stripe in backCanvas.Children.OfType<Border>())stripe.Background=new SolidColorBrush(Color.FromRgb(235,220,10));
       await Idle(d,450);var changed=actualCapture(d);Check(changed!=null,"real composite after background color change");Save(changed!,"actual-background-color-change.png");
       var cp=pixels(changed!);double next=Enumerable.Range(x0,x1-x0).Average(x=>(double)cp[(y*changed!.PixelWidth+x)*4+2]);
       Check(Math.Abs(next-mean)>12,"desktop backdrop updates live when underlying color changes");
       foreach(var stripe in backCanvas.Children.OfType<Border>())stripe.Background=aqua;await Idle(d,350);
       var neutral=new SolidColorBrush(Color.FromRgb(105,105,105));back.Background=neutral;backCanvas.Background=neutral;foreach(var stripe in backCanvas.Children.OfType<Border>())stripe.Visibility=Visibility.Collapsed;
       var means=new List<double>();foreach(double amount in new[]{0d,.5,1d}){
        w.preferences.WindowRounding=.5230607966457023;w.preferences.WindowTransparency=amount;w.AppearanceChanged();await Idle(d,400);d.Activate();await Idle(d);
        Native(d,.5230607966457023,"neutral-"+(int)(amount*100));
        Check(Math.Abs(host.TransparencyFactor-WindowBackdrop.Factor(amount))<.001&&d.Opacity==1,"neutral transparency factor preserved without fading controls "+amount);
        var gray=actualCapture(d);Check(gray!=null,"real neutral composite captured "+amount);Save(gray!,"neutral-"+(int)(amount*100)+"-composited.png");var gp=pixels(gray!);
        int sx=(int)(gray!.PixelWidth*.70),sy=(int)(gray.PixelHeight*.66);var samples=new List<double>();for(int yy=sy-4;yy<=sy+4;yy++)for(int xx=sx-20;xx<=sx+20;xx++){int k=(yy*gray.PixelWidth+xx)*4;Check(Math.Max(gp[k],Math.Max(gp[k+1],gp[k+2]))-Math.Min(gp[k],Math.Min(gp[k+1],gp[k+2]))<25,"neutral backdrop no unintended vivid tint");samples.Add((gp[k]+gp[k+1]+gp[k+2])/3d);}
        means.Add(samples.Average());checks.Add("neutral "+amount+" interior mean "+means[^1]);
       }
       Check(means[1]>means[0]+3&&means[2]>means[1]+3,"actual neutral brightness increases monotonically with transparency");
       back.Background=magenta;backCanvas.Background=magenta;foreach(var stripe in backCanvas.Children.OfType<Border>())stripe.Visibility=Visibility.Visible;w.preferences.WindowRounding=1;w.preferences.WindowTransparency=0;w.AppearanceChanged();await Idle(d,350);
      }
    }
    w.preferences.WindowTransparency=1;w.AppearanceChanged();await Idle(d);Check(Math.Abs(host.TransparencyFactor-.55)<.001,"window transparency still changes independently");await Screen(d,d.GetType().Name+"-transparent",1);
    w.preferences.WindowTransparency=0;w.AppearanceChanged();
    host.SetAppearance(host.Tint,host.TransparencyFactor,32,false);Check(!host.Visible&&!CornerVisible215(handle),"fallback hides host when disabled");host.SetAppearance(host.Tint,1,32,true);await Idle(d);Check(host.Visible,"native material restores from fallback");
    back.Activate();await Idle(d);d.Activate();await Idle(d);Native(d,1,d.GetType().Name+" reactivated");
    d.Width-=25;d.Left+=7;await Idle(d);Native(d,1,d.GetType().Name+" resized and moved");
    var other=new Window{Owner=back,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,Left=d.Left+d.Width*.3,Top=d.Top+d.Height*.3,Width=100,Height=92,Topmost=true,ShowInTaskbar=false,Background=Brushes.LimeGreen};other.Show();other.Activate();await Idle(other);var otherHandle=new WindowInteropHelper(other).Handle;GetWindowRect(otherHandle,out var ob);Check(CornerWindow215(new ProbePoint215{X=(ob.Left+ob.Right)/2,Y=(ob.Top+ob.Bottom)/2})==otherHandle,"other app stays above backdrop, no activation theft");other.Close();
    d.Hide();await Idle(d);Check(!CornerVisible215(handle),"host hidden when WPF dialog hidden");d.Show();d.Activate();await Idle(d,400);Native(d,1,d.GetType().Name+" re-shown");
    d.WindowState=WindowState.Minimized;await Idle(d);Check(!CornerVisible215(handle),"host hidden when minimized");d.WindowState=WindowState.Normal;await Idle(d,450);d.Activate();await Idle(d);Native(d,1,d.GetType().Name+" minimized/restored");await Screen(d,d.GetType().Name+"-restored",1);
    d.WindowState=WindowState.Maximized;await Idle(d);Native(d,0,d.GetType().Name+" maximized");d.WindowState=WindowState.Normal;await Idle(d,450);d.Activate();await Idle(d);Native(d,1,d.GetType().Name+" maximized/restored");
    d.Close();Check(!CornerIsWindow215(handle),"closed WPF dialog destroys native host, no ghost HWND");
   }
   var modal=new OutputSettings(w.preferences){Owner=back,WindowStartupLocation=WindowStartupLocation.Manual,Left=back.Left+35,Top=back.Top+30,Width=Math.Min(940,bw-70),Height=Math.Min(730,bh-60),ShowInTaskbar=false,Topmost=true};
   var completion=new TaskCompletionSource();IntPtr nativeModal=IntPtr.Zero;
   modal.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(async()=>{try{await Idle(modal);var h=Native(modal,1,"real modal playback settings");nativeModal=h.NativeHandle;Check(!CornerEnabled215(new WindowInteropHelper(back).Handle),"real ShowDialog disables owner while host stays passive");await Screen(modal,"actual-modal",1);completion.TrySetResult();}catch(Exception e){completion.TrySetException(e);}finally{modal.Close();}}));
   modal.ShowDialog();await completion.Task;Check(CornerEnabled215(new WindowInteropHelper(back).Handle),"modal close re-enables owner");Check(!CornerIsWindow215(nativeModal),"modal native host destroyed on close");
   Check(checks.Count(s=>s.Contains("actual desktop composite captured"))>=6,"actual composite evidence across all settings windows");
   File.WriteAllLines(Path.Combine(directory,"result.txt"),checks);
  }catch{File.WriteAllLines(Path.Combine(directory,"result.txt"),checks);throw;}finally{foreach(var d in screens.Where(d=>d.IsVisible))d.Close();back.Close();w.Close();}
  static TabControl? FindTab(DependencyObject node){if(node is TabControl t)return t;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)if(FindTab(VisualTreeHelper.GetChild(node,i)) is {} result)return result;return null;}
 }
}
