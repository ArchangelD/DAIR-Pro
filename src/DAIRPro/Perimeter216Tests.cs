using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyPerimeter216Async(string dir){
  Directory.CreateDirectory(dir);Library.Save(new Preferences{Theme="aurora",WindowRounding=.523,WindowTransparency=.565,RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var list=new List<string>();void Check(bool ok,string s){if(!ok)throw new Exception(s);list.Add(s);File.WriteAllLines(Path.Combine(dir,"result.txt"),list);}
  var work=SystemParameters.WorkArea;double bw=Math.Min(1250,work.Width-40),bh=Math.Min(900,work.Height-40);
  var back=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,Left=work.Left+(work.Width-bw)/2,Top=work.Top+(work.Height-bh)/2,Width=bw,Height=bh,ShowInTaskbar=false,Topmost=true,Background=new SolidColorBrush(Color.FromRgb(235,5,215))};
  var w=new MainWindow{WindowStartupLocation=WindowStartupLocation.Manual,ShowInTaskbar=false,Topmost=true};
  async Task Idle(Window owner,int ms=350){await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(ms);owner.UpdateLayout();}
  void Place(Window d){d.WindowStartupLocation=WindowStartupLocation.Manual;d.Width=Math.Min(d.Width,bw-70);d.Height=Math.Min(d.Height,bh-60);d.Left=back.Left+35;d.Top=back.Top+30;d.Topmost=true;d.ShowInTaskbar=false;}
  async Task Snap(Window win,FrameworkElement visual,string tag,double rounding,double max,IntPtr host,Window? foreground=null){
   if(foreground==null)win.Activate();await Idle(win);
   var dpi=VisualTreeHelper.GetDpi(visual);var hwnd=new WindowInteropHelper(win).Handle;var bg=new WindowInteropHelper(back).Handle;
   var fh=foreground==null?IntPtr.Zero:new WindowInteropHelper(foreground).Handle;
   Check(GetWindowRect(hwnd,out var rc)&&GetWindowRect(bg,out var br)&&rc.Left>=br.Left&&rc.Top>=br.Top&&rc.Right<=br.Right&&rc.Bottom<=br.Bottom,tag+" inside fixture");
   var points=new[]{(rc.Left+1,rc.Top+1),(rc.Right-2,rc.Top+1),(rc.Left+1,rc.Bottom-2),(rc.Right-2,rc.Bottom-2),((rc.Left+rc.Right)/2,(rc.Top+rc.Bottom)/2)};
   Check(points.All(pt=>{var h=CornerWindow215(new ProbePoint215{X=pt.Item1,Y=pt.Item2});return h==hwnd||h==host||h==bg||(fh!=IntPtr.Zero&&h==fh);}),tag+" only synthetic fixture visible");
   var center=CornerWindow215(new ProbePoint215{X=points[4].Item1,Y=points[4].Item2});Check(center==hwnd||(fh!=IntPtr.Zero&&center==fh),tag+" actual content in center");
   int width=(int)Math.Round(visual.ActualWidth*dpi.DpiScaleX),height=(int)Math.Round(visual.ActualHeight*dpi.DpiScaleY);
   var bmp=ThemeScreenCapture.Capture(win,visual,width,height,dpi,true);Check(bmp!=null,tag+" actual composite "+GetDpiForWindow(hwnd));
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp!));using(var fs=File.Create(Path.Combine(dir,tag+".png")))png.Save(fs);
   var px=new byte[width*height*4];new FormatConvertedBitmap(bmp!,PixelFormats.Bgra32,null,0).CopyPixels(px,width*4,0);
   if(rounding>=.5){double rr=max*rounding*dpi.DpiScaleX;for(int c=0;c<4;c++){
    Color At(int x,int y){int pos=((c<2?y:height-1-y)*width+(c%2==0?x:width-1-x))*4;return Color.FromRgb(px[pos+2],px[pos+1],px[pos]);}
    var outside=At(1,1);Check(outside.R>150&&outside.B>150&&outside.R-outside.G>100,tag+" clean corner "+c);
    int intermediate=0;
    for(int y=(int)(rr*.13);y<(int)(rr*.72);y++){double crossing=rr-Math.Sqrt(rr*rr-(rr-y-.5)*(rr-y-.5));int a=Math.Max(0,(int)Math.Floor(crossing)-2),z=(int)Math.Ceiling(crossing)+4;var exterior=At(a,y);var inside=At(z+2,y);double span=exterior.R-inside.R;if(span<45)continue;for(int x=a+1;x<z;x++){var col=At(x,y);double coverage=(exterior.R-col.R)/span;if(coverage>.06&&coverage<.94&&col.R>inside.R&&col.R<exterior.R)intermediate++;}}
    Check(intermediate>=3,tag+" real AA "+c+" pixels="+intermediate);
   }}
  }
  try{
   back.Show();Place(w);w.Show();await Idle(w,600);await w.BackdropReady;
   foreach(var theme in new[]{"graphite","aurora"}){
    foreach(double amount in new[]{0d,.523,.78,1d}){
      w.preferences.Theme=theme;w.preferences.WindowTransparency=theme=="aurora"?.565:0;w.preferences.WindowRounding=amount;w.AppearanceChanged();await w.BackdropReady;await Idle(w,300);
      Check(w.AllowsTransparency&&w.MainOutline.Visibility==Visibility.Collapsed&&w.RootSurface.BorderThickness==new Thickness(0),"no duplicate main border");
      await Snap(w,w.RootSurface,"main-"+theme+"-"+(int)Math.Round(amount*100),amount,24,w.mainRendererBackdrop?.Host?.NativeHandle??IntPtr.Zero);
    }
   }
   w.preferences.WindowRounding=.523;w.AppearanceChanged();await Idle(w);
   var settings=new AppearanceWindow(w.preferences,w.AppearanceChanged){Owner=w,Width=Math.Min(750,w.Width-100),Height=Math.Min(550,w.Height-100),Left=w.Left+50,Top=w.Top+50,Topmost=true,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual};settings.Show();settings.Activate();await Idle(settings);
   await Snap(w,w.RootSurface,"main-inactive",.523,24,w.mainRendererBackdrop?.Host?.NativeHandle??IntPtr.Zero,settings);settings.Close();
   w.WindowState=WindowState.Maximized;await Idle(w);Check(w.RootSurface.CornerRadius.TopLeft==0,"maximized main square");w.WindowState=WindowState.Normal;await Idle(w);Place(w);w.Width-=20;await Idle(w);await Snap(w,w.RootSurface,"main-restored-resized",.523,24,w.mainRendererBackdrop?.Host?.NativeHandle??IntPtr.Zero);
   w.preferences.MiniAlwaysOnTop=true;w.EnterMiniPlayer();var mini=w.miniPlayer!;mini.Left=back.Left+60;mini.Top=back.Top+60;mini.Topmost=true;await Idle(mini);
   foreach(double amount in new[]{0d,.523,.78,1d}){w.preferences.WindowRounding=amount;mini.ApplyTheme(w.preferences);mini.Topmost=true;await Snap(mini,(FrameworkElement)mini.Content,"mini-"+(int)Math.Round(amount*100),amount,32,mini.SpecializedCompositionHost?.NativeHandle??IntPtr.Zero);}
  }finally{w.Close();back.Close();}
 }
}
