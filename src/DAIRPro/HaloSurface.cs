using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DAIRPro;

// All floating surfaces use the same palette. Small popups are denser because
// they can sit over bright artwork or the desktop without a backplate.
internal static class HaloSurface
{
 internal static readonly Color Neutral=Color.FromRgb(27,27,27);
 internal static readonly Color Outline=Color.FromArgb(82,191,196,200);
 internal static Color Tint(BitmapSource? image)
 {
  if(image is null)return Neutral;
  int r=0,g=0,b=0;var pixel=new byte[4];
  for(int y=1;y<=3;y++)for(int x=1;x<=3;x++)
  {
   image.CopyPixels(new Int32Rect(Math.Min(image.PixelWidth-1,image.PixelWidth*x/4),Math.Min(image.PixelHeight-1,image.PixelHeight*y/4),1,1),pixel,4,0);
   b+=pixel[0];g+=pixel[1];r+=pixel[2];
  }
  return Color.FromRgb((byte)(19+r/9*.38),(byte)(19+g/9*.38),(byte)(19+b/9*.38));
 }
 internal static Color Mix(Color tint,int neutral,double weight,double opacity=1)=>Color.FromArgb(
  (byte)Math.Round(255*opacity),(byte)Math.Round(neutral+(tint.R-neutral)*weight),
  (byte)Math.Round(neutral+(tint.G-neutral)*weight),(byte)Math.Round(neutral+(tint.B-neutral)*weight));
 internal static LinearGradientBrush Fill(Color tint,double opacity)
 {
  var fill=new LinearGradientBrush(Mix(tint,22,.20,Math.Min(1,opacity+.04)),Mix(tint,11,.12,opacity),52);
  fill.Freeze();return fill;
 }
 // The desktop compositor already supplies the smooth spatial variation for
 // Acrylic. Do not layer a second 8-bit, low-contrast diagonal gradient over
 // it: the handful of quantized levels show up as wide diagonal bands.
 internal static LinearGradientBrush StudioTint(Color tint,double opacity)
 {
  var color=Mix(tint,17,.16,Math.Min(1,opacity+.02));
  var fill=new LinearGradientBrush(color,color,52);fill.Freeze();return fill;
 }
 // Match the theme picker: let the native blurred backdrop show through in glass,
 // while retaining the former density for other themes and the high-contrast fallback.
 internal static double PopupOpacity(bool glass,double glassOpacity,double transparency)=>
  (glass?Math.Clamp(glassOpacity*.7,.58,.76):.91)*WindowBackdrop.PopupFactor(transparency);
 internal static void ApplyPopups(Color tint,bool glass,double glassOpacity,double transparency=0)
 {
  var resources=Application.Current.Resources;
  bool contrast=SystemParameters.HighContrast;
  var opacity=PopupOpacity(glass,glassOpacity,transparency);
  if(resources["HaloPopupFill"] is LinearGradientBrush current && !contrast
     && current.GradientStops[0].Color==Mix(tint,22,.20,Math.Min(1,opacity+.04))
     && current.GradientStops[1].Color==Mix(tint,11,.12,opacity))return;
  SolidColorBrush Brush(Color color){var brush=new SolidColorBrush(color);brush.Freeze();return brush;}
  resources["HaloPopupFill"]=contrast?SystemColors.WindowBrush:Fill(tint,opacity);
  resources["WindowTooltipFill"]=contrast?SystemColors.WindowBrush:WindowBackdrop.Attenuate(Brush(Color.FromRgb(36,36,36)),WindowBackdrop.PopupFactor(transparency));
  resources["WindowQueueFill"]=contrast?SystemColors.WindowBrush:WindowBackdrop.Attenuate(Brush(Color.FromRgb(27,27,27)),WindowBackdrop.PopupFactor(transparency));
  resources["HaloOutline"]=contrast?SystemColors.WindowTextBrush:Brush(Outline);
  resources["HaloInk"]=contrast?SystemColors.WindowTextBrush:Brush(Color.FromRgb(233,233,233));
  resources["HaloMuted"]=contrast?SystemColors.WindowTextBrush:Brush(Color.FromRgb(177,182,191));
  resources["HaloActiveInk"]=contrast?SystemColors.HighlightTextBrush:resources["HaloInk"];
  resources["HaloFocus"]=contrast?SystemColors.WindowTextBrush:Brush(Color.FromRgb(210,220,235));
  resources["HaloSelectedOutline"]=contrast?SystemColors.HighlightBrush:Brush(Color.FromArgb(128,150,196,250));
  resources["HaloHover"]=contrast?SystemColors.HighlightBrush:Brush(Mix(tint,55,.38));
  resources["HaloSelected"]=contrast?SystemColors.HighlightBrush:Brush(Mix(tint,49,.38,.82));
  resources["ComboFieldFill"]=contrast?SystemColors.WindowBrush:Brush(Mix(tint,36,.40));
  resources["ComboFieldHover"]=contrast?SystemColors.WindowBrush:Brush(Mix(tint,45,.40));
  resources["ComboFieldOutline"]=resources["HaloOutline"];
 }
}
public partial class MainWindow
{
 internal Color? HiFiAuroraTint=>preferences.Theme=="aurora"&&!SystemParameters.HighContrast?(ambientCover is null?Color.FromRgb(31,53,64):DeepTint(ambientCover)):null;
 internal Color? HaloPaletteTint=>preferences.Theme switch
 {
  "deep"=>DialogDeepTint,
  "live" or "live-pulse"=>DeepTint(livingCover),"aurora" or "cinema" or "cinema-pulse"=>DeepTint(ambientCover),
  _=>null
 };
}
