using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace DAIRPro;

public partial class MainWindow
{
 FileSystemWatcher? libraryWatcher=>libraryWatchers.Values.FirstOrDefault();
 readonly Dictionary<string,FileSystemWatcher> libraryWatchers=new(StringComparer.OrdinalIgnoreCase);int unavailableDelay=5000;CancellationTokenSource? watchCancellation;LibraryWatchIndex? watchIndex;
 readonly DispatcherTimer watchDebounce=new(){Interval=TimeSpan.FromMilliseconds(750)},watchAudit=new(){Interval=TimeSpan.FromMinutes(15)};
 LibraryChanges libraryChanges=new();
 int watchGeneration,watchPosted,musicEditEpoch,watchRefreshingGeneration=-1;bool watchAgain,watchUnavailableReported,watchAttaching;Task? libraryRefreshTask;
 void StartLibraryWatching(string folder,LibraryWatchIndex index)
 {
  StopLibraryWatching();libraryChanges=new();libraryChanges.Audit();watchIndex=index;watchCancellation=CancellationTokenSource.CreateLinkedTokenSource(libraryFolderCancellation.Token);
  watchDebounce.Tick+=WatchTick;watchAudit.Tick+=WatchAudit;watchAudit.Start();_ = AttachLibraryWatcherAsync(folder);ScheduleLibraryRefresh();
 }
 async Task AttachLibraryWatcherAsync(string folder)
 {
  if(watchAttaching || watchCancellation is null)return;
  var roots=(watchIndex?.Roots.Count>0?watchIndex.Roots:new[]{folder}).Where(root=>!libraryWatchers.ContainsKey(root)).ToArray();if(roots.Length==0)return;
  watchAttaching=true;int generation=watchGeneration;var changes=libraryChanges;var token=watchCancellation.Token;
  var created=new List<(string Root,FileSystemWatcher Watcher)>();
  try
  {
   await Task.Run(()=>
   {
    foreach(string root in roots)
    {
     token.ThrowIfCancellationRequested();if(!Directory.Exists(root))continue;FileSystemWatcher? watcher=null;
     try
     {
      watcher=new FileSystemWatcher(root){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size,InternalBufferSize=32768};
      void Queue(string path){if(Path.GetFileName(path).StartsWith(".\u0061\u0075\u0072\u0061-",StringComparison.OrdinalIgnoreCase))return;changes.Add(path);PostLibraryRefresh(generation);}
      FileSystemEventHandler changed=(_,e)=>Queue(e.FullPath);watcher.Changed+=changed;watcher.Created+=changed;watcher.Deleted+=changed;watcher.Renamed+=(_,e)=>{Queue(e.OldFullPath);Queue(e.FullPath);};
      watcher.Error+=(_,_)=>{changes.Audit();Dispatcher.BeginInvoke(()=>{if(generation!=watchGeneration || closing)return;if(libraryWatchers.Remove(root,out var failed))failed.Dispose();ScheduleLibraryRefresh();});};
      watcher.EnableRaisingEvents=true;created.Add((root,watcher));watcher=null;
     }
     catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){}
     finally{watcher?.Dispose();}
    }
   },token);
   if(closing || token.IsCancellationRequested || generation!=watchGeneration)return;
   int added=created.Count;foreach(var pair in created)libraryWatchers[pair.Root]=pair.Watcher;created.Clear();
   if(added>0){libraryChanges.Audit();ScheduleLibraryRefresh();}
  }
  catch(OperationCanceledException){}
  finally{foreach(var pair in created)pair.Watcher.Dispose();if(generation==watchGeneration)watchAttaching=false;}
 }
 void PostLibraryRefresh(int generation)
 {
  if(Interlocked.Exchange(ref watchPosted,1)!=0 || Dispatcher.HasShutdownStarted)return;
  Dispatcher.BeginInvoke(()=>{Interlocked.Exchange(ref watchPosted,0);if(!closing && librarySession && generation==watchGeneration)ScheduleLibraryRefresh();});
 }
 void ScheduleLibraryRefresh(int milliseconds=750)
 {if(closing || !librarySession || watchCancellation is null)return;watchAgain=true;watchDebounce.Stop();watchDebounce.Interval=TimeSpan.FromMilliseconds(milliseconds);watchDebounce.Start();}
 async void WatchTick(object? sender,EventArgs e){watchDebounce.Stop();await RefreshLibraryAutomaticallyAsync(false);}
 void WatchAudit(object? sender,EventArgs e){libraryChanges.Audit();_ = AttachLibraryWatcherAsync(displayedLibraryFolder);ScheduleLibraryRefresh();}
 internal Task RefreshLibraryAutomaticallyAsync(bool audit=true)
 {
  if(audit)libraryChanges.Audit();
  if(watchRefreshingGeneration==watchGeneration){watchAgain=true;return libraryRefreshTask??Task.CompletedTask;}
  return libraryRefreshTask=RunLibraryRefreshAsync();
 }
 async Task RunLibraryRefreshAsync()
 {
  if(closing || !librarySession || watchCancellation is null || watchIndex is null)return;
  if(importing || committingArtwork || editingTags){ScheduleLibraryRefresh(1200);return;}
  if(!libraryChanges.Pending){watchAgain=false;return;}
  watchAgain=false;int generation=watchGeneration,epoch=musicEditEpoch;watchRefreshingGeneration=generation;string root=displayedLibraryFolder;var index=watchIndex;using var refreshCancellation=CancellationTokenSource.CreateLinkedTokenSource(watchCancellation.Token);var token=refreshCancellation.Token;using var operation=BeginBackgroundOperation("Обновление библиотеки…",refreshCancellation.Cancel,notify:false);
  try{
   var progress=new Progress<LibraryScanProgress>(value=>
   {
    if(!token.IsCancellationRequested)operation.Report(value.Total>0?$"Обновление библиотеки · {value.Checked:N0} / {value.Total:N0}":$"Проверка папок · {value.Found:N0} файлов");
   });
   var batch=libraryChanges.Take();
   var loaded=await Task.Run(()=>{var rows=batch.Full?index.Scan(root,token,progress):index.ScanChanges(root,batch.Paths,token);index.Save(root,token);return rows;},token);token.ThrowIfCancellationRequested();
   if(closing || !librarySession || generation!=watchGeneration)return;
   if(importing || committingArtwork || editingTags || epoch!=musicEditEpoch){libraryChanges.Audit();ScheduleLibraryRefresh();return;}
   var browsing=CaptureBrowsingViewport();string[] selected=TrackGrid.SelectedItems.OfType<Track>().Select(t=>t.Identity).ToArray();
   // History previews are independent snapshots, not live library records.
   // Enriching one here would falsely turn an unchanged audit into a list reset.
   var known=tracks.Concat(queue).Concat(new[]{current}.OfType<Track>()).Distinct().GroupBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.OrdinalIgnoreCase);
   bool changed=loaded.Count!=tracks.Count || !loaded.Select(t=>t.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(tracks.Select(t=>t.Identity));
   var favoriteIds=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);var merged=new List<Track>();var metadataChanged=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var fresh in loaded){
    Track target=fresh;
    if(known.TryGetValue(fresh.Identity,out var existing)){target=existing.FirstOrDefault(t=>ReferenceEquals(t,current))??existing[0];foreach(var old in existing)if(!ReferenceEquals(old,fresh) && old.CopyMetadata(fresh)){changed=true;metadataChanged.Add(old.Identity);}}
    else changed=true;
    target.IsFavorite=favoriteIds.Contains(target.Identity);merged.Add(target);
   }
   if(changed){
    RememberMissingMusic(tracks,merged);browsing.Prime();tracks.ReplaceAll(merged.OrderBy(t=>t.AlbumArtist.Length>0?t.AlbumArtist:t.Artist).ThenBy(t=>t.Album).ThenBy(t=>t.DiscNumber).ThenBy(t=>t.TrackNumber).ThenBy(t=>t.Title));UpdateCounts();
    foreach(var id in selected){var target=tracks.FirstOrDefault(t=>t.Identity.Equals(id,StringComparison.OrdinalIgnoreCase));if(target is not null && !TrackGrid.SelectedItems.Contains(target))TrackGrid.SelectedItems.Add(target);}
    if(current is null && historyVisible && HistoryGrid.SelectedItem is HistoryRow history)UpdateInspector(history.Artwork,metadataChanged.Contains(history.Entry.Identity));
    else if(current is null && (inspectorTrack is null || !tracks.Contains(inspectorTrack)))
    {
     inspectorTrack=null;var first=tracks.FirstOrDefault();if(first is not null)UpdateInspector(first,true);
     else{InspectorTitle.Text=Localizer.T("Выбери трек");InspectorTitle.Active=false;InspectorArtist.Text=InspectorAlbum.Text=InspectorGenre.Text="";InspectorGenre.Visibility=Visibility.Collapsed;SourceText.Text="—";CoverImage.Source=null;backdrop=null;RefreshBackdrop();UpdatePlayingPalette(null);}
    }
    else if(inspectorTrack is {} inspected)UpdateInspector(inspected,metadataChanged.Contains(inspected.Identity));SetPlayIcon();mediaControls?.InvalidateMetadata();SyncWindowsMedia(true);browsing.Restore();
   }
   SetLibraryActivity("");watchUnavailableReported=false;
   if(index.UnavailableRoots.Count>0){SetLibraryActivity($"Недоступно папок: {index.UnavailableRoots.Count} · показан сохранённый индекс");libraryChanges.Audit();ScheduleLibraryRefresh(unavailableDelay);unavailableDelay=Math.Min(60000,unavailableDelay*2);}else unavailableDelay=5000;
   _ = AttachLibraryWatcherAsync(root);LibraryFolderText.ToolTip=root+"\nНажми, чтобы выбрать другую папку";
   if(index.FailedPaths.Count>0){foreach(string path in index.FailedPaths)libraryChanges.Add(path);ScheduleLibraryRefresh(5000);}
  }catch(OperationCanceledException){if(generation==watchGeneration && !closing){watchAgain=false;watchDebounce.Stop();libraryChanges.Audit();SetLibraryActivity("Обновление отменено · список сохранён");}}catch(Exception ex){if(generation==watchGeneration && librarySession){if(!watchUnavailableReported)App.Log(ex);watchUnavailableReported=true;libraryChanges.Audit();SetLibraryActivity("Диск недоступен · показана сохранённая библиотека");LibraryFolderText.ToolTip=root+"\nПапка временно недоступна; повторю обновление автоматически.";foreach(var watcher in libraryWatchers.Values)watcher.Dispose();libraryWatchers.Clear();_ = AttachLibraryWatcherAsync(root);ScheduleLibraryRefresh(unavailableDelay);unavailableDelay=Math.Min(60000,unavailableDelay*2);}}
  finally{if(watchRefreshingGeneration==generation)watchRefreshingGeneration=-1;if(generation==watchGeneration && watchAgain && !watchDebounce.IsEnabled)ScheduleLibraryRefresh();}
 }
 void StopLibraryWatching()
 {
  watchGeneration++;watchDebounce.Stop();watchAudit.Stop();watchDebounce.Tick-=WatchTick;watchAudit.Tick-=WatchAudit;
  foreach(var watcher in libraryWatchers.Values)watcher.Dispose();libraryWatchers.Clear();
  if(watchCancellation is {} cancellation){cancellation.Cancel();if(libraryRefreshTask is {IsCompleted:false} pending)_ = pending.ContinueWith(_=>cancellation.Dispose(),TaskScheduler.Default);else cancellation.Dispose();}
  watchCancellation=null;watchIndex=null;watchAgain=false;watchUnavailableReported=false;watchAttaching=false;SetLibraryActivity("");
 }
}
