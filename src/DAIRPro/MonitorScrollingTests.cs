using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 delegate bool ScrollMonitorCallback(IntPtr monitor,IntPtr dc,ref NativeRect rectangle,IntPtr data);
 [DllImport("user32.dll")]static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,ScrollMonitorCallback callback,IntPtr data);
 internal static async Task VerifyMonitorScrollingAsync(string directory)
 {
  var rectangles=new List<NativeRect>();ScrollMonitorCallback collect=(IntPtr m,IntPtr dc,ref NativeRect r,IntPtr data)=>{rectangles.Add(r);return true;};EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,collect,IntPtr.Zero);
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Gapless=false,Volume=0});
  var player=new AudioPlayer((_,_)=>throw new InvalidOperationException("Monitor scroll probe never opens audio"),source=>new CollectionOutput(source));
  var window=new MainWindow(player,_=>[new("fixture","Fixture")]){ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();var results=new List<object>();
  try
  {
   window.Show();window.tracks.AddRange(Enumerable.Range(0,20000).Select(i=>new Track{Path=Path.Combine(directory,"not-opened.wav"),Title="Scroll probe "+i,Artist="Rendering cadence",Album="Album "+i,DurationSeconds=180}));window.UpdateCounts();window.SetAlbumView(false,false);
   foreach(var rect in rectangles)
   {
    var handle=new WindowInteropHelper(window).Handle;SetFullscreenPosition(handle,IntPtr.Zero,rect.Left+60,rect.Top+60,Math.Min(1440,rect.Right-rect.Left-120),Math.Min(1050,rect.Bottom-rect.Top-120),0x0014);
    await Task.Delay(350);await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();GetWindowRect(handle,out var actual);
    if(actual.Left<rect.Left || actual.Right>rect.Right || actual.Top<rect.Top || actual.Bottom>rect.Bottom)throw new Exception("Probe did not fit its selected monitor");
    var controller=SmoothScrolling.For(window.TrackGrid)!;controller.Scroller!.ScrollToTop();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
    var frames=new List<double>();TimeSpan last=TimeSpan.MinValue;var clock=Stopwatch.StartNew();int initial=controller.RenderUpdates;
    EventHandler handler=(_,e)=>{if(e is RenderingEventArgs frame && frame.RenderingTime!=last){last=frame.RenderingTime;frames.Add(clock.Elapsed.TotalMilliseconds);}};CompositionTarget.Rendering+=handler;
    try{while(clock.ElapsedMilliseconds<1400){controller.ScrollBy(100,true);await Task.Delay(100);}}
    finally{CompositionTarget.Rendering-=handler;controller.Cancel();}
    var intervals=frames.Zip(frames.Skip(1),(a,b)=>b-a).Where(d=>d>.1).Order().ToArray();
    if(controller.RenderUpdates-initial<10 || controller.Scroller.VerticalOffset<=100)throw new Exception("Smooth scrolling did not advance on a selected monitor");
    results.Add(new{monitor=new{rect.Left,rect.Top,rect.Right,rect.Bottom},actualWindow=actual,distinctRenderingCallbacks=frames.Count,scrollUpdates=controller.RenderUpdates-initial,elapsedMs=clock.Elapsed.TotalMilliseconds,callbackRate=frames.Count/clock.Elapsed.TotalSeconds,medianCallbackIntervalMs=intervals.Length>0?intervals[intervals.Length/2]:0,maximumCallbackGapMs=intervals.DefaultIfEmpty().Max(),realizedRows=FindVisual<System.Windows.Controls.Primitives.DataGridRowsPresenter>(window.TrackGrid)?.Children.Count});
   }
   if(player.HasTrack || player.HasOutput)throw new Exception("Probe unexpectedly opened audio");
  }
  finally{window.Close();}
  File.WriteAllText(Path.Combine(directory,"scroll-monitors.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,monitors=results,soundPlayed=false,scope="Actual physical monitor placement of an isolated visible WPF window and production smooth-scrolling controller over 20k synthetic rows. Distinct CompositionTarget callbacks measured for 1.4 seconds per screen; callback rate is not GPU Present/display FPS. No display settings or user music changed."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
