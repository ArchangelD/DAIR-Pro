using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
namespace DAIRPro;
public partial class MainWindow{
 BitmapSource? livingCover;AnimationClock? livingClock;bool livingRunning,livingDynamic;
 LivingPaletteEffect livingEffect=new();
 int livingW,livingH;
 // The cross-fade is finally composited to an 8-bit surface. Use the same small, zero-mean
 // luminance dither on both endpoints: it survives intermediate opacity without crawling on pause.
 static double LivingNoise(uint h){h^=h>>16;h=unchecked(h*0x85ebca6bu);h^=h>>13;h=unchecked(h*0xc2b2ae35u);return (h>>8)/16777216d-.5;}
 internal const double LivingCycleSeconds=6.5,LivingFastCycleSeconds=3.2;
 internal static ImageBrush LivingField(Color a,Color b,int width,int height,bool reverse){
  var pixels=new byte[width*height*4];var x1=new double[width];var x2=new double[width];
  double Bell(double z)=>Math.Exp(-z*z);
  // Broader overlapping colour fields, with a low veil of both hues even between their centres.
  for(int x=0;x<width;x++){double u=(x+.5)/width;x1[x]=Bell((u-(reverse?.83:.13))/.64);x2[x]=Bell((u-(reverse?.12:.90))/.65);}
  for(int y=0;y<height;y++){double v=(y+.5)/height,ya=Bell((v-(reverse?.75:.17))/.77),yb=Bell((v-(reverse?.17:.87))/.78);
   for(int x=0;x<width;x++){
    double f=.035+x1[x]*ya*1.11,g=.035+x2[x]*yb*.73;
    uint key=unchecked((uint)x*0x9e3779b9u+(uint)y*0x632be5abu);
    // Two spatial scales, both subvisual and screen stationary. The small common component
    // remains after filtering; the finer triangular component decorrelates quantization contours.
    double threshold=.5+1.35*LivingNoise(key)+1.35*LivingNoise(key^0xa19dc5efu)
      +.72*LivingNoise(unchecked((uint)(x>>1)*0x7f4a7c15u+(uint)(y>>1)*0x94d049bbu));
    byte Channel(double c,double d,double dark)=>(byte)Math.Clamp(Math.Floor(dark+f*(c-dark)+g*(d-dark)+threshold),0,255);
    int i=(y*width+x)*4;pixels[i]=Channel(a.B,b.B,13);pixels[i+1]=Channel(a.G,b.G,10);pixels[i+2]=Channel(a.R,b.R,10);pixels[i+3]=255;
   }
  }
  var bmp=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);bmp.Freeze();var brush=new ImageBrush(bmp){Stretch=Stretch.Fill};brush.Freeze();return brush;
 }
 void RefreshLiving(BitmapSource? cover){
  if(!Appearance.IsLivingPalette(preferences.Theme)||SystemParameters.HighContrast){LiveField.Visibility=Visibility.Collapsed;livingEffect.ApplyAnimationClock(LivingPaletteEffect.PhaseProperty,null);livingClock=null;livingRunning=false;livingCover=null;LiveBase.Effect=null;return;}
  bool dynamic=preferences.Theme=="live-pulse",changed=livingDynamic!=dynamic;
  if(changed)
  {
   livingEffect.ApplyAnimationClock(LivingPaletteEffect.PhaseProperty,null);livingEffect.Phase=0;
   livingClock=null;livingRunning=false;livingDynamic=dynamic;
  }
  var dpi=VisualTreeHelper.GetDpi(RootSurface);int w=Math.Clamp((int)Math.Ceiling(MainContents.ActualWidth*dpi.DpiScaleX),1,3840),h=Math.Clamp((int)Math.Ceiling(MainContents.ActualHeight*dpi.DpiScaleY),1,2160);
  if(changed||LiveField.Visibility!=Visibility.Visible||!ReferenceEquals(cover,livingCover)||w!=livingW||h!=livingH){
   LiveField.Visibility=Visibility.Visible;livingCover=cover;livingW=w;livingH=h;ConfigureLiving(livingEffect,cover,dynamic,w,h);LiveBase.Effect=livingEffect;
  }
  UpdateLivingMotion();
 }
 static void ConfigureLiving(LivingPaletteEffect effect,BitmapSource? cover,bool dynamic,int width,int height)
 {
  var a=DeepTint(cover);var b=DeepTint(cover,true);
  if(dynamic&&cover is not null){a=VividLivingTone(a);b=VividLivingTone(b);}
  effect.SetTones(a,b,width,height);
 }
 static Color VividLivingTone(Color tone)
 {
  static byte Lift(byte channel)=>(byte)Math.Clamp(Math.Round(10+(channel-10)*1.20),0,255);
  return Color.FromRgb(Lift(tone.R),Lift(tone.G),Lift(tone.B));
 }
 void UpdateLivingMotion()=>UpdateLivingMotion(audio.IsPlaying);
 void UpdateLivingMotion(bool playing){
  if(LiveField?.Visibility!=Visibility.Visible)return;
  bool run=livingCover!=null&&playing&&InterfaceMotion.Enabled(preferences);
  if(livingClock==null&&run){var anim=new DoubleAnimation(0,1,TimeSpan.FromSeconds(livingDynamic?LivingFastCycleSeconds:LivingCycleSeconds)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};anim.AccelerationRatio=.15;anim.DecelerationRatio=.15;anim.EasingFunction=null;livingClock=anim.CreateClock();livingEffect.ApplyAnimationClock(LivingPaletteEffect.PhaseProperty,livingClock);livingRunning=true;}
  else if(livingClock!=null&&livingRunning!=run){if(run)livingClock.Controller!.Resume();else livingClock.Controller!.Pause();livingRunning=run;}
 }
}