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
 internal static async Task VerifyGlassTintAsync(string directory)
 {
  Directory.CreateDirectory(directory);
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);checks.Add(label);}
  Library.Save(new Preferences{HeaderLogoStyle="liquid-glass",Theme="deep",Mode="WASAPI Shared",Device="QA",InterfaceAnimations=true,EconomicalMotion=false,AnimateArtwork=true,AutoFindLyrics=false,RestoreQueue=false});
  var window=new MainWindow(new AudioPlayer(),_=>[new("QA","Test")]){Width=1140,Height=790,ShowInTaskbar=false,ShowActivated=false,Opacity=0,WindowStartupLocation=WindowStartupLocation.Manual,Left=20,Top=20};
  AppearanceWindow? settings=null;
  try{
   async Task Idle(int delay=100){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(delay);window.UpdateLayout();}
   window.Show();window.timer.Stop();await Idle(150);
   var motion=window.glassWaterMotion!;
   bool allowed=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
   var artwork=(DrawingImage)window.DairProHeaderLogo.Source;
   var group=(DrawingGroup)artwork.Drawing;
   var main=(ImageDrawing)group.Children[0];var pro=(ImageDrawing)group.Children[2];
   Check(main.Rect.Height==222&&pro.Rect.Height==126&&Math.Abs(pro.Rect.Height/154-126d/154)<.001,"PRO reduced by 18.18 percent with the original D’AIR art");
   double legacyMainWidth=184*600/(600d+22+154d*320/130);
   Check(Math.Abs(window.DairProLogoHost.Width*600/artwork.Width-legacyMainWidth*.91)<.1,"main D’AIR letters reduce physical size by 9%");
   BitmapSource Fixture(Color color)
   {
    const int size=256;var bytes=new byte[size*size*4];
    for(int y=0;y<size;y++)for(int x=0;x<size;x++){
     double v=.6+.4*(x+y)/(2d*(size-1)),light=.10*Math.Sin(x*Math.PI/size)*Math.Sin(y*Math.PI/size);
     byte C(byte a)=>(byte)Math.Clamp(Math.Round(a*v+light*25),0,255);
     int i=(y*size+x)*4;bytes[i]=C(color.B);bytes[i+1]=C(color.G);bytes[i+2]=C(color.R);bytes[i+3]=255;
    }
    var bitmap=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,bytes,size*4);bitmap.Freeze();return bitmap;
   }
   void Capture(string name,BitmapSource? source=null)
   {
    BitmapSource bmp=source??CaptureWindow();
    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
    using var file=File.Create(Path.Combine(directory,name+".png"));encoder.Save(file);
   }
   BitmapSource CaptureWindow(){int w=(int)Math.Ceiling(window.RootSurface.ActualWidth),h=(int)Math.Ceiling(window.RootSurface.ActualHeight);var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(window.RootSurface);return bmp;}
   void Artwork(BitmapSource? cover,string label){window.InspectorTitle.Text=label;window.InspectorArtist.Text="QA · цветовая фикстура";window.InspectorAlbum.Text="D’AIR Pro";window.SetInspectorArtwork(cover);}
   var warm=Fixture(Color.FromRgb(218,52,32));var cool=Fixture(Color.FromRgb(30,118,228));var green=Fixture(Color.FromRgb(53,166,88));
   var warmTint=GlassWaterEffect.Palette(DeepTint(warm),.90);var coolTint=GlassWaterEffect.Palette(DeepTint(cool),.90);var greenTint=GlassWaterEffect.Palette(DeepTint(green),.90);
   // Same actual compact header geometry, old and new artwork; no track.
   var oldArt=GlassWordmark.Create(false);
   BitmapSource CompareArt(DrawingImage art,double width,double phase,double water,Point4D color)
   {
    int h=(int)Math.Ceiling(width*GlassWordmark.Aspect),w=(int)Math.Ceiling(h*art.Width/art.Height);
    var img=new Image{Source=art,Width=w,Height=h,Stretch=Stretch.Fill,Effect=new GlassWaterEffect{Tint=color,WaterAmount=water,Phase=phase}};
    img.Measure(new Size(w,h));img.Arrange(new Rect(0,0,w,h));img.UpdateLayout();
    var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(img);return bmp;
   }
   double Coverage(BitmapSource bmp){
    byte[] pix=new byte[bmp.PixelWidth*bmp.PixelHeight*4];bmp.CopyPixels(pix,bmp.PixelWidth*4,0);double n=0;
    for(int i=3;i<pix.Length;i+=4)n+=pix[i]/255d;return n;
   }
   Check(main.Rect.Width==627&&pro.Rect.Width==126d*334/130,"original .196 tracking restored: 9 source pixels in main and 7 in suffix while keeping smaller header height");
   var oldLarge=CompareArt(oldArt,930,0,0,new Point4D());var newLarge=CompareArt(artwork,930,0,0,new Point4D());
   double ratio=Coverage(newLarge)/Coverage(oldLarge);
   Capture("before-large",oldLarge);Capture("after-large",newLarge);
   Check(ratio>.60&&ratio<.95,"fine stroke coverage reduced while keeping same letter height with added tracking: "+ratio);
   double compact=156*GlassWordmark.HeaderWidthScale*GlassWordmark.HeaderHeightScale;
   Capture("before-compact-warm",CompareArt(oldArt,compact,0,0,warmTint));
   Capture("after-compact-warm",CompareArt(artwork,compact,0,0,warmTint));
   Capture("after-compact-cool",CompareArt(artwork,compact,0,0,coolTint));
   Capture("after-compact-warm-motion-0",CompareArt(artwork,compact,0,1,warmTint));
   Capture("after-compact-warm-motion-25",CompareArt(artwork,compact,.25,1,warmTint));
   File.WriteAllText(Path.Combine(directory,"fine-glass-metrics.json"),JsonSerializer.Serialize(new{coverageRatio=ratio,compactWidth=compact,aspect=GlassWordmark.Aspect,alphaReduction=1-ratio},new JsonSerializerOptions{WriteIndented=true}));
   Artwork(warm,"Тёплая палитра");await Idle(650);
   Check(motion.DisplayTint==warmTint&&motion.TargetTint==warmTint&&warmTint.X>warmTint.Z&&!motion.TintTransitionActive,"actual warm artwork palette reaches the glass tint");
   Capture("warm-window");
   Artwork(cool,"Холодная палитра");await Idle(100);
   if(allowed)Check(motion.TintTransitionActive&&motion.DisplayTint!=warmTint&&motion.DisplayTint!=coolTint,"artwork change blends through an intermediate color rather than jumping");
   await Idle(500);
   Check(motion.DisplayTint==coolTint&&coolTint.Z>coolTint.X&&!motion.TintTransitionActive,"actual cool artwork palette reaches the glass tint in 450 ms");
   Capture("cool-window");
   window.Width=850;window.Height=630;await Idle();Capture("cool-compact-window");window.Width=1140;window.Height=790;await Idle();
   settings=new AppearanceWindow(window.preferences,window.AppearanceChanged){Owner=window,ShowActivated=false,ShowInTaskbar=false,Opacity=0};settings.Show();await Idle();
   var water=TintChildren<CheckBox>(settings).Single(x=>x.Content?.ToString()=="Движение воды в логотипе");
   var style=TintChildren<ComboBox>(settings).Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="Стиль логотипа");
   water.IsChecked=false;water.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));await Idle();
   Check(!motion.Running&&window.DairProHeaderLogo.Effect is GlassWaterEffect {WaterAmount:0}&&motion.DisplayTint==coolTint,"water off retains the settled adaptive color without periodic work");
   long stopped=motion.FrameCount;await Idle(180);Check(motion.FrameCount==stopped,"static colored logo has no background frame timer");
   Artwork(green,"Зелёная палитра");await Idle(650);
   Check(motion.DisplayTint==greenTint&&!motion.Running&&window.DairProHeaderLogo.Effect is GlassWaterEffect {WaterAmount:0},"color still follows artwork with water disabled, then timer stops");
   Capture("green-window");
   window.WindowState=WindowState.Minimized;await Idle();Check(!motion.Running&&window.DairProHeaderLogo.Effect==null,"minimized tinted logo drops shader and timer");
   window.WindowState=WindowState.Normal;await Idle();Check(window.DairProHeaderLogo.Effect is GlassWaterEffect {WaterAmount:0}&&motion.DisplayTint==greenTint,"restored tinted logo adopts latest palette without water");
   style.SelectedIndex=1;await Idle();Check(ReferenceEquals(window.DairProHeaderLogo.Source,AiryWordmark.Source)&&window.DairProHeaderLogo.Effect is GlassWaterEffect {Airy:true,AirAmount:0}&&window.DairProLogoHost.OpacityMask is null,"Airy retains static artwork and palette with animation disabled");
   style.SelectedIndex=0;await Idle();Check(window.DairProHeaderLogo.Effect is GlassWaterEffect&&motion.DisplayTint==greenTint,"returning to glass uses the current palette");
   Artwork(null,"Без обложки");await Idle(650);
   Check(motion.DisplayTint.W==0&&!motion.Running&&window.DairProHeaderLogo.Effect==null,"no artwork smoothly restores exact original static glass");
   Capture("no-cover-window");
   // Render shader directly with zero water to compare luminance and alpha.
   const int width=342,height=82;
   byte[] Render(Point4D tint)
   {
    var img=new Image{Source=artwork,Width=width,Height=height,Stretch=Stretch.Fill,Effect=new GlassWaterEffect{Tint=tint,WaterAmount=0}};
    img.Measure(new Size(width,height));img.Arrange(new Rect(0,0,width,height));img.UpdateLayout();
    var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(img);
    byte[] pixels=new byte[width*height*4];bmp.CopyPixels(pixels,width*4,0);return pixels;
   }
   var natural=Render(new Point4D());var redPixels=Render(warmTint);var bluePixels=Render(coolTint);
   int alphaDiff=0,opaque=0,changed=0;double lumError=0,redR=0,redB=0,blueR=0,blueB=0;
   double Lum(byte[] x,int i)=>.2126*x[i+2]+.7152*x[i+1]+.0722*x[i];
   for(int i=0;i<natural.Length;i+=4){
    if(natural[i+3]!=redPixels[i+3]||natural[i+3]!=bluePixels[i+3])alphaDiff++;
    if(natural[i+3]>100){opaque++;lumError+=Math.Abs(Lum(natural,i)-Lum(redPixels,i))+Math.Abs(Lum(natural,i)-Lum(bluePixels,i));redR+=redPixels[i+2];redB+=redPixels[i];blueR+=bluePixels[i+2];blueB+=bluePixels[i];if(Math.Abs(redPixels[i+2]-bluePixels[i+2])>4)changed++;}
   }
   double meanLumError=lumError/(2*Math.Max(1,opaque));
   Check(alphaDiff==0&&opaque>5000,"tint keeps every silhouette alpha pixel identical");
   Check(meanLumError<2&&changed>1000&&redR>redB&&blueB>blueR,"strong hue variation without losing original luminance or relief");
   File.WriteAllText(Path.Combine(directory,"glass-tint-report.json"),JsonSerializer.Serialize(new{passed=true,checks,allowed,proHeight=126,previousProHeight=154,transitionMs=450,alphaDiff,opaque,changed,meanLumError,warmTint,coolTint,greenTint,audio=false},new JsonSerializerOptions{WriteIndented=true}));
  }finally{settings?.Close();window.Close();}
 }
 static IEnumerable<T> TintChildren<T>(DependencyObject root) where T:DependencyObject
 {
  for(int n=0;n<VisualTreeHelper.GetChildrenCount(root);n++){
   var child=VisualTreeHelper.GetChild(root,n);if(child is T t)yield return t;
   foreach(var sub in TintChildren<T>(child))yield return sub;
  }
 }
}