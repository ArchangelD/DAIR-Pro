using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace DAIRPro;

// Three small ps_2_0 texture samples for the protected air movement; RGB hue changes keep
// luminance, relief, black levels and original per-pixel transparency intact.
internal sealed class GlassWaterEffect:ShaderEffect
{
 static readonly PixelShader shader=new(){UriSource=new Uri("/DAIRPro;component/Assets/GlassWater.ps",UriKind.Relative)};
 static readonly PixelShader airShader=new(){UriSource=new Uri("/DAIRPro;component/Assets/AiryFlow.ps",UriKind.Relative)};
 public static readonly DependencyProperty InputProperty=RegisterPixelShaderSamplerProperty(nameof(Input),typeof(GlassWaterEffect),0,SamplingMode.Bilinear);
 public static readonly DependencyProperty VeilMaskProperty=RegisterPixelShaderSamplerProperty(nameof(VeilMask),typeof(GlassWaterEffect),1,SamplingMode.Bilinear);
 static readonly Lazy<ImageBrush> airVeilMask=new(()=>{
  var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.UriSource=new Uri("pack://application:,,,/Assets/AirVeilMask.png",UriKind.Absolute);bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.EndInit();bitmap.Freeze();
  var brush=new ImageBrush(bitmap){Stretch=Stretch.Fill,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center,TileMode=TileMode.None};brush.Freeze();return brush;
 });
 public Brush VeilMask{get=>(Brush)GetValue(VeilMaskProperty);set=>SetValue(VeilMaskProperty,value);}
 public static readonly DependencyProperty PhaseProperty=DependencyProperty.Register(nameof(Phase),typeof(double),typeof(GlassWaterEffect),new UIPropertyMetadata(0d,PixelShaderConstantCallback(0)));
 public static readonly DependencyProperty WaterAmountProperty=DependencyProperty.Register(nameof(WaterAmount),typeof(double),typeof(GlassWaterEffect),new UIPropertyMetadata(1d,PixelShaderConstantCallback(1)));
 public static readonly DependencyProperty TintProperty=DependencyProperty.Register(nameof(Tint),typeof(Point4D),typeof(GlassWaterEffect),new UIPropertyMetadata(new Point4D(),PixelShaderConstantCallback(2)));
 public Brush Input {get=>(Brush)GetValue(InputProperty);set=>SetValue(InputProperty,value);}
 internal double Phase {get=>(double)GetValue(PhaseProperty);set=>SetValue(PhaseProperty,value-Math.Floor(value));}
 internal double WaterAmount {get=>(double)GetValue(WaterAmountProperty);set=>SetValue(WaterAmountProperty,Math.Clamp(value,0,1));}
 internal Point4D Tint {get=>(Point4D)GetValue(TintProperty);set=>SetValue(TintProperty,value);}
 internal bool Airy{get;}
 internal double AirAmount=>Airy?WaterAmount:0;
 internal GlassWaterEffect():this(false){}
 internal GlassWaterEffect(bool airy){Airy=airy;PixelShader=airy?airShader:shader;UpdateShaderValue(InputProperty);if(airy){VeilMask=airVeilMask.Value;UpdateShaderValue(VeilMaskProperty);}UpdateShaderValue(PhaseProperty);UpdateShaderValue(WaterAmountProperty);UpdateShaderValue(TintProperty);}

 // Convert the same dark artwork hue used by the interface into a
 // zero-luminance offset. The shader changes chroma but not brightness.
 internal static Point4D Palette(Color c,double strength)
 {
  double peak=Math.Max(c.R,Math.Max(c.G,c.B));
  if(peak<=0)return new Point4D(0,0,0,Math.Clamp(strength,0,1));
  double r=c.R/peak,g=c.G/peak,b=c.B/peak,l=.2126*r+.7152*g+.0722*b;
  return new Point4D(r-l,g-l,b-l,Math.Clamp(strength,0,1));
 }
}

// One capped timer controls both the 7.5-second water cycle and a 450 ms
// artwork transition. A static tinted wordmark requires no recurring work.
// Minimized/hidden/closed windows release their effect and timer; resumed
// windows adopt the latest known palette immediately.
internal sealed class GlassWaterMotion
{
 internal const double PeriodSeconds=7.5, AirPeriodSeconds=11.2, FramesPerSecond=30, TintSeconds=.45;
 readonly Window owner;
 readonly Image image;
 readonly Func<Preferences> preferences;
  // 30ms avoids the Windows coarse-timer 33.3ms→46.9ms quantization. A monotonic
 // 30fps gate below caps actual shader updates without catch-up bursts or a 120Hz rendering subscription.
 readonly DispatcherTimer timer=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(30)};
 double nextFrameTimestamp;
 readonly Stopwatch clock=new(),tintClock=new();
 GlassWaterEffect? effect;
 Point4D tint,fromTint,targetTint;
 bool disposed;
 internal bool Running=>timer.IsEnabled;
 internal bool TintTransitionActive=>tintClock.IsRunning;
 internal Point4D DisplayTint=>tint;
 internal Point4D TargetTint=>targetTint;
 internal long FrameCount {get;private set;}
 internal double Phase=>effect?.Phase??0;
 internal GlassWaterMotion(Window owner,Image image,Func<Preferences> preferences)
 {
  this.owner=owner;this.image=image;this.preferences=preferences;
  owner.Loaded+=Loaded;owner.IsVisibleChanged+=VisibilityChanged;owner.StateChanged+=Changed;owner.Closed+=Closed;
  image.Loaded+=Loaded;image.Unloaded+=Unloaded;image.IsVisibleChanged+=VisibilityChanged;
  SystemParameters.StaticPropertyChanged+=MotionPreferencesChanged;RenderCapability.TierChanged+=Changed;
  timer.Tick+=Tick;
 }
 bool Eligible
 {
  get{
   if(disposed||SystemParameters.HighContrast||!owner.IsLoaded||!owner.IsVisible||owner.WindowState==WindowState.Minimized||
      !image.IsLoaded||!image.IsVisible||image.Source is not DrawingImage||VisualActivity.Suspended(image))return false;
   var p=preferences();return p.ShowHeaderLogo&&p.HeaderLogoStyle is "ice" or "pearl";
  }
 }
 bool InteriorEnabled=>preferences().AnimateGlassLogo&&InterfaceMotion.Enabled(preferences())&&(RenderCapability.Tier>>16)>0&&RenderCapability.IsPixelShaderVersionSupported(2,0);
 bool Airy=>preferences().HeaderLogoStyle is "ice" or "pearl";
 internal double ActivePeriod=>Airy?AirPeriodSeconds:PeriodSeconds;
 bool TintMotionEnabled=>preferences().AnimateArtwork&&InterfaceMotion.Enabled(preferences());
 static Point4D Mix(Point4D a,Point4D b,double t)=>new(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t,a.Z+(b.Z-a.Z)*t,a.W+(b.W-a.W)*t);
 void FinishTint(){tint=targetTint;tintClock.Reset();}
 void UpdateTint()
 {
  if(!tintClock.IsRunning)return;
  var t=Math.Clamp(tintClock.Elapsed.TotalSeconds/TintSeconds,0,1);
  if(t>=1){FinishTint();return;}
  double smooth=t*t*(3-2*t);tint=Mix(fromTint,targetTint,smooth);
 }
 internal void SetTint(Point4D value)
 {
  if(value==targetTint)return;
  UpdateTint();targetTint=value;
  if(Eligible&&TintMotionEnabled){fromTint=tint;tintClock.Restart();}
  else FinishTint();
  Refresh();
 }
 internal void Refresh()
 {
  if(!Eligible){Stop();return;}
  if(!TintMotionEnabled)FinishTint();else UpdateTint();
  bool water=InteriorEnabled;
  if(water){if(!clock.IsRunning)clock.Start();}else clock.Reset();
  bool activeTint=tintClock.IsRunning||tint.W>.0001;
  if(!water&&!activeTint){timer.Stop();Detach();return;}
  try{
   if(effect is null||effect.Airy!=Airy){Detach();effect=new GlassWaterEffect(Airy);if(water)clock.Start();}
   effect.WaterAmount=water?1:0;effect.Phase=water?clock.Elapsed.TotalSeconds/ActivePeriod:0;effect.Tint=tint;
   if(!ReferenceEquals(image.Effect,effect))image.Effect=effect;
   if(water||tintClock.IsRunning){if(!timer.IsEnabled){nextFrameTimestamp=Stopwatch.GetTimestamp();timer.Start();}}
   else timer.Stop(); // frozen tinted appearance, no recurring frame work
  }catch(InvalidOperationException){Stop();}
 }
 void Tick(object? sender,EventArgs e)
 {
  if(!Eligible){Stop();return;}
  double now=Stopwatch.GetTimestamp();
  if(now+Stopwatch.Frequency*.001<nextFrameTimestamp)return;
  nextFrameTimestamp=Math.Max(nextFrameTimestamp+Stopwatch.Frequency/FramesPerSecond,now);
  if(!TintMotionEnabled)FinishTint();else UpdateTint();
  bool water=InteriorEnabled;
  if(water){if(!clock.IsRunning)clock.Start();}else clock.Reset();
  if(effect is null||effect.Airy!=Airy){Refresh();return;}
  if(effect.WaterAmount!=(water?1:0))effect.WaterAmount=water?1:0;effect.Phase=water?clock.Elapsed.TotalSeconds/ActivePeriod:0;if(effect.Tint!=tint)effect.Tint=tint;FrameCount++;
  if(!water&&!tintClock.IsRunning){timer.Stop();if(tint.W<=.0001)Detach();}
 }
 void Detach(){if(ReferenceEquals(image.Effect,effect))image.Effect=null;}
 internal void Stop()
 {
  timer.Stop();clock.Stop();FinishTint();Detach();
 }
 void Loaded(object sender,RoutedEventArgs e)=>Refresh();
 void Unloaded(object sender,RoutedEventArgs e)=>Stop();
 void VisibilityChanged(object sender,DependencyPropertyChangedEventArgs e)=>Refresh();
 void Changed(object? sender,EventArgs e)=>Refresh();
 void MotionPreferencesChanged(object? sender,PropertyChangedEventArgs e)
 {
  if(e.PropertyName is nameof(SystemParameters.ClientAreaAnimation) or nameof(SystemParameters.HighContrast))Refresh();
 }
 void Closed(object? sender,EventArgs e)
 {
  disposed=true;Stop();
  SystemParameters.StaticPropertyChanged-=MotionPreferencesChanged;RenderCapability.TierChanged-=Changed;
  owner.Loaded-=Loaded;owner.IsVisibleChanged-=VisibilityChanged;owner.StateChanged-=Changed;owner.Closed-=Closed;
  image.Loaded-=Loaded;image.Unloaded-=Unloaded;image.IsVisibleChanged-=VisibilityChanged;timer.Tick-=Tick;
 }
}

public partial class MainWindow
{
 GlassWaterMotion? glassWaterMotion;
 BitmapSource? headerPaletteCover;
 string? headerPaletteTheme;
 bool headerPaletteInitialized;
 void InitializeGlassWaterMotion()=>glassWaterMotion=new(this,DairProHeaderLogo,()=>preferences);
 void RefreshGlassWaterMotion()=>glassWaterMotion?.Refresh();

 // Follow the displayed artwork: the actual Inspector artwork is the
 // playing track while playback is active and only changes on track artwork
 // completion. Cache identity and theme; never extract artwork every frame.
 void RefreshGlassLogoPalette()
 {
  if(glassWaterMotion is null)return;
  var cover=CoverImage.Source as BitmapSource;var theme=preferences.Theme;
  if(headerPaletteInitialized&&ReferenceEquals(headerPaletteCover,cover)&&headerPaletteTheme==theme)return;
  headerPaletteInitialized=true;headerPaletteCover=cover;headerPaletteTheme=theme;
  if(cover is null){glassWaterMotion.SetTint(new Point4D());return;}
  // Use the same dominant weighted hue as Deep, Living and Ambient palette.
  // Artwork-driven themes use a stronger match, graphite/frosted a softer accent.
  double strength=(theme is "album" or "deep" or "breath"||Appearance.IsAmbientPalette(theme)||Appearance.IsLivingPalette(theme)) ? .90 : .66;
  try{glassWaterMotion.SetTint(GlassWaterEffect.Palette(DeepTint(cover),strength));}
  catch(ArgumentException){glassWaterMotion.SetTint(new Point4D());}
  catch(InvalidOperationException){glassWaterMotion.SetTint(new Point4D());}
 }
}