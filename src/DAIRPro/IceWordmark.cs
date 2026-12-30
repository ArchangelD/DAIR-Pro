using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;

// Display the generated D’AIR PRO ice wordmark. Its dark preview field is not
// part of the wordmark: compose an alpha mask at runtime and keep the original
// pixels and colour of the letters. The original ice art is cropped and scaled for display; no
// additional color generation is needed.
internal static class IceWordmark
{
 const int CropX=0,CropY=0,CropWidth=648,CropHeight=138;
 internal const double Aspect=(double)CropHeight/CropWidth;
 static readonly Lazy<(BitmapSource Image,ImageBrush Mask)> Art=new(Create);
 static (BitmapSource,ImageBrush) Create()
 {
  var approved=new BitmapImage();
  approved.BeginInit();approved.UriSource=new Uri("pack://application:,,,/Assets/DAIRPro-Ice-Wordmark.png",UriKind.Absolute);
  approved.CacheOption=BitmapCacheOption.OnLoad;approved.EndInit();approved.Freeze();
  if(approved.PixelWidth!=648||approved.PixelHeight!=138)throw new InvalidOperationException("Unexpected ice wordmark dimensions.");
  var image=new CroppedBitmap(approved,new Int32Rect(CropX,CropY,CropWidth,CropHeight));image.Freeze();
  var pixels=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
  int stride=CropWidth*4;byte[] rgba=new byte[stride*CropHeight];pixels.CopyPixels(rgba,stride,0);
  // Measured background luminance is 17–34. The ice silhouette is well
  // separated; only the narrow anti-aliased boundary is feathered.
  for(int i=0;i<rgba.Length;i+=4){
   double luma=.0722*rgba[i]+.7152*rgba[i+1]+.2126*rgba[i+2];
   double t=Math.Clamp((luma-35)/25,0,1);byte alpha=(byte)Math.Round(255*t*t*(3-2*t));
   rgba[i]=rgba[i+1]=rgba[i+2]=255;rgba[i+3]=alpha;
  }
  var mask=BitmapSource.Create(CropWidth,CropHeight,96,96,PixelFormats.Bgra32,null,rgba,stride);mask.Freeze();
  var brush=new ImageBrush(mask){Stretch=Stretch.Fill,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center,TileMode=TileMode.None};brush.Freeze();
  return (image,brush);
 }
 internal static void Apply(Grid host,Image image)
 {
  if(ReferenceEquals(image.Source,Art.Value.Image))return;
  var art=Art.Value;
  image.Source=art.Image;host.OpacityMask=art.Mask;
 }
 internal static void Resize(Grid host,bool compact)
 {
  host.Width=compact?156:184;
  host.Height=host.Width*Aspect;
 }
}
