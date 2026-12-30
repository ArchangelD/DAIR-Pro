using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task ProbeGalleryFramesAsync(string directory)
 {
  var tracks=await Task.Run(()=>
  {
   string music=Path.Combine(directory,"Music");Directory.CreateDirectory(music);var rows=new List<Track>();var picture=EmbeddedArtworkTests.Picture(110,1024);var format=new WaveFormat(48000,16,2);
   for(int i=0;i<400;i++)
   {
    string path=Path.Combine(music,$"cover-{i:000}.wav");using(var writer=new WaveFileWriter(path,format))writer.Write(new byte[400],0,400);
    using(var tags=TagLib.File.Create(path)){tags.Tag.Title="Track "+i;tags.Tag.Album="Album "+i.ToString("000");tags.Tag.Performers=["Frame probe"];tags.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(picture)){Type=TagLib.PictureType.FrontCover}];tags.Save();}rows.Add(Library.ReadTrack(path));
   }
   return rows;
  });
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Volume=0,Gapless=false});var player=new AudioPlayer((_,_)=>throw new Exception("Frame probe does not decode audio"),source=>new CollectionOutput(source));
  var window=new MainWindow(player,_=>[new("fixture","Fixture")]){ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();var results=new List<object>();var monitors=new List<NativeRect>();ScrollMonitorCallback collect=(IntPtr m,IntPtr dc,ref NativeRect rect,IntPtr data)=>{monitors.Add(rect);return true;};EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,collect,IntPtr.Zero);
  try
  {
   window.Show();window.tracks.AddRange(tracks);window.UpdateCounts();window.SetAlbumView(true,false);await window.InspectorReady;await window.BackdropReady;
   foreach(var monitor in monitors)
   {
    SetFullscreenPosition(new WindowInteropHelper(window).Handle,IntPtr.Zero,monitor.Left+70,monitor.Top+70,Math.Min(1700,monitor.Right-monitor.Left-140),Math.Min(1100,monitor.Bottom-monitor.Top-140),0x0014);
    await Task.Delay(200);await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();
    var panel=FindVisual<AlbumVirtualPanel>(window.AlbumList)!;var controller=SmoothScrolling.For(window.AlbumList)!;controller.Scroller!.ScrollToTop();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
    var frames=new List<double>();var containers=new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);TimeSpan previous=TimeSpan.MinValue;var clock=Stopwatch.StartNew();int maximumRealized=0;long allocated=GC.GetAllocatedBytesForCurrentThread();int gen0=GC.CollectionCount(0),gen1=GC.CollectionCount(1),gen2=GC.CollectionCount(2),direction=1;
    EventHandler handler=(_,e)=>
    {
     if(e is not RenderingEventArgs frame || frame.RenderingTime==previous)return;previous=frame.RenderingTime;frames.Add(clock.Elapsed.TotalMilliseconds);maximumRealized=Math.Max(maximumRealized,panel.RealizedCount);
     for(int i=0;i<VisualTreeHelper.GetChildrenCount(panel);i++)containers.Add(VisualTreeHelper.GetChild(panel,i));
    };
    CompositionTarget.Rendering+=handler;
    try
    {
     while(clock.ElapsedMilliseconds<6000)
     {
      if(controller.Destination>=controller.Scroller.ScrollableHeight-400)direction=-1;else if(controller.Destination<=200)direction=1;
      controller.ScrollBy(220*direction,true);await Task.Delay(50);
     }
    }
    finally{CompositionTarget.Rendering-=handler;controller.Cancel();}
    allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;var intervals=frames.Zip(frames.Skip(1),(a,b)=>b-a).Where(d=>d>.1).Order().ToArray();
    await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();
    for(int i=0;i<VisualTreeHelper.GetChildrenCount(panel);i++)
    {
     var child=(FrameworkElement)VisualTreeHelper.GetChild(panel,i);int item=window.AlbumList.ItemContainerGenerator.IndexFromContainer(child);
     if(item<0 || !ReferenceEquals(child.DataContext,window.AlbumList.Items[item]))throw new Exception("Recycled card retained a disconnected or incorrect album");
    }
    double Percentile(double fraction)=>intervals.Length==0?0:intervals[Math.Min(intervals.Length-1,(int)(intervals.Length*fraction))];
    if(frames.Count<100 || maximumRealized>120)throw new Exception("Frame probe did not retain a responsive virtualized gallery");
    results.Add(new{monitor=new{monitor.Left,monitor.Top,monitor.Right,monitor.Bottom},frameCallbacks=frames.Count,medianGapMs=Percentile(.5),p95GapMs=Percentile(.95),p99GapMs=Percentile(.99),maximumGapMs=intervals.DefaultIfEmpty().Max(),gapsOver16ms=intervals.Count(d=>d>16.67),gapsOver33ms=intervals.Count(d=>d>33.34),uniqueContainerObjects=containers.Count,maximumRealized,uiThreadAllocatedBytes=allocated,collections=new{gen0=GC.CollectionCount(0)-gen0,gen1=GC.CollectionCount(1)-gen1,gen2=GC.CollectionCount(2)-gen2},decodedThumbnailCache=ThumbnailCache.Count});
   }
  }
  finally{window.Close();}
  File.WriteAllText(Path.Combine(directory,"gallery-frames.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,sourceAssemblySha256=EmbeddedArtworkTests.Hash(typeof(App).Assembly.Location),monitors=results,soundPlayed=false,scope="Six-second gallery traversals per actual monitor, 400 generated tagged WAVs with embedded 1024px PNG artwork, asynchronous disk cache, unique container identities and UI-thread allocation; distinct WPF callback gaps, not GPU present FPS. Filesystem cache and other desktop load affect comparisons."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
