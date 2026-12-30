using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;
/// <summary>Single visual fallback; never written into media tags or thumbnail cache.</summary>
public sealed class IdleArtwork : Border
{
 static readonly Geometry Wave=CreateWave();
 internal const string BackgroundKey="IdleArtworkPalette";
 internal const string MainBackgroundKey="MainIdleArtworkPalette";
 static readonly Brush Base=CreateBase(Color.FromRgb(23,25,29));
 static readonly LinearGradientBrush Titanium=CreateTitanium();
 static Geometry CreateWave(){var g=Geometry.Parse("M 170,2 L 170,498 M 128,62 L 128,438 M 212,62 L 212,438 M 109,115 C 76,180 76,319 109,385 M 231,115 C 264,180 264,319 231,385 M 70,161 C 34,206 34,294 70,339 M 270,161 C 306,206 306,294 270,339 M 27,195 C 0,228 0,272 27,307 M 313,195 C 340,228 340,272 313,307");g.Freeze();return g;}
 internal static Brush CreateBase(Color tint)
 {
  // A fixed dither applied to continuous RGB values removes visible 8-bit
  // contour bands. No image, visible noise, light spot or diagonal stop.
  const int n=640;var pixels=new byte[n*n*4];int[] channels=[tint.B,tint.G,tint.R];
  double avg=(tint.R+tint.G+tint.B)/3d;
  for(int y=0;y<n;y++)
  {
   double t=(y+.5)/n;double shade=15-19*(t*t*(3-2*t));
   for(int x=0;x<n;x++)
   {
    uint h=unchecked((uint)(x+n*y)*0x9e3779b9u);h^=h>>16;h=unchecked(h*0x85ebca6bu);h^=h>>13;
    double noise=(h&65535)/65536d;
    int i=(y*n+x)*4;
    for(int c=0;c<3;c++)
    {
     double baseChannel=32+Math.Clamp((avg-30)*.22,-4,7)+Math.Clamp((channels[c]-avg)*.48,-12,12);
     pixels[i+c]=(byte)Math.Clamp(Math.Floor(baseChannel+shade+noise),0,255);
    }
    pixels[i+3]=255;
   }
  }
  var image=BitmapSource.Create(n,n,96,96,PixelFormats.Bgra32,null,pixels,n*4);image.Freeze();
  var brush=new ImageBrush(image){Stretch=Stretch.Fill};brush.Freeze();return brush;
 }
 // One immutable, genuinely translucent texture for the large glass
 // placeholder. Its alpha lets the already-composited window material through.
 static readonly Lazy<Brush> SmokedGlass=new(CreateSmokedGlass);
 internal static Brush GlassBase=>SmokedGlass.Value;
 static Brush CreateSmokedGlass()
 {
  const int n=640;var pixels=new byte[n*n*4];
  for(int y=0;y<n;y++)
  {
   double v=(y+.5)/n;
   double reflection=42*Math.Exp(-v*5.7)+12*Math.Exp(-Math.Pow((v-.11)/.17,2));
   double opacity=.58+.13*Math.Exp(-v*4.5)+.07*v;
   for(int x=0;x<n;x++)
   {
    double u=(x+.5)/n;
    double light=1-Math.Pow(2*u-1,2);
    // A broad restrained top reflection, then a darker translucent body;
    // no sampled desktop image, new blur pass or animated material.
    double shade=16+reflection+9*light*Math.Exp(-v*4)-2*(1-light);
    uint h=unchecked((uint)(x+n*y)*0x9e3779b9u);h^=h>>16;h=unchecked(h*0x85ebca6bu);h^=h>>13;
    double noise=(h&65535)/65536d;
    int i=(y*n+x)*4;
    pixels[i]=(byte)Math.Clamp(Math.Floor(shade+3+noise),0,255);
    pixels[i+1]=(byte)Math.Clamp(Math.Floor(shade+1.5+noise),0,255);
    pixels[i+2]=(byte)Math.Clamp(Math.Floor(shade+noise),0,255);
    pixels[i+3]=(byte)Math.Clamp(Math.Floor(opacity*255+noise),0,255);
   }
  }
  var image=BitmapSource.Create(n,n,96,96,PixelFormats.Bgra32,null,pixels,n*4);image.Freeze();
  var brush=new ImageBrush(image){Stretch=Stretch.Fill};brush.Freeze();return brush;
 }
 static LinearGradientBrush CreateTitanium(){var b=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,StartPoint=new(0,0),EndPoint=new(340,500)};b.GradientStops.Add(new(Color.FromRgb(174,184,197),0));b.GradientStops.Add(new(Color.FromRgb(120,131,143),.48));b.GradientStops.Add(new(Color.FromRgb(166,175,186),.77));b.GradientStops.Add(new(Color.FromRgb(102,113,126),1));b.Freeze();return b;}
 public IdleArtwork(){if(Application.Current is { } app){if(!app.Resources.Contains(BackgroundKey)){app.Resources[BackgroundKey]=Base;app.Resources[MainBackgroundKey]=Base;}SetResourceReference(BackgroundProperty,BackgroundKey);}else Background=Base;IsHitTestVisible=false;Focusable=false;}
 protected override void OnRender(DrawingContext dc){
  base.OnRender(dc);double size=System.Math.Min(ActualWidth,ActualHeight);if(size<4)return;
  // Small thumbnails get a slightly larger, subpixel-legible version of the same symbol.
  double fraction=size<70?.58:size<130?.48:.40,scale=size*fraction/500;
  DrawWave(dc,ActualWidth,ActualHeight,scale,.72);
 }
 internal static void DrawWave(DrawingContext dc,double width,double height,double scale,double minStroke)
 {
  if(scale<=0)return;
  var pen=new Pen(Titanium,System.Math.Max(3.5,minStroke/scale)){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
  dc.PushTransform(new TranslateTransform((width-340*scale)/2,(height-500*scale)/2));dc.PushTransform(new ScaleTransform(scale,scale));dc.DrawGeometry(null,pen,Wave);dc.Pop();dc.Pop();
 }
}

/// <summary>Compact transparent brand mark, using the idle-cover geometry and titanium ink.</summary>
public sealed class EmptyCollectionWave : FrameworkElement
{
 public EmptyCollectionWave(){IsHitTestVisible=false;Focusable=false;}
 protected override void OnRender(DrawingContext dc)
 {
  base.OnRender(dc);
  double scale=Math.Min((ActualWidth-2)/340,(ActualHeight-2)/500);
  IdleArtwork.DrawWave(dc,ActualWidth,ActualHeight,scale,.9);
 }
}