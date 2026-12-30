using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
namespace DAIRPro;
public partial class MainWindow{
 BitmapSource? deepCover; Color? deepTarget;
 static (double h,double s,double v) Hsv(double r,double g,double b){double v=Math.Max(r,Math.Max(g,b)),d=v-Math.Min(r,Math.Min(g,b));return (d==0?0:(60*(v==r?(g-b)/d:v==g?2+(b-r)/d:4+(r-g)/d)+360)%360,v==0?0:d/v,v/255);}
 internal static Color DeepTint(BitmapSource? src,bool secondary=false){
 (double h,double s,double v) hue=Hsv(48,51,57);
 if(src!=null){double scale=64d/Math.Max(src.PixelWidth,src.PixelHeight);var sm=new TransformedBitmap(src,new ScaleTransform(scale,scale));var bm=new FormatConvertedBitmap(sm,PixelFormats.Bgra32,null,0);var buf=new byte[bm.PixelWidth*bm.PixelHeight*4];bm.CopyPixels(buf,bm.PixelWidth*4,0);
 var w=new double[16];var rgb=new double[16,3];for(int y=0;y<bm.PixelHeight;y+=2)for(int x=0;x<bm.PixelWidth;x+=2){int i=(y*bm.PixelWidth+x)*4;if(buf[i+3]<128)continue;var (h,s,v)=Hsv(buf[i+2],buf[i+1],buf[i]);if(v<.08)continue;int k=s<.15?12+(int)(v*3.99):(int)(h/30);double wt=.4+s*.6+v*.3;w[k]+=wt;for(int j=0;j<3;j++)rgb[k,j]+=wt*buf[i+2-j];}
 int a=Array.IndexOf(w,w.Max());if(w[a]==0)hue=Hsv(112,112,112);else{var b=Enumerable.Range(0,16).Where(i=>i!=a&&w[i]>=.18*w[a]&&(i>=12||a>=12||Math.Min(Math.Abs(i-a),12-Math.Abs(i-a))>1)).OrderByDescending(i=>w[i]).DefaultIfEmpty(a).First();(double h,double s,double v) At(int k)=>Hsv(rgb[k,0]/w[k],rgb[k,1]/w[k],rgb[k,2]/w[k]);hue=At(a);var accent=At(b);if(secondary){hue=b!=a?accent:(hue.h,hue.s*.55,hue.v);}else if(hue.s<.25&&accent.s>hue.s+.1)hue=accent;}}
 double sat=hue.s<.08?hue.s:Math.Min(.78,.22+.8*hue.s);byte Ch(int n){double k=(n+hue.h/60)%6;return (byte)Math.Round(255*.24*(1-sat*Math.Clamp(Math.Min(k,4-k),0,1)));}return Color.FromRgb(Ch(5),Ch(3),Ch(1));}
 int deepPixels;double deepDpiX,deepDpiY;int deepFadeId;
 internal static ImageBrush DeepField(Color tint,int height,double dx,double dy){
  const int width=256;var pixels=new byte[width*height*4];byte[] top=[tint.B,tint.G,tint.R],night=[8,6,5];
  for(int y=0;y<height;y++){double t=(y+.5)/height;double Blend(double start,double span,double a,double b,double m,double n){double x=(t-start)/span,x2=x*x,x3=x2*x;return (2*x3-3*x2+1)*a+(x3-2*x2+x)*span*m+(-2*x3+3*x2)*b+(x3-x2)*span*n;}
   double f=t<.28?Blend(0,.28,.30,0,-1.07,0):t<.63?Blend(.28,.35,0,.52,0,1.54):t<.93?Blend(.63,.30,.52,1,1.54,0):1;
   for(int x=0;x<width;x++){uint h=unchecked((uint)(x+256*y)*0x9e3779b9u);h^=h>>16;h=unchecked(h*0x85ebca6bu);h^=h>>13;double noise=(h&65535)/65536d;int i=(y*width+x)*4;for(int c=0;c<3;c++)pixels[i+c]=(byte)Math.Clamp(Math.Floor(top[c]*(1-f)+night[c]*f+noise),0,255);pixels[i+3]=255;}
  }var bmp=BitmapSource.Create(width,height,96*dx,96*dy,PixelFormats.Bgra32,null,pixels,width*4);bmp.Freeze();
  var brush=new ImageBrush(bmp){ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,width/dx,height/dy),TileMode=TileMode.Tile,Stretch=Stretch.Fill};brush.Freeze();return brush;}
 void RefreshDeepPalette(BitmapSource? cover){
  if(preferences.Theme!="deep"||SystemParameters.HighContrast){deepFadeId++;DeepPrevious.BeginAnimation(OpacityProperty,null);DeepPrevious.Background=DeepSurface.Background=null;deepCover=null;deepTarget=null;return;}
  var dpi=VisualTreeHelper.GetDpi(RootSurface);int height=Math.Clamp((int)Math.Ceiling(Math.Max(1,RootSurface.ActualHeight)*dpi.DpiScaleY),1,8192);var target=ReferenceEquals(cover,deepCover)&&deepTarget.HasValue?deepTarget.Value:DeepTint(cover);
  if(deepTarget==target&&deepPixels==height&&deepDpiX==dpi.DpiScaleX&&deepDpiY==dpi.DpiScaleY){deepCover=cover;return;}
  var old=DeepSurface.Background;bool animate=old!=null&&deepTarget!=target&&SystemParameters.ClientAreaAnimation;deepCover=cover;deepTarget=target;deepPixels=height;deepDpiX=dpi.DpiScaleX;deepDpiY=dpi.DpiScaleY;int id=++deepFadeId;
  DeepPrevious.BeginAnimation(OpacityProperty,null);DeepPrevious.Background=null;DeepSurface.Background=DeepField(target,height,deepDpiX,deepDpiY);
  if(animate && InterfaceMotion.Enabled(preferences) && preferences.AnimateArtwork){DeepPrevious.Background=old;DeepPrevious.Opacity=0;var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(450)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop};fade.Completed+=(_,_)=>{if(id==deepFadeId)DeepPrevious.Background=null;};DeepPrevious.BeginAnimation(OpacityProperty,fade);}
 }
}
