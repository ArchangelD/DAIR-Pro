using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
namespace DAIRPro;
public sealed class FolderNameConverter : IValueConverter
{
 public static FolderNameConverter Instance {get;}=new();
 public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>Path.GetFileName(((string)value).TrimEnd(Path.DirectorySeparatorChar)) is {Length:>0} name?name:value;
 public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>throw new NotSupportedException();
}
public sealed class TrackCollection : ObservableCollection<Track>
{
 public void ReplaceAll(IEnumerable<Track> values){Items.Clear();foreach(var value in values)Items.Add(value);OnPropertyChanged(new(nameof(Count)));OnPropertyChanged(new("Item[]"));OnCollectionChanged(new(NotifyCollectionChangedAction.Reset));}
 public void AddRange(IEnumerable<Track> additions)
 {
  foreach(var track in additions)Items.Add(track);
  OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
  OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
 }
}
public partial class MainWindow : Window
{
 readonly HomeNetwork homeNetwork=new(); readonly TrackCollection tracks=new();
 readonly ObservableCollection<string> folders=[];
 readonly AudioPlayer audio;
 readonly Preferences preferences=Library.Load();
 readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(200)};
 AlbumBackdrop? backdrop;
 readonly DispatcherTimer backdropResize=new(){Interval=TimeSpan.FromMilliseconds(120)};
 readonly DispatcherTimer saveTimer=new(){Interval=TimeSpan.FromMilliseconds(500)};
 bool controlsReady,editingVolume;string volumeEditInitial="";double lastVolume=1;EqualizerWindow? equalizer;
 ICollectionView? view;
 List<Track> queue=[];
 CancellationTokenSource? playCancellation;
 Track? current;
 string category="all",selectedFolder="";
 bool importing,closing,seeking,shuffled,openingTrack,explorerSession;
 TaskCompletionSource? importCompleted;
 readonly SemaphoreSlim shellOpenGate=new(1);
 double? pendingSeek;
 readonly SeekGesture seekGesture;
 int repeatMode;
 public MainWindow():this(new AudioPlayer()){}
 readonly Func<string,List<OutputDevice>> enumerateOutputs;
 internal MainWindow(AudioPlayer player,Func<string,List<OutputDevice>>? enumerateOutputs=null)
 {
  audio=player;this.enumerateOutputs=enumerateOutputs??AudioPlayer.Devices;
  Localizer.Configure(preferences.Language);InitializeComponent();HomeNetworkButton.ToolTip=Localizer.Phrase("Домашняя сеть","Home network");MainBrandName.Configure(0,false);VolumeText.ToolTip=Localizer.Phrase("Громкость: нажми, чтобы ввести значение от 0 до 100%","Volume: click to enter a value from 0 to 100%");ExplorerButton.ToolTip=Localizer.Phrase("Проводник · открыть папки и файлы в отдельном окне","File browser · open folders and files in a separate window");System.Windows.Automation.AutomationProperties.SetName(ExplorerButton,Localizer.Phrase("Проводник","File browser"));System.Windows.Automation.AutomationProperties.SetName(SeekBar,Localizer.Phrase("Позиция воспроизведения","Playback position"));InitializeMusicSearch();InitializeVoice();InitializeNavigationOrder();InitializeFolderLibrary();
  InitializeTrackFileDrag();InitializeListeningFeatures();InitializeLibraryUtilities();InitializeAlbumWaveMenu();InitializeCollectionTools();InitializeDuplicateSearch();InitializeTagEditing();
  InitializeArtworkEditing();
  InitializeInterfaceMotion();
  InspectorDividerAnchor.LayoutUpdated+=(_,_)=>UpdateInspectorSeparator();
  backdropResize.Tick+=(_,_)=>{backdropResize.Stop();RefreshBackdrop();};
  MainContents.SizeChanged+=(_,_)=>UpdateMainClip();
  RootSurface.SizeChanged+=(_,e)=>{if(!fullscreenTransition)mainRendererBackdrop?.Radius(RootSurface.CornerRadius.TopLeft);if(themeTransition is not null){themeTransitionGeneration++;ClearThemeTransition();if(themeTransitionPendingApply){themeTransitionPendingApply=false;ApplyTheme();saveTimer.Stop();saveTimer.Start();}}UpdateMainClip();if(!fullscreenTransition)ApplyResponsiveLayout(e.NewSize.Width);if(backdrop is not null || preferences.Theme=="deep"||Appearance.IsLivingPalette(preferences.Theme)||Appearance.IsAmbientPalette(preferences.Theme)){backdropResize.Stop();backdropResize.Start();}}; DpiChanged+=(_,_)=>{UpdateMainFrame();if(preferences.Theme=="deep"||Appearance.IsLivingPalette(preferences.Theme)||Appearance.IsAmbientPalette(preferences.Theme)){backdropResize.Stop();backdropResize.Start();}};
  StateChanged+=(_,_)=>{if(fullscreenTransition || WindowState==WindowState.Minimized)return;UpdateMainFrame();ApplyResponsiveLayout(NativeClientWidth());FitTrackColumns();if(inspectorTrack is {} track)UpdateInspector(track,true);};
  InitializeFullscreen();InitializeVisualActivity();InitializeGlassWaterMotion();InitializeSmoothScrolling();
  ApplyResponsiveLayout(Width);
  var seekFeedback=new SeekFeedback(SeekBar,preferences);seekGesture=new(SeekBar,SafeSeek,value=>{seeking=value;if(value)SetWaveMotion(false);seekFeedback.SetActive(value);});
  Deactivated+=(_,_)=>seekGesture.End();
  ApplyAlbumBackgroundStyle();
  SourceInitialized+=(_,_)=>{OuterWindowMaterial.DisableNativeFrame(this);ApplyTheme();};
  SourceInitialized+=(_,_)=>HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WindowBoundsHook);
  preferences.Volume=Math.Clamp(double.IsFinite(preferences.Volume)?preferences.Volume:1,0,1);preferences.EqualizerBands=Equalizer.Normalize(preferences.EqualizerBands);preferences.EqualizerPresets??=[];
  preferences.EqualizerStereoWidth=Equalizer.NormalizeWidth(preferences.EqualizerStereoWidth);
  VolumeSlider.Value=preferences.Volume*100;lastVolume=preferences.Volume>0?preferences.Volume:1;controlsReady=true;audio.UpdateDsp(preferences);UpdateVolumeLabels();
  saveTimer.Tick+=(_,_)=>{saveTimer.Stop();if(!closing)SavePreferences();};
  view=CollectionViewSource.GetDefaultView(tracks);view.Filter=Matches;InitializeMissingArtworkFilter();
  ApplyCollectionSort(false);TrackGrid.ItemsSource=view;TrackGrid.SizeChanged+=(_,_)=>FitTrackColumns();
  foreach(var folder in preferences.Folders.Where(Directory.Exists))folders.Add(folder);
  audio.Ended+=error=>Dispatcher.BeginInvoke(new Action(()=>OnPlaybackEnded(error)));
  audio.OutputWarning+=reason=>{RecordPlaybackProblem(reason:reason);StatusText.Text=Localizer.T("Чтение аудио задерживается · подробности в диагностике");};
  audio.OutputRecovered+=reason=>{RecordPlaybackRecovery(reason);UpdateOutputLabels();SetPlayIcon();};
  audio.OutputInterrupted+=reason=>RecordPlaybackProblem(reason:reason);
  audio.OutputRecoveryConfirmed+=detail=>RecordPlaybackRecoveryConfirmed(detail);
  timer.Tick+=(_,_)=>{if(closing)return;audio.Poll();CheckDeviceConnection();RefreshPlaybackPosition();RefreshClipIndicator();TickSleep();TickListeningHistory();TickSession();SetPlayIcon();SyncMiniPlayer();};
  timer.Start();
  SourceInitialized+=(_,_)=>UpdateMainFrame();UpdateMainFrame();
  InitializeLibraryEnhancements();InitializeSessionState();InitializeHistory();ValidateOutput();InitializeCollectionFeatures();InitializeBackgroundOperations();InitializeCollectionConvenience();InitializePhoneSyncMenus();InitializeRelocation();InitializeLibraryHealth();LayoutAlbums(albumWidth);ApplyTheme();UpdateOutputLabels();InitializeMainContrast();InitializeFooterGlass();InitializeReleaseUpdates();
 }
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
 void ApplyAlbumBackgroundStyle()
 {
  // Dark, softly blurred album colours are composed inside an opaque window.
  if(SystemParameters.HighContrast)return;
  Resources["MainPanel"]=new SolidColorBrush(Color.FromArgb(26,8,8,8));
  // The shade is baked together with the high-precision colour field before final dithering.
  Resources["MainSheen"]=Brushes.Transparent;
  Resources["MainRim"]=new SolidColorBrush(Color.FromRgb(192,192,192));
 }
 void ValidateOutput()
 {
  try
  {
   var available=enumerateOutputs(preferences.Mode);
   if(available.Count==0 && preferences.Mode=="ASIO"){StatusText.Text=Localizer.T("ASIO-выход недоступен. Выбери устройство или профиль.");return;}
   if(string.IsNullOrEmpty(preferences.Device)&&preferences.Mode!="ASIO")preferences.Device=available.FirstOrDefault(d=>d.IsSystemDefault)?.Id??"";
  }
  catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.T("Устройства вывода недоступны. Проверь их в настройках.");}
 }
 public async Task InitializeLibraryAsync(IEnumerable<string> extraPaths,bool restoreSession=true)
 {try{await InitializeLibraryCoreAsync(extraPaths,restoreSession);}finally{sessionStarting=false;}}
 async Task InitializeLibraryCoreAsync(IEnumerable<string> extraPaths,bool restoreSession=true)
 {
  // Each launch starts a new session; only explicitly requested files are imported.
  var paths=extraPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  if(paths.Length==0 && restoreSession && await RestoreSessionAsync())return;
  if(paths.Length==0){explorerSession=true;if(restoreSession)await RestoreQueueAsync();UpdateCounts();return;}
  if(paths.Length>0)await ImportPathsAsync(paths);
  UpdateCounts();
 }
 async Task ImportPathsAsync(IEnumerable<string> paths)
 {
  if(importing){StatusText.Text=Localizer.T("Дождись завершения текущего добавления.");return;}
  ExitLibrarySession();
  // Add extends the visible session, without resurrecting a previous list.
  explorerSession=false;
  importing=true;importCompleted=new(TaskCreationOptions.RunContinuationsAsynchronously);int failures=0,existing=0;
  var known=tracks.Select(t=>t.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase);var favoriteIds=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);
  var progress=new Progress<string>(s=>{if(!closing)StatusText.Text=s;});
  List<Track> added=[];
  try
  {
   added=await Task.Run(()=>
   {
    List<Track> result=[];int count=0;
    var loaded=ReadInputTracks(paths.Where(File.Exists).Where(Library.IsSupported),ex=>{failures++;App.Log(ex);});
    foreach(var track in loaded)
    {
     if(closing)break;
     if(!known.Add(track.Identity)){existing++;continue;}
     track.IsFavorite=favoriteIds.Contains(track.Identity);result.Add(track);
     if(++count%32==0)((IProgress<string>)progress).Report($"Читаю библиотеку: {count} треков…");
    }
    return result;
   });
   if(closing)return;
   tracks.AddRange(added.OrderBy(t=>t.Artist).ThenBy(t=>t.Album).ThenBy(t=>t.TrackNumber).ThenBy(t=>t.Title));
   Renumber();UpdateCounts();SavePreferences();
   StatusText.Text=Localizer.Language=="en"?$"Added: {added.Count}"+(existing>0?$" · already in library: {existing}":"")+(failures>0?$" · not read: {failures} (details in Data/errors.log)":""):$"Добавлено: {added.Count}"+(existing>0?$" · уже в библиотеке: {existing}":"")+(failures>0?$" · не прочитано: {failures} (подробности в Data/errors.log)":"");
   if(TrackGrid.SelectedItem is null && tracks.Count>0)TrackGrid.SelectedItem=tracks[0];
   if(inspectorTrack is null && tracks.Count>0)UpdateInspector(tracks[0]);
  }
  catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.T("Не удалось добавить музыку: ")+ex.Message;}
  finally{importing=false;importCompleted?.TrySetResult();}
 }
 // Prepare the selected identity first (including CUE mapping); defer unrelated audio tags.
 CancellationTokenSource? explorerExpansion;
 void CancelExplorerExpansion(){explorerExpansion?.Cancel();explorerExpansion=null;}
 sealed record ExplorerOpenPlan(List<Track> First,string[] Neighbors,Dictionary<string,List<Track>> Cues);
 static ExplorerOpenPlan PrepareExplorerOpen(string[] files)
 {
  if(files.Length!=1)return new(ReadInputTracks(files,App.Log),[],new(StringComparer.OrdinalIgnoreCase));
  var file=files[0];var cues=new Dictionary<string,List<Track>>(StringComparer.OrdinalIgnoreCase);
  string[] paths;
  try{paths=Library.ScanFolder(Path.GetDirectoryName(file)!,false).Append(file).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(Path.GetFileName,StringComparer.CurrentCultureIgnoreCase).ToArray();}
  catch(Exception ex){App.Log(ex);paths=[file];}
  // Discover CUEs before opening a raw source: its first segment, not the
  // whole album image, is the existing Explorer behavior.
  foreach(var cue in paths.Where(p=>Path.GetExtension(p).Equals(".cue",StringComparison.OrdinalIgnoreCase)))
   try{if(cue.Equals(file,StringComparison.OrdinalIgnoreCase)||CueSheet.ReferencesAudioFile(cue,file))cues[cue]=Library.ReadTracks(cue);}catch(Exception ex){App.Log(ex);cues[cue]=[];}
  var first=cues.Values.SelectMany(rows=>rows).Where(t=>t.ImportPath.Equals(file,StringComparison.OrdinalIgnoreCase)||t.Path.Equals(file,StringComparison.OrdinalIgnoreCase)).ToList();
  if(first.Count==0 && !cues.ContainsKey(file))first=ReadInputTracks([file],App.Log);
  foreach(var track in first)track.AddedUtc??=DateTimeOffset.UtcNow;
  return new(first,paths,cues);
 }
 static List<Track> ExpandExplorerOpen(ExplorerOpenPlan plan,CancellationToken token)
 {
  var rows=new List<Track>();var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  var first=plan.First.ToDictionary(t=>t.Identity,StringComparer.OrdinalIgnoreCase);
  // Unrelated cue metadata is parsed only in the deferred pass.
  var cues=new Dictionary<string,List<Track>>(plan.Cues,StringComparer.OrdinalIgnoreCase);
  foreach(var cue in plan.Neighbors.Where(p=>Path.GetExtension(p).Equals(".cue",StringComparison.OrdinalIgnoreCase)&&!cues.ContainsKey(p)))
  {token.ThrowIfCancellationRequested();try{cues[cue]=Library.ReadTracks(cue);}catch(Exception ex){App.Log(ex);cues[cue]=[];}}
  var cueSources=cues.Values.SelectMany(t=>t).Select(t=>t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
  foreach(var path in plan.Neighbors)
  {
   token.ThrowIfCancellationRequested();
   if(cueSources.Contains(path) && !cues.ContainsKey(path))continue;
   try
   {
    IEnumerable<Track> loaded=cues.TryGetValue(path,out var cue)?cue:first.TryGetValue(path,out var selected)?[selected]:Library.ReadTracks(path);
    foreach(var row in loaded)if(ids.Add(row.Identity)){var track=first.GetValueOrDefault(row.Identity,row);track.AddedUtc??=DateTimeOffset.UtcNow;rows.Add(track);}
   }catch(Exception ex){App.Log(ex);}
  }
  return rows;
 }
 async Task ExpandExplorerQueueAsync(ExplorerOpenPlan plan,Track selected,bool replaceVisible,CancellationTokenSource request)
 {
  var initialQueue=queue;int revision=queueRevision,snapshot=sessionRevision,reveal=playingRevealGeneration;
  try
  {
   var loaded=await Task.Run(()=>ExpandExplorerOpen(plan,request.Token),request.Token);
   if(closing || request.IsCancellationRequested || !ReferenceEquals(explorerExpansion,request) || current!=selected || !ReferenceEquals(initialQueue,queue) || revision!=queueRevision || snapshot!=sessionRevision || importing || !initialQueue.SequenceEqual(plan.First))return;
   if(!loaded.Contains(selected))return;
   // A single Explorer-file activation is a temporary album session, not an
   // indiscriminate import of all differently tagged records in that folder.
   if(replaceVisible)loaded=loaded.Where(t=>AlbumKey(t)==AlbumKey(selected)).ToList();
   var favoriteIds=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var track in loaded)track.IsFavorite=favoriteIds.Contains(track.Identity);
   if(replaceVisible)
   {
    tracks.ReplaceAll(loaded);Renumber();UpdateCounts();
    if(reveal==playingRevealGeneration){TrackGrid.SelectedItem=selected;QueueRevealPlayingItem(true);}
   }
   queue=loaded;RefreshQueue();if(!openingTrack && audio.HasTrack)PrepareFollowingTrack();PersistQueue();
  }
  catch(OperationCanceledException){}
  catch(Exception ex){App.Log(ex);}
  finally{if(ReferenceEquals(explorerExpansion,request))explorerExpansion=null;request.Dispose();}
 }
 public async Task OpenExplorerFilesAsync(IEnumerable<string> paths,bool waitForNeighbors=true)
 {
  Task? expansion=null;
  await shellOpenGate.WaitAsync();
  try
  {
   if(closing)return;
   if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
   if(miniPlayer is not null)miniPlayer.Activate();else Activate();
   var files=paths.Where(File.Exists).Where(Library.IsSupported).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
   if(files.Length==0)return;
   while(importing && importCompleted is not null)await importCompleted.Task;
   if(closing)return;
   var plan=await ReadExplorerPlanAsync(files);if(closing)return;
   var requested=files.SelectMany(path=>plan.First.Where(t=>string.Equals(t.ImportPath,path,StringComparison.OrdinalIgnoreCase) || string.Equals(t.Path,path,StringComparison.OrdinalIgnoreCase))).Distinct().ToList();
   if(requested.Count==0)return;
   CancelExplorerExpansion();
   var favoriteIds=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var track in requested)track.IsFavorite=favoriteIds.Contains(track.Identity);
   ExitLibrarySession();explorerSession=true;tracks.ReplaceAll(requested);Renumber();
   SearchBox.Text="";SetCategory("all","Все треки");
   TrackGrid.SelectedItem=requested[0];TrackGrid.ScrollIntoView(requested[0]);
   queue=requested;RefreshQueue();_=StartTrackAsync(requested[0],false);
   if(files.Length==1 && plan.Neighbors.Length>0){var request=explorerExpansion=new();expansion=ExpandExplorerQueueAsync(plan,requested[0],true,request);}
  }
  finally{shellOpenGate.Release();}
  if(waitForNeighbors && expansion is not null)await expansion;
 }
 async Task<ExplorerOpenPlan> ReadExplorerPlanAsync(string[] files)
 {
  importing=true;importCompleted=new(TaskCreationOptions.RunContinuationsAsynchronously);
  try{return await Task.Run(()=>PrepareExplorerOpen(files));}
  finally{importing=false;importCompleted?.TrySetResult();}
 }
 void AddMenu_Click(object sender,RoutedEventArgs e){var button=(Button)sender;button.ContextMenu.PlacementTarget=button;button.ContextMenu.IsOpen=true;}
 async void AddFiles_Click(object sender,RoutedEventArgs e)
 {
  var dialog=new OpenFileDialog{Title=Localizer.T("Добавить музыку"),Multiselect=true,Filter="Музыка|*.flac;*.wav;*.aif;*.aiff;*.mp3;*.m4a;*.aac;*.wma;*.cue|Все файлы|*.*"};
  if(dialog.ShowDialog(this)==true)await ImportPathsAsync(dialog.FileNames);
 }
 async void AddFolder_Click(object sender,RoutedEventArgs e)
 {
  if(importing){StatusText.Text=Localizer.T("Дождись завершения добавления.");return;}
  var dialog=new OpenFolderDialog{Title=Localizer.T("Выбрать папку с музыкой"),Multiselect=false};
  if(dialog.ShowDialog(this)!=true)return;
  var folder=Path.GetFullPath(dialog.FolderName);
  if(!folders.Contains(folder,StringComparer.OrdinalIgnoreCase))folders.Add(folder);
  await ImportPathsAsync(Library.ScanFolder(folder));
 }
 async void Files_Drop(object sender,DragEventArgs e)
 {
  e.Handled=true;
  e.Effects=TrackFileDragGesture.ImportEffect(e.Data,e.AllowedEffects);
  if(e.Effects==DragDropEffects.None)return;
  var items=(string[])e.Data.GetData(DataFormats.FileDrop);
  IEnumerable<string> Paths()
  {
   foreach(var item in items)
    if(Directory.Exists(item)){foreach(var path in Library.ScanFolder(item))yield return path;}
    else yield return item;
  }
  foreach(var folder in items.Where(Directory.Exists))if(!folders.Contains(folder,StringComparer.OrdinalIgnoreCase))folders.Add(folder);
  await ImportPathsAsync(Paths());
 }
 bool Matches(object item)
 {
  if(item is not Track t)return false;
  if(category=="hires" && !t.HiRes || category=="favorites" && !t.IsFavorite)return false;
  if(category=="folder" && !t.Path.StartsWith(selectedFolder.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return false;
  return MissingArtworkMatches(t)&&musicSearch.Matches(t);
 }
 void SetCategory(string value,string title)
 {
  CancelAlbumFlight();HideWave();HideHistory();category=value;ViewTitle.Text=value=="all"?Localizer.T(librarySession?"Библиотека":"Коллекция"):value=="favorites"?Localizer.T(title):title;
  SyncNavigationSelection();searchTimer.Stop();musicSearch=MusicSearch.Parse(SearchBox.Text.Trim());AddPendingHistoryTrack();view?.Refresh();UpdateCounts();QueueRevealPlayingItem(true);AnimateSection(preferences.AlbumView?AlbumSurface:TrackPresentationSurface);
 }
 bool ShowingCollectionContent=>!waveVisible && !historyVisible;
 void All_Click(object sender,RoutedEventArgs e)
 {
  if(ShowingCollectionContent && category=="all" && !librarySession && !preferences.AlbumView)return;
  ExitLibrarySession();SetAlbumView(false,false,false);SetCategory("all","Все треки");saveTimer.Stop();saveTimer.Start();
 }
 void HiRes_Click(object sender,RoutedEventArgs e)
 {
  if(!ShowingCollectionContent || category!="hires" || preferences.AlbumView){SetAlbumView(false,false,false);SetCategory("hires","Hi-Res");}
 }
 void Favorites_Click(object sender,RoutedEventArgs e)
 {
  if(!ShowingCollectionContent || category!="favorites" || preferences.AlbumView){SetAlbumView(false,false,false);SetCategory("favorites","Избранное");}
 }
 void Folder_Click(object sender,RoutedEventArgs e){selectedFolder=(string)((Button)sender).Tag;SetCategory("folder",Path.GetFileName(selectedFolder.TrimEnd(Path.DirectorySeparatorChar)));}
 void Search_Changed(object sender,TextChangedEventArgs e){searchTimer.Stop();if(string.IsNullOrWhiteSpace(SearchBox.Text)){ApplySearch();return;}searchTimer.Start();}
 void UpdateCounts()
 {
  sessionRowsDirty=true;
  if(view is null)return;var visible=view.Cast<Track>().ToArray();Renumber(visible);RefreshAlbums(visible);CountLabel.Text=$"{visible.Length} {(Localizer.Language=="en"?(visible.Length==1?"track":"tracks"):"треков")}"+(visible.Length>0?$" · {Library.Time(visible.Sum(t=>t.DurationSeconds))}":"");
  if(missingArtworkOnly&&missingArtworkScan!=null)CountLabel.Text+=Localizer.Phrase($" · проверено {missingArtworkChecked}/{missingArtworkTotal}",$" · checked {missingArtworkChecked}/{missingArtworkTotal}");
  EmptyState.Visibility=visible.Length==0?Visibility.Visible:Visibility.Collapsed;
  AlbumSurface.Visibility=preferences.AlbumView && visible.Length>0?Visibility.Visible:Visibility.Collapsed;
  EmptyTitle.Text=Localizer.T(tracks.Count==0?(librarySession?"В выбранной папке нет музыки":"Твоя музыка — здесь"):"Нет подходящих треков");
  EmptyHint.Text=Localizer.T(tracks.Count==0?(librarySession?"Выбери другую папку или обнови библиотеку":"Добавь папку с музыкой или перетащи файлы"):"Попробуй другой поиск или раздел библиотеки");
  EmptyAddButton.Visibility=tracks.Count==0 && !librarySession?Visibility.Visible:Visibility.Collapsed;
  UpdateHistoryPresentation();PresentMissingArtworkFilter();
 }
 void Renumber(IEnumerable<Track>? visible=null){int number=0;foreach(var track in visible??view?.Cast<Track>()??tracks)track.Number=(++number).ToString("00");}
 void Track_SelectionChanged(object sender,SelectionChangedEventArgs e){if(!trackCardsSyncing && current is null && !historyVisible && !preferences.AlbumView)UpdateInspector(TrackGrid.SelectedItem as Track);}
 async void Track_DoubleClick(object sender,MouseButtonEventArgs e)
 {
  if(FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject) is not null && TrackGrid.SelectedItem is Track t)await StartTrackAsync(t,true);
 }
 internal static T? FindAncestor<T>(DependencyObject? item) where T:DependencyObject
 {while(item is not null){if(item is T match)return match;item=SmoothScrolling.Parent(item);}return null;}
 internal async Task StartTrackAsync(Track track,bool resetQueue,double? startPosition=null)
 {
  if(committingArtwork || !await EnsureAudioControlAsync())return;
  sessionStarting=false;stoppedByUser=false;sessionResumePosition=null;if(!sessionRowsDirty && !sessionRows.Any(t=>t.Identity.Equals(track.Identity,StringComparison.OrdinalIgnoreCase)))sessionRowsDirty=true;
  if(sleep.Fading){FinishSleep();return;}
  if(deviceBlocked){BlockOrReopenDisconnect();return;}
  CaptureListeningPosition();SetPausedTileTrack(null);playCancellation?.Cancel();playCancellation?.Dispose();playCancellation=new();var ct=playCancellation.Token;
  if(current is not null)current.IsPlaying=false;foreach(var t in tracks)t.IsPlaying=false;
  if(resetQueue){queue=view!.Cast<Track>().ToList();if(!queue.Contains(track))queue.Add(track);QueueList.ItemsSource=queue;}
  ClearSegmentSelection();ResetWaveform();current=track;UpdateInspector(track);
  openingTrack=true;pendingSeek=startPosition;seeking=false;
  if(!audio.UsesTestOutput)
  {
   try{string mode=preferences.Mode,device=preferences.Device;bool available=await Task.Run(()=>OutputAvailable(mode,device),ct);if(ct.IsCancellationRequested || closing || mode!=preferences.Mode || device!=preferences.Device)return;if(!available){BlockDisconnectedOutput();return;}}
   catch(Exception ex){App.Log(ex);BlockDisconnectedOutput();return;}
  }
  SeekBar.Maximum=Math.Max(1,double.IsFinite(track.DurationSeconds)?track.DurationSeconds:0);SeekBar.Value=0;
  PositionText.Text="0:00";DurationText.Text=Library.Time(track.DurationSeconds);
  StatusText.Text=track.Format=="FLAC"?Localizer.Phrase("Подготавливаю FLAC без потери точности…","Preparing FLAC without loss of precision…"):Localizer.Phrase("Открываю запись…","Opening track…");
  PlayButton.IsEnabled=false;StopButton.IsEnabled=true;
  try
  {
   await audio.OpenAsync(track,preferences,ct,()=>pendingSeek);
   if(closing || ct.IsCancellationRequested)return;
   openingTrack=false;pendingSeek=null;track.IsPlaying=true;ShowTrackLogoReflection(track);listeningHistory.Begin(track,audio.Position);DurationText.Text=Library.Time(audio.Duration);RefreshPlaybackPosition();
   UpdateOutputLabels();SetPlayIcon();QueueRevealPlayingItem(true);BeginWaveform(track,audio.AnalysisWavePath);BeginLoudnessAnalysis(track);PrepareFollowingTrack();
  }
  catch(OperationCanceledException){}
  catch(Exception ex){if(!ct.IsCancellationRequested){App.Log(ex);RecordPlaybackProblem(ex);StatusText.Text=Localizer.T("Воспроизведение не началось: ")+ex.Message;UpdateOutputLabels();MessageBox.Show(this,ex.Message,"Не удалось открыть аудиовыход",MessageBoxButton.OK,MessageBoxImage.Information);}}
  finally{if(!closing && !ct.IsCancellationRequested){openingTrack=false;pendingSeek=null;PlayButton.IsEnabled=true;}}
 }
 async void Play_Click(object sender,RoutedEventArgs e)=>await TogglePlaybackAsync();
 async Task TogglePlaybackAsync()
 {
  if(committingArtwork || !await EnsureAudioControlAsync())return;
  try
  {
   if(deviceBlocked){if(await ResumeSelectedOutput(preferences.Mode,preferences.Device))disconnectedWindow?.Close();else BlockOrReopenDisconnect();return;}
   if(audio.IsPlaying){audio.Pause();SetPausedTileTrack(current);CaptureListeningPosition();if(current is not null)current.IsPlaying=false;StatusText.Text=preferences.Mode=="ASIO"?Localizer.Phrase("Пауза · ASIO удерживает устройство","Paused · ASIO keeps the device open"):audio.HasOutput?Localizer.Phrase("Пауза · выход сохраняется без звука","Paused · output remains open silently"):Localizer.Phrase("Пауза · аудиоустройство освобождено","Paused · audio device released");UpdateOutputLabels();SetPlayIcon();return;}
   if(sessionResumePosition is {} saved && current is not null){await StartTrackAsync(current,false,saved);return;}
   if(stoppedByUser && current is not null){await StartTrackAsync(current,false);return;}
   if(audio.IsPaused){audio.Resume(preferences);if(current is not null)current.IsPlaying=true;UpdateOutputLabels();SetPlayIcon();PrepareFollowingTrack();return;}
   if(current is null && TrackGrid.SelectedItem is null && queue.Count>0){await StartTrackAsync(queueResumeTrack is {} resume && queue.Contains(resume)?resume:queue[0],false);return;}
   var track=preferences.AlbumView?(AlbumTracks.SelectedItem as Track??selectedAlbum?.Tracks.FirstOrDefault()):TrackGrid.SelectedItem as Track??current??view?.Cast<Track>().FirstOrDefault();if(track is not null){if(preferences.AlbumView && selectedAlbum is not null){queue=selectedAlbum.Tracks.ToList();QueueList.ItemsSource=queue;}await StartTrackAsync(track,!preferences.AlbumView);}
  }
  catch(Exception ex){App.Log(ex);RecordPlaybackProblem(ex);StatusText.Text=ex.Message;MessageBox.Show(this,ex.Message,"Аудиовыход",MessageBoxButton.OK,MessageBoxImage.Information);}
 }
 Track? pausedTileTrack;
 void SetPausedTileTrack(Track? next){if(ReferenceEquals(pausedTileTrack,next))return;pausedTileTrack?.SetPausedTile(false);pausedTileTrack=next;next?.SetPausedTile(true);}
 void SetPlayIcon(){SetPausedTileTrack(audio.IsPaused&&audio.HasTrack?current:null);UpdateLivingMotion();UpdateAmbientPlayback(audio.IsPlaying);RefreshCoverBreathing();SetWaveMotion(audio.IsPlaying && !seeking && !openingTrack);RefreshHistoryActivity();RefreshPlayingAlbum();InspectorTitle.Active=audio.IsPlaying && ReferenceEquals(current,inspectorTrack);StopButton.IsEnabled=!committingArtwork && (openingTrack || audio.HasTrack || sessionResumePosition is not null);SetTransportSymbol(audio.IsPlaying);bool favorite=current?.IsFavorite??(TrackGrid.SelectedItem as Track)?.IsFavorite??false;FavoriteButton.Foreground=(Brush)FindResource(favorite?"Ink":"Muted");FavoriteHeart.Fill=favorite?(Brush)FindResource("Ink"):Brushes.Transparent;SyncMiniPlayer();SyncWindowsMedia();mainContrast?.UpdateNow();}
 void Volume_Changed(object sender,RoutedPropertyChangedEventArgs<double> e){if(!controlsReady)return;preferences.Volume=e.NewValue/100;if(preferences.Volume>0)lastVolume=preferences.Volume;UpdateVolumeLabels();DspChanged();}
 void Volume_Wheel(object sender,MouseWheelEventArgs e){VolumeSlider.Value=Math.Clamp(VolumeSlider.Value+(e.Delta>0?3:-3),0,100);e.Handled=true;}
 void Mute_Click(object sender,RoutedEventArgs e){VolumeSlider.Value=VolumeSlider.Value>0?0:lastVolume*100;}
 void UpdateVolumeLabels(){if(!editingVolume)SetAnimatedVolume((preferences.Volume*100).ToString("0.##",CultureInfo.CurrentCulture)+"%");MuteButton.Content=preferences.Volume==0?"\uE74F":"\uE767";}
 void VolumeText_GotKeyboardFocus(object sender,KeyboardFocusChangedEventArgs e)
 {
  editingVolume=true;volumeEditInitial=(preferences.Volume*100).ToString("0.##",CultureInfo.CurrentCulture);VolumeText.Text=volumeEditInitial;VolumeText.SelectAll();
 }
 void VolumeText_PreviewMouseLeftButtonDown(object sender,MouseButtonEventArgs e)
 {
  if(!VolumeText.IsKeyboardFocusWithin){VolumeText.Focus();e.Handled=true;}
 }
 void FinishVolumeEdit(bool apply)
 {
  if(!editingVolume)return;
  string text=VolumeText.Text.Trim();bool changed=text!=volumeEditInitial;
  bool valid=double.TryParse(text.Replace(',','.'),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double value) && double.IsFinite(value) && value>=0 && value<=100;
  editingVolume=false;
  if(apply && changed && valid)VolumeSlider.Value=value;
  UpdateVolumeLabels();
 }
 void VolumeText_LostKeyboardFocus(object sender,KeyboardFocusChangedEventArgs e)=>FinishVolumeEdit(true);
 void VolumeText_PreviewKeyDown(object sender,KeyEventArgs e)
 {
  if(e.Key is not (Key.Enter or Key.Escape))return;
  FinishVolumeEdit(e.Key==Key.Enter);Keyboard.ClearFocus();e.Handled=true;
 }
 void DspChanged(){audio.UpdateDsp(preferences);UpdateOutputLabels();saveTimer.Stop();saveTimer.Start();}
 void Equalizer_Click(object sender,RoutedEventArgs e)
 {
  if(equalizer is not null){equalizer.PresentModeless();return;}
  comparisonWindow?.Close();
  equalizer=CreateEqualizerWindow();equalizer.Owner=this;equalizer.Closed+=(_,_)=>{audio.PreviewEqualizer(null);equalizer=null;SavePreferences();};equalizer.PresentModeless();
 }
 internal EqualizerWindow CreateEqualizerWindow()=>new(preferences,DspChanged,()=> (audio.HeadroomDb,audio.ClippedSamples),preset=>{audio.PreviewEqualizer(preset);UpdateOutputLabels();},()=>audio.TruePeakDb,audio.EnableTruePeak);
 async void OnPlaybackEnded(Exception? error)
 {
  if(closing || stoppedByUser)return;
  if(error is not null){App.Log(error);RecordPlaybackProblem(error);BlockDisconnectedOutput(error.Message,false);return;}
  if(deviceBlocked)return;
  if(sleep.Mode=="end" || sleep.Fading){FinishSleep();return;}
  if(audio.Segment is {} range){try{audio.Seek(range.Start,preferences);audio.Resume(preferences);}catch(Exception ex){App.Log(ex);BlockDisconnectedOutput();}return;}
  if(current is null)return;
  listeningHistory.CompleteActive();
  if(repeatMode==2){await StartTrackAsync(current,false);return;}
  await AdvanceAsync(1,true);
 }
 async Task AdvanceAsync(int direction,bool automatic=false)
 {
  if(queue.Count==0){queue=view!.Cast<Track>().ToList();QueueList.ItemsSource=queue;}
  if(queue.Count==0)return;
  int index=current is null?-1:queue.IndexOf(current);
  int next=shuffled && queue.Count>1?Random.Shared.Next(queue.Count-1):index+direction;
  if(shuffled && queue.Count>1 && next>=index)next++;
  if(next>=queue.Count && automatic && repeatMode==0){audio.Stop();if(current is not null)current.IsPlaying=false;StatusText.Text=Localizer.T("Очередь завершена");UpdateOutputLabels();SetPlayIcon();return;}
  next=(next%queue.Count+queue.Count)%queue.Count;
  await StartTrackAsync(queue[next],false);
 }
 async void Next_Click(object sender,RoutedEventArgs e)=>await AdvanceAsync(1);
 async void Previous_Click(object sender,RoutedEventArgs e){if((sessionResumePosition??audio.Position)>3){SafeSeek(0);return;}await AdvanceAsync(-1);}
 void Shuffle_Click(object sender,RoutedEventArgs e){shuffled=!shuffled;ShuffleButton.Foreground=(Brush)FindResource(shuffled?"Accent":"Muted");StatusText.Text=shuffled?Localizer.Phrase("Перемешивание включено","Shuffle on"):Localizer.Phrase("Перемешивание выключено","Shuffle off");PrepareFollowingTrack();}
 void Repeat_Click(object sender,RoutedEventArgs e){repeatMode=(repeatMode+1)%3;RepeatButton.Foreground=(Brush)FindResource(repeatMode>0?"Accent":"Muted");RepeatButton.ToolTip=repeatMode switch{1=>Localizer.Phrase("Повтор всей очереди","Repeat queue"),2=>Localizer.Phrase("Повтор одного трека","Repeat track"),_=>Localizer.T("Повтор выключен")};StatusText.Text=RepeatButton.ToolTip.ToString();PrepareFollowingTrack();}
 void Favorite_Click(object sender,RoutedEventArgs e){var track=current??TrackGrid.SelectedItem as Track;if(track is not null){ToggleFavorite(track);if(preferences.AnimateControls)InterfaceMotion.Favorite(FavoriteHeart,preferences);}}
 void ToggleFavorite(Track track)
 {
  bool favorite=!track.IsFavorite;track.IsFavorite=favorite;
  foreach(var row in tracks.Concat(queue).Concat(new[]{current}.OfType<Track>()).Where(t=>t.Identity.Equals(track.Identity,StringComparison.OrdinalIgnoreCase)))row.IsFavorite=favorite;
  preferences.Favorites.RemoveAll(id=>id.Equals(track.Identity,StringComparison.OrdinalIgnoreCase));
  if(favorite)preferences.Favorites.Add(track.Identity);
  view?.Refresh();UpdateCounts();SavePreferences();SetPlayIcon();
 }
 void Queue_Click(object sender,RoutedEventArgs e){if(queue.Count==0){queue=view!.Cast<Track>().ToList();QueueList.ItemsSource=queue;}QueuePopup.IsOpen=!QueuePopup.IsOpen;}
 async void Queue_DoubleClick(object sender,MouseButtonEventArgs e){if(QueueList.SelectedItem is Track track){QueuePopup.IsOpen=false;await StartTrackAsync(track,false);}}
 void Seek_Start(object sender,MouseButtonEventArgs e)=>seekGesture.Begin();
 void Seek_End(object sender,MouseButtonEventArgs e)=>seekGesture.End();
 void Seek_KeyUp(object sender,KeyEventArgs e){if(e.Key is Key.Left or Key.Right or Key.Home or Key.End)SafeSeek(SeekBar.Value);}
 void RefreshPlaybackPosition()
 {
  RefreshFooterLyric(current,seeking?SeekBar.Value:sessionResumePosition??audio.Position);
  // The decoded stream does not exist during FLAC preparation. Keep the metadata
  // range and requested position until it is ready, rather than replacing them with zero.
  SetWaveMotion(audio.IsPlaying && !openingTrack && !seeking);
  if(openingTrack || seeking)return;
  if(sessionResumePosition is {} saved && current is not null){SeekBar.Maximum=Math.Max(1,current.DurationSeconds);SeekBar.Value=saved;PositionText.Text=Library.Time(saved);return;}
  SeekBar.Maximum=Math.Max(1,audio.Duration);SeekBar.Value=Math.Min(SeekBar.Maximum,audio.Position);PositionText.Text=Library.Time(audio.Position);
 }
 void SafeSeek(double seconds)
 {
  if(committingArtwork)return;
  if(audio.SourceReadDelayed || transportSettling){StatusText.Text=Localizer.T("Чтение аудио задерживается · перемотка будет доступна после его завершения");return;}
  if(!double.IsFinite(seconds))return;
  if(sessionResumePosition is not null){sessionResumePosition=Math.Clamp(seconds,0,Math.Max(0,current?.DurationSeconds??0));RefreshPlaybackPosition();return;}
  if(sleep.Mode=="end" && sleep.Fading){audio.CancelSleepFade();sleep.ClearFade();}
  if(openingTrack)
  {
   pendingSeek=Math.Clamp(seconds,0,SeekBar.Maximum);PositionText.Text=Library.Time(pendingSeek.Value);
   return;
  }
  try{audio.Seek(seconds,preferences);UpdateOutputLabels();SetPlayIcon();SyncWindowsMedia(true);}catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.T("Не удалось перемотать: ")+ex.Message;}
 }
 void UpdateInspector(Track? track,bool refreshCover=false)
 {
  if(track is null)return;
  bool sameCover=!refreshCover && ReferenceEquals(inspectorTrack,track);
  if(!sameCover)animateInspectorCover=!refreshCover && inspectorTrack is not null && inspectorTrack.Identity!=track.Identity;
  inspectorTrack=track;
  if(!sameCover && !refreshCover)AnimateTrackText();
  InspectorCaption.Text=Localizer.T(current is null?"В Ы Б Р А Н Н Ы Й   Т Р Е К":"С Е Й Ч А С   И Г Р А Е Т");
  InspectorTitle.Text=track.Title;InspectorTitle.Active=audio.IsPlaying && ReferenceEquals(current,track);InspectorGenre.Text=string.IsNullOrWhiteSpace(track.Genre)?"":Localizer.T("Жанр: ")+track.Genre;InspectorGenre.Visibility=string.IsNullOrWhiteSpace(track.Genre)?Visibility.Collapsed:Visibility.Visible;InspectorArtist.Text=track.Artist;InspectorAlbum.Text=track.Album;
  if(!sameCover || track.IndexedFileSize is not null)SourceText.Text=$"{track.Format} · {track.Resolution}"+Environment.NewLine+(track.IndexedFileSize is {} bytes?$"{Localizer.T(track.CuePath is null?"Размер файла":"Исходный файл")}: {bytes/1_000_000d:0.0} {(Localizer.Language=="en"?"MB":"МБ")}":Localizer.T("Размер файла: …"));
  if(!sameCover)
  {
   // Keep the displayed artwork and palette until the latest selection's
   // asynchronous read completes, including a confirmed no-artwork result.
   LoadLibraryInspector(track);
  }
 }
 int backdropGeneration;readonly SemaphoreSlim backdropWorker=new(1);
 internal Task BackdropReady {get;private set;}=Task.CompletedTask;
 void RefreshBackdrop()=>BackdropReady=RefreshBackdropAsync();
 async Task RefreshBackdropAsync()
 {
  if(CoverImage.Source is null){footerArtworkTint=Color.FromRgb(27,27,27);ApplyFooterGlass();}
  RefreshLiving(CoverImage.Source as BitmapSource);RefreshAmbient(CoverImage.Source as BitmapSource);RefreshDeepPalette(CoverImage.Source as BitmapSource);RefreshScrollAccent();RefreshGlassLogoPalette();RefreshIdleArtworkPalette();backdropResize.Stop();int generation=++backdropGeneration;var field=backdrop;double brightness=preferences.BackgroundBrightness;var dpi=VisualTreeHelper.GetDpi(RootSurface);
  int width=(int)Math.Round((RootSurface.ActualWidth>0?RootSurface.ActualWidth:Width)*dpi.DpiScaleX);
  int height=(int)Math.Round((RootSurface.ActualHeight>0?RootSurface.ActualHeight:Height)*dpi.DpiScaleY);
  if(preferences.Theme!="album" || field is null){ShowAlbumBackground(null);SyncMiniPlayer();DialogAppearanceChanged?.Invoke();return;}
  await backdropWorker.WaitAsync();
  try
  {
   if(generation!=backdropGeneration || closing)return;
   var image=await Task.Run(()=>field.Render(width,height,brightness));
   if(generation!=backdropGeneration || closing)return;
   ShowAlbumBackground(image);SyncMiniPlayer();DialogAppearanceChanged?.Invoke();
  }
  catch(Exception ex){if(!closing)App.Log(ex);}
  finally{backdropWorker.Release();}
 }
 internal event Action? DialogAppearanceChanged;
 internal BitmapSource? DialogBackdrop=>preferences.Theme=="album" && !SystemParameters.HighContrast?AlbumBackground.Source as BitmapSource:null;
 void UpdateOutputLabels()
 {
  UpdateSegmentMarkers();
  var label=audio.HasOutput && !string.IsNullOrEmpty(audio.Route)?audio.Route:SelectedOutputLabel();
  FooterDevice.Text=label.Replace("ASIO 2.0 - ","");OutputNameText.Text=FooterDevice.Text;
  string state=audio.IsPlaying?AudioPlayer.Describe(audio.OutputFormat):Localizer.T(audio.IsPaused?(audio.HasOutput?"пауза":"пауза · устройство освобождено"):"ожидает воспроизведения");
  OutputFormatText.Text=preferences.Mode+" · "+state;
  FooterFormat.Text=preferences.Mode+(audio.IsPlaying && audio.OutputFormat is not null?$" · {audio.OutputFormat.SampleRate/1000d:0.###} {(Localizer.Language=="en"?"kHz":"кГц")}":"");
  SignalNoteText.Text=audio.IsPlaying?Localizer.AudioStatus(audio.SignalNote):Localizer.T("Формат выхода появится при воспроизведении");
  InspectorPresetText.Text=preferences.EqualizerEnabled?(preferences.EqualizerPresetName is {Length:>0} preset?PresetInventory.DisplayName(preferences,preset):Localizer.T("Свой EQ")):Localizer.T("Выключен");
  ProcessingText.Text=Localizer.AudioStatus(audio.PlaybackProcessing);EqualizerButton.Foreground=(Brush)FindResource(preferences.EqualizerEnabled?"Ink":"Muted");
  if((audio.IsPlaying || audio.IsPaused) && !openingTrack && !deviceBlocked)
  {
   var actualOutput=audio.HasOutput?audio.OutputFormat:null;
   StatusText.Text=ClipStatus(AudioTract.Describe(audio.SourceFormat,actualOutput,preferences.Mode,audio.IsPaused,(audio.PlaybackProcessing=="Выключена"?"Без DSP плеера":audio.PlaybackProcessing)+(sleep.Status.Length>0?" · "+sleep.Status:"")+(SegmentStatus().Length>0?" · "+SegmentStatus():"")),audio.IsPlaying && audio.RecentClipping);
  }
  mainContrast?.UpdateNow();
 }
 OutputSettings? suspendedOutputSettings;
 OfflineLyricsWindow? offlineLyrics;
 void OpenOfflineLyrics(Window settings){
  // Hiding the modal Settings window returns control to MainWindow without committing its draft.
  if(settings is OutputSettings draft)suspendedOutputSettings=draft;
  settings.Hide();
  Dispatcher.BeginInvoke(new Action(()=>{
   if(closing)return;
   offlineLyrics??=new OfflineLyricsWindow(()=>tracks.ToArray()){Owner=this};
   if(!offlineLyrics.IsVisible)offlineLyrics.Show();offlineLyrics.Activate();
  }));
 }
 Track[] HomeNetworkCollection()
 {
  return tracks.Count>0?tracks.ToArray():new[]{current}.OfType<Track>().Concat(queue).DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToArray();
 }
 Track[] HomeNetworkFavorites()=>new[]{current}.OfType<Track>().Concat(tracks).Concat(queue)
  .Where(t=>t.IsFavorite).DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToArray();
 FrameworkElement HomeNetworkPanel()=>homeNetwork.Panel(HomeNetworkCollection,HomeNetworkFavorites,PhoneSyncSnapshot,()=>phoneSync.Panel(HomeNetworkCollection,PhoneSyncPlaylists));
 void HomeNetwork_Click(object sender,RoutedEventArgs e)
 {
  var title=Localizer.Phrase("Домашняя сеть","Home network");
  var window=new StudioDialog{Owner=this,Title=title,Width=480,Height=590,MinWidth=370,MinHeight=420,MaxHeight=Math.Max(420,SystemParameters.WorkArea.Height*.94)};
  window.Height=Math.Min(window.Height,window.MaxHeight);
  CompactSettings.Apply(window);var shell=new DockPanel{Margin=new Thickness(22)};
  var heading=new TextBlock{Text=title,FontSize=24,Margin=new Thickness(0,0,0,8)};
  DockPanel.SetDock(heading,Dock.Top);shell.Children.Add(heading);
  shell.Children.Add(HomeNetworkPanel());window.Content=shell;
  window.ShowDialog();
 }
 async void Settings_Click(object sender,RoutedEventArgs e)
 {
  if(!await EnsureAudioControlAsync())return;
  var settings=suspendedOutputSettings??new OutputSettings(preferences,sleep.Mode,AnalyzeCurrentListAsync,sleep.Status,owner=>ShowPlaybackDiagnostics(owner),OpenOfflineLyrics,owner=>new EmbedLyricsWindow(tracks.ToArray(),()=>current?.Path){Owner=owner}.ShowDialog(),CheckReleaseUpdates,()=>HomeNetworkPanel(),owner=>new LrcLibraryWindow(tracks.ToArray()){Owner=owner}.ShowDialog(),AutomaticReleaseCheckChanged){Owner=this};suspendedOutputSettings=null;
  if(settings.ShowDialog()!=true)return;
  preferences.LyricsStorage=settings.LyricsStorage;if(preferences.AutoFindLyrics!=settings.AutoFindLyrics){preferences.AutoFindLyrics=settings.AutoFindLyrics;footerFetch?.Cancel();footerLyricTrack=null;}
  preferences.TrackTransition=settings.TrackTransition;preferences.CrossfadeSeconds=settings.CrossfadeSeconds;
  ApplyPlaybackSettings(settings.Mode,settings.Device,settings.ChannelOffset,settings.ReplayGainMode,settings.PreventClipping,settings.RememberSettings,settings.AnalyzeMissing,settings.MultichannelMode);ConfigureSleep(settings.SleepMode,settings.RestartSleep);PrepareFollowingTrack();
  if(Localizer.Normalize(preferences.Language)!=settings.InterfaceLanguage){preferences.Language=settings.InterfaceLanguage;SavePreferences();MessageBox.Show(this,settings.InterfaceLanguage=="en"?"Language saved. Restart D’AIR Pro to apply it.":"Язык сохранён. Перезапусти D’AIR Pro, чтобы применить перевод.","D’AIR Pro",MessageBoxButton.OK,MessageBoxImage.Information);}
 }
 void ApplyPlaybackSettings(string mode,string device,int channelOffset,string replayMode,bool preventClipping,bool remember,bool? analyzeMissing=null,string? multichannel=null)
 {
  bool different=preferences.Mode!=mode || preferences.Device!=device || preferences.ChannelOffset!=channelOffset || multichannel is not null && ChannelLayout.Mode(multichannel)!=ChannelLayout.Mode(preferences.MultichannelMode);
  OutputMemory.Save(preferences);preferences.RememberOutputSettings=remember;
  if(different)
  {
   playCancellation?.Cancel();if(audio.HasTrack)audio.SuspendForDeviceLoss();else audio.Stop();audio.CancelPreparedNext();SetPausedTileTrack(audio.IsPaused&&audio.HasTrack?current:null);foreach(var track in tracks)track.IsPlaying=false;
   deviceBlocked=false;disconnectedWindow?.Close();openingTrack=false;pendingSeek=null;PlayButton.IsEnabled=true;
   OutputMemory.Restore(preferences,mode,device);preferences.Mode=mode;preferences.Device=device;preferences.ChannelOffset=channelOffset;preferences.ActiveProfileId=null;
   controlsReady=false;VolumeSlider.Value=preferences.Volume*100;controlsReady=true;UpdateVolumeLabels();equalizer?.Close();comparisonWindow?.Close();
  }
  if(multichannel is not null)preferences.MultichannelMode=ChannelLayout.Mode(multichannel);
  preferences.ReplayGainMode=ReplayGain.NormalizeMode(replayMode);preferences.ReplayGainPreventClipping=preventClipping;
  if(analyzeMissing is bool analyze)preferences.ReplayGainAnalyzeMissing=analyze;
  if(current is not null)BeginLoudnessAnalysis(current);
  audio.UpdateDsp(preferences);ProfileButton.Content=ProfileLabel()+" ▾";SavePreferences();UpdateOutputLabels();SetPlayIcon();
  if(different)StatusText.Text=Localizer.T("Выход выбран. Нажми Play для продолжения.");
 }
 async void ContextPlay_Click(object sender,RoutedEventArgs e){if(TrackGrid.SelectedItem is Track track)await StartTrackAsync(track,true);}
 void ContextFavorite_Click(object sender,RoutedEventArgs e){if(TrackGrid.SelectedItem is Track track)ToggleFavorite(track);}
 void ContextRemove_Click(object sender,RoutedEventArgs e)
 {
  if(TrackGrid.SelectedItem is not Track track)return;
  var before=tracks.ToArray();var queueBefore=queue.ToArray();
  if(track==current){playCancellation?.Cancel();audio.Stop();current=null;UpdateOutputLabels();}
  queue.Remove(track);QueueList.ItemsSource=null;QueueList.ItemsSource=queue;tracks.Remove(track);RememberCollectionAction("удаление трека из списка",before,queueBefore);Renumber();UpdateCounts();SavePreferences();StatusText.Text=explorerSession?Localizer.Phrase("Трек убран из списка. Файл сохранён.","Track removed from the list. The file was kept."):Localizer.Phrase("Трек убран из библиотеки. Файл сохранён.","Track removed from the library. The file was kept.");SetPlayIcon();
 }
 void SavePreferences()
 {
  OutputMemory.Save(preferences);
  if(!explorerSession){preferences.Paths=tracks.Select(t=>t.ImportPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();preferences.Folders=folders.ToList();}
  var displayed=tracks.Select(t=>t.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase);
  preferences.Favorites=preferences.Favorites.Where(path=>!displayed.Contains(path)).Concat(tracks.Where(t=>t.IsFavorite).Select(t=>t.Identity)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  try{Library.Save(preferences);}catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.T("Не удалось сохранить библиотеку: ")+ex.Message;}
 }
 void Window_KeyDown(object sender,KeyEventArgs e)
 {
  if(e.Key==Key.Escape && navigationMoving is not null){StopNavigationDrag();Mouse.Capture(null);e.Handled=true;return;}
  if(e.Key==Key.Z && Keyboard.Modifiers==ModifierKeys.Control && !IsTextEditing(e.OriginalSource as DependencyObject)){e.Handled=UndoCollectionAction();return;}
  if(HandleFullscreenKey(e.Key)){e.Handled=true;return;}
  if(Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift) && e.Key==Key.P){OpenPlaylist_Click(this,new());e.Handled=true;return;}
  if(Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift) && e.Key==Key.S){SavePlaylist_Click(this,new());e.Handled=true;return;}
  if(Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.B){PromptBookmark(audio.Position);e.Handled=true;return;}
  if(e.Key==Key.M && Keyboard.Modifiers==ModifierKeys.Control){EnterMiniPlayer();e.Handled=true;return;}
  if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){SearchBox.Focus();SearchBox.SelectAll();e.Handled=true;return;}
  if(e.Key==Key.O && Keyboard.Modifiers==ModifierKeys.Control){AddFiles_Click(this,new());e.Handled=true;return;}
  if(e.Key==Key.O && Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){AddFolder_Click(this,new());e.Handled=true;return;}
  if(e.OriginalSource is TextBox || e.Key==Key.Space && e.OriginalSource is Button)return;
  if(e.OriginalSource==InspectorArtist || e.OriginalSource==InspectorGenre)return;
  if(e.Key==Key.Space){Play_Click(this,new());e.Handled=true;}
  else if(e.Key==Key.Right && Keyboard.Modifiers==ModifierKeys.Control){Next_Click(this,new());e.Handled=true;}
  else if(e.Key==Key.Left && Keyboard.Modifiers==ModifierKeys.Control){Previous_Click(this,new());e.Handled=true;}
 }
 void Minimize_Click(object sender,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
 void Maximize_Click(object sender,RoutedEventArgs e){if(fullscreen){ExitFullscreen();return;}ChangeWindowGeometry(()=>{WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;RootSurface.UpdateLayout();FitTrackColumns();RootSurface.UpdateLayout();});}
 void Close_Click(object sender,RoutedEventArgs e)=>Close();
 async void Window_Closing(object? sender,CancelEventArgs e){StopVoice();if(!closeSourceReady && (audio.SourceReadDelayed || transportSettling)){e.Cancel=true;if(closingAfterRead)return;closingAfterRead=true;StatusText.Text=Localizer.T("Завершаю чтение перед закрытием…");await audio.QuiesceSourceAsync();closeSourceReady=true;Close();return;}PersistSession();PersistQueue(true);sessionStore.FlushAsync().GetAwaiter().GetResult();queueStore.FlushAsync().GetAwaiter().GetResult();closing=true;homeNetwork.Stop();missingWindow?.End();offlineLyrics?.EndSession();DisposePlayer();SavePreferences();}
 public void DisposePlayer(){StopVoice();voiceTimeout?.Stop();voiceResultTimeout?.Stop();StopReleaseChecks();StopMissingArtworkFilter();CancelExplorerExpansion();CloseLyrics();themeTransitionGeneration++;themeTransitionPendingApply=false;ClearThemeTransition();taskNoticeDelay.Stop();tasksWindow?.Close();libraryHealthWindow?.Close();relocationCancellation?.Cancel();CaptureListeningPosition();listeningHistory.Changed-=RefreshHistoryRows;smartDateTimer.Stop();smartPlaylistsWindow?.Close();settingsBackupWindow?.Close();diagnosticsWindow?.Close();inspectorArtworkCancellation?.Cancel();StopLibraryWatching();tagEditor?.Close();libraryFolderCancellation.Cancel();artworkWindow?.Close();audioPathWindow?.Close();DisposePresentation();playCancellation?.Cancel();timer.Stop();searchTimer.Stop();saveTimer.Stop();backdropResize.Stop();loudnessCancellation.Cancel();coverViewer?.Close();equalizer?.Close();profilesWindow?.Close();comparisonWindow?.Close();disconnectedWindow?.Close();deviceWatcher?.Dispose();try{audio.Dispose();playbackJournal.FlushAsync().GetAwaiter().GetResult();listeningHistory.FlushAsync().GetAwaiter().GetResult();}catch(Exception ex){App.Log(ex);}}
 public async Task VerifyUiAsync(IEnumerable<string> fixtures,string directory)
 {
  await InitializeLibraryAsync(fixtures);
  if(tracks.Count!=6)throw new Exception("Import count mismatch: "+tracks.Count);
  SearchBox.Text="192000";ApplySearch();if(view!.Cast<Track>().Count()!=1)throw new Exception("Search mismatch");
  SearchBox.Text="";SetCategory("hires","Hi-Res");if(view!.Cast<Track>().Count()!=4)throw new Exception("Hi-Res filter mismatch");
  SetCategory("all","Все треки");ToggleFavorite(tracks[0]);SetCategory("favorites","Избранное");if(view!.Cast<Track>().Count()!=1)throw new Exception("Favorites mismatch");
  SetCategory("all","Все треки");var saved=Library.Load();if(saved.Paths.Count!=6 || saved.Favorites.Count!=1)throw new Exception("Persistence mismatch");
  VolumeSlider.Value=50;if(preferences.Volume!=.5 || VolumeText.Text!="50%")throw new Exception("Volume UI mismatch");Mute_Click(this,new());if(preferences.Volume!=0)throw new Exception("Mute UI mismatch");Mute_Click(this,new());if(preferences.Volume!=.5)throw new Exception("Mute restoration failed");VolumeSlider.Value=100;
  var eq=new EqualizerWindow(preferences,DspChanged,()=> (audio.HeadroomDb,audio.ClippedSamples));eq.Verify(directory);eq.Close();SavePreferences();
  saved=Library.Load();if(saved.Volume!=1 || !saved.EqualizerEnabled || !saved.EqualizerPresets.ContainsKey("Проверка") || Math.Abs(saved.EqualizerStereoWidth-1.1)>1e-10 || Math.Abs(saved.EqualizerPresets["Проверка"].StereoWidth-1.1)>1e-10)throw new Exception("DSP persistence failed");
  var outputDialog=new OutputSettings(preferences);if(outputDialog.Background is not SolidColorBrush bg || bg.Color.R>40 || bg.Color.G>40 || bg.Color.B>40)throw new Exception("Output dialog is not dark");outputDialog.RenderPreview(Path.Combine(directory,"output-settings.png"));outputDialog.Close();
  preferences.EqualizerEnabled=false;preferences.EqualizerBands=new double[18];preferences.EqualizerStereoWidth=1;preferences.EqualizerPresets.Remove("Проверка");DspChanged();SavePreferences();
  TrackGrid.SelectedItem=tracks[2];RenderPreview(Path.Combine(directory,"studio-tested.png"));
  await WaitVisibleThumbnailsAsync();RenderPreview(Path.Combine(directory,"studio-tested.png"));
  await File.WriteAllTextAsync(Path.Combine(directory,"ui-verification.json"),"{\"passed\":true,\"import\":true,\"search\":true,\"hiresFilter\":true,\"favorites\":true,\"persistence\":true,\"volume\":true,\"mute\":true,\"equalizer\":true,\"presetSave\":true,\"darkOutputDialog\":true,\"preview\":true}");
 }
 public void RenderPreview(string file,double width=1140,double height=790)
 {
  Width=width;Height=height;ApplyResponsiveLayout(width);RootSurface.Measure(new Size(width,height));RootSurface.Arrange(new Rect(0,0,width,height));RootSurface.UpdateLayout();
  FitTrackColumns();RootSurface.UpdateLayout();RefreshBackdrop();
  var bitmap=new RenderTargetBitmap((int)width,(int)height,96,96,PixelFormats.Pbgra32);bitmap.Render(RootSurface);
  var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var output=File.Create(file);png.Save(output);
 }
 internal async Task WaitVisibleThumbnailsAsync()
 {
  if(view is null)return;
  if(preferences.AlbumView)await Task.WhenAll(albums.Take(24).Select(a=>a.Artwork.EnsureThumbnailAsync()));
  await Task.WhenAll(view.Cast<Track>().Where(t=>TrackGrid.ItemContainerGenerator.ContainerFromItem(t) is DataGridRow).Select(t=>t.EnsureThumbnailAsync()));
  RootSurface.UpdateLayout();
 }
 void ApplyResponsiveLayout(double width)
 {
  if(width<=0)return;bool compact=width<1000,narrow=width<850;
  bool expanded = fullscreen || WindowState == WindowState.Maximized;
  bool enlargedWindowCover = !compact && !preferences.ShowHeaderLogo && !expanded;
  bool alignCoverToTop = !compact && !preferences.ShowHeaderLogo;
  InspectorColumn.MinWidth=compact?205:280;
  InspectorColumn.MaxWidth=enlargedWindowCover?760:520;
  double inspectorShare = enlargedWindowCover ? .415 : compact ? .29 : .28;
  InspectorColumn.Width=new GridLength(Math.Clamp(width*inspectorShare,InspectorColumn.MinWidth,InspectorColumn.MaxWidth));
  // With the logo hidden, the left side of the title bar has room for the cover.
  var bodyHost = (FrameworkElement?)neutralBody ?? BodyGrid;
  Grid.SetRow(bodyHost,alignCoverToTop?0:1);
  Grid.SetRowSpan(bodyHost,alignCoverToTop?4:3);
  double inspectorTop = !alignCoverToTop ? 0 : WindowState==WindowState.Maximized && !fullscreen ? 27 : 30;
  InspectorPanel.Margin = new Thickness(0,inspectorTop,0,InspectorPanel.Margin.Bottom);
  InspectorStack.Margin=new Thickness(compact?18:16,alignCoverToTop?0:compact?20:16,compact?18:16,16);
  double libraryInset = compact ? 20 : expanded ? 56 : enlargedWindowCover ? 30 : 18;
  for (int i = 0; i < NavigationPanel.Children.Count; i++)
  {
   double gap = i == NavigationPanel.Children.Count - 1 ? 0 : compact ? 3 : 8;
   ((FrameworkElement)NavigationPanel.Children[i]).Margin = new Thickness(0,0,gap,0);
  }
  LibraryPanel.Margin=new Thickness(libraryInset,(compact?20:12)+(alignCoverToTop?TitleBarRow.Height.Value:0),compact?20:18,14);
  
  // Keep all window controls inside the title bar even with a long profile name.
  bool compactTitle=width<1100;
  TitleBarGrid.Margin=new Thickness(compactTitle?10:23,0,8,0);
  MainBrandName.Width=compactTitle?89:110;HeaderWordmarks.Resize(DairProLogoHost,compactTitle);
  ProfileButton.MaxWidth=compactTitle?80:140;ProfileButton.Margin=new Thickness(0,0,compactTitle?5:12,0);
  VolumeSlider.Width=compactTitle?54:102;VolumeText.Width=compactTitle?30:38;TitleVolumeGroup.Margin=new Thickness(0,0,compactTitle?4:13,0);
  MinimizeButton.Width=MaximizeButton.Width=CloseButton.Width=compactTitle?40:47;
  double libraryHorizontalMargin=libraryInset+(compact?20:18);
  LayoutAlbums(Math.Max(1,width-InspectorColumn.Width.Value-libraryHorizontalMargin));
  ViewTitle.FontSize=compact?22:24;InspectorTitle.FontSize=compact?18:21;
  LibraryCaption.Text=Localizer.T(compact?"К О Л Л Е К Ц И Я":"Л О К А Л Ь Н А Я   К О Л Л Е К Ц И Я");
  bool stackedSearch=width-InspectorColumn.Width.Value-libraryHorizontalMargin<550;
  var searchParent=stackedSearch?FilterSearchGrid:LibraryHeader;
  if(SearchSurface.Parent!=searchParent){((Grid)SearchSurface.Parent).Children.Remove(SearchSurface);searchParent.Children.Add(SearchSurface);}
  SearchColumn.Width=new GridLength(0);SearchHeaderColumn.Width=new GridLength(stackedSearch?0:224+Math.Clamp(width-InspectorColumn.Width.Value-libraryHorizontalMargin-550,0,34));
  Grid.SetRow(SearchSurface,stackedSearch?1:0);Grid.SetColumn(SearchSurface,stackedSearch?0:1);Grid.SetColumnSpan(SearchSurface,stackedSearch?2:1);
  SearchSurface.Margin=new Thickness(0,stackedSearch?9:0,stackedSearch?0:8,0);
  FilterSearchGrid.Margin=new Thickness(0,10,0,preferences.AlbumView?10:7);
  CountLabel.Margin=new Thickness(0,0,0,10);
  bool stackedSignal=InspectorColumn.Width.Value-(compact?36:32)<240;
  if(SignalGrid.RowDefinitions.Count!=(stackedSignal?6:3)){SignalGrid.RowDefinitions.Clear();for(int i=0;i<(stackedSignal?6:3);i++)SignalGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});}
  SignalLabelColumn.Width=new GridLength(stackedSignal?0:72);
  for(int i=0;i<SignalGrid.Children.Count;i++)
  {var child=(FrameworkElement)SignalGrid.Children[i];Grid.SetColumn(child,stackedSignal?0:i%2);Grid.SetRow(child,stackedSignal?i:i/2);Grid.SetColumnSpan(child,stackedSignal?2:1);child.Margin=new Thickness(0,0,0,stackedSignal?(i%2==0?3:10):(i<4?7:0));}
  PlaybackRow.Height=new GridLength(compact?179:111);
  StatusText.FontSize=compact?9:10;StatusText.LineHeight=compact?12:14;StatusText.MaxHeight=compact?54:70;
  PlayerPanel.Margin=new Thickness(compact?18:16,compact?8:5,compact?18:16,compact?6:5);
  PlayerPanel.RowDefinitions[0].Height=compact?GridLength.Auto:new GridLength(1,GridUnitType.Star);
  Grid.SetColumn(NowPlayingPanel,0);Grid.SetColumnSpan(NowPlayingPanel,compact?2:1);
  Grid.SetRow(TransportPanel,compact?1:0);Grid.SetColumn(TransportPanel,compact?0:1);Grid.SetColumnSpan(TransportPanel,compact?3:1);
  TransportPanel.Margin=new Thickness(0,compact?6:11,0,compact?-20:-24);
  UpdateFooterLyricSpacing(compact);TransportPanel.RowDefinitions[3].Height=new GridLength(36);
  PlayerPanel.ColumnDefinitions[2].Width=compact?GridLength.Auto:new GridLength(1,GridUnitType.Star);
  TransportColumn.MinWidth=compact?0:280;TransportColumn.Width=compact?new GridLength(1,GridUnitType.Star):new GridLength(Math.Clamp((width-34)*.42,280,720));
  FooterDevicePanel.Visibility=width<1400?Visibility.Collapsed:Visibility.Visible;
  FooterDevicePanel.MaxWidth=width<1200?125:170;
 }
 void FitTrackColumns()
 {
  if(TrackGrid.ActualWidth<250)return;bool compact=TrackGrid.ActualWidth<490;
  TrackGrid.Tag=compact;
  TrackGrid.Columns[0].Width=compact?26:32;TrackGrid.Columns[1].Width=60;
  TrackGrid.Columns[3].Visibility=compact?Visibility.Collapsed:Visibility.Visible;TrackGrid.Columns[4].Width=54;
  double titleWidth=TrackGrid.ActualWidth-(compact?26:32)-60-(compact?0:119)-54-18;
  // Keep Format in its maximized position; let Time use most of the free space
  // to its right, while leaving a margin before the vertical scrollbar.
  double trailingGap=(fullscreen || WindowState==WindowState.Maximized) && !compact?Math.Clamp(titleWidth-200,0,119):0;
  double timeOffset=Math.Min(96,trailingGap);
  TrackGrid.Columns[3].Width=119+timeOffset;
  TrackGrid.Columns[2].MinWidth=95;TrackGrid.Columns[2].Width=Math.Max(95,titleWidth-trailingGap);
 }
}






