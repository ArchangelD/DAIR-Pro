using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DAIRPro;

public partial class MainWindow
{
 // Small snapshots of production background layers. Never call ChangeTheme or
 // attach animation clocks to the host; it has no window, player or data store.
 internal BitmapSource RenderThemeBackdrop(string theme,BitmapSource? cover,AlbumBackdrop? album,int width,int height,bool motion,bool highContrast)
 {
  double phase=theme switch{"cinema"=>1,"live-pulse" or "aurora" or "cinema-pulse" when motion=>.56,"live" when motion=>.32,_=>0};
  return CreateThemeBackdropRenderer(theme,cover,album,width,height,highContrast)(phase);
 }
 Func<double,BitmapSource> CreateThemeBackdropRenderer(string theme,BitmapSource? cover,AlbumBackdrop? album,int width,int height,bool highContrast)
 {
  LivingPaletteEffect? shader=null;
  Border? breathing=null;
  var size=new Size(width,height);
  var host=new Grid{Width=width,Height=height,ClipToBounds=true,Background=highContrast?SystemColors.WindowBrush:Appearance.MainBackground(false,preferences.GlassOpacity)};
  if(!highContrast)
  {
   if(theme=="album"&&album is not null)
    host.Children.Add(new Image{Source=album.Render(width,height,preferences.BackgroundBrightness),Stretch=Stretch.Fill});
   else if(theme=="deep")
    host.Children.Add(new Border{Background=DeepField(DeepTint(cover),height,1,1)});
   else if(Appearance.IsLivingPalette(theme)||Appearance.IsAmbientPalette(theme))
   {
    var effect=Appearance.IsLivingPalette(theme)?new LivingPaletteEffect():CreateAmbientEffect(theme);
    var dpi=VisualTreeHelper.GetDpi(MainContents);
    int w=Math.Max(1,(int)Math.Ceiling(MainContents.ActualWidth*dpi.DpiScaleX));
    int h=Math.Max(1,(int)Math.Ceiling(MainContents.ActualHeight*dpi.DpiScaleY));
    if(Appearance.IsLivingPalette(theme))ConfigureLiving(effect,cover,theme=="live-pulse",Math.Min(w,3840),Math.Min(h,2160));
    else ConfigureAmbient(effect,theme,cover,w,h,AmbientAnchor(theme=="cinema-pulse"));
    shader=effect;
    host.Children.Add(new Border{Background=Brushes.Black,Effect=effect});
   }
   else if(theme=="glass")
   {
    // A privacy-preserving illustrative frosted backdrop, not a desktop
    // capture: soft, desaturated color through the same neutral glass tint.
    // The editable material and actual window renderer remain untouched.
    host.Background=new SolidColorBrush(Color.FromRgb(74,82,91));
    Color Tone(Color c)=>Color.FromRgb((byte)Math.Clamp(86+c.R*2.15,0,255),(byte)Math.Clamp(86+c.G*2.15,0,255),(byte)Math.Clamp(86+c.B*2.15,0,255));
    var primary=cover is null?Color.FromRgb(153,185,208):Tone(DeepTint(cover));
    var secondary=cover is null?Color.FromRgb(202,167,151):Tone(DeepTint(cover,true));
    RadialGradientBrush Frost(Color color,Point center,double rx,double ry,byte alpha){
     var brush=new RadialGradientBrush{Center=center,GradientOrigin=center,RadiusX=rx,RadiusY=ry};
     brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha,color.R,color.G,color.B),0));
     brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(alpha*.62),color.R,color.G,color.B),.48));
     brush.GradientStops.Add(new GradientStop(Color.FromArgb(0,color.R,color.G,color.B),1));brush.Freeze();return brush;
    }
    host.Children.Add(new Border{Background=Frost(primary,new Point(.18,.25),.68,.78,230)});
    host.Children.Add(new Border{Background=Frost(secondary,new Point(.88,.77),.65,.78,200)});
    host.Children.Add(new Border{Background=Frost(Color.FromRgb(224,230,235),new Point(.77,.03),.66,.57,105)});
    var tint=Appearance.MainBackground(true,preferences.GlassOpacity);
    host.Children.Add(new Border{Background=WindowBackdrop.Attenuate(tint,WindowBackdrop.Factor(preferences.WindowTransparency))});
   }
   else if(theme=="breath"&&cover is not null)
   {
    var glow=new Border{Background=CreateBreathingGlow(cover),Opacity=BreathingGlowOpacity(0),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
    // This host is rendered before the artwork overlay is drawn. Place the
    // real glow around that same artwork, not around an unrelated live-window viewport.
    double coverWidth=Math.Max(1,CoverFrame.ActualWidth);
    var rect=ThemePreview.BreathingGlowRect(width,height,Math.Clamp(Math.Clamp(coverWidth*.24,52,110)/coverWidth,.20,.32));
    glow.Width=rect.Width;glow.Height=rect.Height;
    glow.RenderTransform=new TranslateTransform(rect.X,rect.Y);
    breathing=glow;
    host.Children.Add(glow);
   }
  }
  host.Measure(size);host.Arrange(new Rect(size));host.UpdateLayout();
  return phase=>
  {
   if(shader is not null)shader.Phase=phase;
   if(breathing is not null)breathing.Opacity=BreathingGlowOpacity(phase);
   var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
   bitmap.Render(host);bitmap.Freeze();return bitmap;
  };
 }
}
