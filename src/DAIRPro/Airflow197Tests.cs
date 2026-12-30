using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyAirflow197Async(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);checks.Add(label);}
  Library.Save(new Preferences{HeaderLogoStyle="airy",Theme="deep",Mode="WASAPI Shared",Device="QA",InterfaceAnimations=true,EconomicalMotion=false,AnimateArtwork=true,AnimateGlassLogo=true,AutoFindLyrics=false,RestoreQueue=false});
  var window=new MainWindow(new AudioPlayer(),_=>[new("QA","Test")]){Width=1140,Height=790,ShowInTaskbar=false,ShowActivated=false,Opacity=0,WindowStartupLocation=WindowStartupLocation.Manual,Left=20,Top=20};
  AppearanceWindow? settings=null;
  try{
   async Task Idle(int delay=100){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(delay);window.UpdateLayout();}
   window.Show();window.timer.Stop();await Idle(200);
   var motion=window.glassWaterMotion!;var art=AiryWordmark.Source;
   bool allowed=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
   Check(ReferenceEquals(window.DairProHeaderLogo.Source,art)&&motion.ActivePeriod==8.5,"actual Airy header uses original-spacing artwork and 8.5s air cycle");
   Check(Math.Abs(window.DairProLogoHost.Height/(184d*224/1100)-.91)<.001,"Airy height retained at exactly 91% of .196");
   Check(AiryWordmark.Pixels.PixelWidth==1100&&Math.Abs(window.DairProLogoHost.Width-184*.91)<.001,"Airy original source spacing restored at the reduced height");
   var sourcePixels=new FormatConvertedBitmap(AiryWordmark.Pixels,PixelFormats.Bgra32,null,0);var rgba=new byte[1100*224*4];sourcePixels.CopyPixels(rgba,1100*4,0);
   (int top,int bottom) Bounds(int left,int right){int top=224,bottom=0;for(int y=0;y<224;y++)for(int x=left;x<right;x++)if(rgba[(y*1100+x)*4+3]>30){top=Math.Min(top,y);bottom=Math.Max(bottom,y+1);}return(top,bottom);}
   Check(Bounds(0,230)==(6,219)&&Bounds(300,493)==(8,216)&&Bounds(525,559)==(8,216)&&Bounds(610,765)==(8,217),"Airy AIR cap height visually aligned with unchanged D");
   Check(Bounds(830,925)==(107,216)&&Bounds(930,985)==(137,216)&&Bounds(985,1099)==(136,217),"Airy Pro 9% smaller, aligned to AIR baseline with stable spacing");
   Check(GlassWordmark.MainTracking==9&&GlassWordmark.ProTracking==7,"Glass original .196 tracking restored");
   Check(motion.Running==allowed&&(!allowed||window.DairProHeaderLogo.Effect is GlassWaterEffect{Airy:true,AirAmount:1}),"airflow starts only with OS and user animation enabled");
   long before=motion.FrameCount;double phaseBefore=motion.Phase;await Idle(350);
   if(allowed)Check(motion.FrameCount>before&&motion.FrameCount-before<=17&&motion.Phase!=phaseBefore,"airflow advances at maximum 30fps");
   // Use actual cover palette and ensure no source/shape replacement.
   const int size=64;var coverBytes=new byte[size*size*4];for(int i=0;i<coverBytes.Length;i+=4){coverBytes[i]=35;coverBytes[i+1]=65;coverBytes[i+2]=210;coverBytes[i+3]=255;}
   var cover=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,coverBytes,size*4);cover.Freeze();window.SetInspectorArtwork(cover);await Idle(700);
   var tint=GlassWaterEffect.Palette(DeepTint(cover),.90);Check(motion.DisplayTint==tint&&ReferenceEquals(window.DairProHeaderLogo.Source,art),"playing-cover tint coexists with the original Airy source");
   settings=new AppearanceWindow(window.preferences,window.AppearanceChanged){Owner=window,ShowActivated=false,ShowInTaskbar=false,Opacity=0};settings.Show();await Idle();
   var motionSwitch=TintChildren<CheckBox>(settings).Single(x=>x.Content?.ToString()=="Движение воздуха в логотипе");
   var style=TintChildren<ComboBox>(settings).Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="Стиль логотипа");
   Check(motionSwitch.IsChecked==true,"Airy exposes animation switch with air-specific label");
   async Task Toggle(bool on){motionSwitch.IsChecked=on;motionSwitch.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));await Idle();}
   await Toggle(false);Check(!motion.Running&&window.DairProHeaderLogo.Effect is GlassWaterEffect{Airy:true,AirAmount:0}&&motion.DisplayTint==tint,"switch off stops air timer while retaining cover tint");
   before=motion.FrameCount;await Idle(300);Check(motion.FrameCount==before,"disabled animation renders no additional timer frames");window.SavePreferences();Check(!Library.Load().AnimateGlassLogo,"explicit animation off persists through reload");
   await Toggle(true);Check(motion.Running==allowed,"user can resume air motion");
   style.SelectedIndex=0;await Idle();Check(motionSwitch.Content?.ToString()=="Движение воды в логотипе"&&motion.ActivePeriod==7.5&&(!allowed||window.DairProHeaderLogo.Effect is GlassWaterEffect{Airy:false,WaterAmount:1}),"switching to liquid glass keeps its separate unchanged water effect");
   style.SelectedIndex=1;await Idle();Check(motionSwitch.Content?.ToString()=="Движение воздуха в логотипе"&&motion.ActivePeriod==8.5&&(!allowed||window.DairProHeaderLogo.Effect is GlassWaterEffect{Airy:true,AirAmount:1}),"return to Airy restores independent air shader and period");
   window.preferences.EconomicalMotion=true;window.ApplyTheme();await Idle();Check(!motion.Running&&window.DairProHeaderLogo.Effect is GlassWaterEffect{Airy:true,AirAmount:0},"economy mode stops air but keeps palette");
   window.preferences.EconomicalMotion=false;window.preferences.InterfaceAnimations=false;window.ApplyTheme();await Idle();Check(!motion.Running,"global animations off stops air");
   window.preferences.InterfaceAnimations=true;window.ApplyTheme();await Idle();
   window.WindowState=WindowState.Minimized;await Idle();Check(!motion.Running&&window.DairProHeaderLogo.Effect==null,"minimized window stops animation and removes shader");
   window.WindowState=WindowState.Normal;await Idle();
   // Render the compiled WPF shader at explicit phases without advancing the app clock.
   void Capture(string name,BitmapSource bitmap)
   {
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var fs=File.Create(Path.Combine(directory,name+".png"));png.Save(fs);
   }
   (byte[] Pixels,BitmapSource Bitmap) Render(int w,int h,double phase,double amount,Point4D palette)
   {
    var img=new Image{Source=art,Width=w,Height=h,Stretch=Stretch.Fill,Effect=new GlassWaterEffect(true){Tint=palette,WaterAmount=amount,Phase=phase}};
    img.Measure(new Size(w,h));img.Arrange(new Rect(0,0,w,h));img.UpdateLayout();
    var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(img);var bytes=new byte[w*h*4];bmp.CopyPixels(bytes,w*4,0);return(bytes,bmp);
   }
   var metrics=new List<object>();
   foreach(var (w,h) in new[]{(550,112),(167,34),(149,30)})
   {
    var a=Render(w,h,0,1,tint);var b=Render(w,h,.25,1,tint);var c=Render(w,h,.5,1,tint);var d=Render(w,h,.75,1,tint);var seam=Render(w,h,1,1,tint);var last=Render(w,h,254d/255,1,tint);
    var offA=Render(w,h,0,0,tint);var offB=Render(w,h,.5,0,tint);
    int alphaDiff=0,outsideDiff=0,changed=0,n=0,maxLoopDiff=0;double sum=0,nearSeam=0;
    for(int i=0;i<a.Pixels.Length;i+=4){int x=i/4%w;if(a.Pixels[i+3]!=b.Pixels[i+3]||a.Pixels[i+3]!=c.Pixels[i+3]||a.Pixels[i+3]!=d.Pixels[i+3])alphaDiff++;
     // Right of D: apostrophe and AIR Pro must not move by even one RGB value.
     if(x>=Math.Ceiling(w*.206)+1&&(Enumerable.Range(0,4).Any(j=>a.Pixels[i+j]!=b.Pixels[i+j]||a.Pixels[i+j]!=c.Pixels[i+j]||a.Pixels[i+j]!=d.Pixels[i+j])))outsideDiff++;
     if(x<w*.206&&a.Pixels[i+3]>100){n++;int diff=Math.Max(Math.Abs(a.Pixels[i]-c.Pixels[i]),Math.Max(Math.Abs(a.Pixels[i+1]-c.Pixels[i+1]),Math.Abs(a.Pixels[i+2]-c.Pixels[i+2])));sum+=diff;if(diff>3)changed++;}
     for(int j=0;j<4;j++){maxLoopDiff=Math.Max(maxLoopDiff,Math.Abs(a.Pixels[i+j]-seam.Pixels[i+j]));nearSeam+=Math.Abs(a.Pixels[i+j]-last.Pixels[i+j]);}
    }
    double mean=sum/Math.Max(n,1);
    Check(alphaDiff==0&&outsideDiff==0,w+"px: silhouette and apostrophe/AIR Pro remain pixel-identical");
    Check(mean>3&&changed>n*.25,w+"px: noticeable soft flow inside D at actual header size");
    Check(maxLoopDiff==0&&nearSeam/a.Pixels.Length<1,w+"px: exact seamless start/end and smooth final frame");
    Check(offA.Pixels.SequenceEqual(offB.Pixels),w+"px: animation disabled preserves static appearance at all phases");
    metrics.Add(new{width=w,height=h,alphaDiff,outsideDiff,DInterior=n,changed,meanDDelta=mean,maxLoopDiff,nearSeamMean=nearSeam/a.Pixels.Length});
    Capture("air-"+w+"-phase0",a.Bitmap);Capture("air-"+w+"-phase25",b.Bitmap);Capture("air-"+w+"-phase50",c.Bitmap);Capture("air-"+w+"-phase75",d.Bitmap);Capture("air-"+w+"-off",offA.Bitmap);
   }
   // Source remains fixed; capture actual main window after restoring the header.
   var win=new RenderTargetBitmap((int)window.RootSurface.ActualWidth,(int)window.RootSurface.ActualHeight,96,96,PixelFormats.Pbgra32);win.Render(window.RootSurface);Capture("actual-window",win);
   settings.Close();settings=null;window.Close();Check(!motion.Running&&window.DairProHeaderLogo.Effect==null,"closing removes effect and timer");
   File.WriteAllText(Path.Combine(directory,"airflow197-report.json"),JsonSerializer.Serialize(new{passed=true,checks,metrics,period=GlassWaterMotion.AirPeriodSeconds,fpsCap=GlassWaterMotion.FramesPerSecond},new JsonSerializerOptions{WriteIndented=true}));
  }finally{settings?.Close();if(window.IsLoaded)window.Close();}
 }
}
