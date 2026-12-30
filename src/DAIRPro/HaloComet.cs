using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
namespace DAIRPro;
public sealed partial class WaveformPresenter{
 public bool HaloComet {get;set;}
 internal static readonly DependencyProperty LightProperty=DependencyProperty.Register("CometLight",typeof(double),typeof(WaveformPresenter),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
 internal static readonly DependencyProperty DragProperty=DependencyProperty.Register("CometDrag",typeof(double),typeof(WaveformPresenter),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
 bool cometPlaying,allowMotion=true,lastLit,lastDrag;
 Slider? cometSlider;Color maskColor;BitmapSource? mask;
 public WaveformPresenter(){Loaded+=(_,_)=>{if(HaloComet&&TemplatedParent is Slider s){cometSlider=s;s.IsMouseCaptureWithinChanged+=DragChanged;RefreshLight();}};Unloaded+=(_,_)=>{if(cometSlider!=null)cometSlider.IsMouseCaptureWithinChanged-=DragChanged;cometSlider=null;};}
 void DragChanged(object sender,DependencyPropertyChangedEventArgs e)=>RefreshLight();
 internal void ApplyPlaybackMotion(bool playing,Preferences preferences){bool motion=InterfaceMotion.Enabled(preferences);SmoothMotion=playing && motion && preferences.AnimateControls;SetCometState(playing,motion);}
 internal void SetCometState(bool playing,bool motion){cometPlaying=playing;if(allowMotion&&!motion){BeginAnimation(LightProperty,null);BeginAnimation(DragProperty,null);}allowMotion=motion;RefreshLight();}
 void RefreshLight(){if(!HaloComet)return;bool drag=cometSlider?.IsMouseCaptureWithin==true,lit=drag||cometPlaying;
  void Animate(DependencyProperty dp,bool to,int ms){double old=(double)GetValue(dp),target=to?1:0;BeginAnimation(dp,null);SetValue(dp,target);if(allowMotion&&IsVisible){var keys=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};keys.KeyFrames.Add(new DiscreteDoubleKeyFrame(old,KeyTime.FromTimeSpan(TimeSpan.Zero)));keys.KeyFrames.Add(new SplineDoubleKeyFrame(target,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),new KeySpline(.4,0,.2,1)));BeginAnimation(dp,keys);}}
  if(lit!=lastLit){lastLit=lit;Animate(LightProperty,lit,550);}if(drag!=lastDrag){lastDrag=drag;Animate(DragProperty,drag,150);}
 }
 static double Ease(double v)=>v*v*(3-2*v);
 BitmapSource Mask(Color c){if(mask!=null&&maskColor==c)return mask;const int w=384,h=96;var pixels=new byte[w*h*4];for(int i=0;i<w;i++){double behind=1-(i+.5)/w,spread=.12+.88*behind,along=1-Ease(behind);for(int j=0;j<h;j++){double edge=Math.Min(1,Math.Abs((j+.5)*2/h-1)/spread);int k=(j*w+i)*4;pixels[k]=c.B;pixels[k+1]=c.G;pixels[k+2]=c.R;pixels[k+3]=(byte)Math.Round(255*along*(1-Ease(edge)));}}mask=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);mask.Freeze();maskColor=c;return mask;}
 void DrawComet(DrawingContext dc){var drag=(double)GetValue(DragProperty);double light=(double)GetValue(LightProperty),left=6+2.5*drag,mid=ActualHeight/2,width=Math.Max(0,ActualWidth-2*left),thick=4.5+2.5*drag;
  var c=(Accent as SolidColorBrush)?.Color??Colors.Silver;double len=width*Math.Clamp(Duration>0?DisplayPosition/Duration:0,0,1),x=left+len;
  void Line(Brush b,double end){var pen=new Pen(b,thick){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};dc.DrawLine(pen,new(left,mid),new(end,mid));}
  Line(SystemParameters.HighContrast?SystemColors.GrayTextBrush:Brushes.DimGray,left+width);
  if(len>0){Brush fill=SystemParameters.HighContrast?SystemColors.HighlightBrush:Accent;if(light>0&&!SystemParameters.HighContrast){double tail=Math.Min(104,len),spread=Math.Min(19,mid);dc.PushOpacity(light*Math.Min(1,tail/20));dc.DrawImage(Mask(c),new Rect(x-tail,mid-spread,tail,spread*2));dc.Pop();byte W(byte v)=>(byte)Math.Round(v+(255-v)*light);var g=new LinearGradientBrush(c,Color.FromRgb(W(c.R),W(c.G),W(c.B)),0){MappingMode=BrushMappingMode.Absolute,StartPoint=new(x-Math.Min(52,len),mid),EndPoint=new(x,mid),ColorInterpolationMode=ColorInterpolationMode.SRgbLinearInterpolation};fill=g;}Line(fill,x);}DrawSegment(dc,left,width);
 }
}