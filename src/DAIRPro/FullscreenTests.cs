using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyFullscreenAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  foreach(var (monitor,work) in new[]{(new NativeRect{Right=2560,Bottom=1440},new NativeRect{Right=2560,Bottom=1380}),(new NativeRect{Left=-1920,Right=0,Bottom=1080},new NativeRect{Left=-1872,Right=0,Bottom=1080}),(new NativeRect{Top=-1440,Right=2560,Bottom=0},new NativeRect{Top=-1400,Right=2560,Bottom=0})})
  {
   var normal=new MinMaxInfo();ApplyMonitorBounds(ref normal,monitor,work,false);var full=new MinMaxInfo();ApplyMonitorBounds(ref full,monitor,work,true);
   Check(normal.MaxSize.X==work.Right-work.Left && normal.MaxSize.Y==work.Bottom-work.Top && normal.MaxPosition.X==work.Left-monitor.Left && normal.MaxPosition.Y==work.Top-monitor.Top,"ordinary maximization respects monitor taskbar bounds");
   Check(full.MaxPosition.X==0 && full.MaxPosition.Y==0 && full.MaxSize.X==monitor.Right-monitor.Left && full.MaxSize.Y==monitor.Bottom-monitor.Top,"fullscreen includes taskbar area for primary, negative or upper monitor coordinates");
  }
  var workArea=new NativeRect{Left=-1920,Top=0,Right=0,Bottom=1040};
  var offscreen=new NativeRect{Left=-650,Top=100,Right=350,Bottom=800};var fitted=FitRestoredWindow(offscreen,workArea);
  Check(fitted.Left==-1000 && fitted.Right==0 && fitted.Top==100 && fitted.Bottom==800,"restored window moves fully onto negative-coordinate monitor without resizing");
  var already=new NativeRect{Left=-1800,Top=60,Right=-1000,Bottom=700};var unchanged=FitRestoredWindow(already,workArea);
  Check(unchanged.Left==already.Left && unchanged.Right==already.Right && unchanged.Top==already.Top && unchanged.Bottom==already.Bottom,"fully visible restored window keeps its original position and size");
  var format=new WaveFormat(48000,16,2);string path=Path.Combine(directory,"full.wav");using(var file=new WaveFileWriter(path,format))file.Write(new byte[format.AverageBytesPerSecond*5],0,format.AverageBytesPerSecond*5);
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Gapless=false,Volume=.2});CollectionOutput? output=null;int decodes=0;
  var player=new AudioPlayer((_,_)=>{decodes++;return Task.FromResult(new DecodedTrack(new WaveFileReader(path)));},source=>output=new CollectionOutput(source));
  var window=new MainWindow(player,_=>[new("fixture","Fixture")]){Left=100,Top=100,Width=1140,Height=790,Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  async Task Idle(){await window.FullscreenReady;await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  NativeRect Rect(){if(!GetWindowRect(new WindowInteropHelper(window).Handle,out var rect))throw new Exception("No native window rectangle");return rect;}
  bool Same(NativeRect a,NativeRect b)=>Math.Abs(a.Left-b.Left)<=1 && Math.Abs(a.Top-b.Top)<=1 && Math.Abs(a.Right-b.Right)<=1 && Math.Abs(a.Bottom-b.Bottom)<=1;
  // ApplicationIdle does not wait for the OS maximize/restore animation.
  var settleTimes=new List<long>();
  async Task AwaitNormal(NativeRect expected){var sw=System.Diagnostics.Stopwatch.StartNew();while(!Same(Rect(),expected) && sw.ElapsedMilliseconds<2000)await Task.Delay(20);settleTimes.Add(sw.ElapsedMilliseconds);}
  void Preview(string name){var image=new RenderTargetBitmap((int)Math.Ceiling(window.RootSurface.ActualWidth),(int)Math.Ceiling(window.RootSurface.ActualHeight),96,96,PixelFormats.Pbgra32);image.Render(window.RootSurface);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using var file=File.Create(Path.Combine(directory,name));png.Save(file);}
  try
  {
   window.Show();await Idle();window.tracks.Add(Library.ReadTrack(path));window.UpdateCounts();await window.StartTrackAsync(window.tracks[0],true);await window.NextTrackReady;await Idle();
   var before=Rect();var chrome=WindowChrome.GetWindowChrome(window);var resize=window.ResizeMode;var border=chrome.ResizeBorderThickness;double caption=chrome.CaptionHeight;var queue=window.queue.ToArray();int starts=output!.Starts,stops=output.Stops;double position=player.Position;
   var hwnd=new WindowInteropHelper(window).Handle;var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};Check(GetMonitorInfo(MonitorFromWindow(hwnd,2),ref info),"native current monitor can be read");
   var buttons=((Panel)window.FullscreenButton.Parent).Children.OfType<Button>().ToArray();Check(Array.IndexOf(buttons,window.FullscreenButton)<Array.IndexOf(buttons,window.ThemeButton),"fullscreen control appears before the appearance button");
   window.FullscreenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   await Idle();var full=Rect();
   Check(window.fullscreen && window.WindowState==WindowState.Normal && Same(full,info.Monitor),$"native borderless fullscreen exactly covers complete monitor: {full.Left},{full.Top},{full.Right},{full.Bottom}");
   var bottom=window.RootSurface.PointToScreen(new Point(window.RootSurface.ActualWidth,window.RootSurface.ActualHeight));Check(Math.Abs(bottom.Y-info.Monitor.Bottom)<=1 && Math.Abs(bottom.X-info.Monitor.Right)<=1,"fullscreen client content extends into the former taskbar strip");
   Check(window.RootSurface.BorderThickness.Left==0 && window.RootSurface.CornerRadius.TopLeft==0 && window.MainContents.Clip is null && window.ResizeMode==ResizeMode.NoResize && chrome.CaptionHeight==0,"fullscreen has no rim, rounded clipping or resize/drag margin");
   Check(!window.fullscreenDwmHeld && window.Opacity==0 && !Application.Current.Windows.OfType<FullscreenMotionWindow>().Any() && !Application.Current.Windows.OfType<FullscreenCoverMotionWindow>().Any(),"direct fullscreen leaves no snapshot, cover overlay or disabled DWM motion");
   Check(ShellFullscreen.Mark(hwnd,true),"Explorer accepts explicit fullscreen registration for the player HWND");
   int positionChanges=0;HwndSource.FromHwnd(hwnd)!.AddHook((IntPtr h,int message,IntPtr w,IntPtr l,ref bool consumed)=>{if(message==0x0047)positionChanges++;return IntPtr.Zero;});int beforeActivation=positionChanges;
   window.FullscreenActivation(true);await Idle();Check(!window.Topmost && Same(Rect(),info.Monitor),"activation refits the current monitor without permanent topmost state");window.FullscreenActivation(false);Check(!window.Topmost,"switching to another application leaves ordinary stacking available");
   Check(positionChanges==beforeActivation,"reactivating an already fitted fullscreen does not trigger another native resize or frame redraw");
   bool handled=false;window.WindowBoundsHook(hwnd,0x007E,IntPtr.Zero,IntPtr.Zero,ref handled);await Idle();Check(!handled && Same(Rect(),info.Monitor),"display changes refit fullscreen without consuming the Windows message");
   window.WindowState=WindowState.Maximized;await Idle();Check(window.fullscreen && window.WindowState==WindowState.Normal && Same(Rect(),info.Monitor),"external maximize or restore cannot shrink an active fullscreen into the work area");
   Check(window.FullscreenButton.ToolTip.ToString()!.Contains("Esc"),"fullscreen button switches to an exit hint");Preview("fullscreen.png");
   window.FullscreenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

   await Idle();Check(!window.fullscreen && window.WindowState==WindowState.Normal && Same(Rect(),before),"second click restores the exact previous normal rectangle");
   Check(window.ResizeMode==resize && chrome.ResizeBorderThickness==border && chrome.CaptionHeight==caption && !window.Topmost && window.RootSurface.Padding.Left==1,"exit restores window resizing, frame, caption and original stacking");
   window.Maximize_Click(window,new());await Idle();var maximized=Rect();
   var wholeTransitions=new List<NativeRect>();
   bool recordGeometry=true;
   HwndSource.FromHwnd(hwnd)!.AddHook((IntPtr h,int message,IntPtr w,IntPtr l,ref bool consumed)=>{
    if(recordGeometry && message==0x0047 && GetWindowRect(h,out var currentBounds))wholeTransitions.Add(currentBounds);
    return IntPtr.Zero;
   });
   window.ToggleFullscreen();await Idle();Check(Same(Rect(),info.Monitor),"entering from ordinary maximized mode also covers the taskbar");
   recordGeometry=false;
   File.WriteAllText(Path.Combine(directory,"geometry-enter.json"),JsonSerializer.Serialize(wholeTransitions.Select(r=>new{r.Left,r.Top,r.Right,r.Bottom})));
   Check(wholeTransitions.All(r=>Same(r,maximized)||Same(r,info.Monitor)),"maximize-to-fullscreen never exposes an intermediate restored rectangle");
   wholeTransitions.Clear();recordGeometry=true;
   Check(window.HandleFullscreenKey(Key.Escape),"Escape handles exit from fullscreen");await Idle();Check(!window.fullscreen && window.WindowState==WindowState.Maximized && Same(Rect(),maximized),"Escape restores previous maximized work-area bounds");
   recordGeometry=false;
   File.WriteAllText(Path.Combine(directory,"geometry-exit.json"),JsonSerializer.Serialize(wholeTransitions.Select(r=>new{r.Left,r.Top,r.Right,r.Bottom})));
   Check(wholeTransitions.All(r=>Same(r,maximized)||Same(r,info.Monitor)),"fullscreen-to-maximize never exposes an intermediate restored rectangle");
   window.ToggleFullscreen();await Idle();window.Maximize_Click(window,new());await Idle();Check(!window.fullscreen && window.WindowState==WindowState.Maximized,"standard maximize button exits fullscreen without leaving a sticky mode");
   window.ToggleFullscreen();await Idle();window.Minimize_Click(window,new());await Idle();Check(window.fullscreen && window.WindowState==WindowState.Minimized,"minimize remains available while fullscreen");window.WindowState=WindowState.Normal;await Idle();Check(Same(Rect(),info.Monitor),"restoring minimized fullscreen returns to complete monitor bounds");
   window.EnterMiniPlayer();await Idle();Check(!window.fullscreen && window.miniPlayer is not null && !window.Topmost,"entering the widget releases fullscreen and its temporary stacking");window.ShowActivated=true;window.ReturnFromMini();await Idle();Check(window.WindowState==WindowState.Maximized && Same(Rect(),maximized),"returning from the widget keeps previous ordinary maximized state");
   Check(player.IsPlaying && decodes==1 && output.Starts==starts && output.Stops==stops && player.Position==position && window.queue.SequenceEqual(queue),"all fullscreen, restore and widget transitions preserve audio stream, position and queue");
   window.Maximize_Click(window,new());await Idle();await AwaitNormal(before);var restored=Rect();Check(Same(restored,before),$"normal restore bounds survive repeated fullscreen and widget transitions: {restored.Left},{restored.Top},{restored.Right},{restored.Bottom}; original {before.Left},{before.Top},{before.Right},{before.Bottom}");Preview("fullscreen-restored.png");
   window.ToggleFullscreen();window.ToggleFullscreen();window.ToggleFullscreen();window.HandleFullscreenKey(Key.Escape);await Task.Delay(350);await Idle();
   Check(!window.fullscreen && Same(Rect(),before) && window.Opacity==0 && !window.fullscreenDwmHeld,"rapid repeated toggles finish at requested bounds without a stale surface, hidden owner or disabled DWM animation");
   window.EnterFullscreen();window.Minimize_Click(window,new());await Idle();Check(window.Opacity==0 && WindowState.Minimized==window.WindowState,"minimizing during preparation cancels motion without restoring or showing the minimized owner");window.WindowState=WindowState.Normal;await Idle();
   window.EnterFullscreen();window.EnterMiniPlayer();await Idle();Check(!window.fullscreen && window.miniPlayer is not null,"requesting the widget during motion cancels it before showing the widget");window.ReturnFromMini();await Idle();
   Check(!Application.Current.Windows.OfType<FullscreenMotionWindow>().Any() && !Application.Current.Windows.OfType<FullscreenCoverMotionWindow>().Any(),"completed or cancelled transitions leave no animation windows behind");
   var screens=new List<NativeRect>();ScrollMonitorCallback collect=(IntPtr m,IntPtr dc,ref NativeRect rect,IntPtr data)=>{screens.Add(rect);return true;};EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,collect,IntPtr.Zero);
   var perMonitor=new List<object>();
   foreach(var screen in screens)
   {
    SetFullscreenPosition(hwnd,IntPtr.Zero,screen.Left+24,screen.Top+24,Math.Min(1440,screen.Right-screen.Left-48),Math.Min(960,screen.Bottom-screen.Top-48),0x0014);await Idle();
    var start=Rect();double dpi=VisualTreeHelper.GetDpi(window).PixelsPerInchX;
    window.Maximize_Click(window,new());await Idle();var work=Rect();
    window.EnterFullscreenCore();await Idle();Check(Same(Rect(),screen),"full monitor bounds at "+dpi+" DPI on "+screen.Left+","+screen.Top);
    window.EnterMiniPlayer();await Idle();Check(window.miniPlayer is {IsVisible:true} && !window.IsVisible,"mini-player owns visible presentation at "+dpi+" DPI");
    window.ReturnFromMini();await Idle();Check(window.IsVisible && window.WindowState==WindowState.Maximized && Same(Rect(),work),"restore maximized on the original screen at "+dpi+" DPI");
    window.Maximize_Click(window,new());await Idle();await AwaitNormal(start);var end=Rect();Check(Same(end,start),"original window rectangle after mini on "+screen.Left+","+screen.Top+" at "+dpi+" DPI");
    perMonitor.Add(new{dpi,monitor=new{screen.Left,screen.Top,screen.Right,screen.Bottom},normal=new{start.Left,start.Top,start.Right,start.Bottom},restored=new{end.Left,end.Top,end.Right,end.Bottom}});
   }
   File.WriteAllText(Path.Combine(directory,"fullscreen.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,perMonitor,restoreSettledMs=settleTimes,soundPlayed=false,monitor=new{info.Monitor.Left,info.Monitor.Top,info.Monitor.Right,info.Monitor.Bottom},workArea=new{info.Work.Left,info.Work.Top,info.Work.Right,info.Work.Bottom},scope="Native borderless full-monitor/work-area geometry, Explorer fullscreen COM registration, display/restore transitions, synthetic negative/upper monitors, Escape, resize/chrome restoration, minimize and widget round trips with unchanged in-memory audio. Transparent fixture: actual visible taskbar occlusion requires separate desktop verification. No global taskbar state is changed."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{window.ExitFullscreenImmediately();window.Close();}
 }
}
