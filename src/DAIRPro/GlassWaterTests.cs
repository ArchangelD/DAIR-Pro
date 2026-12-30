using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyGlassWaterAsync(string directory)
 {
  Directory.CreateDirectory(directory);
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);checks.Add(label);}
  var fresh=new Preferences();
  Check(fresh.ShowHeaderLogo&&fresh.HeaderLogoStyle=="airy"&&fresh.AnimateGlassLogo,"Airy defaults while glass water preference remains enabled");
  Library.Save(new Preferences{HeaderLogoStyle="liquid-glass",Theme="graphite",Mode="WASAPI Shared",Device="QA",InterfaceAnimations=true,EconomicalMotion=false,AutoFindLyrics=false,RestoreQueue=false});
  var window=new MainWindow(new AudioPlayer(),_=>[new("QA","Test")]){Width=1140,Height=790,ShowInTaskbar=false,ShowActivated=false,Opacity=0,WindowStartupLocation=WindowStartupLocation.Manual,Left=20,Top=20};
  AppearanceWindow? settings=null;
  try{
   async Task Idle(int delay=100){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(delay);window.UpdateLayout();}
   window.Show();window.timer.Stop();await Idle(200);
   var motion=window.glassWaterMotion!;
   bool allowed=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
   Check(motion.Running==allowed&&(!allowed||window.DairProHeaderLogo.Effect is GlassWaterEffect),"real header starts motion only when OS/global animation settings permit");
   var original=window.DairProHeaderLogo.Source as DrawingImage??throw new InvalidOperationException("Missing glass source");
   settings=new AppearanceWindow(window.preferences,window.AppearanceChanged){Owner=window,ShowActivated=false,ShowInTaskbar=false,Opacity=0};settings.Show();await Idle();
   var toggle=WaterChildren<CheckBox>(settings).Single(x=>x.Content?.ToString()=="Показывать логотип");
   var water=WaterChildren<CheckBox>(settings).Single(x=>x.Content?.ToString()=="Движение воды в логотипе");
   var style=WaterChildren<ComboBox>(settings).Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="Стиль логотипа");
   Check(water.IsChecked==true&&toggle.IsChecked==true&&style.SelectedIndex==0,"actual settings expose checked water toggle and default glass style");
   async Task Toggle(CheckBox box,bool value){box.IsChecked=value;box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));await Idle();}
   long first=motion.FrameCount;await Idle(300);if(allowed)Check(motion.FrameCount>first&&motion.FrameCount-first<=15,"visible header advances with a 30 Hz cap");
   await Toggle(water,false);Check(!motion.Running&&window.DairProHeaderLogo.Effect==null&&ReferenceEquals(original,window.DairProHeaderLogo.Source),"individual switch stops timer and restores exact static artwork");
   long stopped=motion.FrameCount;await Idle(200);Check(motion.FrameCount==stopped,"disabled water does not render frames");
   window.SavePreferences();Check(!Library.Load().AnimateGlassLogo,"manual water setting persists");
   await Toggle(water,true);Check(motion.Running==allowed&&(!allowed||window.DairProHeaderLogo.Effect is GlassWaterEffect),"individual switch restores water");
   await Toggle(toggle,false);Check(!motion.Running&&window.DairProHeaderLogo.Effect==null,"hidden logo releases shader and timer");
   await Toggle(toggle,true);Check(motion.Running==allowed,"visible logo resumes water");
   style.SelectedIndex=1;await Idle();Check(motion.Running==allowed&&(!allowed||window.DairProHeaderLogo.Effect is GlassWaterEffect {Airy:true,AirAmount:1})&&ReferenceEquals(window.DairProHeaderLogo.Source,AiryWordmark.Source),"Airy switches to independent air flow, retaining original art");
   style.SelectedIndex=0;await Idle();Check(motion.Running==allowed&&ReferenceEquals(original,window.DairProHeaderLogo.Source),"return to glass resumes exact original glass source");
   window.WindowState=WindowState.Minimized;await Idle();Check(!motion.Running&&window.DairProHeaderLogo.Effect==null,"minimized window stops timer and shader");
   window.WindowState=WindowState.Normal;await Idle();Check(motion.Running==allowed,"restored window resumes effect");
   window.Hide();await Idle();Check(!motion.Running&&window.DairProHeaderLogo.Effect==null,"hidden main window stops timer and shader");
   window.Show();await Idle();Check(motion.Running==allowed,"showing the main window resumes effect");
   window.preferences.EconomicalMotion=true;window.ApplyTheme();await Idle();Check(!motion.Running&&window.DairProHeaderLogo.Effect==null,"economy mode stops water");
   window.preferences.EconomicalMotion=false;window.preferences.InterfaceAnimations=false;window.ApplyTheme();await Idle();
   Check(!motion.Running&&window.DairProHeaderLogo.Effect==null,"global animation disable stops water");
   window.preferences.InterfaceAnimations=true;window.ApplyTheme();await Idle();Check(motion.Running==allowed,"global animation re-enable respects independent water option");
   window.SavePreferences();Check(Library.Load().AnimateGlassLogo,"enabled water remains enabled after reload");
   // Render the actual WPF shader at two times on an isolated transparent image.
   // No video/audio decode and no production profile usage; this also measures
   // exact fixed silhouette alpha and the intentional moving interior colors.
   const int width=368,height=82;
   (byte[] Pixels,BitmapSource Image) Render(double phase)
   {
    var img=new Image{Source=original,Width=width,Height=height,Stretch=Stretch.Fill,Effect=new GlassWaterEffect{Phase=phase}};
    img.Measure(new Size(width,height));img.Arrange(new Rect(0,0,width,height));img.UpdateLayout();
    var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(img);
    byte[] pixels=new byte[width*height*4];bmp.CopyPixels(pixels,width*4,0);return (pixels,bmp);
   }
   void Capture(string name,BitmapSource bmp){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(Path.Combine(directory,name+".png"));encoder.Save(fs);}
   var a=Render(0);var b=Render(.25);var c=Render(.5);var seam=Render(1);var last=Render(224d/225);
   Capture("water-phase-0",a.Image);Capture("water-phase-25",b.Image);Capture("water-phase-50",c.Image);
   int alphaDiff=0,interiorDiff=0,opaqueCount=0,maxLoopDiff=0;double sum=0,nearSeam=0;
   for(int i=0;i<a.Pixels.Length;i+=4){
    if(a.Pixels[i+3]!=b.Pixels[i+3]||a.Pixels[i+3]!=c.Pixels[i+3])alphaDiff++;
    if(a.Pixels[i+3]>100){opaqueCount++;int d=Math.Max(Math.Abs(a.Pixels[i]-b.Pixels[i]),Math.Max(Math.Abs(a.Pixels[i+1]-b.Pixels[i+1]),Math.Abs(a.Pixels[i+2]-b.Pixels[i+2])));if(d>2)interiorDiff++;sum+=d;}
    for(int j=0;j<4;j++){maxLoopDiff=Math.Max(maxLoopDiff,Math.Abs(a.Pixels[i+j]-seam.Pixels[i+j]));nearSeam+=Math.Abs(a.Pixels[i+j]-last.Pixels[i+j]);}
   }
   File.WriteAllText(Path.Combine(directory,"water-pixel-metrics.json"),JsonSerializer.Serialize(new{alphaDiff,interiorDiff,opaqueCount,maxLoopDiff,meanInteriorDelta=sum/Math.Max(1,opaqueCount),nearSeamMean=nearSeam/a.Pixels.Length},new JsonSerializerOptions{WriteIndented=true}));
   Check(opaqueCount>5000&&alphaDiff==0,"phase changes preserve every silhouette alpha pixel");
   Check(interiorDiff>500&&sum/Math.Max(1,opaqueCount)>1,"shader moves visibly distinct interior water pixels");
   Check(maxLoopDiff==0&&nearSeam/a.Pixels.Length<2,"7.5-second loop returns exactly to start with smooth last-frame transition");
   settings.Close();settings=null;
   window.Close();Check(!motion.Running&&window.DairProHeaderLogo.Effect==null,"closing removes shader and timer");
   File.WriteAllText(Path.Combine(directory,"glass-water-report.json"),JsonSerializer.Serialize(new{passed=true,checks,allowed,periodSeconds=GlassWaterMotion.PeriodSeconds,fpsCap=GlassWaterMotion.FramesPerSecond,alphaDiff,interiorDiff,opaqueCount,maxLoopDiff,meanInteriorDelta=sum/Math.Max(1,opaqueCount),nearSeamMean=nearSeam/a.Pixels.Length,audio=false,video=false},new JsonSerializerOptions{WriteIndented=true}));
  }finally{settings?.Close();if(window.IsLoaded)window.Close();}
 }
 static IEnumerable<T> WaterChildren<T>(DependencyObject root) where T:DependencyObject
 {
  for(int n=0;n<VisualTreeHelper.GetChildrenCount(root);n++){
   var child=VisualTreeHelper.GetChild(root,n);if(child is T t)yield return t;
   foreach(var sub in WaterChildren<T>(child))yield return sub;
  }
 }
}