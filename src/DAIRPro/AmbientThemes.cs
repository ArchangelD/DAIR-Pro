using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace DAIRPro;

public partial class MainWindow
{
 LivingPaletteEffect? ambientEffect;
 string? ambientTheme;
 BitmapSource? ambientCover;
 Color cinemaFrom,cinemaTo;
 Track? cinemaTrack;bool cinemaQueued;
 internal const double AuroraTravelSeconds=3.8,CinemaCueSeconds=2.2,CinemaGlowSeconds=2.15;
 bool ambientRunning;
 AnimationClock? ambientClock;

 void StopAmbientClock()
 {
  if(ambientClock is not null)ambientEffect?.ApplyAnimationClock(LivingPaletteEffect.PhaseProperty,null);
  ambientClock=null;ambientRunning=false;
 }

 void RefreshAmbient(BitmapSource? cover,bool? playing=null)
 {
  var theme=preferences.Theme;
  if(!Appearance.IsAmbientPalette(theme)||SystemParameters.HighContrast)
  {
   AmbientField.Visibility=Visibility.Collapsed;StopAmbientClock();ambientEffect=null;ambientCover=null;ambientTheme=null;cinemaTrack=null;cinemaQueued=false;AmbientField.Effect=null;return;
  }
  bool isAurora=theme=="aurora",isCinemaMotion=theme=="cinema-pulse",newTheme=ambientTheme!=theme;
  var dpi=VisualTreeHelper.GetDpi(MainContents);int w=Math.Max(1,(int)Math.Ceiling(MainContents.ActualWidth*dpi.DpiScaleX)),h=Math.Max(1,(int)Math.Ceiling(MainContents.ActualHeight*dpi.DpiScaleY));
  if(newTheme)
  {
   StopAmbientClock();ambientEffect=CreateAmbientEffect(theme);
   AmbientField.Effect=ambientEffect;ambientTheme=theme;ambientCover=null;cinemaTrack=current;cinemaQueued=theme=="cinema"&&current!=null;
  }
  var effect=ambientEffect!;AmbientField.Visibility=Visibility.Visible;
  if(isAurora||isCinemaMotion)
   ConfigureAmbient(effect,theme,cover,w,h,AmbientAnchor(isCinemaMotion));
  else
  {
   var tint=AmbientColors(theme,cover).Primary;
   bool artChanged=!ReferenceEquals(ambientCover,cover);
   if(newTheme){cinemaFrom=cinemaTo=tint;effect.Phase=1;}
   else if(artChanged||cinemaTo!=tint){
    // Retarget an in-flight cue; asynchronously delivered artwork must not play it twice.
    if(ambientClock==null||ambientClock.CurrentState==ClockState.Filling){cinemaFrom=cinemaTo;if(cover!=null)cinemaQueued=true;}
    cinemaTo=tint;
   }
   SetAmbientAnchor(effect,AmbientAnchor(false));
   effect.SetTones(cinemaFrom,cinemaTo,w,h);
  }
  ambientCover=cover;UpdateAmbientPlayback(playing??audio.IsPlaying);
 }

 static LivingPaletteEffect CreateAmbientEffect(string theme)=>new(theme=="aurora"?"AuroraField":theme=="cinema-pulse"?"CinemaMotionField":"CinemaField");
 static (Color Primary,Color Secondary) AmbientColors(string theme,BitmapSource? cover)
 {
  var tint=cover is null?theme switch{"aurora"=>Color.FromRgb(16,87,83),"cinema-pulse"=>Color.FromRgb(35,52,80),_=>Color.FromRgb(30,34,41)}:VividLivingTone(DeepTint(cover));
  var accent=theme=="cinema"?tint:cover is null?(theme=="aurora"?Color.FromRgb(53,42,99):Color.FromRgb(53,38,77)):VividLivingTone(DeepTint(cover,true));
  return (tint,accent);
 }
 static void SetAmbientAnchor(LivingPaletteEffect effect,Point4D anchor)=>effect.SetAnchor(anchor.X,anchor.Y,anchor.Z,anchor.W);
 static void ConfigureAmbient(LivingPaletteEffect effect,string theme,BitmapSource? cover,int width,int height,Point4D anchor)
 {
  var (tint,accent)=AmbientColors(theme,cover);
  if(theme!="aurora")SetAmbientAnchor(effect,anchor);
  effect.SetTones(tint,accent,width,height);
 }
 System.Windows.Media.Media3D.Point4D AmbientAnchor(bool trackSize)
 {
  var p=CoverFrame.TranslatePoint(new Point(CoverFrame.ActualWidth*.5,CoverFrame.ActualHeight*.50),MainContents);
  double w=MainContents.ActualWidth,h=MainContents.ActualHeight;
  double x=w>0?p.X/w:.15,y=h>0?p.Y/h:.34;
  if(trackSize&&CoverFrame.ActualWidth>1&&CoverFrame.ActualHeight>1&&w>0&&h>0)
   return new(x,y,w/(CoverFrame.ActualWidth*.5),h/(CoverFrame.ActualHeight*.5));
  return new(Math.Clamp(x,.09,.38),Math.Clamp(y,.15,.57),8,4);
 }
 static Color AmbientTone(Color first,Color second,double mix)
 {
  byte Blend(byte a,byte b)=>(byte)Math.Clamp(Math.Round(a+(b-a)*mix),0,255);
  return Color.FromRgb(Blend(first.R,second.R),Blend(first.G,second.G),Blend(first.B,second.B));
 }

 void StartAmbientClock(TimeSpan period,bool repeating)
 {
  var animation=new DoubleAnimation(0,1,period){AutoReverse=repeating,AccelerationRatio=repeating?.20:.13,DecelerationRatio=repeating?.20:.15,RepeatBehavior=repeating?RepeatBehavior.Forever:new RepeatBehavior(1)};
  ambientClock=animation.CreateClock();ambientEffect!.ApplyAnimationClock(LivingPaletteEffect.PhaseProperty,ambientClock);ambientRunning=true;
 }

 void UpdateAmbientPlayback(bool playing)
 {
  if(ambientEffect is null||!AmbientField.IsVisible)return;
  bool enabled=InterfaceMotion.Enabled(preferences),run=playing&&enabled;
  if(ambientTheme=="cinema"&&!ReferenceEquals(cinemaTrack,current)){
   cinemaTrack=current;cinemaQueued=current!=null;
   // Same album / same bitmap: begin from the light currently displayed, never from an older album.
   cinemaFrom=AmbientTone(cinemaFrom,cinemaTo,ambientEffect.Phase);var dpi=VisualTreeHelper.GetDpi(MainContents);
   ambientEffect.SetTones(cinemaFrom,cinemaTo,Math.Max(1,(int)Math.Ceiling(MainContents.ActualWidth*dpi.DpiScaleX)),Math.Max(1,(int)Math.Ceiling(MainContents.ActualHeight*dpi.DpiScaleY)));
  }
  if(ambientTheme=="cinema"&&cinemaQueued&&run){
   cinemaQueued=false;StopAmbientClock();ambientEffect.Phase=0;StartAmbientClock(TimeSpan.FromSeconds(CinemaCueSeconds),false);
  }
  if(!enabled){cinemaQueued=false;
   if(ambientClock is not null){StopAmbientClock();ambientEffect.Phase=ambientTheme=="cinema"?1:0;}
   return;
  }
  if(ambientClock is null&&(ambientTheme is "aurora" or "cinema-pulse")&&run){StartAmbientClock(TimeSpan.FromSeconds(ambientTheme=="aurora"?AuroraTravelSeconds:CinemaGlowSeconds),true);return;}
  if(ambientClock is not null&&ambientRunning!=run){
   if(run)ambientClock.Controller!.Resume();else ambientClock.Controller!.Pause();
   ambientRunning=run;
  }
 }
}