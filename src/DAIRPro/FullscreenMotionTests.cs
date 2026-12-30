using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyFullscreenMotionAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  var monitors=new List<NativeRect>();ScrollMonitorCallback collect=(IntPtr m,IntPtr dc,ref NativeRect rect,IntPtr data)=>{monitors.Add(rect);return true;};EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,collect,IntPtr.Zero);
  Check(monitors.Count>0,"Real display geometry enumerated");
  foreach(var (a,b) in new[]{(new NativeRect{Left=-1600,Top=80,Right=-200,Bottom=1000},new NativeRect{Left=-1920,Top=0,Right=0,Bottom=1080}),
    (new NativeRect{Left=80,Top=-1100,Right=1400,Bottom=-100},new NativeRect{Left=0,Top=-1440,Right=2560,Bottom=0})})
  {
   Check(EqualFullscreenRect(InterpolateFullscreenRect(a,b,0),a)&&EqualFullscreenRect(InterpolateFullscreenRect(a,b,1),b),"Negative and upper monitor endpoints exact");
   bool monotone=true;var prev=a;
   for(int i=1;i<=100;i++){var r=InterpolateFullscreenRect(a,b,i/100d);monotone &= Between(r.Left,prev.Left,b.Left)&&Between(r.Top,prev.Top,b.Top)&&Between(r.Right,prev.Right,b.Right)&&Between(r.Bottom,prev.Bottom,b.Bottom);prev=r;}
   Check(monotone,"Interpolation never overshoots or reverses on negative coordinates");
  }
  static bool Between(int value,int a,int b)=>value>=Math.Min(a,b)-1&&value<=Math.Max(a,b)+1;
  static bool Within(NativeRect value,NativeRect a,NativeRect b)=>Between(value.Left,a.Left,b.Left)&&Between(value.Top,a.Top,b.Top)&&Between(value.Right,a.Right,b.Right)&&Between(value.Bottom,a.Bottom,b.Bottom);
  var format=new WaveFormat(48000,16,2);string file=Path.Combine(directory,"silent-motion.wav");using(var writer=new WaveFileWriter(file,format))writer.Write(new byte[format.AverageBytesPerSecond*3],0,format.AverageBytesPerSecond*3);
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Theme="glass",WindowTransparency=.81,InterfaceAnimations=true,EconomicalMotion=false,AnimateControls=true,AutoFindLyrics=false,RestoreQueue=false,Gapless=false,Volume=.2});
  CollectionOutput? output=null;int decoded=0;
  var player=new AudioPlayer((_,_)=>{decoded++;return Task.FromResult(new DecodedTrack(new WaveFileReader(file)));},p=>output=new CollectionOutput(p));
  var w=new MainWindow(player,_=>[new("fixture","Synthetic")]){Left=80,Top=80,Width=1100,Height=760,ShowActivated=false,ShowInTaskbar=false};
  w.timer.Stop();var reports=new List<object>();var samples=new List<(NativeRect rect,long ms)>();bool sampling=false;var clock=new Stopwatch();int glassSamples=0,badGlass=0;
  IntPtr hwnd=IntPtr.Zero;
  NativeRect Rect(){if(!GetWindowRect(hwnd,out var r))throw new Exception("No HWND rectangle");return r;}
  void RenderProbe(object? sender,EventArgs args)
  {
   if(w.fullscreenMotionTarget is null||!sampling)return;
   if(w.MainCompositionHost is {Active:true} host){glassSamples++;if(!host.Visible||!host.ImmediatelyBelow||!GetWindowRect(host.NativeHandle,out var rect)||!EqualFullscreenRect(rect,Rect()))badGlass++;}
  }
  async Task Idle(){await w.FullscreenReady.WaitAsync(TimeSpan.FromSeconds(5));await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();}
  async Task Measure(string label,NativeRect from,NativeRect to,Action action,bool expectMotion)
  {
   samples.Clear();glassSamples=0;badGlass=0;clock.Restart();sampling=true;action();
   if(expectMotion)Check(w.fullscreenMotionTarget.HasValue&&!w.FullscreenReady.IsCompleted,"Motion is asynchronous at "+label);
   else if(EqualFullscreenRect(from,to))Check(w.fullscreenMotionTarget is null&&w.FullscreenReady.IsCompleted,"Zero-length geometry remains immediate "+label);
   await Idle();clock.Stop();sampling=false;
   var distinct=samples.Select(x=>x.rect).Distinct().ToArray();
   Check(EqualFullscreenRect(Rect(),to),"Exact endpoint "+label);
   Check(distinct.All(r=>Within(r,from,to)),"No geometry outside source/destination bounds "+label);
   var prev=from;bool monotone=true;foreach(var n in distinct){monotone &= Within(n,prev,to);prev=n;}
   Check(monotone,"Real HWND changes monotonically "+label);
   if(expectMotion)
   {
    int intermediates=distinct.Count(r=>!EqualFullscreenRect(r,from)&&!EqualFullscreenRect(r,to));
    Check(intermediates>=4,"At least four genuine intermediate rectangles "+label);
    Check(clock.ElapsedMilliseconds>=130&&clock.ElapsedMilliseconds<800,"Motion completes within bounded time "+label);
    Check(glassSamples>0&&badGlass==0,"Live composition host aligned on observed render ticks "+label);
   }
   Check(!w.fullscreenDwmHeld&&w.fullscreenMotionTarget is null&&w.Opacity==1&&!Application.Current.Windows.OfType<FullscreenMotionWindow>().Any()&&!Application.Current.Windows.OfType<FullscreenCoverMotionWindow>().Any(),"No snapshot, opacity change or DWM hold leak "+label);
   reports.Add(new{label,expectedMotion=expectMotion,elapsedMs=clock.ElapsedMilliseconds,distinct=distinct.Length,intermediate=distinct.Count(r=>!EqualFullscreenRect(r,from)&&!EqualFullscreenRect(r,to)),glassSamples,badGlass,samples=samples.Select(x=>new{x.ms,x.rect.Left,x.rect.Top,x.rect.Right,x.rect.Bottom}).ToArray()});
  }
  try
  {
   w.Show();await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);hwnd=new WindowInteropHelper(w).Handle;
   HwndSource.FromHwnd(hwnd)!.AddHook((IntPtr h,int message,IntPtr a,IntPtr b,ref bool handled)=>{if(sampling&&message==0x0047&&GetWindowRect(h,out var n))samples.Add((n,clock.ElapsedMilliseconds));return IntPtr.Zero;});
   CompositionTarget.Rendering+=RenderProbe;
   w.tracks.Add(Library.ReadTrack(file));w.UpdateCounts();await w.StartTrackAsync(w.tracks[0],true);await Idle();
   Check(w.CanAnimateFullscreen(),"Current system supports requested motion (not reduced motion or software-only)");
   Check(w.MainCompositionHost is {Visible:true,ImmediatelyBelow:true},"Actual live glass host available");
   int starts=output!.Starts,stops=output.Stops;var queue=w.queue.ToArray();double position=player.Position;
   foreach(var monitor in monitors)
   {
    SetFullscreenPosition(hwnd,IntPtr.Zero,monitor.Left+72,monitor.Top+72,Math.Min(1440,monitor.Right-monitor.Left-144),Math.Min(960,monitor.Bottom-monitor.Top-144),0x0014);await Idle();
    var start=Rect();var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};Check(GetMonitorInfo(MonitorFromWindow(hwnd,2),ref info),"Read monitor work area");
    string at=$"{monitor.Left},{monitor.Top} DPI {VisualTreeHelper.GetDpi(w).PixelsPerInchX}";
    await Measure("button enter "+at,start,monitor,()=>w.FullscreenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)),true);
    Check(w.fullscreen&&w.WindowState==WindowState.Normal,"Borderless full screen after animation");
    await Measure("Escape exit "+at,monitor,start,()=>w.HandleFullscreenKey(Key.Escape),true);
    Check(!w.fullscreen&&w.WindowState==WindowState.Normal,"Restored normal state");
    w.Maximize_Click(w,new());await Idle();var work=Rect();
    bool maxMotion=!EqualFullscreenRect(work,monitor)&&Math.Abs(monitor.Bottom-work.Bottom)+Math.Abs(monitor.Right-work.Right)+Math.Abs(monitor.Left-work.Left)+Math.Abs(monitor.Top-work.Top)>5;
    await Measure("maximized enter "+at,work,monitor,()=>w.ToggleFullscreen(),maxMotion);
    await Measure("maximized exit "+at,monitor,work,()=>w.ToggleFullscreen(),maxMotion);
    Check(w.WindowState==WindowState.Maximized&&!w.fullscreen,"Maximized placement retained after motion");
    w.Maximize_Click(w,new());await Idle();Check(EqualFullscreenRect(Rect(),start),"Ordinary restore rectangle retained on "+at);
   }
   var original=Rect();var lastMonitor=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};Check(GetMonitorInfo(MonitorFromWindow(hwnd,2),ref lastMonitor),"Monitor for interruption tests");
   w.ToggleFullscreen();w.ToggleFullscreen();await Idle();Check(!w.fullscreen&&EqualFullscreenRect(Rect(),original)&&!w.fullscreenDwmHeld,"Opposite request before first frame restores immediately");
   w.ToggleFullscreen();await Task.Delay(75);var mid=Rect();
   Check(!EqualFullscreenRect(mid,original)&&!EqualFullscreenRect(mid,lastMonitor.Monitor),"Rapid reverse begins from a real partial rectangle");
   w.ToggleFullscreen();await Idle();Check(!w.fullscreen&&EqualFullscreenRect(Rect(),original)&&!w.fullscreenDwmHeld,"Rapid reverse returns without stale surface");
   w.ToggleFullscreen();await Task.Delay(55);w.ToggleFullscreen();await Task.Delay(55);w.ToggleFullscreen();await Idle();Check(w.fullscreen&&EqualFullscreenRect(Rect(),lastMonitor.Monitor),"Repeated requests finish at last desired endpoint");
   w.ToggleFullscreen();await Task.Delay(50);w.Minimize_Click(w,new());await Idle();Check(w.WindowState==WindowState.Minimized&&!w.fullscreenDwmHeld,"Minimize during exit stops timer");
   w.WindowState=WindowState.Normal;await Idle();Check(!w.fullscreen&&EqualFullscreenRect(Rect(),original),"Restoring minimized exit yields ordinary bounds");
   w.ToggleFullscreen();await Task.Delay(50);w.Minimize_Click(w,new());await Idle();Check(w.WindowState==WindowState.Minimized&&!w.fullscreenDwmHeld,"Minimize during enter cancels intermediate movement");
   w.WindowState=WindowState.Normal;await Idle();Check(w.fullscreen&&EqualFullscreenRect(Rect(),lastMonitor.Monitor)&&w.FullscreenButton.ToolTip.ToString()!.Contains("Esc"),"Restore minimized enter refits full monitor and refreshes the exit control");
   w.ToggleFullscreen();await Idle();w.ToggleFullscreen();await Task.Delay(50);w.EnterMiniPlayer();await Idle();
   Check(w.miniPlayer is {IsVisible:true}&&!w.fullscreen&&!w.fullscreenDwmHeld,"Mini request during motion ends fullscreen first");
   w.ReturnFromMini();await Idle();Check(EqualFullscreenRect(Rect(),original),"Returning from mini retains prior bounds");
   w.preferences.InterfaceAnimations=false;await Measure("reduced motion enter",original,lastMonitor.Monitor,()=>w.ToggleFullscreen(),false);
   await Measure("reduced motion exit",lastMonitor.Monitor,original,()=>w.ToggleFullscreen(),false);
   w.preferences.InterfaceAnimations=true;w.preferences.EconomicalMotion=true;
   await Measure("economy motion enter",original,lastMonitor.Monitor,()=>w.ToggleFullscreen(),false);
   await Measure("economy motion exit",lastMonitor.Monitor,original,()=>w.ToggleFullscreen(),false);
   w.preferences.EconomicalMotion=false;
   Check(decoded==1&&output.Starts==starts&&output.Stops==stops&&player.IsPlaying&&player.Position==position&&queue.SequenceEqual(w.queue),"Native geometry did not interrupt, replace or seek synthetic audio");
   File.WriteAllText(Path.Combine(directory,"fullscreen-motion.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,reports,soundPlayed=false,noDesktopCapture=true,scope="Real physical WindowPos samples and live composition-host geometry on enumerated monitors, no desktop image or GPU Present FPS."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{CompositionTarget.Rendering-=RenderProbe;w.ExitFullscreenImmediately();w.Close();}
 }
}