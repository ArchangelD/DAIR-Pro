using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyHistoryPresentationAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  string root=Path.Combine(directory,"Music");Directory.CreateDirectory(root);var format=new WaveFormat(48000,16,2);var paths=new List<string>();
  for(int i=0;i<3;i++)
  {
   string path=Path.Combine(root,$"Track-{i}.wav");using(var writer=new WaveFileWriter(path,format))writer.Write(new byte[format.AverageBytesPerSecond*12],0,format.AverageBytesPerSecond*12);
   using(var file=TagLib.File.Create(path)){file.Tag.Title="Композиция "+(i+1);file.Tag.Performers=["Исполнитель "+(i+1)];file.Tag.Album="Альбом "+(i+1);file.Tag.Pictures=[new TagLib.Picture(EmbeddedArtworkTests.Picture((byte)(40+i*80))){Type=TagLib.PictureType.FrontCover}];file.Save();}paths.Add(path);
  }
  var items=paths.Select(Library.ReadTrack).ToList();var now=DateTimeOffset.UtcNow;
  var stored=Enumerable.Range(0,1000).Select(i=>new ListeningEntry("history-"+i,now.AddMinutes(i-1000),items[i%3].Path,null,i%3,"Композиция "+i,"Исполнитель "+(i%3+1),"Альбом "+(i%3+1),12,3,false)).ToList();
  File.WriteAllText(Path.Combine(directory,"listening-history.json"),JsonSerializer.Serialize(stored));Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Gapless=false,LibraryMusicFolder=root,Volume=.2});
  CollectionOutput? output=null;var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),source=>output=new CollectionOutput(source));var window=new MainWindow(player,_=>[new("fixture","Fixture")]){ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  void Inside(FrameworkElement item,FrameworkElement parent,string label){var p=item.TranslatePoint(new Point(),parent);Check(p.X>=-.5 && p.Y>=-.5 && p.X+item.ActualWidth<=parent.ActualWidth+.5 && p.Y+item.ActualHeight<=parent.ActualHeight+.5,label);}
  try
  {
   window.Show();window.tracks.AddRange(items);window.UpdateCounts();await window.StartTrackAsync(items[0],true);await window.NextTrackReady;await window.InspectorReady;await window.BackdropReady;
   var queue=window.queue.ToArray();var active=window.current;int starts=output!.Starts,stops=output.Stops;var outputIdentity=output;
   window.SearchBox.Text="Композиция";window.ApplySearch();window.HistoryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();
   Check(window.historyVisible && window.HistorySurface.IsVisible && !window.TrackGrid.IsVisible && !window.AlbumSurface.IsVisible && !window.EmptyState.IsVisible && window.ViewTitle.Text=="История","history button opens an exclusive panel inside the main window");
   Check(!Application.Current.Windows.OfType<Window>().Any(w=>w!=window && w.Title.Contains("История")),"opening history creates no separate window");
   Check(player.IsPlaying && window.current==active && ReferenceEquals(output,outputIdentity) && output.Starts==starts && output.Stops==stops && window.queue.SequenceEqual(queue),"opening history preserves current audio, decoder and queue");
   await VerifyHistoryIdleAsync(window,output!,directory,checks);
   Check(window.historyRows.Count==1000 && window.HistoryGrid.Items.Count==1000 && window.historyArtwork.Count==3,"persisted history keeps all sessions and shares cover models for repeated music files");
   window.HistoryFilters_Click(window,new());Check(window.HistoryFiltersPopup.IsOpen,"history filters open from their compact button");window.HistoryFiltersPopup.IsOpen=false;
   window.HistoryArtistFilter.Text="исполнитель 2";Check(window.historyRows.Count>0 && window.historyRows.All(r=>r.Entry.Artist.Contains("Исполнитель 2")),"artist filter matches case-insensitively");
   window.HistoryDateFilter.SelectedIndex=4;window.HistoryDatePicker.SelectedDate=now.ToLocalTime().Date.AddDays(-5);Check(window.historyRows.Count==0 && window.HistoryEmpty.IsVisible,"specific local date combines with artist filter");
   window.HistoryDatePicker.SelectedDate=now.ToLocalTime().Date;Check(window.historyRows.All(r=>r.Entry.When.ToLocalTime().Date==now.ToLocalTime().Date),"date filter uses local calendar day");
   window.HistoryFilterReset_Click(window,new());Check(window.historyRows.Count==1000,"reset restores all history entries");
   var historyAlbumRow=window.historyRows.First(r=>r.Entry.Path==items[1].Path);window.HistoryGrid.SelectedItem=historyAlbumRow;var priorOutput=output;var priorQueue=window.queue.ToArray();
   Check(await window.OpenHistoryAlbumAsync() && !window.historyVisible && window.selectedAlbum?.Versions.Any(v=>v.Tracks.Any(t=>t.Identity==items[1].Identity))==true && window.AlbumTracks.SelectedItem is Track chosen && chosen.Identity==items[1].Identity,"history opens the selected track's correct album and version");
   await Idle();Check(player.IsPlaying && ReferenceEquals(output,priorOutput) && window.queue.SequenceEqual(priorQueue) && window.AlbumTracks.SelectedItem is Track revealed && revealed.Identity==items[1].Identity,"album navigation leaves playback and queue untouched and keeps the selected track visible");
   window.SearchBox.Text="Композиция";window.ApplySearch();window.ShowListeningHistory();await Idle();
   var first=window.historyRows[0];await first.Artwork.EnsureThumbnailAsync();await Idle();var container=(DataGridRow)window.HistoryGrid.ItemContainerGenerator.ContainerFromItem(first);
   Check(container is not null && FindScaleVisual<Image>(container)?.Source is not null,"realized history rows display the embedded cover");
   int realized=window.historyRows.Count(r=>window.HistoryGrid.ItemContainerGenerator.ContainerFromItem(r) is DataGridRow);Check(realized<40,"history virtualizes its 1000 sessions instead of creating every row and cover");
   var buttons=((Panel)window.HistoryButton.Parent).Children.OfType<Button>().ToArray();Check(Array.IndexOf(buttons,window.HistoryButton)==Array.IndexOf(buttons,window.LibraryButton)+1,"History is directly beside Library");
   foreach(var size in new[]{(1140,790),(700,540),(1600,900)})
   {
    window.RenderPreview(Path.Combine(directory,$"history-{size.Item1}.png"),size.Item1,size.Item2);await Idle();await window.BackdropReady;
    foreach(var control in new FrameworkElement[]{window.HistoryButton,window.HistorySurface,window.HistoryClearButton,window.HistoryResumeButton,window.HistoryRestartButton})Inside(control,window.LibraryPanel,$"history control fits at {size.Item1} · {control.Name}");
    Check(window.HistoryGrid.Columns.Sum(c=>c.ActualWidth)<=window.HistoryGrid.ActualWidth+1,"history columns fit without horizontal cropping · "+size.Item1);
    var shown=(DataGridRow)window.HistoryGrid.ItemContainerGenerator.ContainerFromItem(window.historyRows[0]);var point=shown.TranslatePoint(new Point(),window.HistoryGrid);Check(point.Y>=-.5 && point.Y+shown.ActualHeight<=window.HistoryGrid.ActualHeight+.5,"at least one complete history row fits · "+size.Item1);
    var cell=window.HistoryGrid.Columns[1].GetCellContent(shown);var stack=FindScaleVisual<StackPanel>(cell)!;var date=(TextBlock)stack.Children[2];var datePoint=date.TranslatePoint(new Point(),shown);Check(datePoint.Y>=-.5 && datePoint.Y+date.ActualHeight<=shown.ActualHeight+.5,"history date remains fully visible inside its row · "+size.Item1);
    window.RenderPreview(Path.Combine(directory,$"history-{size.Item1}.png"),size.Item1,size.Item2);
   }
   window.SearchBox.Text="title:\"Композиция 998\"";window.ApplySearch();Check(window.historyRows.Count==1 && window.historyRows[0].Title=="Композиция 998","history search matches session metadata even when artwork is shared across old titles");
   window.SearchBox.Text="nothing matches";window.ApplySearch();Check(window.HistoryEmpty.IsVisible && window.HistoryEmptyTitle.Text=="Нет подходящих записей" && !window.EmptyState.IsVisible,"history has its own filtered empty state");
   window.SearchBox.Clear();await Idle();var paused=window.historyRows[1];window.HistoryGrid.SelectedItem=paused;await window.PlaySelectedHistoryAsync(true);await Idle();
   Check(player.IsPlaying && player.Position>=3 && window.historyVisible && window.current?.Path==paused.Entry.Path && window.HistoryGrid.SelectedItem is HistoryRow current && current.Entry.Id==window.listeningHistory.ActiveId,"Continue seeks before rendering and reveals its new history session");
   Check(window.StatusText.Text.StartsWith("Файл ") && window.StatusText.Text.Contains("→ выход") && window.StatusText.Text.Contains("WASAPI Shared"),"history Continue retains the actual signal/output/processing footer instead of replacing it with a title-only success notice");
   Check(window.playingHistoryRow is {IsPlaying:true} && window.playingHistoryRow.Entry.Id==window.listeningHistory.ActiveId,"playing history cover uses the current session's animated indicator");
   var selected=window.HistoryGrid.SelectedItem;var sequence=window.historyRows.ToArray();output!.Source.Read(new byte[format.BlockAlign*4800],0,format.BlockAlign*4800);window.CaptureListeningPosition();Check(window.historyRows.SequenceEqual(sequence) && ReferenceEquals(selected,window.HistoryGrid.SelectedItem),"position updates preserve history row objects and selection");
   var earlier=paused.Entry;
   window.HistoryGrid.SelectedItem=paused;await window.PlaySelectedHistoryAsync();
   Check(player.Position<.01 && window.historyVisible && window.current?.Path==earlier.Path,"ordinary history playback defaults to the beginning despite a saved nonzero position");
   async Task Finished(){var wait=Stopwatch.StartNew();while(window.historyBusy && wait.ElapsedMilliseconds<5000)await Task.Delay(10);Check(!window.historyBusy,"history input playback completed");}
   window.HistoryGrid.SelectedItem=paused;window.HistoryGrid.ScrollIntoView(paused);await Idle();
   var historyRow=(DataGridRow)window.HistoryGrid.ItemContainerGenerator.ContainerFromItem(paused);
   window.HistoryGrid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=Control.MouseDoubleClickEvent,Source=historyRow});await Finished();
   Check(player.IsPlaying && player.Position<.01 && window.current?.Path==earlier.Path && window.HistoryGrid.SelectedItem is HistoryRow clicked && clicked.Entry.Id!=earlier.Id,"double-clicking an earlier history session starts a new session at zero");
   window.HistoryGrid.SelectedItem=paused;
   window.HistoryGrid.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),Environment.TickCount,Key.Enter){RoutedEvent=UIElement.PreviewKeyDownEvent});await Finished();
   Check(player.IsPlaying && player.Position<.01 && window.current?.Path==earlier.Path,"Enter also restarts the selected historical track from zero");
   Check(window.StatusText.Text.StartsWith("Файл ") && window.StatusText.Text.Split(Environment.NewLine).Length>=3,"ordinary history playback also leaves complete audio-path information visible in the footer");
   window.HistoryGrid.SelectedItem=paused;window.HistoryResumeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Finished();
   Check(player.Position>=3 && window.historyRows.First(r=>r.Entry.Id==earlier.Id).Entry.Position==earlier.Position,"explicit Continue remains available without overwriting the old session's saved position");
   window.HistoryRestartButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Finished();
   Check(player.Position<.01 && window.historyVisible,"From beginning restarts without leaving the embedded history");
   var missing=new HistoryRow(earlier with{Id="missing-history-fixture",Path=earlier.Path+".missing"},paused.Artwork);window.historyRows.Insert(0,missing);window.HistoryGrid.SelectedItem=missing;
   var retainedOutput=output;string? retainedSession=window.listeningHistory.ActiveId;await window.PlaySelectedHistoryAsync();
   Check(window.StatusText.Text.StartsWith("Файл недоступен") && player.IsPlaying && ReferenceEquals(output,retainedOutput) && window.listeningHistory.ActiveId==retainedSession,"a failed history launch still shows its unavailable-file message and preserves the currently playing output");
   window.Albums_Click(window,new());Check(!window.historyVisible && window.AlbumSurface.IsVisible && window.SearchBox.Text=="Композиция","leaving history restores the collection query and albums");
   window.ShowLibrarySnapshot(root,items,true);window.ShowListeningHistory();var watchedQueue=window.queue.ToArray();window.RefreshLibraryTab();window.UpdateCounts();Check(window.historyVisible && !window.LibraryFolderBar.IsVisible && !window.AlbumSurface.IsVisible && window.HistorySurface.IsVisible,"background library refresh cannot replace the visible history panel");
   window.Library_Click(window,new());Check(!window.historyVisible && window.librarySession && window.LibraryFolderBar.IsVisible && window.AlbumSurface.IsVisible && window.queue.SequenceEqual(watchedQueue),"Library returns to the existing root without interrupting the queue");
   window.ShowListeningHistory();window.HiRes_Click(window,new());Check(!window.historyVisible && window.ViewTitle.Text=="Hi-Res","Hi-Res exits the history panel normally");window.ShowListeningHistory();window.Favorites_Click(window,new());Check(!window.historyVisible,"Favorites exits the history panel normally");window.ShowListeningHistory();window.All_Click(window,new());Check(!window.historyVisible && window.TrackGrid.IsVisible,"Tracks exits the history panel normally");
   window.ShowListeningHistory();var currentOutput=output;window.HistoryClear_Click(window,new());Check(window.historyRows.Count==0 && window.HistoryEmpty.IsVisible && window.HistoryEmptyTitle.Text=="История пока пуста" && player.IsPlaying && ReferenceEquals(output,currentOutput),"clearing embedded history leaves current music playing");await window.listeningHistory.FlushAsync();
   Check(paths.All(File.Exists),"history actions preserve original music files");
  }
  finally{window.Close();}
  File.WriteAllText(Path.Combine(directory,"history-presentation.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Actual in-window history tab, real embedded covers, 1000 persisted sessions, virtualization, search, selection, resume/restart, playback activity, collection and library transitions, background refresh and minimum/wide layout. Isolated audio files and in-memory output."},new JsonSerializerOptions{WriteIndented=true}));
 }
 static async Task VerifyHistoryIdleAsync(MainWindow window,CollectionOutput output,string directory,List<string> checks)
 {
  var viewer=SmoothScrolling.Viewer(window.HistoryGrid)!;var motion=SmoothScrolling.For(window.HistoryGrid)!;
  var samples=new List<object>();var events=new List<object>();
  void Changed(object sender,ScrollChangedEventArgs e){if(e.OriginalSource==viewer)events.Add(new{offset=e.VerticalOffset,change=e.VerticalChange,extent=e.ExtentHeightChange,viewport=e.ViewportHeightChange,animating=motion.Animating});}
  viewer.ScrollChanged+=Changed;
  try
  {
   viewer.ScrollToVerticalOffset(903.5);await Task.Delay(300);window.UpdateLayout();double baseline=viewer.VerticalOffset;var selected=window.HistoryGrid.SelectedItem;
   double top=window.HistoryGrid.TranslatePoint(new Point(),window.RootSurface).Y;double height=window.HistoryGrid.ActualHeight;
   using var operation=window.BeginBackgroundOperation("Проверка стабильности списка");
   window.timer.Start();double drift=0;
   for(int i=0;i<80;i++)
   {
    output.Source.Read(new byte[1920],0,1920);await Task.Delay(100);window.CaptureListeningPosition();if(i==30)operation.Dispose();samples.Add(new{i,offset=viewer.VerticalOffset,extent=viewer.ExtentHeight,viewport=viewer.ViewportHeight,animating=motion.Animating});drift=Math.Max(drift,Math.Abs(viewer.VerticalOffset-baseline));
    if(Math.Abs(window.HistoryGrid.TranslatePoint(new Point(),window.RootSurface).Y-top)>.5 || Math.Abs(window.HistoryGrid.ActualHeight-height)>.5)throw new Exception("Background notice displaces the history viewport");
   }
   File.WriteAllText(Path.Combine(directory,"history-idle-offsets.json"),JsonSerializer.Serialize(new{baseline,drift,samples,events},new JsonSerializerOptions{WriteIndented=true}));
   if(drift>.8 || motion.Animating || !ReferenceEquals(selected,window.HistoryGrid.SelectedItem))throw new Exception("History drifts while idle: "+drift);
   checks.Add("history remains at its chosen fractional offset for eight seconds with offscreen selection, active playback timer and repeated position updates");
  }
  finally{window.timer.Stop();viewer.ScrollChanged-=Changed;viewer.ScrollToTop();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
 }
}
