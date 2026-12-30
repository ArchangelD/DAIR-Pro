using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifySmoothScrollingAsync(string directory)
 {
  var checks=new List<string>();var samples=new List<object>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  ScrollMotion Motion(){var value=new ScrollMotion();value.Reset(100);value.MoveBy(600,10000);return value;}
  var reference=Motion();reference.Advance(.2);
  foreach(int hz in new[]{60,120,165,240})
  {
   var motion=Motion();for(int i=0;i<hz/5;i++)motion.Advance(1d/hz);
   Check(Math.Abs(motion.Position-reference.Position)<1e-8 && Math.Abs(motion.Velocity-reference.Velocity)<1e-7,"equal elapsed time gives equal position and speed at "+hz+" Hz");
   motion.MoveBy(-120,10000);double reversed=motion.Position;motion.Advance(1d/hz);Check(motion.Position<reversed,"direction reversal reacts on the next frame at "+hz+" Hz");
  }
  var switched=Motion();for(int i=0;i<12;i++)switched.Advance(1d/120);for(int i=0;i<16;i++)switched.Advance(1d/165);switched.Advance(.1-16d/165);Check(Math.Abs(switched.Position-reference.Position)<1e-8,"a simulated 120-to-165 Hz monitor transfer preserves the same time-based motion");
  var bounded=new ScrollMotion();bounded.Reset(0);bounded.MoveBy(1000,333.25);double previous=0;for(int i=0;i<240;i++){double next=bounded.Advance(1d/240);Check(next>=previous && next<=333.25,"bounded monotonic step "+i);previous=next;}Check(!bounded.Moving && bounded.Position==333.25,"motion settles exactly and retains no endless tail");
  bounded.Reset(17);bounded.MoveBy(double.NaN,300);bounded.Advance(double.PositiveInfinity);Check(bounded.Position==17 && bounded.Target==17,"invalid motion inputs cannot poison layout coordinates");
  string file=Path.Combine(directory,"fixture.wav");var format=new WaveFormat(48000,16,2);using(var writer=new WaveFileWriter(file,format))writer.Write(new byte[format.AverageBytesPerSecond*5],0,format.AverageBytesPerSecond*5);
  var now=DateTimeOffset.UtcNow;File.WriteAllText(Path.Combine(directory,"listening-history.json"),JsonSerializer.Serialize(Enumerable.Range(0,400).Select(i=>new ListeningEntry("scroll-"+i,now.AddMinutes(i-400),file,null,0,"History "+i,"Artist","Album",5,1,false))));
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Volume=1,Gapless=false});CollectionOutput? output=null;
  var player=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new PrefixProbe(format))),source=>output=new(source));
  var window=new MainWindow(player,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  async Task Exercise(FrameworkElement host,string name)
  {
   await Idle();var motion=SmoothScrolling.For(host)!;var scroll=motion.Scroller!;scroll.ScrollToTop();await Idle();
   int before=motion.RenderUpdates;var positions=new List<double>();double target=Math.Min(300,scroll.ScrollableHeight);Check(target>100,name+" has a pixel scroll range");Check(motion.ScrollBy(target,true),name+" accepts a smooth wheel destination");
   var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<800 && motion.Animating){await Task.Delay(15);positions.Add(scroll.VerticalOffset);}
   await Idle();Check(!motion.Animating && Math.Abs(scroll.VerticalOffset-target)<.8,name+" settles on its exact destination and detaches the rendering callback");
   Check(positions.Any(p=>p>1 && p<target-1) && motion.RenderUpdates-before>=3,name+" displays intermediate pixel positions over several composition frames");
   samples.Add(new{view=name,updates=motion.RenderUpdates-before,elapsedMs=clock.Elapsed.TotalMilliseconds,positions=positions.Take(30)});
   motion.ScrollBy(500,true);await Task.Delay(50);double previous=scroll.VerticalOffset;motion.ScrollBy(-150,true);await Task.Delay(45);Check(scroll.VerticalOffset<previous,name+" reverses immediately without waiting for the old wheel queue");
   scroll.ScrollToVerticalOffset(123.5);await Idle();Check(!motion.Animating && Math.Abs(scroll.VerticalOffset-123.5)<.8,name+" obeys a direct programmatic/fractional offset instead of pulling it back");
   motion.ScrollBy(200,true);host.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=UIElement.PreviewMouseDownEvent});Check(!motion.Animating,name+" cancels interpolation before direct mouse/scrollbar interaction");
   await Idle();double offset=scroll.VerticalOffset,top=host.TranslatePoint(new Point(),window.RootSurface).Y,height=host.ActualHeight;
   using(var operation=window.BeginBackgroundOperation("Обновление фоновой задачи"))
   {
    await Task.Delay(450);await Idle();
    Check(window.tasksButton!.IsVisible && Math.Abs(host.TranslatePoint(new Point(),window.RootSurface).Y-top)<.5 && Math.Abs(host.ActualHeight-height)<.5 && Math.Abs(scroll.VerticalOffset-offset)<.8,name+" keeps viewport geometry and chosen offset when the task notice appears");
   }
   await Idle();Check(Math.Abs(host.TranslatePoint(new Point(),window.RootSurface).Y-top)<.5 && Math.Abs(host.ActualHeight-height)<.5 && Math.Abs(scroll.VerticalOffset-offset)<.8,name+" stays in place when the background task finishes and its notice disappears");
  }
  try
  {
   window.Show();var rows=Enumerable.Range(0,20000).Select(i=>new Track{Path=file,Title="Track "+i,Artist="Artist",Album=i<200?"Long album":"Album "+(i/4),TrackNumber=i<200?i+1:i%4+1,DurationSeconds=5,SampleRate=48000,Bits=16,Channels=2}).ToArray();window.tracks.AddRange(rows);window.UpdateCounts();await window.StartTrackAsync(rows[0],true);await window.NextTrackReady;await Idle();var renderer=output!;var queue=window.queue.ToArray();renderer.Source.Read(new byte[4096],0,4096);double position=player.Position;int starts=renderer.Starts;
   window.SetAlbumView(false,false);await Exercise(window.TrackGrid,"Tracks");Check(FindVisual<DataGridRowsPresenter>(window.TrackGrid)?.Children.Count<100,"pixel scrolling retains track-row virtualization for twenty thousand tracks");
   window.SetAlbumView(true,false);window.LayoutAlbums(window.albumWidth);await Exercise(window.AlbumList,"Albums");var panel=FindVisual<AlbumVirtualPanel>(window.AlbumList)!;Check(panel.RealizedCount>0 && panel.RealizedCount<100,"smooth album scrolling keeps only nearby covers realized");
   window.selectedAlbum=window.albums.First(a=>a.Tracks.Count==200);window.AlbumList.SelectedItem=window.selectedAlbum;window.OpenAlbumTracks();await Exercise(window.AlbumTracks,"Album tracks");
   window.ShowListeningHistory();await Exercise(window.HistoryGrid,"History");Check(FindVisual<DataGridRowsPresenter>(window.HistoryGrid)?.Children.Count<100,"history keeps recycling with pixel scrolling");
   var active=SmoothScrolling.For(window.HistoryGrid)!;active.ScrollBy(200,true);window.WindowState=WindowState.Minimized;await Idle();Check(!active.Animating,"minimizing the main window removes the active scroll rendering subscription");window.WindowState=WindowState.Normal;await Idle();
   active.ScrollBy(100,true);window.HideHistory();window.SetAlbumView(false,false);await Idle();Check(!active.Animating,"changing tabs cancels motion in the hidden pane");
   var table=SmoothScrolling.For(window.TrackGrid)!;table.Scroller!.ScrollToTop();await Idle();table.ScrollBy(81.5,false);await Idle();Check(!table.Animating && Math.Abs(table.Scroller.VerticalOffset-81.5)<.8,"reduced-motion fallback moves immediately with no rendering subscription");
   table.Scroller.ScrollToBottom();await Idle();Check(!table.ScrollBy(100,true) && !table.Animating,"wheel input at the lower boundary starts no idle animation");
   Check(player.IsPlaying && ReferenceEquals(renderer,player.OutputIdentity) && renderer.Starts==starts && renderer.Stops==0 && player.Position==position && window.queue.SequenceEqual(queue),"scrolling every view and minimizing preserve audio output, exact position and queue");
  }
  finally{window.Close();}
  File.WriteAllText(Path.Combine(directory,"smooth-scrolling.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,samples,soundPlayed=false,scope="Exact elapsed-time motion simulated at 60/120/165/240 Hz and a refresh-rate change; real WPF composition/intermediate offsets, pixel recycling at 20k tracks, external scroll cancellation, visibility/minimize lifecycle, reduced motion and unchanged in-memory playback. Simulated rates are not proof of physical 240 FPS or present cadence on every GPU/monitor."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
