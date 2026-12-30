using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;

internal sealed class AlbumBackdrop
{
 const int FieldWidth=256,FieldHeight=192;
 readonly float[] colours;
 BitmapSource? rendered;
 int renderedWidth,renderedHeight;double renderedBrightness;
 public AlbumBackdrop(BitmapSource cover)
 {
  // Quantize only the source artwork, not the blurred colour transitions.
  var image=new Image{Source=cover,Width=FieldWidth,Height=FieldHeight,Stretch=Stretch.UniformToFill};
  image.Measure(new Size(FieldWidth,FieldHeight));image.Arrange(new Rect(0,0,FieldWidth,FieldHeight));image.UpdateLayout();
  var sample=new RenderTargetBitmap(FieldWidth,FieldHeight,96,96,PixelFormats.Pbgra32);sample.Render(image);
  var bytes=new byte[FieldWidth*FieldHeight*4];sample.CopyPixels(bytes,FieldWidth*4,0);colours=new float[FieldWidth*FieldHeight*3];
  for(int i=0;i<FieldWidth*FieldHeight;i++)for(int c=0;c<3;c++)colours[i*3+c]=bytes[i*4+c]+21*(1-bytes[i*4+3]/255f);
  // Three separable box passes approximate a broad Gaussian. Floating-point
  // intermediate values preserve fractions lost by an 8-bit effect bitmap.
  var scratch=new float[colours.Length];
  for(int pass=0;pass<3;pass++){Blur(colours,scratch,true);Blur(scratch,colours,false);}
 }
 static void Blur(float[] input,float[] output,bool horizontal)
 {
  const int radius=27,window=radius*2+1;
  int lines=horizontal?FieldHeight:FieldWidth,length=horizontal?FieldWidth:FieldHeight;
  for(int line=0;line<lines;line++)for(int c=0;c<3;c++)
  {
   int Index(int position)=>((horizontal?line*FieldWidth+position:position*FieldWidth+line)*3)+c;
   double sum=0;for(int p=-radius;p<=radius;p++)sum+=input[Index(Math.Clamp(p,0,length-1))];
   for(int p=0;p<length;p++)
   {output[Index(p)]=(float)(sum/window);sum+=input[Index(Math.Min(length-1,p+radius+1))]-input[Index(Math.Max(0,p-radius))];}
  }
 }
 static uint Hash(uint value)
 {unchecked{value^=value>>16;value*=0x7feb352d;value^=value>>15;value*=0x846ca68b;return value^(value>>16);}}
 public BitmapSource Render(int width,int height,double brightness=1)
 {
  brightness=Math.Clamp(double.IsFinite(brightness)?brightness:1,.2,1.3);
  width=Math.Clamp(width,1,3840);height=Math.Clamp(height,1,2160);
  if(rendered is not null && width==renderedWidth && height==renderedHeight && brightness==renderedBrightness)return rendered;
  var bytes=new byte[width*height*4];
  var xIndices=new int[width];var xWeights=new double[width];
  for(int x=0;x<width;x++){double sx=32+(x+.5)/width*191;xIndices[x]=(int)sx;xWeights[x]=sx-xIndices[x];}
  for(int y=0;y<height;y++)
  {
   double t=(y+.5)/height,sy=32+t*127;int iy=(int)sy;double fy=sy-iy;
   // Continuous slope, with the original dark shade and colour intensity.
   double shade=(88+122*(.82*t+.18*t*t))/255;
   for(int x=0;x<width;x++)
   {
    int ix=xIndices[x],i=(y*width+x)*4;double fx=xWeights[x];
    // Fixed per-pixel, zero-mean sub-level dithering breaks up colour bands
    // without stripes, visible texture or noise that changes on every frame.
    uint seed=(uint)(y*width+x);double noise=((Hash(seed^0xa531u)&65535)-(double)(Hash(seed^0x18b7u)&65535))/65535*.9;
    for(int c=0;c<3;c++)
    {
     double top=colours[(iy*FieldWidth+ix)*3+c]*(1-fx)+colours[(iy*FieldWidth+ix+1)*3+c]*fx;
     double bottom=colours[((iy+1)*FieldWidth+ix)*3+c]*(1-fx)+colours[((iy+1)*FieldWidth+ix+1)*3+c]*fx;
     double value=((top*(1-fy)+bottom*fy)*.72+21*.28)*(1-shade)+10*shade;
     bytes[i+c]=(byte)Math.Clamp(Math.Round(value*brightness+noise),0,255);
    }
    bytes[i+3]=255;
   }
  }
  rendered=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,bytes,width*4);rendered.Freeze();renderedWidth=width;renderedHeight=height;renderedBrightness=brightness;return rendered;
 }
}
