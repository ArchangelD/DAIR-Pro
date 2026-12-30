using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyThemeNativeTransition246Async(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();var measurements=new List<object>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Theme="graphite",Gapless=false,WindowTransparency=.8123752495,InterfaceAnimations=true,RestoreQueue=false,AutoFindLyrics=false});
  var player=new AudioPlayer((_,_)=>throw new Exception("Theme fixture must not open audio"),source=>new CollectionOutput(source));
  // The only pixels captured come from this synthetic topmost window and our
  // test player. No capture of the user's documents, wallpaper or other apps.
  var fixture=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,Left=24,Top=24,Width=1250,Height=820,Topmost=true,ShowActivated=false,ShowInTaskbar=false,Background=Brushes.DarkOrange};
  var stripe=new Grid();stripe.ColumnDefinitions.Add(new ColumnDefinition());stripe.ColumnDefinitions.Add(new ColumnDefinition());stripe.Children.Add(new Border{Background=new SolidColorBrush(Color.FromRgb(212,103,43))});var right=new Border{Background=new SolidColorBrush(Color.FromRgb(41,143,180))};Grid.SetColumn(right,1);stripe.Children.Add(right);fixture.Content=stripe;
  var w=new MainWindow(player,_=>[new("fixture","Fixture")]){WindowStartupLocation=WindowStartupLocation.Manual,Left=65,Top=65,Width=1050,Height=700,Topmost=true,Opacity=1,ShowInTaskbar=false,ShowActivated=false,forceThemeAnimationForTests=true,forceThemeScreenCaptureForTests=true};w.timer.Stop();
  async Task Idle(int delay=0){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Render);w.UpdateLayout();if(delay>0)await Task.Delay(delay);ThemeScreenCapture.FlushComposition();}
  async Task Until(Func<bool> condition,string label,int ms=2500){var watch=Stopwatch.StartNew();while(!condition()&&watch.ElapsedMilliseconds<ms)await Task.Delay(4);Check(condition(),label);}
  BitmapSource Capture(string tag)
  {
   var dpi=VisualTreeHelper.GetDpi(w.RootSurface);var width=(int)Math.Ceiling(w.RootSurface.ActualWidth*dpi.DpiScaleX);var height=(int)Math.Ceiling(w.RootSurface.ActualHeight*dpi.DpiScaleY);
   var frame=ThemeScreenCapture.Capture(w,w.RootSurface,width,height,dpi,true)??throw new Exception("Native synthetic capture failed: "+tag);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(frame));using var fs=File.Create(Path.Combine(directory,tag+".png"));png.Save(fs);return frame;
  }
  byte[] Pixels(BitmapSource frame){var b=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);var raw=new byte[b.PixelWidth*b.PixelHeight*4];b.CopyPixels(raw,b.PixelWidth*4,0);return raw;}
  double Error(BitmapSource a,BitmapSource b,EllipseGeometry? circle=null)
  {
   if(a.PixelWidth!=b.PixelWidth||a.PixelHeight!=b.PixelHeight)throw new Exception("Frame bounds changed");
   var x=Pixels(a);var y=Pixels(b);double sum=0;int count=0;double dpi=a.DpiX/96;
   for(int row=40;row<a.PixelHeight-40;row+=11)for(int col=40;col<a.PixelWidth-40;col+=11)
   {
    if(circle!=null&&(new Point(col/dpi,row/dpi)-circle.Center).Length<circle.RadiusX+16)continue;
    int index=(row*a.PixelWidth+col)*4;for(int c=0;c<3;c++){sum+=Math.Abs(x[index+c]-y[index+c]);count++;}
   }
   if(count<10)throw new Exception("Insufficient unrevealed pixels");return sum/count;
  }
  async Task Select(string id,bool picker)
  {
   if(picker)
   {
    w.ShowThemePicker(w.ThemeButton);await Idle(25);var tile=Children<Button>(w.themePicker!.Child).Single(b=>Equals(b.Tag,id));tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    await Until(()=>w.preferences.Theme==id,"real theme picker selected "+id);
   }
   else
   {
    int index=Array.FindIndex(Appearance.Themes,t=>t.Id==w.preferences.Theme);Check(Appearance.Themes[(index+1)%Appearance.Themes.Length].Id==id,"next theme is "+id);w.ThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(w.preferences.Theme==id,"real left button selected "+id);
   }
  }
  async Task Transition(string old,string next,bool transparent,bool picker=true)
  {
   Check(w.preferences.Theme==old,"source "+old);
   var prefix=(transparent?"translucent-":"opaque-")+old+"-to-"+next;await Idle(130);
   var origin=w.RootSurface.PointToScreen(new Point());var bounds=w.RootSurface.RenderSize;var prior=Capture(prefix+"-00-before");
   bool native=w.windowNativeBackdrop;Check(!transparent||native,"native material exists for "+old);
   bool composedSource=native||w.RootSurface.Background is null||w.RootSurface.Background.Opacity<.999||w.RootSurface.Background is SolidColorBrush solid&&solid.Color.A<255;
   await Select(next,picker);
   var overlay=w.themeTransition;Check(overlay?.Child is Image{Source:BitmapSource},"old frame overlay captured for "+prefix);
   var snapshot=(BitmapSource)((Image)overlay!.Child).Source;
   Check(!composedSource||snapshot.Format==PixelFormats.Bgra32,"transparent source uses composed screen snapshot, not alpha WPF RTB: "+prefix);
   Check(!overlay.IsHitTestVisible&&overlay.Background is null,"overlay adds no fake dark background or input block");
   // A screen capture before the click and the frozen image must have the
   // same content; allow tiny differences from the legitimate theme-button
   // and animated old background. The overlay's displayed stage is exact.
   double oldError=Error(prior,snapshot);
   if(old is "graphite" or "glass" or "deep")Check(oldError<10,"pre-click old-frame colors preserved "+prefix);
   await Idle(8);var prep=Capture(prefix+"-01-prepared");double prepError=Error(snapshot,prep);
   Check(prepError<3.0,"complete frozen frame matches actual display before reveal "+prefix+" error="+prepError);
   await Until(()=>overlay.Clip is CombinedGeometry,"circular geometry begins "+prefix);
   var circle=(EllipseGeometry)((CombinedGeometry)overlay.Clip).Geometry2;
   await Idle(25);var early=Capture(prefix+"-02-early");double earlyError=Error(snapshot,early,circle);
   Check(earlyError<3.0,"unrevealed exterior still old composed frame "+prefix+" error="+earlyError);
   double first=circle.RadiusX;await Task.Delay(165);var middle=Capture(prefix+"-03-middle");double middleError=Error(snapshot,middle,circle);
   Check(circle.RadiusX>first&&middleError<3.0,"circle expands while unrevealed exterior remains unchanged "+prefix+" error="+middleError);
   await Until(()=>w.themeTransition is null&&w.themeFreeze is null&&!w.themeTransitionPendingApply,"latest transition completes and removes guard "+prefix);
   await Idle(80);var after=Capture(prefix+"-04-after");var changed=Error(prior,after);
   Check(w.preferences.Theme==next&&w.RootSurface.RenderSize==bounds&&w.RootSurface.PointToScreen(new Point())==origin,"theme changes without geometry jump "+prefix);
   measurements.Add(new{prefix,sourceWasNative=native,composedSource,oldError,prepError,earlyError,middleError,changed,frameWidth=prior.PixelWidth,frameHeight=prior.PixelHeight,dpi=prior.DpiX});
  }
  try{
   fixture.Show();await Idle(100);w.Show();await Idle(300);Check(w.IsVisible&&w.Topmost&&fixture.IsVisible,"synthetic topmost fixture and actual WPF window active");bool graphiteNative=w.windowNativeBackdrop;if(graphiteNative)Check(w.MainCompositionHost?.Visible==true,"initial graphite compositor active");
   var pixels=new byte[128*128*4];for(int y=0;y<128;y++)for(int x=0;x<128;x++){int i=(y*128+x)*4;pixels[i]=(byte)(50+y);pixels[i+1]=(byte)(30+x);pixels[i+2]=(byte)(220-x);pixels[i+3]=255;}
   var art=BitmapSource.Create(128,128,96,96,PixelFormats.Bgra32,null,pixels,128*4);art.Freeze();w.CoverImage.Source=art;w.backdrop=new AlbumBackdrop(art);w.RefreshBackdrop();await w.BackdropReady;await Idle(120);
   // Actual screen pixels must include the player rather than just the
   // synthetic underlying stripe. Compare a native blank fixture color.
   var initial=Capture("native-proof");var raw=Pixels(initial);var stripeColor=Color.FromRgb(212,103,43);int center=((initial.PixelHeight/2)*initial.PixelWidth+initial.PixelWidth/4)*4;
   Check(Math.Abs(raw[center+2]-stripeColor.R)+Math.Abs(raw[center+1]-stripeColor.G)+Math.Abs(raw[center]-stripeColor.B)>35,"captured screen is composed through the player, not plain desktop stripe");
   await Transition("graphite","deep",graphiteNative);Check(w.windowNativeBackdrop&&w.MainCompositionHost?.Visible==true,"deep retains a real native backdrop at saved transparency");await Transition("deep","glass",true);await Transition("glass","graphite",true);Check(w.windowNativeBackdrop==graphiteNative,"graphite returns to its effective native/opaque policy");
   w.preferences.WindowTransparency=0;w.ApplyTheme();await w.BackdropReady;await Idle(150);Check(!w.windowNativeBackdrop,"zero global transparency makes graphite opaque");
   await Transition("graphite","album",false);await Transition("album","glass",false);await Transition("glass","graphite",false);
   w.preferences.WindowTransparency=.8123752495;w.ApplyTheme();await w.BackdropReady;await Idle(180);
   w.ChangeTheme("deep");await Task.Delay(12);w.ChangeTheme("aurora");await Task.Delay(12);w.ChangeTheme("graphite");
   await Until(()=>w.themeTransition is null&&w.themeFreeze is null&&!w.themeTransitionPendingApply,"rapid native transitions cancel prior overlay and guard");Check(w.preferences.Theme=="graphite","last rapid theme wins");
   w.ChangeTheme("deep");w.Width=1000;w.UpdateLayout();await Idle(50);
   Check(w.themeTransition is null&&w.themeFreeze is null&&!w.themeTransitionPendingApply&&w.preferences.Theme=="deep","resize cancels preparation and applies latest requested theme");
   // The production screen capture is intentionally declined when the owner
   // is inactive. It must apply immediately instead of presenting a dark RTB.
   w.Opacity=.5;await Idle(40);w.ChangeTheme("aurora");await Idle();Check(w.themeTransition is null&&w.themeFreeze is null&&w.preferences.Theme=="aurora","composited capture intentionally denied for partly transparent HWND, applies instantly without fake dark fallback");w.Opacity=1;await Idle(50);
   Check(!player.HasOutput&&!player.HasTrack,"theme tests did not open audio or hardware device");
  }
  finally{w.Close();w.DisposePlayer();fixture.Close();}
  File.WriteAllText(Path.Combine(directory,"theme-native-transition.json"),JsonSerializer.Serialize(new{passed=true,checks,measurements,scope="Real WPF picker route and native DWM screen captures of a synthetic topmost colored fixture only; no user desktop or music; close, cancellation and physical pixel comparison."},new JsonSerializerOptions{WriteIndented=true}));
 }
}