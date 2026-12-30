using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
namespace DAIRPro;
internal static class WindowBackdrop
{
 internal static double Normalize(double v)=>Math.Clamp(double.IsFinite(v)?v:0,0,1);
 internal static double Factor(double amount)=>SystemParameters.HighContrast?1:1-.45*Normalize(amount);
 internal static double PopupFactor(double amount)=>SystemParameters.HighContrast?1:1-.35*Normalize(amount);
 internal static bool Requested(double amount)=>!SystemParameters.HighContrast&&Normalize(amount)>0;
 internal static Brush Attenuate(Brush? brush,double factor){if(brush is null)return Brushes.Transparent;var copy=brush.CloneCurrentValue();copy.Opacity*=factor;if(copy.CanFreeze)copy.Freeze();return copy;}
 internal static Brush Combine(Brush? background,Brush? overlay,double factor){
  var drawing=new DrawingGroup();var rect=new RectangleGeometry(new Rect(0,0,1,1));
  foreach(var brush in new[]{background,overlay})if(brush!=null)drawing.Children.Add(new GeometryDrawing(brush.CloneCurrentValue(),null,rect));
  var composite=new DrawingBrush(drawing){Stretch=Stretch.Fill,Opacity=factor};if(composite.CanFreeze)composite.Freeze();return composite;
 }
}
public partial class MainWindow
{
 bool windowNativeBackdrop;RendererBackdrop? mainRendererBackdrop;
 internal StudioCompositionHost? MainCompositionHost=>mainRendererBackdrop?.Host;
 bool ApplyMainWindowBackdrop(){
  bool glass=preferences.Theme=="glass"&&!SystemParameters.HighContrast;
  bool want=glass||WindowBackdrop.Requested(DialogWindowTransparency);var hwnd=new WindowInteropHelper(this).Handle;
  if(hwnd!=IntPtr.Zero){mainRendererBackdrop??=new RendererBackdrop(this,()=>{windowNativeBackdrop=mainRendererBackdrop?.Visible==true;RefreshMainBackdropLayers();if(preferences.Theme=="glass")Resources["MainPanel"]=new SolidColorBrush(windowNativeBackdrop?Color.FromArgb(25,8,8,8):Color.FromRgb(30,33,38));});windowNativeBackdrop=mainRendererBackdrop.Apply(want,RootSurface.CornerRadius.TopLeft);}
  Background=Brushes.Transparent;
  RefreshMainBackdropLayers();
  HaloSurface.ApplyPopups(SystemParameters.HighContrast?HaloSurface.Neutral:HaloPaletteTint??HaloSurface.Tint(DialogBackdrop),DialogGlassEnabled,DialogGlassOpacity,DialogWindowTransparency);
  return windowNativeBackdrop;
 }
 void RefreshMainBackdropLayers(){
  if(RootSurface==null)return;
  bool glass=preferences.Theme=="glass"&&!SystemParameters.HighContrast;
  bool active=windowNativeBackdrop&&WindowBackdrop.Requested(DialogWindowTransparency);
  double factor=active?WindowBackdrop.Factor(DialogWindowTransparency):1;
  bool layered=active&&(preferences.Theme=="deep"||Appearance.IsLivingPalette(preferences.Theme)||Appearance.IsAmbientPalette(preferences.Theme)||preferences.Theme=="album"&&AlbumBackground.Source!=null);
  var bg=Appearance.MainBackground(glass&&windowNativeBackdrop,preferences.GlassOpacity);
  Resources["MainBg"]=layered?WindowBackdrop.Attenuate(bg,.10):WindowBackdrop.Attenuate(bg,factor);
  DeepSurface.Opacity=factor;LiveField.Opacity=factor;AmbientField.Opacity=factor;
 }
}
