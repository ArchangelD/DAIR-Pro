using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DAIRPro;

// Static shared Android liquid-glass art, with a matching generated PRO suffix.
// FineGlass adapts stroke contours once; all assets are then drawn once
// and frozen. Optional GlassWaterEffect shifts only the interior water band at 30 Hz.
internal static class GlassWordmark
{
 internal const double MainTracking=9, ProTracking=7;
 internal const double HeaderHeightScale=.91;
 const double MainWidth=600+3*MainTracking, MainHeight=222;
 const double ProHeight=126, ProWidth=ProHeight*(320+2*ProTracking)/130;
 const double Gap=22, TotalWidth=MainWidth+Gap+ProWidth;
 internal const double Aspect=MainHeight/TotalWidth; internal const double HeaderWidthScale=TotalWidth/(600+22+154d*320/130);
 static readonly Lazy<DrawingImage> Art=new(()=>Create(true));
 static BitmapImage Load(string name)
 {
  var art=new BitmapImage();art.BeginInit();art.UriSource=new Uri("pack://application:,,,/Assets/"+name,UriKind.Absolute);
  art.CacheOption=BitmapCacheOption.OnLoad;art.EndInit();art.Freeze();return art;
 }
 internal static DrawingImage Create(bool fine)
 {
  var main=Load("DAIR-Glass-Wordmark.png");var apostrophe=Load("DAIR-Glass-Apostrophe.png");var pro=Load("DAIR-Glass-Pro.png");
  if(main.PixelWidth!=600||main.PixelHeight!=222||apostrophe.PixelWidth!=39||apostrophe.PixelHeight!=52||pro.PixelWidth!=320||pro.PixelHeight!=130)
   throw new InvalidOperationException("Unexpected liquid-glass wordmark dimensions.");
  var group=new DrawingGroup();
  double mainWidth=fine?MainWidth:600,proWidth=fine?ProWidth:ProHeight*320/130;
  group.Children.Add(new ImageDrawing(fine?FineGlass.Render(main,10.5,4,(int)MainTracking):main,new Rect(0,0,mainWidth,MainHeight)));
  // Same proportional apostrophe placement as the Android header.
  group.Children.Add(new ImageDrawing(apostrophe,new Rect(600*.309+(fine?MainTracking*.5:0),MainHeight*.018,600*.058,MainHeight*.21)));
  group.Children.Add(new ImageDrawing(fine?FineGlass.Render(pro,6.5,3,(int)ProTracking):pro,new Rect(mainWidth+Gap,(MainHeight-ProHeight)/2,proWidth,ProHeight)));
  group.Freeze();var result=new DrawingImage(group);result.Freeze();return result;
 }
 internal static void Apply(Grid host,Image image)
 {
  image.Source=Art.Value;
  host.OpacityMask=null; // native per-pixel alpha; no dark preview background or extra alpha multiplication
 }
 internal static void Resize(Grid host,bool compact)
 {
  host.Width=(compact?156:184)*HeaderWidthScale*HeaderHeightScale;
  host.Height=host.Width*Aspect;
 }
}