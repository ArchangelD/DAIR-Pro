using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace DAIRPro;

// Calculate the mixed gradient before the 8-bit display conversion. In particular, do not animate
// the opacity of two already rounded screen images: their contours jump at different thresholds.
internal sealed class LivingPaletteEffect:ShaderEffect
{
 static readonly PixelShader shader=new(){UriSource=new Uri("/DAIRPro;component/Assets/LivingPalette.ps",UriKind.Relative)};
 static readonly DependencyProperty PrimaryProperty=DependencyProperty.Register("Primary",typeof(Point4D),typeof(LivingPaletteEffect),new UIPropertyMetadata(new Point4D(),PixelShaderConstantCallback(0)));
 static readonly DependencyProperty SecondaryProperty=DependencyProperty.Register("Secondary",typeof(Point4D),typeof(LivingPaletteEffect),new UIPropertyMetadata(new Point4D(),PixelShaderConstantCallback(1)));
 internal static readonly DependencyProperty PhaseProperty=DependencyProperty.Register(nameof(Phase),typeof(double),typeof(LivingPaletteEffect),new UIPropertyMetadata(0d,PixelShaderConstantCallback(2)));
 static readonly DependencyProperty TilesProperty=DependencyProperty.Register("Tiles",typeof(Point4D),typeof(LivingPaletteEffect),new UIPropertyMetadata(new Point4D(1,1,0,0),PixelShaderConstantCallback(3)));
 static readonly DependencyProperty AnchorProperty=DependencyProperty.Register("Anchor",typeof(Point4D),typeof(LivingPaletteEffect),new UIPropertyMetadata(new Point4D(.15,.34,8,4),PixelShaderConstantCallback(4)));
 static readonly DependencyProperty NoiseProperty=RegisterPixelShaderSamplerProperty("Noise",typeof(LivingPaletteEffect),1,SamplingMode.NearestNeighbor);
 const int TileSize=64;
 static readonly Brush noise=CreateNoise();
 internal LivingPaletteEffect(string? shaderName=null)
 {
  PixelShader=shaderName is null?shader:new PixelShader{UriSource=new Uri($"/DAIRPro;component/Assets/{shaderName}.ps",UriKind.Relative)};SetValue(NoiseProperty,noise);
  foreach(var property in new[]{PrimaryProperty,SecondaryProperty,PhaseProperty,TilesProperty,AnchorProperty,NoiseProperty})UpdateShaderValue(property);
 }
 internal double Phase {get=>(double)GetValue(PhaseProperty);set=>SetValue(PhaseProperty,value);}
 internal void SetAnchor(double x,double y,double radiiX=0,double radiiY=0)=>SetValue(AnchorProperty,new Point4D(x,y,radiiX,radiiY));
 internal void SetTones(Color a,Color b,int width,int height)
 {
  static Point4D Rgb(Color c)=>new(c.R/255d,c.G/255d,c.B/255d,0);
  SetValue(PrimaryProperty,Rgb(a));SetValue(SecondaryProperty,Rgb(b));SetValue(TilesProperty,new Point4D(width/(double)TileSize,height/(double)TileSize,0,0));
 }
 static Brush CreateNoise()
 {
  var random=new Random(91751);var pixels=new byte[TileSize*TileSize*4];
  for(int i=0;i<pixels.Length;i+=4){var n=(byte)((random.Next(256)+random.Next(256))/2);pixels[i]=pixels[i+1]=pixels[i+2]=n;pixels[i+3]=255;}
  var image=BitmapSource.Create(TileSize,TileSize,96,96,PixelFormats.Bgra32,null,pixels,TileSize*4);image.Freeze();
  var brush=new ImageBrush(image);brush.Freeze();return brush;
 }
}