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
 internal static async Task VerifyAiry195Async(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);checks.Add(label);}
  var fresh=Library.Load();Check(fresh.HeaderLogoStyle=="airy"&&fresh.ShowHeaderLogo,"new profile uses Airy visibly");
  string path=Path.Combine(directory,"library.json");
  File.WriteAllText(path,"""{"HeaderLogoStyle":"ice","HeaderLogoDefaultsVersion":1,"ShowIceLogo":false,"Volume":0.42}""");
  var migrated=Library.Load();Check(migrated.HeaderLogoStyle=="airy"&&!migrated.ShowHeaderLogo&&migrated.Volume==.42,"explicit Ice migrated; hidden choice and other preferences preserved");
  File.WriteAllText(path,"""{"HeaderLogoStyle":"liquid-glass","HeaderLogoDefaultsVersion":1,"ShowIceLogo":false,"AnimateGlassLogo":false}""");
  var existing=Library.Load();Check(existing.HeaderLogoStyle=="liquid-glass"&&!existing.ShowHeaderLogo&&!existing.AnimateGlassLogo,"explicit glass, hidden switch and motion survive migration");
  Library.Save(existing);Check(Library.Load().HeaderLogoStyle=="liquid-glass"&&Library.Load().HeaderLogoDefaultsVersion==2,"no reapplication of new default");
  Library.Save(new Preferences{AnimateGlassLogo=false,Theme="deep",Mode="WASAPI Shared",Device="QA",InterfaceAnimations=true,EconomicalMotion=false,AnimateArtwork=true,AutoFindLyrics=false,RestoreQueue=false});
  var window=new MainWindow(new AudioPlayer(),_=>[new("QA","Test")]){Width=1140,Height=790,ShowInTaskbar=false,ShowActivated=false,Opacity=0,WindowStartupLocation=WindowStartupLocation.Manual,Left=20,Top=20};
  AppearanceWindow? settings=null;
  try{
   async Task Idle(int delay=100){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(delay);window.UpdateLayout();}
   window.Show();window.timer.Stop();await Idle(200);
   var motion=window.glassWaterMotion!;
   var art=AiryWordmark.Source;
   Check(ReferenceEquals(window.DairProHeaderLogo.Source,art)&&window.DairProLogoHost.OpacityMask is null,"real default window loads native-alpha source and no rectangular mask");
   var src=new FormatConvertedBitmap(AiryWordmark.Pixels,PixelFormats.Bgra32,null,0);byte[] bytes=new byte[src.PixelWidth*src.PixelHeight*4];src.CopyPixels(bytes,src.PixelWidth*4,0);
   int pixelAlpha(int x,int y)=>bytes[(y*src.PixelWidth+x)*4+3];
   Check(src.PixelWidth==1100&&src.PixelHeight==224&&pixelAlpha(0,0)==0&&pixelAlpha(1099,223)==0&&pixelAlpha(110,60)==255,"approved source shape native transparency");
   Check(window.DairProLogoReflection.OpacityMask is ImageBrush,"reflection restricted to lettering without double-masking source");
   bool allowed=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
   BitmapSource Fixture(Color color)
   {
    const int size=256;var data=new byte[size*size*4];for(int y=0;y<size;y++)for(int x=0;x<size;x++){
     double v=.6+.4*(x+y)/(2d*(size-1));byte C(byte a)=>(byte)Math.Clamp(Math.Round(a*v),0,255);int i=(y*size+x)*4;data[i]=C(color.B);data[i+1]=C(color.G);data[i+2]=C(color.R);data[i+3]=255;
    }var bmp=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,data,size*4);bmp.Freeze();return bmp;
   }
   void Capture(string name,BitmapSource? bmp=null)
   {
    if(bmp is null){int w=(int)Math.Ceiling(window.RootSurface.ActualWidth),h=(int)Math.Ceiling(window.RootSurface.ActualHeight);var r=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);r.Render(window.RootSurface);bmp=r;}
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(Path.Combine(directory,name+".png"));png.Save(fs);
   }
   void Artwork(BitmapSource? cover,string label){window.InspectorTitle.Text=label;window.InspectorArtist.Text="QA · цветовая фикстура";window.InspectorAlbum.Text="D’AIR Pro";window.SetInspectorArtwork(cover);}
   byte[] Render(Point4D tint,string name)
   {
    const int w=550,h=112;var image=new Image{Source=art,Width=w,Height=h,Stretch=Stretch.Fill,Effect=new GlassWaterEffect{Tint=tint,WaterAmount=0}};
    image.Measure(new Size(w,h));image.Arrange(new Rect(0,0,w,h));image.UpdateLayout();var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bitmap.Render(image);Capture(name,bitmap);
    var data=new byte[w*h*4];bitmap.CopyPixels(data,w*4,0);return data;
   }
   var natural=Render(new Point4D(),"neutral-large");
   var palette=new[]{("warm",Color.FromRgb(218,52,32),"Тёплая палитра"),("cool",Color.FromRgb(30,118,228),"Холодная палитра"),("green",Color.FromRgb(53,166,88),"Зелёная палитра")};
   var variants=new List<object>();Point4D previous=new();
   foreach(var (name,color,label) in palette)
   {
    var cover=Fixture(color);var tint=GlassWaterEffect.Palette(DeepTint(cover),.90);Artwork(cover,label);
    if(allowed){await Idle(100);Check(motion.TintTransitionActive&&motion.DisplayTint!=previous&&motion.DisplayTint!=tint,name+" smooth intermediate palette");}
    await Idle(550);
    Check(motion.DisplayTint==tint&&!motion.Running&&window.DairProHeaderLogo.Effect is GlassWaterEffect {WaterAmount:0},name+" settled hue with no recurring animation work");
    Capture(name+"-window");var pixels=Render(tint,name+"-large");
    int alphaDiff=0,n=0;double lumError=0,r=0,g=0,b=0;
    for(int i=0;i<natural.Length;i+=4){if(natural[i+3]!=pixels[i+3])alphaDiff++;if(natural[i+3]>100){n++;lumError+=Math.Abs(.2126*(natural[i+2]-pixels[i+2])+.7152*(natural[i+1]-pixels[i+1])+.0722*(natural[i]-pixels[i]));r+=pixels[i+2];g+=pixels[i+1];b+=pixels[i];}}
    double error=lumError/Math.Max(1,n);Check(alphaDiff==0&&n>10000&&error<2,name+" preserves alpha, contrast and texture luminosity");
    Check(name=="warm"?r>g&&r>b:name=="cool"?b>r&&b>g:g>r&&g>b,name+" actual rendered RGB hue follows cover");
    variants.Add(new{name,alphaDiff,opaque=n,meanLuminanceError=error,meanRed=r/n,meanGreen=g/n,meanBlue=b/n});previous=tint;
   }
   window.Width=850;window.Height=630;await Idle();Capture("green-compact-window");Check(window.DairProLogoHost.Width>=149&&window.DairProLogoHost.Height>=30,"compact header still legible and proportional");
   window.WindowState=WindowState.Minimized;await Idle();Check(!motion.Running&&window.DairProHeaderLogo.Effect==null,"minimize releases shader and timer");
   window.WindowState=WindowState.Normal;await Idle();Check(window.DairProHeaderLogo.Effect is GlassWaterEffect {WaterAmount:0},"restored Airy remembers cover tint");
   window.ShowTrackLogoReflection(new Track{Path=Path.Combine(directory,"synthetic.wav")});Check(!window.DairProLogoReflection.Active,"obsolete track-change sweep remains disabled; cover tint and interior motion independent");window.DairProLogoReflection.Stop();
   settings=new AppearanceWindow(window.preferences,window.AppearanceChanged){Owner=window,ShowActivated=false,ShowInTaskbar=false,Opacity=0};settings.Show();await Idle();
   var style=TintChildren<ComboBox>(settings).Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="Стиль логотипа");
   Check(style.SelectedIndex==1&&style.Items.Cast<string>().SequenceEqual(new[]{"Жидкое стекло","Воздушный"}),"Russian Airy replaces Ice, glass unchanged");
   window.preferences.AnimateGlassLogo=true;style.SelectedIndex=0;await Idle();Check(!ReferenceEquals(window.DairProHeaderLogo.Source,art)&&window.DairProLogoReflection.OpacityMask is null&&motion.Running==allowed,"glass unchanged with animated water and no reflection mask");
   window.preferences.AnimateGlassLogo=false;style.SelectedIndex=1;await Idle();Check(ReferenceEquals(window.DairProHeaderLogo.Source,art)&&!motion.Running&&window.DairProHeaderLogo.Effect is GlassWaterEffect {WaterAmount:0},"return to Airy has current palette, no water");
   Artwork(null,"Без обложки");await Idle(650);Check(motion.DisplayTint.W==0&&!motion.Running&&window.DairProHeaderLogo.Effect==null,"no artwork returns exact original source colors");Capture("neutral-window");
   settings.Close();settings=null;
   Localizer.Configure("en");settings=new AppearanceWindow(window.preferences,()=>{}){Owner=window,ShowActivated=false,ShowInTaskbar=false,Opacity=0};settings.Show();await Idle();
   Check(TintChildren<ComboBox>(settings).Any(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="Logo style"&&x.Items.Cast<string>().Contains("Airy")),"English Airy visible");
   File.WriteAllText(Path.Combine(directory,"airy195-report.json"),JsonSerializer.Serialize(new{passed=true,checks,variants},new JsonSerializerOptions{WriteIndented=true}));
  }finally{settings?.Close();Localizer.Configure("ru");window.Close();}
 }
}
