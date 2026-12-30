using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;
// Approved Airy artwork: D and apostrophe unchanged, AIR cap height aligned and rim highlights softened, smaller Pro on shared baseline.
internal static class AiryWordmark
{
 internal const int PixelWidth=1100,PixelHeight=224;
 internal const double HeaderHeightScale=.91;
 internal const double Aspect=(double)PixelHeight/PixelWidth;
 static readonly Lazy<(DrawingImage Image,ImageBrush Mask)> Art=new(Create);
 static (DrawingImage,ImageBrush) Create()
 {
  var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.UriSource=new Uri("pack://application:,,,/Assets/DAIR-Airy-Pro.png",UriKind.Absolute);bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.EndInit();bitmap.Freeze();
  if(bitmap.PixelWidth!=PixelWidth||bitmap.PixelHeight!=PixelHeight)throw new InvalidOperationException("Unexpected airy wordmark dimensions.");
  var draw=new ImageDrawing(bitmap,new Rect(0,0,PixelWidth,PixelHeight));draw.Freeze();
  var image=new DrawingImage(draw);image.Freeze();
  var mask=new ImageBrush(bitmap){Stretch=Stretch.Fill,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center,TileMode=TileMode.None};mask.Freeze();
  return (image,mask);
 }
 internal static DrawingImage Source=>Art.Value.Image;
 internal static BitmapSource Pixels=>(BitmapSource)((ImageDrawing)Source.Drawing).ImageSource;
 internal static void Apply(Grid host,Image image,FrameworkElement reflection)
 {
  image.Source=Source;host.OpacityMask=null;reflection.OpacityMask=Art.Value.Mask;
 }
 internal static void Resize(Grid host,bool compact)
 {
  host.Width=(compact?164:184)*HeaderHeightScale;
  host.Height=host.Width*Aspect;
 }
}
