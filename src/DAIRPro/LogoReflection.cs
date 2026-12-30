using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DAIRPro;

internal sealed class LogoReflection : FrameworkElement
{
 internal static readonly DependencyProperty AngleProperty=DependencyProperty.Register(
  nameof(Angle),typeof(double),typeof(LogoReflection),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
 internal double Angle{get=>(double)GetValue(AngleProperty);set=>SetValue(AngleProperty,value);}
 internal bool Active=>HasAnimatedProperties;
 internal void Play(Preferences preferences)
 {
  Stop();
  if(!InterfaceMotion.Enabled(preferences) || !preferences.AnimateArtwork || !IsVisible)return;
  var motion=new DoubleAnimation(0,360,InterfaceMotion.Time(preferences,2100)){EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
  motion.Completed+=(_,_)=>Stop();
  BeginAnimation(AngleProperty,motion);
 }
 internal void Stop(){BeginAnimation(AngleProperty,null);InvalidateVisual();}
 protected override void OnRender(DrawingContext dc)
 {
  if(!Active || SystemParameters.HighContrast)return;
  double side=Math.Min(ActualWidth,ActualHeight),radius=side*.49;
  var center=new Point(ActualWidth/2,ActualHeight/2);
  dc.PushClip(new EllipseGeometry(center,radius,radius));
  dc.PushTransform(new RotateTransform(Angle,center.X,center.Y));
  var beam=new LinearGradientBrush{StartPoint=new Point(.2,0),EndPoint=new Point(.8,0)};
  beam.GradientStops.Add(new GradientStop(Colors.Transparent,0));
  beam.GradientStops.Add(new GradientStop(Color.FromArgb(36,216,231,247),.47));
  beam.GradientStops.Add(new GradientStop(Color.FromArgb(88,234,244,255),.50));
  beam.GradientStops.Add(new GradientStop(Color.FromArgb(36,216,231,247),.53));
  beam.GradientStops.Add(new GradientStop(Colors.Transparent,1));
  dc.DrawRectangle(beam,null,new Rect(center.X-radius,center.Y-radius,side,side));
  dc.Pop();dc.Pop();
 }
}

public partial class MainWindow
{
 string? logoReflectionTrack;
 internal void ShowTrackLogoReflection(Track track)
 {
  if(string.Equals(logoReflectionTrack,track.Identity,StringComparison.OrdinalIgnoreCase))return;
  logoReflectionTrack=track.Identity;
  // The old rotating highlight competes with the Airy interior animation and cover tint. Do not start it on track changes.
   DairProLogoReflection.Stop();
 }
}
