using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace DAIRPro;

// Only the 96x96 opacity field is redrawn per frame; album images stay decoded.
internal sealed class ArtworkDissolve(Image incoming, Image outgoing, Preferences preferences, bool thumbnail)
{
 const int Side=96;
 internal const double MinSeconds=.3,MaxSeconds=4,DefaultSeconds=2;
 internal static double NormalizeSeconds(double seconds)=>Math.Clamp(double.IsFinite(seconds)?seconds:DefaultSeconds,MinSeconds,MaxSeconds);
 byte[]? field;
 readonly byte[] alpha=new byte[256];
 WriteableBitmap? mask;
 BlurEffect? blur;
 readonly Stopwatch clock=new();
 double duration;
 double Progress=>Math.Clamp(clock.Elapsed.TotalMilliseconds/duration,0,1);

 internal void Show(ImageSource? next,string identity,bool animate)
 {
  var old=field is not null && Progress<.5 ? outgoing.Source : incoming.Source;
  Finish();
  incoming.Source=next;
  if(!animate || old is null || next is null || ReferenceEquals(old,next) || !incoming.IsVisible || !InterfaceMotion.Enabled(preferences) || !preferences.AnimateArtwork)return;
  duration=thumbnail?InterfaceMotion.Time(preferences,540).TimeSpan.TotalMilliseconds:NormalizeSeconds(preferences.ArtworkRevealSeconds)*1000;
  field=MakeField(identity);
  mask=new WriteableBitmap(Side,Side,96,96,PixelFormats.Pbgra32,null);
  incoming.OpacityMask=new ImageBrush(mask){Stretch=Stretch.Fill};
  blur=new BlurEffect{RenderingBias=RenderingBias.Performance};
  incoming.Effect=blur;
  outgoing.Source=old;
  Frame(0);
  clock.Restart();
  CompositionTarget.Rendering+=Render;
  incoming.IsVisibleChanged+=VisibilityChanged;
 }
 void VisibilityChanged(object sender,DependencyPropertyChangedEventArgs e){if(!incoming.IsVisible)Finish();}
 void Render(object? sender,EventArgs e)
 {
  double t=Progress;
  if(t>=1 || !InterfaceMotion.Enabled(preferences) || incoming.Source is null){Finish();return;}
  Frame(t);
 }
 readonly uint[] pixels=new uint[Side*Side];
 void Frame(double t)
 {
  for(int i=0;i<256;i++)alpha[i]=(byte)Math.Clamp(Math.Round(1275*t-4*i),0,255);
  for(int i=0;i<pixels.Length;i++)pixels[i]=(uint)alpha[field![i]]<<24;
  mask!.WritePixels(new Int32Rect(0,0,Side,Side),pixels,Side*4,0);
  blur!.Radius=(thumbnail?3:20)*Math.Max(0,1-t/.85)*(1-t);
  double tail=Math.Clamp((t-.74)/.26,0,1);
  outgoing.Opacity=1-tail*tail*(3-2*tail);
 }
 void Finish()
 {
  if(field is null)return;
  CompositionTarget.Rendering-=Render;
  incoming.IsVisibleChanged-=VisibilityChanged;
  clock.Reset();incoming.OpacityMask=null;incoming.Effect=null;
  outgoing.Source=null;outgoing.Opacity=1;field=null;mask=null;blur=null;
 }
 static byte[] MakeField(string identity)
 {
  unchecked{
   int seed=17;foreach(char c in identity)seed=seed*31+c;
   var random=new Random(seed);
   double[,] Grid(int n){var g=new double[n+1,n+1];for(int y=0;y<=n;y++)for(int x=0;x<=n;x++)g[y,x]=random.NextDouble();return g;}
   static double Sample(double[,] g,double x,double y){
    int n=g.GetLength(0)-1;double u=x*n,v=y*n;int i=(int)u,j=(int)v;
    double a=u-i,b=v-j;a=a*a*(3-2*a);b=b*b*(3-2*b);
    return (g[j,i]*(1-a)+g[j,i+1]*a)*(1-b)+(g[j+1,i]*(1-a)+g[j+1,i+1]*a)*b;
   }
   var low=Grid(4);var mid=Grid(8);var high=Grid(16);var f=new byte[Side*Side];
   for(int i=0;i<f.Length;i++){double x=(i%Side+.5)/Side,y=(i/Side+.5)/Side;f[i]=(byte)Math.Round(255*(.68*Sample(low,x,y)+.24*Sample(mid,x,y)+.08*Sample(high,x,y)));}
   return f;
  }
 }
}
