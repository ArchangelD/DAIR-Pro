using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyThemePickerBlur220Async(string dir){
  Directory.CreateDirectory(dir);var checks=new List<string>();
  void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);}
  Check(System.Text.Json.JsonSerializer.Deserialize<Preferences>("{}")!.ThemePickerBlur==1,"missing setting defaults to fully frosted");
  Library.Save(new Preferences{Theme="aurora",WindowTransparency=1,ThemePickerBlur=1,InterfaceAnimations=false,RestoreQueue=false,AutoFindLyrics=false});
  var area=SystemParameters.WorkArea;double bw=Math.Min(1500,area.Width-20),bh=Math.Min(920,area.Height-20);
  var canvas=new Canvas{Background=Brushes.DarkSlateGray};
  for(int x=0;x<bw;x+=14){var stripe=new Border{Width=7,Height=bh,Background=Brushes.Cyan};Canvas.SetLeft(stripe,x);canvas.Children.Add(stripe);}
  var back=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,Left=area.Left+(area.Width-bw)/2,Top=area.Top+(area.Height-bh)/2,Width=bw,Height=bh,ShowInTaskbar=false,Topmost=true,Content=canvas};
  var w=new MainWindow{Width=Math.Min(960,bw-420),Height=Math.Min(720,bh-100),Left=back.Left+40,Top=back.Top+30,ShowInTaskbar=false,ShowActivated=true,WindowStartupLocation=WindowStartupLocation.Manual,Topmost=true};w.timer.Stop();
  async Task Idle(int delay=350){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();await Task.Delay(delay);}
  void Save(BitmapSource b,string name){var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));using var fs=File.Create(Path.Combine(dir,name+".png"));enc.Save(fs);}
  Slider? Find(DependencyObject d){if(d is Slider s&&System.Windows.Automation.AutomationProperties.GetName(s).Contains("Размытие палитры тем"))return s;for(int i=0;i<VisualTreeHelper.GetChildrenCount(d);i++)if(Find(VisualTreeHelper.GetChild(d,i)) is {} result)return result;return null;}
  try{
   back.Show();w.Show();await Idle();w.ShowThemePicker(w.ThemeButton);await Idle(600);
   var popup=w.themePicker!;var surface=(Border)popup.Child;var host=w.themePickerCompositionHost;Check(popup.IsOpen&&host?.Active==true&&host.Visible&&host.ImmediatelyBelow,"real native compositor immediately behind picker HWND");
   var h=host!.NativeHandle;var overlay=((HwndSource)PresentationSource.FromVisual(surface)).Handle;var main=new WindowInteropHelper(w).Handle;var bg=new WindowInteropHelper(back).Handle;
   Check(!CornerEnabled215(h)&&CornerTitleLength215(h)==0&&(CornerStyle215(h,-20)&0x40000)==0,"passive untitled host absent from Alt-Tab");
   Check(CornerMessage215(h,0x84,IntPtr.Zero,IntPtr.Zero).ToInt64()==-1,"host HTTRANSPARENT");
   Check(GetWindowRect(overlay,out var r),"actual popup bounds");Check(GetWindowRect(main,out var m),"actual main bounds");Check(GetWindowRect(bg,out var b)&&r.Left>=b.Left&&r.Top>=b.Top&&r.Right<=b.Right&&r.Bottom<=b.Bottom,"picker fully within synthetic fixture");
   Check(r.Left<m.Right&&r.Right>m.Right+80,"actual picker overlaps main edge and synthetic desktop");
   var dpi=VisualTreeHelper.GetDpi(surface);Check(Math.Abs(host.RadiusPixels-surface.CornerRadius.TopLeft*dpi.DpiScaleX)<1,"one actual antialiased rounded native geometry");
   Check(surface.Effect==null&&surface.BorderThickness==new Thickness(0)&&surface.Background is SolidColorBrush clear&&clear.Color.A==1,"UI sharp, no duplicate rim/background");
   Check(Children<Button>(popup.Child).Count(x=>x.Tag is string)==9,"nine unchanged thumbnails");
   var deltas=new List<int>();var averages=new List<double>();
   foreach(double strength in new[]{0d,.5,1d}){
    w.preferences.ThemePickerBlur=strength;w.refreshThemePickerMaterial!();await Idle(450);
    var probes=new[]{(r.Left+1,r.Top+1),(r.Right-2,r.Top+1),(r.Left+1,r.Bottom-2),(r.Right-2,r.Bottom-2),((r.Left+r.Right)/2,(r.Top+r.Bottom)/2)};
    Check(probes.All(pt=>{var wh=CornerWindow215(new ProbePoint215{X=pt.Item1,Y=pt.Item2});return wh==overlay||wh==h||wh==bg||wh==main||wh==w.mainRendererBackdrop?.Host?.NativeHandle;})&&CornerWindow215(new ProbePoint215{X=probes[4].Item1,Y=probes[4].Item2})==overlay,"only known fixture visible");
    var actual=ThemeScreenCapture.Capture(w,surface,(int)Math.Round(surface.ActualWidth*dpi.DpiScaleX),(int)Math.Round(surface.ActualHeight*dpi.DpiScaleY),dpi,true);
    Check(actual!=null,"real composite "+strength);Save(actual!,"picker-"+(int)(strength*100));
    var pixels=new byte[actual!.PixelWidth*actual.PixelHeight*4];new FormatConvertedBitmap(actual,PixelFormats.Bgra32,null,0).CopyPixels(pixels,actual.PixelWidth*4,0);
    int left=Math.Max((int)(actual.PixelWidth*.58),m.Right-r.Left+20),right=actual.PixelWidth-24,y=(int)(18*dpi.DpiScaleY);
    Check(right-left>40,"sample lies on actual desktop side of palette");
    var values=Enumerable.Range(left,right-left).Select(x=>pixels[(y*actual.PixelWidth+x)*4+1]).ToArray();deltas.Add(values.Max()-values.Min());averages.Add(values.Average(x=>(double)x));
    Check(host.BackdropStrength==1-(1-strength)*(1-strength),"native blurred layer strength "+strength);
    Check(surface.Effect==null&&surface.Opacity==1,"controls remain unblurred "+strength);
   }
   Check(deltas[0]>25&&deltas[1]<deltas[0]*.60&&deltas[2]<deltas[1]*.70,"real sharp texture fades "+string.Join(",",deltas));
   w.preferences.WindowTransparency=0;w.refreshThemePickerMaterial!();await Idle();Check(host.BackdropStrength==1&&host.Tint.A>220,"transparency changes independent tint");
   popup.IsOpen=false;await Idle();Check(!CornerIsWindow215(h)&&w.themePickerCompositionHost==null,"no phantom host after close");
   w.OpenAppearance();await Idle();var slider=Find(w.appearanceWindow!);Check(slider!=null&&slider.Minimum==0&&slider.Maximum==1,"real accessible slider");slider!.Value=.35;await Idle(750);Check(Math.Abs(Library.Load().ThemePickerBlur-.35)<.001&&Library.Load().WindowTransparency==0,"slider persisted independently");w.appearanceWindow!.Close();
  }finally{if(w.themePicker?.IsOpen==true)w.themePicker.IsOpen=false;w.Close();back.Close();}
 }
}
