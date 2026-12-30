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
 internal static async Task VerifyFooterEdge219Async(string dir){
  Directory.CreateDirectory(dir);var checks=new List<string>();
  void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);}
  Check(System.Text.Json.JsonSerializer.Deserialize<Preferences>("{}")!.FooterEdgeSoftness==null,"legacy setting absent: original per-theme edge retained");
  Library.Save(new Preferences{Theme="aurora",FooterTransparency=.4,FooterBlurAmount=1,InterfaceAnimations=false,RestoreQueue=false,AutoFindLyrics=false});
  var area=SystemParameters.WorkArea;double bw=Math.Min(1250,area.Width-40),bh=Math.Min(900,area.Height-40);
  var back=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,Left=area.Left+(area.Width-bw)/2,Top=area.Top+(area.Height-bh)/2,Width=bw,Height=bh,ShowInTaskbar=false,Topmost=true,Background=Brushes.DarkSlateGray};
  var w=new MainWindow{Width=Math.Min(1140,bw-70),Height=Math.Min(790,bh-60),Left=back.Left+35,Top=back.Top+30,ShowInTaskbar=false,ShowActivated=true,WindowStartupLocation=WindowStartupLocation.Manual,Topmost=true};w.timer.Stop();
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();await Task.Delay(250);}
  void Save(BitmapSource b,string name){var p=new PngBitmapEncoder();p.Frames.Add(BitmapFrame.Create(b));using var fs=File.Create(Path.Combine(dir,name+".png"));p.Save(fs);}
  BitmapSource Native(string name){
   var dpi=VisualTreeHelper.GetDpi(w.RootSurface);var hwnd=new WindowInteropHelper(w).Handle;var bg=new WindowInteropHelper(back).Handle;var host=w.mainRendererBackdrop?.Host?.NativeHandle??IntPtr.Zero;
   Check(GetWindowRect(hwnd,out var rc)&&GetWindowRect(bg,out var br)&&rc.Left>=br.Left&&rc.Top>=br.Top&&rc.Right<=br.Right&&rc.Bottom<=br.Bottom,"synthetic WPF window inside controlled backdrop");
   var probes=new[]{(rc.Left+1,rc.Top+1),(rc.Right-2,rc.Top+1),(rc.Left+1,rc.Bottom-2),(rc.Right-2,rc.Bottom-2),((rc.Left+rc.Right)/2,(rc.Top+rc.Bottom)/2)};
   Check(probes.All(pt=>{var h=CornerWindow215(new ProbePoint215{X=pt.Item1,Y=pt.Item2});return h==hwnd||h==host||h==bg;})&&CornerWindow215(new ProbePoint215{X=probes[4].Item1,Y=probes[4].Item2})==hwnd,"only known synthetic fixture visible");
   var actual=ThemeScreenCapture.Capture(w,w.RootSurface,(int)Math.Round(w.RootSurface.ActualWidth*dpi.DpiScaleX),(int)Math.Round(w.RootSurface.ActualHeight*dpi.DpiScaleY),dpi,true);
   Check(actual!=null,"real composite "+name);Save(actual!,name);return actual!;
  }
  int Pixel(BitmapSource b,Point p){var dpi=VisualTreeHelper.GetDpi(w.RootSurface);byte[] q=new byte[4];b.CopyPixels(new Int32Rect((int)Math.Round(p.X*dpi.DpiScaleX),(int)Math.Round(p.Y*dpi.DpiScaleY),1,1),q,4,0);return q[1];}
  Slider? Find(DependencyObject d){if(d is Slider s&&System.Windows.Automation.AutomationProperties.GetName(s).Contains("Мягкость границы нижней панели"))return s;for(int i=0;i<VisualTreeHelper.GetChildrenCount(d);i++)if(Find(VisualTreeHelper.GetChild(d,i)) is {} result)return result;return null;}
  try{
   back.Show();w.Show();await Idle();
   var rows=Enumerable.Range(0,320).Select(i=>new Track{Path=Path.Combine(dir,"fixture"+i+".wav"),Title="Synthetic track "+i,Artist="Fixture",Album="Fixture "+i/8,Format="FLAC",Bits=24,SampleRate=48000,DurationSeconds=200}).ToArray();
   w.tracks.AddRange(rows);w.Renumber();w.UpdateCounts();w.SetAlbumView(false,false);await Idle();SmoothScrolling.Viewer(w.TrackGrid)!.ScrollToVerticalOffset(120);await Idle();
   foreach(var theme in Appearance.Themes.Select(t=>t.Id)){
    w.preferences.Theme=theme;w.preferences.FooterEdgeSoftness=null;w.ApplyTheme();await Idle();
    Check(w.FooterFrostLayer.OpacityMask==((theme is "glass" or "graphite" or "breath")?w.neutralFooterMask:w.defaultFooterMask),"legacy mask unchanged "+theme);
    foreach(double amount in new[]{0d,.5,1d}){
     w.preferences.FooterEdgeSoftness=amount;w.ApplyFooterGlass();await Idle();
     Check(w.FooterBlur.OpacityMask is null&&w.FooterTint.OpacityMask is null&&w.FooterFrostLayer.OpacityMask==w.customFooterMask,"identical edge mask for tint and sampled layer "+theme+" "+amount);
     Check(amount==0?w.customFooterMask==Brushes.White:w.customFooterMask is LinearGradientBrush g&&Math.Abs(g.EndPoint.Y-72*amount)<.01,"correct fade distance "+theme+" "+amount);
     Check(w.FooterBlur.BlurRadius==48&&w.preferences.FooterTransparency==.4&&w.PlayButton.Opacity==1&&w.PlayButton.IsHitTestVisible,"independent parameters "+theme+" "+amount);
    }
   }
   var marker=new Border{Background=Brushes.Lime,Width=125,Height=130,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(25,w.FooterSurface.TranslatePoint(new Point(),w.BodyGrid).Y-28,0,0)};Grid.SetColumn(marker,1);Panel.SetZIndex(marker,999);w.BodyGrid.Children.Add(marker);await Idle();
   foreach(string theme in new[]{"aurora","glass"}){
    w.preferences.Theme=theme;w.preferences.FooterBlurAmount=0;w.ApplyTheme();await w.BackdropReady;await Idle();
    var origin=w.FooterSurface.TranslatePoint(new Point(),w.RootSurface);var markerX=marker.TranslatePoint(new Point(marker.Width*.40,0),w.RootSurface).X;var near=new List<int>();
    foreach(double amount in new[]{0d,.5,1d}){
     w.preferences.FooterEdgeSoftness=amount;w.ApplyFooterGlass();await Idle();w.Activate();await Idle();
     var b=Native(theme+"-"+(int)(amount*100));int above=Pixel(b,new Point(markerX,origin.Y-10));int at=Pixel(b,new Point(markerX,origin.Y+13));near.Add(at);
     Check(above>180,theme+" marker remains sharp above panel");
    }
    Check(near[0]+25<near[1]&&near[1]+12<near[2],theme+" actual seam transitions progressively "+string.Join(",",near));
    w.preferences.FooterBlurAmount=1;w.ApplyFooterGlass();await Idle();Native(theme+"-100-frost");
   }
   w.BodyGrid.Children.Remove(marker);w.preferences.FooterEdgeSoftness=null;w.preferences.Theme="aurora";w.ApplyTheme();w.OpenAppearance();await Idle();
   var slider=Find(w.appearanceWindow!);Check(slider!=null&&slider.Minimum==0&&slider.Maximum==1&&Math.Abs(slider.Value-.25)<.001,"accessible slider defaults to original 18 DIP");
   w.ChangeTheme("glass");await Idle();Check(w.preferences.FooterEdgeSoftness==null&&Math.Abs(slider!.Value-34d/72)<.001,"theme switch preserves automatic legacy default until user change");
   slider!.Value=.63;await Task.Delay(750);await Idle();Check(Math.Abs(Library.Load().FooterEdgeSoftness!.Value-.63)<.001&&Library.Load().FooterBlurAmount==1&&Library.Load().FooterTransparency==.4,"manual softness persisted independently");
   w.ChangeTheme("aurora");await Idle();Check(Math.Abs(slider.Value-.63)<.001,"manual softness follows all themes");
   w.appearanceWindow!.RenderPreview(Path.Combine(dir,"actual-settings-150.png"),1.5);w.appearanceWindow!.Close();
  }finally{w.Close();back.Close();}
 }
}
