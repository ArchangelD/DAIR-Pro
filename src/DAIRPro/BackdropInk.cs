using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;

// Cache a tiny luminance field once per backdrop. Scrolling samples this field,
// never the full-sized artwork, and chooses ink for the text's current location.
internal sealed class BackdropInk
{
 const int Size=64;readonly double[] values=new double[Size*Size];readonly Color[] colors=new Color[Size*Size];readonly Dictionary<Color,SolidColorBrush> paints=[];
 readonly bool uniform;
 // The sRGB transfer function depends only on the 8-bit channel, not the current pixel.
 static readonly double[] linearChannel=Enumerable.Range(0,256).Select(i=>{double c=i/255d;return c<=.04045?c/12.92:Math.Pow((c+.055)/1.055,2.4);}).ToArray();
 static readonly double[] contrastShifts=[.25,.5,.75];
 static readonly SolidColorBrush lightMuted=Paint(Color.FromRgb(211,211,211)),darkMuted=Paint(Color.FromRgb(37,37,37));
 internal BackdropInk(Color color){uniform=true;Array.Fill(values,Luminance(color));Array.Fill(colors,color);}
 internal BackdropInk(BitmapSource source)
 {
  var small=new TransformedBitmap(source,new ScaleTransform(Size/(double)source.PixelWidth,Size/(double)source.PixelHeight));
  var converted=new FormatConvertedBitmap(small,PixelFormats.Bgra32,null,0);var pixels=new byte[Size*Size*4];converted.CopyPixels(pixels,Size*4,0);
  for(int i=0;i<values.Length;i++)
  {
   double alpha=pixels[i*4+3]/255d;
   colors[i]=Color.FromRgb((byte)(pixels[i*4+2]*alpha+21*(1-alpha)),(byte)(pixels[i*4+1]*alpha+21*(1-alpha)),(byte)(pixels[i*4]*alpha+21*(1-alpha)));values[i]=Luminance(colors[i]);
  }
  uniform=colors.All(c=>c==colors[0]);
 }
 static SolidColorBrush Paint(Color color){var brush=new SolidColorBrush(color);brush.Freeze();return brush;}
 internal static Color Over(Color bottom,Color top)
 {
  double a=top.A/255d;return Color.FromRgb((byte)Math.Round(top.R*a+bottom.R*(1-a)),(byte)Math.Round(top.G*a+bottom.G*(1-a)),(byte)Math.Round(top.B*a+bottom.B*(1-a)));
 }
 internal SolidColorBrush ChooseOnLayers(Rect area,IReadOnlyList<Color> layers,SolidColorBrush preferred,bool secondary)
 {
  double low=1,high=0;
  double Sample(int index)
  {
   if(layers.Count==0)return values[index];
   var color=colors[index];for(int i=0;i<layers.Count;i++)color=Over(color,layers[i]);return Luminance(color);
  }
  if(uniform)low=high=Sample(0);
  else for(int y=0;y<3;y++)for(int x=0;x<3;x++)
  {
   int ix=Math.Clamp((int)((area.X+area.Width*x/2)*Size),0,Size-1),iy=Math.Clamp((int)((area.Y+area.Height*y/2)*Size),0,Size-1);
   double value=Sample(iy*Size+ix);low=Math.Min(low,value);high=Math.Max(high,value);
  }
  double Ratio(Color color){double l=Luminance(color);if(l>low && l<high)return 1;return Math.Min((Math.Max(l,low)+.05)/(Math.Min(l,low)+.05),(Math.Max(l,high)+.05)/(Math.Min(l,high)+.05));}
  if(preferred.Color.A==255 && Ratio(preferred.Color)>=4.5)return preferred;
  bool white=1.05/(high+.05)>=(low+.05)/.05;Color chosen=white?Colors.White:Colors.Black;
  var original=preferred.Color;int chroma=Math.Max(original.R,Math.Max(original.G,original.B))-Math.Min(original.R,Math.Min(original.G,original.B));
  if(chroma>25)
  {
   foreach(double factor in contrastShifts)
   {
    byte Shift(byte value)=>(byte)Math.Round(white?value+(255-value)*factor:value*(1-factor));var candidate=Color.FromRgb(Shift(original.R),Shift(original.G),Shift(original.B));
    if(Ratio(candidate)>=4.5){chosen=candidate;break;}
   }
  }
  else if(secondary){var muted=white?lightMuted.Color:darkMuted.Color;if(Ratio(muted)>=4.5)chosen=muted;}
  if(!paints.TryGetValue(chosen,out var brush)){if(paints.Count>128)paints.Clear();paints[chosen]=brush=Paint(chosen);}return brush;
 }
 internal static double Luminance(Color color)
 {
  return .2126*linearChannel[color.R]+.7152*linearChannel[color.G]+.0722*linearChannel[color.B];
 }
 internal static double Contrast(Color a,Color b){double x=Luminance(a),y=Luminance(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
 internal SolidColorBrush Choose(Rect area,bool secondary=false)
 {
  double low=1,high=0;
  if(uniform)low=high=values[0];
  else for(int y=0;y<3;y++)for(int x=0;x<3;x++)
  {
   int ix=Math.Clamp((int)((area.X+area.Width*x/2)*Size),0,Size-1),iy=Math.Clamp((int)((area.Y+area.Height*y/2)*Size),0,Size-1);
   double value=values[iy*Size+ix];low=Math.Min(low,value);high=Math.Max(high,value);
  }
  bool white=1.05/(high+.05)>=(low+.05)/.05;var primary=white?Brushes.White:Brushes.Black;
  if(!secondary)return primary;
  var muted=white?lightMuted:darkMuted;double luminance=Luminance(muted.Color);
  double ratio=white?(luminance+.05)/(high+.05):(low+.05)/(luminance+.05);
  return ratio>=4.5?muted:primary;
 }
}
