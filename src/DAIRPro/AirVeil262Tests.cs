using System.Diagnostics;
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
 internal static async Task VerifyAirVeil262Async(string dir,bool preview){
  Directory.CreateDirectory(dir);var checks=new List<string>();void Check(bool ok,string label){checks.Add((ok?"PASS ":"FAIL ")+label);File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);if(!ok)throw new InvalidOperationException(label);}
  Library.Save(new Preferences{HeaderLogoStyle="ice",Theme="graphite",AnimateGlassLogo=true,InterfaceAnimations=true,EconomicalMotion=false,AutoFindLyrics=false,RestoreQueue=false});
  using var audio=new AudioPlayer((_,_)=>throw new Exception("No audio requested"),p=>new CollectionOutput(p));
  var window=new MainWindow(audio,_=>[new("fixture","Fixture")]){Width=1140,Height=790,ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=30,Top=30};window.timer.Stop();
  async Task Idle(int delay=120){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();await Task.Delay(delay);}
  static void Save(string file,BitmapSource bmp){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(file);encoder.Save(fs);}
  (byte[] Pixel,BitmapSource Image) Render(string style,double phase,int width,int height,double amount=1){var shader=new GlassWaterEffect(true){Phase=phase,WaterAmount=amount};var img=new Image{Source=HeaderWordmarks.Get(style),Width=width,Height=height,Stretch=Stretch.Fill};RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);img.Effect=shader;
   img.Measure(new Size(width,height));img.Arrange(new Rect(0,0,width,height));img.UpdateLayout();var b=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);b.Render(img);var raw=new byte[width*height*4];b.CopyPixels(raw,width*4,0);return(raw,b);}
  try{
   window.Show();await Idle();var motion=window.glassWaterMotion!;bool allowed=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast&&(RenderCapability.Tier>>16)>0&&RenderCapability.IsPixelShaderVersionSupported(2,0);
   Check(window.DairProHeaderLogo.Source==HeaderWordmarks.Get("ice"),"real header displays current silver Ice material");
   Check(motion.Running==allowed&&(!allowed||window.DairProHeaderLogo.Effect is GlassWaterEffect{Airy:true,AirAmount:1}),"real header activates air veil only on eligible graphics and motion settings");
   Check(motion.ActivePeriod==11.2&&GlassWaterMotion.FramesPerSecond==30,"11.2s continuous loop, 30 Hz cap");
   var timing=new List<object>();
   async Task<(double Sec,int Frames,double CPU)> Measure(){using var proc=Process.GetCurrentProcess();var cpu=proc.TotalProcessorTime;long f=motion.FrameCount;var sw=Stopwatch.StartNew();await Task.Delay(2500);sw.Stop();proc.Refresh();return(sw.Elapsed.TotalSeconds,(int)(motion.FrameCount-f),(proc.TotalProcessorTime-cpu).TotalMilliseconds);}
   var on=await Measure();Check(!allowed||on.Frames>0&&on.Frames<=Math.Ceiling(on.Sec*30)+3,"visible timer frame budget "+on.Frames+" in "+on.Sec.ToString("F2")+"s");
   window.OpenAppearance();await Idle();var settings=window.appearanceWindow!;
   IEnumerable<DependencyObject> Desc(DependencyObject a){yield return a;for(int i=0;i<VisualTreeHelper.GetChildrenCount(a);i++)foreach(var b in Desc(VisualTreeHelper.GetChild(a,i)))yield return b;}
   var control=Desc(settings).OfType<CheckBox>().Single(x=>x.Content?.ToString() is "Движение внутри буквы D" or "Motion inside D");
   async Task Toggle(bool v){control.IsChecked=v;control.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));await Idle();}
   Check(control.IsChecked==true,"real settings retain air veil toggle");await Toggle(false);var off=await Measure();Check(!motion.Running&&off.Frames==0&&window.DairProHeaderLogo.Effect is null,"disabled animation stops all recurring work");window.SavePreferences();Check(!Library.Load().AnimateGlassLogo,"toggle off persists");
   await Toggle(true);Check(motion.Running==allowed,"toggle resumes air veil");var sameOn=await Measure();Check(!allowed||sameOn.Frames>0&&sameOn.Frames<=Math.Ceiling(sameOn.Sec*30)+3,"same-window active frame cap");window.SavePreferences();Check(Library.Load().AnimateGlassLogo,"toggle on persists");settings.Close();
   window.WindowState=WindowState.Minimized;await Idle();var pausePhase=motion.Phase;long paused=motion.FrameCount;await Idle(400);Check(!motion.Running&&motion.FrameCount==paused&&motion.Phase==pausePhase&&window.DairProHeaderLogo.Effect is null,"minimized pauses phase and releases shader with zero callbacks");
   window.WindowState=WindowState.Normal;await Idle(100);double delta=(motion.Phase-pausePhase+1)%1;Check(motion.Running==allowed&&(!allowed||delta<.10),"restore continues from paused phase instead of resetting");
   window.Hide();await Idle();long hidden=motion.FrameCount;await Idle(350);Check(!motion.Running&&motion.FrameCount==hidden&&window.DairProHeaderLogo.Effect is null,"hidden window releases effect and timer");window.Show();await Idle();Check(motion.Running==allowed,"show resumes animation");
   window.preferences.EconomicalMotion=true;window.ApplyTheme();await Idle();Check(!motion.Running,"economy mode stops animation");window.preferences.EconomicalMotion=false;window.preferences.InterfaceAnimations=false;window.ApplyTheme();await Idle();Check(!motion.Running,"global motion off stops animation");window.preferences.InterfaceAnimations=true;window.ApplyTheme();await Idle();
   window.preferences.ShowHeaderLogo=false;window.ApplyTheme();await Idle();Check(!motion.Running,"hidden logo stops animation");window.preferences.ShowHeaderLogo=true;window.preferences.HeaderLogoStyle="plain";window.ApplyTheme();await Idle();Check(!motion.Running&&window.DairProHeaderLogo.Effect is null,"plain text does not animate");
   window.preferences.HeaderLogoStyle="pearl";window.ApplyTheme();await Idle();Check(motion.Running==allowed,"pearl respects same protected veil and system settings");
   var metrics=new List<object>();foreach(var style in new[]{"ice","pearl"})foreach(var (width,height) in new[]{(839,210),(276,69)}){
    var a=Render(style,0,width,height);var b=Render(style,.25,width,height);var c=Render(style,.5,width,height);var end=Render(style,1,width,height);var near=Render(style,1-1d/(11.2*30),width,height);var still=Render(style,0,width,height,0);int alphaDiff=0,outsideDiff=0,interiorDiff=0,opaqueCount=0,maxLoop=0;double sum=0,nearSum=0;
    for(int y=0;y<height;y++)for(int x=0;x<width;x++){int i=(y*width+x)*4;int deltaRgb=Math.Max(Math.Abs(a.Pixel[i]-b.Pixel[i]),Math.Max(Math.Abs(a.Pixel[i+1]-b.Pixel[i+1]),Math.Abs(a.Pixel[i+2]-b.Pixel[i+2])));if(a.Pixel[i+3]!=b.Pixel[i+3]||a.Pixel[i+3]!=c.Pixel[i+3]||a.Pixel[i+3]!=still.Pixel[i+3])alphaDiff++;
     if(x>=Math.Ceiling(214d/839*width)){if(deltaRgb!=0||a.Pixel[i]!=c.Pixel[i]||a.Pixel[i+1]!=c.Pixel[i+1]||a.Pixel[i+2]!=c.Pixel[i+2])outsideDiff++;}
     else if(a.Pixel[i+3]>180){opaqueCount++;if(deltaRgb>2)interiorDiff++;sum+=deltaRgb;}
     for(int q=0;q<4;q++){maxLoop=Math.Max(maxLoop,Math.Abs(a.Pixel[i+q]-end.Pixel[i+q]));nearSum+=Math.Abs(a.Pixel[i+q]-near.Pixel[i+q]);}
    }
    string tag=style+"-"+width;Check(alphaDiff==0,tag+" exact fixed silhouette alpha");Check(outsideDiff==0,tag+" all apostrophe/AIR/Pro pixels unchanged");Check(interiorDiff>opaqueCount*.14,tag+" visible internal texture displacement "+interiorDiff+" of "+opaqueCount);Check(maxLoop==0&&nearSum/a.Pixel.Length<1.6,tag+" seam exact periodic return and smooth last frame");metrics.Add(new{style,width,height,alphaDiff,outsideDiff,interiorDiff,opaqueCount,meanDDelta=sum/Math.Max(1,opaqueCount),maxLoop,nearSeamMean=nearSum/a.Pixel.Length});
    if(width==839){Save(Path.Combine(dir,tag+"-phase0.png"),a.Image);Save(Path.Combine(dir,tag+"-phase25.png"),b.Image);Save(Path.Combine(dir,tag+"-phase50.png"),c.Image);Save(Path.Combine(dir,tag+"-still.png"),still.Image);}
   }
   File.WriteAllText(Path.Combine(dir,"air-veil-metrics.json"),JsonSerializer.Serialize(new{allowed,tier=RenderCapability.Tier>>16,on=new{on.Sec,on.Frames,on.CPU},off=new{off.Sec,off.Frames,off.CPU},sameOn=new{sameOn.Sec,sameOn.Frames,sameOn.CPU},fps=on.Frames/on.Sec,sameWindowFps=sameOn.Frames/sameOn.Sec,metrics},new JsonSerializerOptions{WriteIndented=true}));
   Check(!audio.HasTrack&&!audio.HasOutput,"synthetic testing only; no audio played");
   window.Close();Check(!motion.Running&&window.DairProHeaderLogo.Effect is null,"closing releases animation/resources");
   if(preview){string frames=Path.Combine(dir,"frames");Directory.CreateDirectory(frames);for(int k=0;k<336;k++){var x=Render("ice",k/336d,560,140);Save(Path.Combine(frames,k.ToString("D4")+".png"),x.Image);}}
  }finally{if(window.IsLoaded)window.Close();window.DisposePlayer();}
 }
}