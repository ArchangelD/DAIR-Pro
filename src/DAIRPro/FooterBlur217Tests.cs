using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyFooterBlur217Async(string dir){
  Directory.CreateDirectory(dir);var checks=new List<string>();
  void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);}
  Check(System.Text.Json.JsonSerializer.Deserialize<Preferences>("{}")!.FooterBlurAmount==1,"missing setting migrates to maximum");
  Library.Save(new Preferences{Theme="aurora",FooterTransparency=.4,InterfaceAnimations=false,RestoreQueue=false,AutoFindLyrics=false});
  var area=SystemParameters.WorkArea;double bw=Math.Min(1250,area.Width-40),bh=Math.Min(900,area.Height-40);
  var back=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,Left=area.Left+(area.Width-bw)/2,Top=area.Top+(area.Height-bh)/2,Width=bw,Height=bh,ShowInTaskbar=false,Topmost=true,Background=Brushes.DarkSlateGray};
  var w=new MainWindow{Width=Math.Min(1140,bw-70),Height=Math.Min(790,bh-60),Left=back.Left+35,Top=back.Top+30,ShowInTaskbar=false,ShowActivated=true,WindowStartupLocation=WindowStartupLocation.Manual,Topmost=true};w.timer.Stop();
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();await Task.Delay(180);}
  RenderTargetBitmap Capture(string tag){
   var scale=1.5;var b=new RenderTargetBitmap((int)Math.Round(w.RootSurface.ActualWidth*scale),(int)Math.Round(w.RootSurface.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);b.Render(w.RootSurface);
   var p=new PngBitmapEncoder();p.Frames.Add(BitmapFrame.Create(b));using var fs=File.Create(Path.Combine(dir,tag+".png"));p.Save(fs);return b;
  }
  int Pixel(BitmapSource b,double x,double y){byte[] k=new byte[4];b.CopyPixels(new Int32Rect((int)Math.Round(x*1.5),(int)Math.Round(y*1.5),1,1),k,4,0);return k[1];}
  Slider? Find(DependencyObject d){if(d is Slider s&&System.Windows.Automation.AutomationProperties.GetName(s).Contains("Размытие нижней панели"))return s;for(int i=0;i<VisualTreeHelper.GetChildrenCount(d);i++)if(Find(VisualTreeHelper.GetChild(d,i)) is {} result)return result;return null;}
  try{
   back.Show();w.Show();await Idle();
   var rows=Enumerable.Range(0,320).Select(i=>new Track{Path=Path.Combine(dir,"fixture"+i+".wav"),Title="Synthetic track "+i,Artist="Fixture",Album="Fixture "+i/8,Format="FLAC",Bits=24,SampleRate=48000,DurationSeconds=200}).ToArray();
   w.tracks.AddRange(rows);w.Renumber();w.UpdateCounts();w.SetAlbumView(false,false);await Idle();SmoothScrolling.Viewer(w.TrackGrid)!.ScrollToVerticalOffset(120);await Idle();
   var marker=new Border{Background=Brushes.Lime,Width=125,Height=68,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(25,w.FooterSurface.TranslatePoint(new Point(),w.BodyGrid).Y+42,0,0)};Grid.SetColumn(marker,1);Panel.SetZIndex(marker,999);w.BodyGrid.Children.Add(marker);await Idle();
   foreach(var theme in Appearance.Themes.Select(t=>t.Id)){
    w.preferences.Theme=theme;w.ApplyTheme();await w.BackdropReady;await Idle();
    var edge=marker.TranslatePoint(new Point(marker.Width,30),w.RootSurface);var peaks=new List<int>();var actualPeaks=new List<int>();
    foreach(double amount in new[]{0d,.5,1d}){
     w.preferences.FooterBlurAmount=amount;w.ApplyFooterGlass();await Idle();
     Check(Math.Abs(w.FooterBlur.BlurRadius-48*amount)<.01,theme+" radius "+amount);
     var b=Capture(theme+"-"+(int)(amount*100));
     int peak=0;for(int dx=-8;dx<8;dx++)peak=Math.Max(peak,Math.Abs(Pixel(b,edge.X+dx,edge.Y)-Pixel(b,edge.X+dx+1,edge.Y)));peaks.Add(peak);
     if(theme is "live" or "aurora" or "glass"){
      w.Activate();await Idle();var dpi=VisualTreeHelper.GetDpi(w.RootSurface);
      var hwnd=new System.Windows.Interop.WindowInteropHelper(w).Handle;var bg=new System.Windows.Interop.WindowInteropHelper(back).Handle;var host=w.mainRendererBackdrop?.Host?.NativeHandle??IntPtr.Zero;
      Check(GetWindowRect(hwnd,out var rc)&&GetWindowRect(bg,out var br)&&rc.Left>=br.Left&&rc.Top>=br.Top&&rc.Right<=br.Right&&rc.Bottom<=br.Bottom,"synthetic window bounds verified");
      var probes=new[]{(rc.Left+1,rc.Top+1),(rc.Right-2,rc.Top+1),(rc.Left+1,rc.Bottom-2),(rc.Right-2,rc.Bottom-2),((rc.Left+rc.Right)/2,(rc.Top+rc.Bottom)/2)};
      Check(probes.All(pt=>{var h=CornerWindow215(new ProbePoint215{X=pt.Item1,Y=pt.Item2});return h==hwnd||h==host||h==bg;})&&CornerWindow215(new ProbePoint215{X=probes[4].Item1,Y=probes[4].Item2})==hwnd,"only known synthetic fixture visible");
      var actual=ThemeScreenCapture.Capture(w,w.RootSurface,(int)Math.Round(w.RootSurface.ActualWidth*dpi.DpiScaleX),(int)Math.Round(w.RootSurface.ActualHeight*dpi.DpiScaleY),dpi,true);
      Check(actual!=null,theme+" actual foreground composite "+amount);
      var p=new PngBitmapEncoder();p.Frames.Add(BitmapFrame.Create(actual!));using(var fs=File.Create(Path.Combine(dir,theme+"-"+(int)(amount*100)+"-actual.png")))p.Save(fs);
      int Green(double x,double y){byte[] k=new byte[4];actual!.CopyPixels(new Int32Rect((int)Math.Round(x*dpi.DpiScaleX),(int)Math.Round(y*dpi.DpiScaleY),1,1),k,4,0);return k[1];}
      int nativePeak=0;for(int dx=-8;dx<8;dx++)nativePeak=Math.Max(nativePeak,Math.Abs(Green(edge.X+dx,edge.Y)-Green(edge.X+dx+1,edge.Y)));actualPeaks.Add(nativePeak);
     }
     Check(w.FooterTint.Opacity==1&&w.SeekBar.Opacity==1&&w.PlayButton.Opacity==1&&w.SeekBar.IsHitTestVisible&&!w.FooterBlur.IsHitTestVisible,theme+" controls unaffected");
    }
    Check(peaks[0]>10&&peaks[2]<peaks[0]*.5&&peaks[1]<=peaks[0],theme+" actual sharp edge "+string.Join(",",peaks));
    if(actualPeaks.Count>0)Check(actualPeaks[0]>10&&actualPeaks[2]<actualPeaks[0]*.5,theme+" real desktop edge "+string.Join(",",actualPeaks));
   }
   w.BodyGrid.Children.Remove(marker);w.OpenAppearance();await Idle();var slider=Find(w.appearanceWindow!);Check(slider!=null&&slider.Minimum==0&&slider.Maximum==1,"real accessible blur slider");
   slider!.Value=.23;await Task.Delay(750);await Idle();Check(Math.Abs(Library.Load().FooterBlurAmount-.23)<.001&&Math.Abs(w.FooterBlur.BlurRadius-11.04)<.01&&Math.Abs(Library.Load().FooterTransparency-.4)<.001,"slider persists independently");w.appearanceWindow!.RenderPreview(Path.Combine(dir,"actual-settings-150.png"),1.5);w.appearanceWindow!.Close();
  }finally{w.Close();back.Close();}
 }
}
