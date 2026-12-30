using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyHistoryAlbumNavigationAsync(string directory,string seed)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  var shared=Path.Combine(directory,"Shared folder");var root1=Path.Combine(directory,"Library first");Directory.CreateDirectory(shared);Directory.CreateDirectory(root1);
  var format=new WaveFormat(48000,16,2);string silence=Path.Combine(directory,"decode.wav");using(var w=new WaveFileWriter(silence,format)){w.Write(new byte[format.AverageBytesPerSecond*12],0,format.AverageBytesPerSecond*12);}
  string Fixture(string folder,string name,string album,int number)
  {
   string path=Path.Combine(folder,name+".flac");File.Copy(seed,path);using var tag=TagLib.File.Create(path);tag.Tag.Title=name;tag.Tag.Album=album;tag.Tag.Performers=["Synthetic artist"];tag.Tag.AlbumArtists=["Synthetic artist"];tag.Tag.Track=(uint)number;tag.Save();return path;
  }
  var a=Fixture(shared,"01 First","Fixture album",1);var b=Fixture(shared,"02 Requested","Fixture album",2);var c=Fixture(shared,"03 Last","Fixture album",3);var unrelated=Fixture(shared,"Unrelated","Different album",1);var other=Fixture(root1,"Other root","Root album",1);
  var target=Library.ReadTrack(b);var first=Library.ReadTrack(a);var previous=Library.ReadTrack(other);
  Check(target.Format=="FLAC"&&target.HiRes,"real tagged Hi-Res FLAC metadata");
  var early=new ListeningEntry("older-outside",DateTimeOffset.UtcNow.AddMinutes(-20),target.Path,target.CuePath,target.TrackNumber,target.Title,target.Artist,target.Album,target.DurationSeconds,0,false);
  var second=new ListeningEntry("older-other",DateTimeOffset.UtcNow.AddMinutes(-10),previous.Path,previous.CuePath,previous.TrackNumber,previous.Title,previous.Artist,previous.Album,previous.DurationSeconds,0,false);
  File.WriteAllText(Path.Combine(directory,"listening-history.json"),JsonSerializer.Serialize(new[]{early,second}));
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="mock",Gapless=false,AutoFindLyrics=false,Volume=0,LibraryMusicFolder=root1,LibraryMusicFolders=[root1,shared],Favorites=[target.Identity],RestoreLastSession=false,RestoreQueue=false,InterfaceAnimations=false});
  CollectionOutput? output=null;int decodes=0;
  var player=new AudioPlayer((_,_)=>{decodes++;return Task.FromResult(new DecodedTrack(new WaveFileReader(silence)));},p=>output=new CollectionOutput(p));
  var wdw=new MainWindow(player,_=>[new("mock","Mock output")]){ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-12000,Top=-12000};wdw.timer.Stop();
  async Task Idle(){await wdw.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(30);wdw.UpdateLayout();}
  async Task Wait(Func<bool> done,string reason){var sw=Stopwatch.StartNew();while(!done()&&sw.ElapsedMilliseconds<8000)await Task.Delay(20);Check(done(),reason);await Idle();}
  bool Selected(ItemsControl list,object item)=>list switch{DataGrid grid=>ReferenceEquals(grid.SelectedItem,item),ListBox lb=>ReferenceEquals(lb.SelectedItem,item),_=>false};
  bool Visible(ItemsControl list,object item)
  {
   if(list.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement container || SmoothScrolling.Viewer(list) is not {} scroll)return false;
   if(!container.IsVisible)return false;var rect=container.TransformToAncestor(scroll).TransformBounds(new Rect(container.RenderSize));return rect.Top>=-1&&rect.Bottom<=scroll.ActualHeight+2;
  }
  void Click(MenuItem item)=>item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
  MenuItem HistoryAlbum()=>wdw.HistoryGrid.ContextMenu.Items.OfType<MenuItem>().Last();
  MenuItem CurrentAlbum()=>wdw.CoverFrame.ContextMenu.Items.OfType<MenuItem>().First();
  try
  {
   wdw.Show();wdw.tracks.Add(previous);wdw.UpdateCounts();await wdw.StartTrackAsync(previous,true);await Idle();
   var oldOutput=output;var oldQueue=wdw.queue.ToArray();int oldDecodes=decodes;
   wdw.HistoryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();
   var row=wdw.historyRows.First(r=>r.Entry.Id==early.Id);wdw.HistoryGrid.SelectedItem=wdw.historyRows.First(r=>r.Entry.Id!=early.Id);
   wdw.HistoryGrid.ScrollIntoView(row);await Idle();var realized=(DataGridRow)wdw.HistoryGrid.ItemContainerGenerator.ContainerFromItem(row);
   wdw.HistoryGrid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Right){RoutedEvent=UIElement.PreviewMouseRightButtonDownEvent,Source=realized});
   Check(Selected(wdw.HistoryGrid,row),"actual right click selects the clicked historical row");
   Click(HistoryAlbum());await Wait(()=>!wdw.historyBusy,"history album context command completed");
   Check(!wdw.historyVisible&&wdw.compactAlbumTracks&&wdw.selectedAlbum?.Tracks.Count==3,"history absent from collection opens exact three-track album");
   Check(wdw.AlbumTracks.SelectedItem is Track fromHistory&&fromHistory.Identity==target.Identity&&Visible(wdw.AlbumTracks,fromHistory),"requested historical row is selected and in view");
   Check(!wdw.tracks.Any(t=>t.Path==unrelated)&&wdw.tracks.Count==4,"unrelated same-directory album not imported; prior collection retained");
   Check(ReferenceEquals(output,oldOutput)&&wdw.current==previous&&decodes==oldDecodes&&wdw.queue.SequenceEqual(oldQueue)&&player.IsPlaying,"open album never reopens output or alters playing track/queue");
   // Exact same Explorer entry point used by command line and IPC, no shell/hardware playback.
   await wdw.OpenExplorerFilesAsync([b]);await Wait(()=>player.IsPlaying&&wdw.current?.Path==b,"Explorer FLAC requested track starts through mock output");
   Check(wdw.tracks.Count==3&&wdw.queue.Count==3&&wdw.tracks.All(t=>t.Album=="Fixture album"),"Explorer expands only requested album not another album sharing the folder");
   var now=wdw.current!;var renderer=output;var savedQueue=wdw.queue.ToArray();int opens=decodes;
   Click(CurrentAlbum());await Wait(()=>!wdw.historyBusy,"current-cover context menu opens album");
   Check(wdw.compactAlbumTracks&&wdw.AlbumTracks.SelectedItem==now&&Visible(wdw.AlbumTracks,now),"current Explorer FLAC revealed in album details");
   Check(ReferenceEquals(output,renderer)&&wdw.queue.SequenceEqual(savedQueue)&&decodes==opens,"current cover album command preserves audio and queue");
   wdw.AllButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(Selected(wdw.TrackGrid,now)&&Visible(wdw.TrackGrid,now),"Tracks reveals playing row");
   wdw.AlbumsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();var card=wdw.albumByTrack[now.Identity];Check(Selected(wdw.AlbumList,card)&&Visible(wdw.AlbumList,card), $"Albums reveals playing card · selected={Selected(wdw.AlbumList,card)} visible={Visible(wdw.AlbumList,card)} list={wdw.AlbumList.IsVisible} detail={wdw.AlbumDetail.IsVisible}");
   wdw.HiResButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(Selected(wdw.TrackGrid,now)&&Visible(wdw.TrackGrid,now),"Hi-Res reveals qualifying current track");
   wdw.FavButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(Selected(wdw.TrackGrid,now)&&Visible(wdw.TrackGrid,now),"Favorites reveals current favorite");
   wdw.ShowLibrarySnapshot(root1,new[]{previous,first,target}.ToList(),false);await Idle();card=wdw.albumByTrack[now.Identity];
   Check(wdw.librarySession&&Selected(wdw.AlbumList,card)&&Visible(wdw.AlbumList,card),"Library reveals current album in secondary configured root");
   wdw.ExitLibrarySession();wdw.tracks.ReplaceAll([previous]);wdw.UpdateCounts();wdw.ShowListeningHistory();await Idle();
   row=wdw.historyRows.First(r=>r.Entry.Id==early.Id);wdw.HistoryGrid.SelectedItem=row;
   await wdw.PlaySelectedHistoryAsync();await Wait(()=>player.IsPlaying&&wdw.current?.Path==b,"history-only file playback succeeds");
   now=wdw.current!;Check(wdw.tracks.Any(t=>ReferenceEquals(t,now)),"history playback inserts only playing record into collection");
   wdw.AllButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(Selected(wdw.TrackGrid,now)&&Visible(wdw.TrackGrid,now),"history-started current track now visible in Tracks");
   // Pending asynchronous reveal must defer to a deliberate manual scroll.
   var many=Enumerable.Range(0,160).Select(i=>new Track{Path=Path.Combine(directory,"synthetic-"+i+".wav"),Title="Synthetic "+i,Album="Synthetic"}).Append(now).ToArray();
   wdw.tracks.ReplaceAll(many);wdw.UpdateCounts();wdw.TrackGrid.ScrollIntoView(many[0]);await Idle();
   wdw.QueueRevealPlayingItem(true);wdw.TrackGrid.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,0,120){RoutedEvent=UIElement.PreviewMouseWheelEvent,Source=wdw.TrackGrid});await Idle();
   Check(!Visible(wdw.TrackGrid,now),"manual wheel cancels pending automatic reveal");
   wdw.ShowListeningHistory();await Idle();var missing=new HistoryRow(early with{Id="missing",Path=Path.Combine(shared,"missing.flac")},target);wdw.historyRows.Insert(0,missing);wdw.HistoryGrid.SelectedItem=missing;
   var activeOutput=output;Click(HistoryAlbum());await Wait(()=>!wdw.historyBusy,"missing album command returns");
   Check(wdw.historyVisible&&ReferenceEquals(output,activeOutput)&&wdw.StatusText.Text.Contains("недоступен",StringComparison.OrdinalIgnoreCase),"missing file reports reason without leaving History or interrupting audio");
   Check(Library.Load().LibraryMusicFolders.Count==2,"navigation never rewrites configured roots");
   // Exact regression: last track opened via Explorer in a 16-track album,
   // then real routed wheel events move off the bottom and back.
   var longFolder=Path.Combine(directory,"Long album");Directory.CreateDirectory(longFolder);
   var longer=Enumerable.Range(1,16).Select(i=>Fixture(longFolder,$"Track {i:00}","Long album",i)).ToArray();
   await wdw.OpenExplorerFilesAsync([longer[^1]]);await Wait(()=>wdw.current?.Path==longer[^1]&&player.IsPlaying,"open long album last track");
   Click(CurrentAlbum());await Wait(()=>!wdw.historyBusy,"long album opened");wdw.Width=1150;wdw.Height=760;await Idle();
   var controller=SmoothScrolling.For(wdw.AlbumTracks)!;var scroll=controller.Scroller!;
   scroll.ScrollToBottom();await Idle();await Task.Delay(300);
   double bottom=scroll.VerticalOffset;Check(bottom>450,"16-track album has scrollable last row with footer inset");
   var playingOutput=output;var playingQueue=wdw.queue.ToArray();int scrollDecodes=decodes;
   async Task Wheel(int delta){wdw.AlbumTracks.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,0,delta){RoutedEvent=UIElement.PreviewMouseWheelEvent,Source=wdw.AlbumTracks});await Task.Delay(350);await Idle();}
   for(int i=0;i<25 && scroll.VerticalOffset>1;i++){double before=scroll.VerticalOffset;await Wheel(120);File.AppendAllText(Path.Combine(directory,"scroll-regression.txt"),$"up {i}: {before:F2} -> {scroll.VerticalOffset:F2}, max {scroll.ScrollableHeight:F2}\n");Check(before<1?scroll.VerticalOffset<1:scroll.VerticalOffset<before-Math.Min(before/2,.5),$"upward wheel {i+1} makes progress without snapping back ({before:F2} -> {scroll.VerticalOffset:F2}, bottom={bottom:F2}, max={scroll.ScrollableHeight:F2})");Check(Math.Abs(scroll.ScrollableHeight-bottom)<1,"footer extent remains stable during upward scroll");}
   Check(scroll.VerticalOffset<1,$"top of Explorer album reachable: {scroll.VerticalOffset:F2}");
   for(int i=0;i<25 && scroll.VerticalOffset<bottom-1;i++){double before=scroll.VerticalOffset;await Wheel(-120);File.AppendAllText(Path.Combine(directory,"scroll-regression.txt"),$"down {i}: {before:F2} -> {scroll.VerticalOffset:F2}, max {scroll.ScrollableHeight:F2}\n");Check(scroll.VerticalOffset>before,"downward motion makes progress");}
   Check(Math.Abs(scroll.VerticalOffset-bottom)<1&&Visible(wdw.AlbumTracks,wdw.current!),"downward wheel returns to accessible last playing track");
   Check(ReferenceEquals(playingOutput,output)&&playingQueue.SequenceEqual(wdw.queue)&&scrollDecodes==decodes&&player.IsPlaying,"bidirectional wheel does not reopen playback or alter queue");
   // A large album must still recycle all but nearby rows and the one
   // footer-bearing container, not keep all of its artwork in memory.
   var large=Enumerable.Range(1,160).Select(i=>new Track{Path=Path.Combine(directory,$"large-{i}.wav"),Title=$"Long {i:000}",Album="Large",Artist="Synthetic",TrackNumber=i,DurationSeconds=12}).ToArray();
   wdw.AlbumTracks.ItemsSource=large;await Idle();scroll.ScrollToBottom();await Idle();await Task.Delay(150);
   double largeBottom=scroll.VerticalOffset;for(int i=0;i<7;i++)await Wheel(120);
   Check(scroll.VerticalOffset<largeBottom-650,"160-track album can scroll away from its final row");
   Check(FindVisual<VirtualizingStackPanel>(wdw.AlbumTracks)!.Children.Count<45,"large album retains bounded row realization");
   scroll.ScrollToTop();await Idle();Check(scroll.VerticalOffset<1,"large album scrolls directly to top");
   scroll.ScrollToBottom();await Idle();Check(Math.Abs(scroll.VerticalOffset-scroll.ScrollableHeight)<1,"large album scrolls directly to bottom");
  }
  finally{wdw.Close();}
  File.WriteAllText(Path.Combine(directory,"history-album-navigation.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Actual WPF history right-click/context command, Explorer file handler on tagged synthetic FLAC, same-folder album boundaries, current-cover menu, tabs/secondary root, manual scroll and missing file; mock decoder/output."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
