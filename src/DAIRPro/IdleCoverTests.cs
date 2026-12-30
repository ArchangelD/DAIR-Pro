using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyIdleCoverAsync(string dir)
 {
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Theme="graphite",InterfaceAnimations=false});
  var player=new AudioPlayer((_,_)=>throw new InvalidOperationException("No audio"),_=>throw new InvalidOperationException("No output"));
  if(new Preferences().Theme!="glass" || Appearance.Themes[0].Id!="glass" || Appearance.Themes[1].Id!="aurora")throw new Exception("Theme defaults/order");
  var legacy=new Preferences{EqualizerEngine="iir",Theme="aurora",CompareGain=.7};legacy.Comparison.EngineComparison=true;legacy.Comparison.Active="A";Library.NormalizeEqEngine(legacy);
  if(legacy.EqualizerEngine!="fir"||legacy.CompareEngines||legacy.Comparison.EngineComparison||legacy.CompareGain!=1||legacy.Theme!="aurora")throw new Exception("Legacy EQ migration");
  legacy.Comparison.B=new EqualizerPreset{Preamp=-3};legacy.Comparison.Apply(legacy,"B");if(legacy.EqualizerEngine!="fir"||legacy.EqualizerPreamp!=-3)throw new Exception("Preset B selection");
  var curve=EqualizerResponse.Curve(new EqualizerPreset(),257);if(curve.Any(x=>Math.Abs(x)>1e-4))throw new Exception("Flat native response");
  var boosted=new EqualizerPreset();boosted.Bands[9]=6;var shaped=EqualizerResponse.Curve(boosted,257);if(shaped.Max()<5.8||shaped.Max()>6.2)throw new Exception("Native response boost");
  var w=new MainWindow(player,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
  try{
   w.Show();await w.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   if(w.EmptyCollectionMark is not EmptyCollectionWave || w.EmptyCollectionMark.IsHitTestVisible)throw new Exception("Wrong empty-collection symbol");
   var mark=new EmptyCollectionWave{Width=34,Height=40};
   mark.Measure(new Size(34,40));mark.Arrange(new Rect(0,0,34,40));mark.UpdateLayout();
   var markImage=new RenderTargetBitmap(68,80,192,192,PixelFormats.Pbgra32);markImage.Render(mark);
   var markPixels=new byte[68*80*4];markImage.CopyPixels(markPixels,68*4,0);
   if(markPixels[3]!=0||markPixels[(67+79*68)*4+3]!=0||markPixels[(34+40*68)*4+3]==0)throw new Exception("Wave transparency or central line missing");
   var markEncoder=new PngBitmapEncoder();markEncoder.Frames.Add(BitmapFrame.Create(markImage));
   using(var markFile=File.Create(Path.Combine(dir,"empty-collection-wave.png")))markEncoder.Save(markFile);
   w.animateInspectorCover=false;
   BitmapSource Capture(string name){
    w.CoverFrame.UpdateLayout();int n=(int)Math.Ceiling(w.CoverFrame.ActualWidth);
    if(n<100||Math.Abs(w.CoverFrame.ActualHeight-w.CoverFrame.ActualWidth)>1)throw new Exception("Cover geometry");
    var bitmap=new RenderTargetBitmap(n,n,96,96,PixelFormats.Pbgra32);bitmap.Render(w.CoverFrame);bitmap.Freeze();
    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var fs=File.Create(Path.Combine(dir,name+".png"));encoder.Save(fs);return bitmap;
   }
   w.SetInspectorArtwork(null);var empty=Capture("idle-cover");
   var original=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{72,103,198,255},4);original.Freeze();
   w.SetInspectorArtwork(original);var real=Capture("synthetic-real-cover");
   if(!ReferenceEquals(w.CoverImage.Source,original))throw new Exception("Actual artwork source changed");
   byte[] Read(BitmapSource b,int x,int y){var px=new byte[4];b.CopyPixels(new Int32Rect(x,y,1,1),px,4,0);return px;}
   int n=real.PixelWidth;
   foreach(var (x,y) in new[]{(10,10),(n/2,n/2),(n-10,n-10)})if(!Read(real,x,y).SequenceEqual(new byte[]{72,103,198,255}))throw new Exception("Placeholder leaked into a real cover");
   w.SetInspectorArtwork(null);var again=Capture("idle-cover-restored");
   var a=new byte[n*n*4];var b=new byte[n*n*4];empty.CopyPixels(a,n*4,0);again.CopyPixels(b,n*4,0);if(!a.SequenceEqual(b))throw new Exception("Placeholder did not restore exactly");
   if(Read(empty,8,8).SequenceEqual(Read(empty,n-8,n-8)))throw new Exception("Missing dark gradient");
   if(w.IdleCoverSurface.Background is not ImageBrush)throw new Exception("Wrong gradient");
   var themeSamples=new HashSet<string>();
   foreach(var theme in Appearance.Themes)
   {
    w.preferences.Theme=theme.Id;w.ApplyTheme();await w.BackdropReady;
    var sample=Capture("placeholder-"+theme.Id);
    themeSamples.Add(string.Join(",",Read(sample,20,20)));
   }
   if(themeSamples.Count<4)throw new Exception("Placeholder palette does not adapt to themes");
   w.preferences.Theme="graphite";w.ApplyTheme();await w.BackdropReady;
   // The smoked material belongs only to the large empty inspector cover.
   w.preferences.Theme="glass";w.ApplyTheme();await w.BackdropReady;
   var glass=Capture("smoked-main-idle");
   if(!ReferenceEquals(w.IdleCoverSurface.Background,IdleArtwork.GlassBase)||!IdleArtwork.GlassBase.IsFrozen)throw new Exception("Glass placeholder must share one immutable material");
   // The empty inspector is genuinely translucent, not an opaque imitation.
   int gn=glass.PixelWidth;var body=Read(glass,gn/4,gn/2);
   if(body[3]<100||body[3]>205)throw new Exception("Glass body must have actual partial alpha");
   int rimAlpha=Enumerable.Range(0,3).Max(y=>(int)Read(glass,gn/2,y)[3]);
   if(rimAlpha>190)throw new Exception("No extra rim over translucent glass");
   double priorRounding=w.preferences.MainCoverRounding;
   w.preferences.MainCoverRounding=.782;w.ApplyCoverRounding();var rounded=Capture("smoked-rounded");
   if(w.CoverFrame.Clip is not RectangleGeometry geometry||Math.Abs(geometry.RadiusX-w.CoverFrame.ActualWidth*.12*.782)>.01||Read(rounded,0,0)[3]!=0)throw new Exception("Glass must follow adjustable rounded clip");
   w.preferences.MainCoverRounding=0;w.ApplyCoverRounding();var square=Capture("smoked-square");
   if(Read(square,2,2)[3]<100)throw new Exception("Square rounding must retain glass material");
   w.preferences.MainCoverRounding=priorRounding;w.ApplyCoverRounding();
   var ordinary=Application.Current.Resources[IdleArtwork.BackgroundKey];
   var gallery=new IdleArtwork{Width=112,Height=112};gallery.Measure(new Size(112,112));gallery.Arrange(new Rect(0,0,112,112));gallery.UpdateLayout();
   if(!ReferenceEquals(gallery.Background,ordinary)||ReferenceEquals(ordinary,IdleArtwork.GlassBase))throw new Exception("Glass gallery tile changed");
   byte[] Bytes(BitmapSource image){var bytes=new byte[image.PixelWidth*image.PixelHeight*4];image.CopyPixels(bytes,image.PixelWidth*4,0);return bytes;}
   if(ordinary is not ImageBrush {ImageSource:BitmapSource ordinaryImage}||IdleArtwork.CreateBase(Color.FromRgb(20,21,22)) is not ImageBrush {ImageSource:BitmapSource expectedImage}||!Bytes(ordinaryImage).SequenceEqual(Bytes(expectedImage)))throw new Exception("Glass gallery backing differs from .245");
   w.SetInspectorArtwork(original);var glassReal=Capture("smoked-main-real");
   if(!ReferenceEquals(w.IdleCoverSurface.Background,ordinary)||!ReferenceEquals(w.CoverImage.Source,original)||!Read(glassReal,glassReal.PixelWidth/2,glassReal.PixelHeight/2).SequenceEqual(new byte[]{72,103,198,255}))throw new Exception("Opaque glass real artwork changed");
   var alpha=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{72,103,198,120},4);alpha.Freeze();
   w.SetInspectorArtwork(alpha);var alphaReal=Capture("smoked-main-alpha");
   if(!ReferenceEquals(w.IdleCoverSurface.Background,ordinary)||!ReferenceEquals(w.CoverImage.Source,alpha))throw new Exception("Transparent real cover lost prior backing");
   w.SetInspectorArtwork(null);var glassRestored=Capture("smoked-main-restored");
   if(!ReferenceEquals(w.IdleCoverSurface.Background,IdleArtwork.GlassBase)||!Bytes(glass).SequenceEqual(Bytes(glassRestored)))throw new Exception("Smoked empty cover did not restore exactly");
   w.preferences.Theme="graphite";w.ApplyTheme();await w.BackdropReady;
   if(!ReferenceEquals(w.IdleCoverSurface.Background,Application.Current.Resources[IdleArtwork.BackgroundKey]))throw new Exception("Other themes must share unchanged backing");
   foreach(int tiny in new[]{24,44,60,112,144,320}){
    var tile=new IdleArtwork{Width=tiny,Height=tiny};tile.Measure(new Size(tiny,tiny));tile.Arrange(new Rect(0,0,tiny,tiny));tile.UpdateLayout();var bmp=new RenderTargetBitmap(tiny,tiny,96,96,PixelFormats.Pbgra32);bmp.Render(tile);
    var top=Read(bmp,1,1);var bottom=Read(bmp,tiny-2,tiny-2);if(top.SequenceEqual(bottom))throw new Exception("Missing miniature gradient");
    var px=new byte[tiny*tiny*4];bmp.CopyPixels(px,tiny*4,0);if(!px.Where((v,i)=>i%4==0).Any(v=>v>90))throw new Exception("Illegible miniature "+tiny);
    var e=new PngBitmapEncoder();e.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(Path.Combine(dir,"thumbnail-"+tiny+".png"));e.Save(fs);
   }
   File.WriteAllText(Path.Combine(dir,"idle-cover-report.txt"),"PASS: glass-only main placeholder, true partial alpha, no rim and adjustable rounding, unchanged gallery and real alpha/opaque backing, exact restoration; theme-adaptive dithered shared idle artwork 24/44/60/112/144/320px, real art untouched, restoration exact, glass/aurora theme order, FIR migration and A/B, native curve.");
  }finally{w.Close();player.Dispose();}
 }
}