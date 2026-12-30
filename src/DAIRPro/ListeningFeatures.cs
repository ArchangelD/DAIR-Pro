using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
namespace DAIRPro;

internal sealed class SleepSchedule(Func<double>? clock=null)
{
 readonly Func<double> now=clock??(()=>Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency);
 internal string Mode {get;private set;}="off";double deadline,fadeDeadline;
 internal bool Fading {get;private set;}
 internal double Remaining=>Mode is "30" or "60"?Math.Max(0,deadline-now()):0;
 internal bool Due=>Mode is "30" or "60" && Remaining==0;
 internal bool FadeExpired=>Fading && now()>=fadeDeadline;
 internal string Status=>Mode=="off"?"":Fading?Localizer.Phrase("Таймер · затухание","Timer · fading out"):Mode=="end"?Localizer.Phrase("Таймер · после трека","Timer · after track"):Localizer.Phrase("Таймер · ","Timer · ")+Library.Time(Remaining);
 internal void Configure(string mode,bool restart=false){mode=mode is "30" or "60" or "end"?mode:"off";if(mode==Mode && !restart)return;Mode=mode;Fading=false;deadline=now()+(mode=="60"?3600:1800);}
 internal void BeginFade(double seconds){Fading=true;fadeDeadline=now()+seconds+.5;}
 internal void ClearFade()=>Fading=false;
 internal void Reset(){Mode="off";Fading=false;}
}
public partial class MainWindow
{
 readonly SleepSchedule sleep=new();readonly CancellationTokenSource loudnessCancellation=new();readonly HashSet<string> loudnessGroups=[];
 void InitializeListeningFeatures()
 {
  TrackGrid.PreviewMouseRightButtonDown+=(_,e)=>{if(FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject) is DataGridRow row && !TrackGrid.SelectedItems.Contains(row.Item))TrackGrid.SelectedItem=row.Item;};
  AlbumTracks.PreviewMouseRightButtonDown+=(_,e)=>{if(FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is ListBoxItem row && !AlbumTracks.SelectedItems.Contains(row.DataContext))AlbumTracks.SelectedItem=row.DataContext;};
  AlbumTracks.ContextMenu=new ContextMenu();
  foreach(var (label,next) in new[]{("Играть следующим",true),("Добавить в очередь",false)}){var item=new MenuItem{Header=Localizer.T(label)};item.Click+=(_,_)=>{if(AlbumTracks.SelectedItem is Track t)EnqueueTrack(t,next);};AlbumTracks.ContextMenu.Items.Add(item);}
  InitializeQueueReordering();
  InitializeQueueTools();
  InitializeLocalRadio();
 }
 void ContextNext_Click(object sender,RoutedEventArgs e){if(TrackGrid.SelectedItem is Track t)EnqueueTrack(t,true);}
 void ContextEnqueue_Click(object sender,RoutedEventArgs e){if(TrackGrid.SelectedItem is Track t)EnqueueTrack(t,false);}
 void EnqueueTrack(Track track,bool next)
 {
  if(track==current){StatusText.Text=Localizer.T("Этот трек уже воспроизводится.");return;}
  var before=tracks.ToArray();var queueBefore=queue.ToArray();
  if(queue.Count==0 && current is not null)queue.Add(current);
  queue.Remove(track);int index=current is null?-1:queue.IndexOf(current);
  if(next)queue.Insert(Math.Clamp(index+1,0,queue.Count),track);else queue.Add(track);
  RememberCollectionAction("изменение очереди",before,queueBefore);RefreshQueue();PrepareFollowingTrack();StatusText.Text=(Localizer.Language=="en"?(next?"Up next: ":"In queue: "):(next?"Следующим: ":"В очереди: "))+track.Title;
 }
 void RefreshQueue(){sessionRowsDirty=true;queueSnapshotDirty=true;queueRevision++;var selected=QueueList.SelectedItem;QueueList.ItemsSource=null;QueueList.ItemsSource=queue;QueueList.SelectedItem=selected;}
 void MoveQueueTrack(Track track,int insert)
 {
  int from=queue.IndexOf(track);if(from<0)return;var before=tracks.ToArray();var queueBefore=queue.ToArray();insert=Math.Clamp(insert,0,queue.Count);queue.RemoveAt(from);if(insert>from)insert--;queue.Insert(insert,track);RememberCollectionAction("порядок очереди",before,queueBefore);RefreshQueue();QueueList.SelectedItem=track;PrepareFollowingTrack();
 }
 Track? queueDragTrack;Point queueDragOrigin;readonly string queueDragFormat="DAIRPro.QueueOrder."+Guid.NewGuid().ToString("N");
 void InitializeQueueReordering()
 {
  QueueList.AllowDrop=true;
  QueueList.PreviewMouseLeftButtonDown+=(_,e)=>{queueDragTrack=FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as Track;queueDragOrigin=e.GetPosition(QueueList);};
  QueueList.PreviewMouseLeftButtonUp+=(_,_)=>queueDragTrack=null;
  QueueList.PreviewMouseMove+=(_,e)=>
  {
   if(e.LeftButton!=MouseButtonState.Pressed){queueDragTrack=null;return;}if(queueDragTrack is not Track t)return;var p=e.GetPosition(QueueList);if(Math.Abs(p.X-queueDragOrigin.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y-queueDragOrigin.Y)<SystemParameters.MinimumVerticalDragDistance)return;
   queueDragTrack=null;QueuePopup.StaysOpen=true;try{DragDrop.DoDragDrop(QueueList,new DataObject(queueDragFormat,t),DragDropEffects.Move);}finally{QueuePopup.StaysOpen=false;ClearQueueMotion();}
  };
  QueueList.DragOver+=(_,e)=>{bool valid=e.Data.GetDataPresent(queueDragFormat);e.Effects=valid?DragDropEffects.Move:DragDropEffects.None;if(valid)MoveQueuePreview(FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject),e);e.Handled=true;};
  QueueList.DragLeave+=(_,e)=>{if(!QueueList.IsMouseOver)ClearQueueMotion();};
  QueueList.Drop+=(_,e)=>
  {
   e.Handled=true;ClearQueueMotion();var row=FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
   e.Effects=DropQueueTrack(e.Data,row?.DataContext as Track,row is not null && e.GetPosition(row).Y>row.ActualHeight/2)?DragDropEffects.Move:DragDropEffects.None;
  };
  QueueList.PreviewKeyDown+=(_,e)=>{if(Keyboard.Modifiers==ModifierKeys.Alt && QueueList.SelectedItem is Track t && e.Key is Key.Up or Key.Down){int i=queue.IndexOf(t);MoveQueueTrack(t,e.Key==Key.Up?Math.Max(0,i-1):Math.Min(queue.Count,i+2));e.Handled=true;}};
  QueueList.ToolTip=Localizer.T("Перетащи строку для изменения порядка. Alt+↑ / Alt+↓. Двойной щелчок — воспроизвести.");
 }
 internal bool DropQueueTrack(IDataObject data,Track? target,bool after)
 {
  if(!data.GetDataPresent(queueDragFormat) || data.GetData(queueDragFormat) is not Track track || !queue.Contains(track) || target is not null && !queue.Contains(target))return false;
  int insert=target is null?queue.Count:queue.IndexOf(target)+(after?1:0);MoveQueueTrack(track,insert);return true;
 }
 async Task AnalyzeLoudnessAsync(IEnumerable<Track> input,Action<string>? progress=null)
 {
  var groups=AlbumVersions.Build(input.DistinctBy(t=>t.Identity),new Dictionary<string,string>()).SelectMany(a=>a.Versions).Select(v=>v.Tracks.ToArray()).ToArray();int total=groups.Sum(g=>g.Length),done=0;using var cancellation=CancellationTokenSource.CreateLinkedTokenSource(loudnessCancellation.Token);var token=cancellation.Token;using var operation=BeginBackgroundOperation("Анализ громкости…",cancellation.Cancel);
  foreach(var group in groups)
  {
   var results=new List<LoudnessData>();
   foreach(var track in group){token.ThrowIfCancellationRequested();string label=$"Анализ громкости · {++done}/{total}";operation.Report(label);progress?.Invoke(label);results.Add(await LoudnessAnalyzer.GetAsync(track,token,track.Path==current?.Path?audio.AnalysisWavePath:null));}
   if(closing)return;LoudnessAnalyzer.ApplyAlbum(group,results);audio.UpdateDsp(preferences);UpdateOutputLabels();
  }
  progress?.Invoke($"Готово · {total} треков. Результат в кэше; файлы сохранены.");
 }
 async Task AnalyzeCurrentListAsync(Action<string> progress)
 {
  if(tracks.Count==0){progress("Сначала добавь музыку в текущий список.");return;}
  try{await AnalyzeLoudnessAsync(tracks.ToArray(),progress);}catch(OperationCanceledException){}catch(Exception ex){App.Log(ex);progress("Не удалось выполнить анализ: "+ex.Message);}
 }
 async void BeginLoudnessAnalysis(Track track)
 {
  if(!preferences.ReplayGainAnalyzeMissing || ReplayGain.NormalizeMode(preferences.ReplayGainMode)=="off")return;
  bool album=preferences.ReplayGainMode=="album";if(album?track.ReplayGainAlbumGain is not null:track.ReplayGainTrackGain is not null)return;
  string sourceKey=AlbumKey(track);var candidates=tracks.Where(t=>AlbumKey(t)==sourceKey).ToArray();
  var edition=AlbumVersions.Build(candidates,new Dictionary<string,string>()).SelectMany(a=>a.Versions).FirstOrDefault(v=>v.Tracks.Contains(track));
  string key=edition?.Key??sourceKey;if(!loudnessGroups.Add(key))return;
  try{var group=edition?.Tracks.ToArray()??candidates;await AnalyzeLoudnessAsync(group.Length>0?group:[track]);}
  catch(OperationCanceledException){}catch(Exception ex){App.Log(ex);}
  finally{loudnessGroups.Remove(key);}
 }
 void ConfigureSleep(string mode,bool restart=false)
 {
  if(mode==sleep.Mode && !restart)return;audio.CancelSleepFade();sleep.Configure(mode,restart);PrepareFollowingTrack();UpdateOutputLabels();
 }
 void TickSleep()
 {
  if(sleep.Mode=="off" || audio.SourceReadDelayed || transportSettling)return;
  if(sleep.Fading){if(!audio.IsPlaying || audio.SleepFadeComplete || sleep.FadeExpired)FinishSleep();}
  else if(sleep.Due){if(audio.IsPlaying){audio.BeginSleepFade(3);sleep.BeginFade(3);}else FinishSleep();}
  else if(sleep.Mode=="end" && audio.IsPlaying && audio.Duration-audio.Position<=3 && audio.Duration>0){double seconds=Math.Max(.02,audio.Duration-audio.Position);audio.BeginSleepFade(seconds);sleep.BeginFade(seconds);}
  if(sleep.Mode!="off")UpdateOutputLabels();
 }
 void FinishSleep()
 {
  playCancellation?.Cancel();openingTrack=false;PlayButton.IsEnabled=true;audio.CancelPreparedNext();if(audio.HasTrack)audio.SuspendForDeviceLoss();audio.CancelSleepFade();sleep.Reset();
  SetPausedTileTrack(audio.IsPaused&&audio.HasTrack?current:null);foreach(var t in tracks)t.IsPlaying=false;UpdateOutputLabels();SetPlayIcon();StatusText.Text=Localizer.T("Таймер завершён · воспроизведение на паузе");
 }
}
