using System.IO;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace DAIRPro;


internal static class LocalRadio
{
 internal static IReadOnlyList<Track> Build(Track seed,IEnumerable<Track> library,IReadOnlyDictionary<string,float[]> vectors)
 {
  if(!vectors.TryGetValue(seed.Identity,out var reference))return [];
  var identities=new HashSet<string>(StringComparer.OrdinalIgnoreCase){seed.Identity};
  return library.Where(t=>!t.IsUnavailable&&identities.Add(t.Identity)&&vectors.ContainsKey(t.Identity))
   .Select(t=>(Track:t,Score:WaveEngine.Similarity(reference,vectors[t.Identity])))
   .Where(t=>double.IsFinite(t.Score)).OrderByDescending(t=>t.Score)
   .ThenBy(t=>t.Track.Identity,StringComparer.OrdinalIgnoreCase).Take(70).Select(t=>t.Track).ToArray();
 }
}

public partial class MainWindow
{

 bool waveTestVectors;
 readonly Dictionary<string,float[]> waveVectors=new(StringComparer.OrdinalIgnoreCase);
 CancellationTokenSource? waveScan;
 Task? waveWorker;
 int waveRevision,radioRevision=-1, waveScanned,waveTotal,waveFailed,waveDecoderUnavailable;
 string? waveError;
 Track? scanSeed;
 RadioInput? radioSeedInput;
 readonly record struct RadioInput(string Identity,bool Unavailable);
 IReadOnlyList<Track> radioMatches=[];
 internal int RadioBuilds{get;private set;}
 IReadOnlyList<Track> RadioMatches(Track seed)
 {
  var key=new RadioInput(seed.Identity,seed.IsUnavailable);
  if(radioSeedInput==key&&radioRevision==waveRevision&&radioMatches.All(t=>!t.IsUnavailable))return radioMatches;
  radioSeedInput=key;radioRevision=waveRevision;RadioBuilds++;return radioMatches=LocalRadio.Build(seed,tracks,waveVectors);
 }
 void StopWaveScan(){try{waveScan?.Cancel();}catch(ObjectDisposedException){}waveScan=null;scanSeed=null;}
 void EnsureWaveScan(Track seed)
 {
  if(waveTestVectors){scanSeed=seed;return;}if(!WaveEngine.Available){waveVectors.Clear();
#if DAIRPRO_PRIVATE
   waveError=Localizer.Phrase("Личная модель не подключена. Сначала настройте внешний локальный MERIT через Configure-PrivateMerit.ps1; автоматической загрузки нет.","Private model not configured. Configure local external MERIT with Configure-PrivateMerit.ps1; nothing is downloaded automatically.");
#else
   waveError=Localizer.Phrase($"Модель {WaveEngine.Name} не подключена. Поместите проверенные файлы в {WaveEngine.RelativeModelFolder}.",$"{WaveEngine.Name} model not installed. Place verified files in {WaveEngine.RelativeModelFolder}.");
#endif
   return;}
  if(scanSeed?.Identity==seed.Identity)return;
  // A new reference already indexed does not interrupt the current library scan.
  if(waveScan is not null&&waveVectors.ContainsKey(seed.Identity)){scanSeed=seed;return;}
  var previous=waveWorker;StopWaveScan();var cts=new CancellationTokenSource();waveScan=cts;scanSeed=seed;
  waveError=null;waveScanned=waveFailed=waveDecoderUnavailable=0;waveVectors.Clear();waveRevision++;
  var snapshot=new[]{seed}.Concat(tracks).Where(t=>!t.IsUnavailable).DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).Select(t=>t.MetadataCopy()).ToArray();
  waveTotal=snapshot.Length;
  waveWorker=Task.Run(async()=>{
   if(previous is not null)try{await previous.ConfigureAwait(false);}catch{}
   var token=cts.Token;
   var cached=new List<(string Identity,float[] Vector)>();var missing=new List<(Track Track,string Key)>();
   int failed=0,scanned=0,missingDecoder=0;
   async Task Report(string? error=null)
   {
    var rows=cached.ToArray();cached.Clear();int done=scanned,errors=failed,decoderMissing=missingDecoder;
    if(token.IsCancellationRequested)return;
    await Dispatcher.InvokeAsync(()=>{if(waveScan!=cts)return;foreach(var row in rows)waveVectors[row.Identity]=row.Vector;waveScanned=done;waveFailed=errors;waveDecoderUnavailable=decoderMissing;waveError=error;waveRevision++;if(waveVisible)RefreshWave();},System.Windows.Threading.DispatcherPriority.Background);
   }
   try{
    using var engine=new WaveEngine();
    foreach(var track in snapshot)
    {
     token.ThrowIfCancellationRequested();
     try{string key=WaveEngine.Key(track);if(WaveEngine.TryRead(key) is float[] vector){cached.Add((track.Identity,vector));scanned++;}else missing.Add((track,key));}
     catch(IOException){failed++;}catch(UnauthorizedAccessException){failed++;}
     if(cached.Count>=128)await Report().ConfigureAwait(false);
    }
    await Report().ConfigureAwait(false);
    if(missing.Count>0)engine.EnsureSessions();
    foreach(var item in missing)
    {
     token.ThrowIfCancellationRequested();
     // Do not drain laptop battery. Resume on mains power.
     while(WaveEngine.OnBattery())await Task.Delay(1500,token).ConfigureAwait(false);
     try{var vector=await engine.AnalyzeAsync(item.Track,item.Key,token).ConfigureAwait(false);cached.Add((item.Track.Identity,vector));scanned++;}
     catch(OperationCanceledException){throw;}
     catch(FfmpegUnavailableException ex){failed++;missingDecoder++;App.Log(new IOException("Wave skipped: "+item.Track.Path,ex));}
     catch(Exception ex) when(ex is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException or FormatException or TagLib.CorruptFileException or TagLib.UnsupportedFormatException or System.Runtime.InteropServices.COMException){failed++;App.Log(new IOException("Wave skipped: "+item.Track.Path,ex));}
     if(cached.Count>=4||cached.Count>0&&item.Track.Identity==seed.Identity)await Report().ConfigureAwait(false);
    }
    await Report().ConfigureAwait(false);
   }catch(OperationCanceledException){}
    catch(Exception ex){await Report(Localizer.Phrase("Анализ остановлен: ","Analysis stopped: ")+ex.Message).ConfigureAwait(false);}
   finally{cts.Dispose();}
  });
 }

 void InitializeLocalRadio()
 {
  tracks.CollectionChanged+=(_,_)=>{StopWaveScan();radioSeedInput=null;waveRevision++;radioMatches=[];};Closed+=(_,_)=>StopWaveScan();
  void Add(ContextMenu menu,Func<Track?> selection)
  {
   var item=new MenuItem{Header=Localizer.T("Волна по треку")};item.Click+=async(_,_)=>{if(selection() is Track seed)await StartLocalRadioAsync(seed);};menu.Items.Add(item);
  }
  Add(TrackGrid.ContextMenu,()=>TrackGrid.SelectedItem as Track);Add(AlbumTracks.ContextMenu,()=>AlbumTracks.SelectedItem as Track);
  WaveList.ContextMenu=new ContextMenu();Add(WaveList.ContextMenu,()=>WaveList.SelectedItem as Track);
  WaveList.PreviewMouseRightButtonDown+=(_,e)=>{if(FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is ListBoxItem row)WaveList.SelectedItem=row.DataContext;};
 }
 internal void InitializeAlbumWaveMenu()
 {
  var submenu=new MenuItem{Header=Localizer.T("Волна по треку")};submenu.Items.Add(new MenuItem{Header=Localizer.T("Подготовка…"),IsEnabled=false});AlbumList.ContextMenu.Items.Add(new Separator());AlbumList.ContextMenu.Items.Add(submenu);
  submenu.SubmenuOpened+=(_,_)=>PopulateAlbumWaveMenu(submenu);
  AlbumList.ContextMenu.Opened+=(_,_)=>{submenu.IsEnabled=AlbumList.SelectedItem is AlbumCard;if(submenu.IsEnabled)PopulateAlbumWaveMenu(submenu);};
 }
 internal void PopulateAlbumWaveMenu(MenuItem submenu)
 {
  submenu.Items.Clear();if(AlbumList.SelectedItem is not AlbumCard album)return;foreach(var track in album.Tracks){var item=new MenuItem{Header=track.Title,Tag=track,ToolTip=track.Artist};item.Click+=async(_,_)=>await StartLocalRadioAsync(track);submenu.Items.Add(item);}if(submenu.Items.Count==0)submenu.Items.Add(new MenuItem{Header=Localizer.T("В альбоме нет треков"),IsEnabled=false});
 }
 internal async Task<bool> StartLocalRadioAsync(Track seed)
 {
  if(importing || committingArtwork || editingTags || openingTrack){StatusText.Text=Localizer.T("Дождись завершения текущей операции.");return false;}
  if(!waveVisible||scanSeed?.Identity!=seed.Identity)ShowWave(seed);var candidates=RadioMatches(seed);if(candidates.Count==0){ShowWave(seed);StatusText.Text=waveError??Localizer.Phrase("Сначала дождитесь анализа звучания.","Wait for audio analysis first.");return false;}
  bool keepPlaying=audio.IsPlaying && current is not null && current.Identity.Equals(seed.Identity,StringComparison.OrdinalIgnoreCase) && audio.ActiveTrack?.Identity.Equals(seed.Identity,StringComparison.OrdinalIgnoreCase)==true;
  var previous=queue.ToArray();queue=[keepPlaying?current!:seed,..candidates];shuffled=false;repeatMode=0;ShuffleButton.Foreground=(System.Windows.Media.Brush)FindResource("Muted");RepeatButton.Foreground=(System.Windows.Media.Brush)FindResource("Muted");RepeatButton.ToolTip=Localizer.T("Повтор выключен");RefreshQueue();
  if(keepPlaying){audio.CancelPreparedNext();PrepareFollowingTrack();}
  else {await StartTrackAsync(seed,false);if(!ReferenceEquals(current,seed) || !audio.IsPlaying){queue=previous.ToList();RefreshQueue();PrepareFollowingTrack();return false;}}
  if(waveVisible){waveSeed=seed;RefreshWave();InterfaceMotion.RevealRows(WaveList,preferences);}if(WaveButton.Content is UIElement waveIcon)InterfaceMotion.Pulse(waveIcon,preferences,1.08);StatusText.Text=Localizer.Language=="en"?$"Local radio · {candidates.Count} similar {(candidates.Count==1?"track":"tracks")}":$"Локальное радио · {candidates.Count} похожих треков";PersistQueue();return true;
 }
 bool waveVisible;string waveSavedQuery="",waveSavedTitle="";Track? waveSeed;IReadOnlyList<Track> waveCandidates=[];
 void Wave_Click(object sender,RoutedEventArgs e){if(waveVisible)return;CancelAlbumFlight();ShowWave();AnimateSection(WaveSurface);InterfaceMotion.RevealRows(WaveList,preferences);}
 internal void ShowWave(Track? seed=null)
 {
  if(historyVisible)HideHistory();
  if(!waveVisible){waveSeed=seed??(audio.HasTrack && current is not null?current:(preferences.AlbumView?AlbumTracks.SelectedItem as Track:TrackGrid.SelectedItem as Track)??current);waveSavedQuery=SearchBox.Text;waveSavedTitle=ViewTitle.Text;waveVisible=true;SearchBox.Clear();}
  if(seed is not null)waveSeed=seed;
  RefreshWave();UpdateWavePresentation();
 }
 void HideWave()
 {
  if(!waveVisible)return;StopWaveScan();waveVisible=false;WaveSurface.Visibility=Visibility.Collapsed;WaveButton.Background=System.Windows.Media.Brushes.Transparent;ViewTitle.Text=waveSavedTitle;SearchPlaceholder.Text=Localizer.T("Поиск по коллекции");SearchBox.Text=waveSavedQuery;
  TrackGrid.Visibility=preferences.AlbumView?Visibility.Collapsed:Visibility.Visible;CountLabel.Visibility=preferences.AlbumView?Visibility.Collapsed:Visibility.Visible;UpdateCounts();
 }
 void UpdateWavePresentation()
 {
  if(WaveSurface is null || !waveVisible)return;WaveSurface.Visibility=Visibility.Visible;SyncNavigationSelection();ViewTitle.Text=Localizer.T("Волна");SearchPlaceholder.Text=Localizer.T("Поиск по волне");
  TrackGrid.Visibility=AlbumSurface.Visibility=EmptyState.Visibility=CountLabel.Visibility=LibraryFolderBar.Visibility=LibraryActivityText.Visibility=Visibility.Collapsed;HistorySurface.Visibility=Visibility.Collapsed;
  foreach(var button in new[]{AllButton,AlbumsButton,HiResButton,FavButton,LibraryButton,HistoryButton})button.Background=System.Windows.Media.Brushes.Transparent;
 }
 void RefreshWave()
 {
  if(!waveVisible)return;if(waveSeed is not null)EnsureWaveScan(waveSeed);waveCandidates=waveSeed is null?[]:RadioMatches(waveSeed);var query=MusicSearch.Parse(SearchBox.Text.Trim());var visible=waveCandidates.Where(query.Matches).ToArray();if(WaveList.ItemsSource is not IEnumerable<Track> old||!old.SequenceEqual(visible)){var selected=WaveList.SelectedItem as Track;WaveList.ItemsSource=visible;if(selected is not null&&visible.Contains(selected))WaveList.SelectedItem=selected;}
  WaveSummary.Text=waveSeed is null?Localizer.Phrase("Трек не выбран","No track selected"):Localizer.Language=="en"?$"Based on: {waveSeed.Title} · {waveSeed.Artist} · similar tracks: {waveCandidates.Count}":$"По треку: {waveSeed.Title} · {waveSeed.Artist} · похожих треков: {waveCandidates.Count}";
  WaveSummary.Text+=waveSeed is null?"":" · "+WaveEngine.Name; WaveSummary.Text+=waveSeed is null?"":waveError is not null?" · "+waveError:$" · {waveScanned+waveFailed}/{waveTotal}"+(waveFailed>0?Localizer.Phrase($" · пропущено: {waveFailed}",$" · skipped: {waveFailed}"):"")+(waveScanned+waveFailed<waveTotal&&WaveEngine.OnBattery()?Localizer.Phrase(" · пауза от батареи"," · paused on battery"):"");if(waveDecoderUnavailable>0)WaveSummary.Text+=Localizer.Phrase($" · FFmpeg нужен для {waveDecoderUnavailable} пропущенных (необязательно)",$" · Optional FFmpeg needed for {waveDecoderUnavailable} skipped");WaveEmpty.Visibility=visible.Length==0?Visibility.Visible:Visibility.Collapsed;WaveEmpty.Text=waveSeed is null?Localizer.T("Выбери или включи трек, чтобы увидеть похожие записи"):waveCandidates.Count==0?(waveError??(waveTotal>0&&waveScanned+waveFailed>=waveTotal?Localizer.Phrase("Анализ завершён. Похожих записей нет.","Analysis complete. No similar tracks."):Localizer.Phrase($"Анализ звучания: {waveScanned}/{waveTotal} · пропущено: {waveFailed}",$"Audio analysis: {waveScanned}/{waveTotal} · skipped: {waveFailed}"))):Localizer.Phrase("Поиск не дал результатов","No search results");WavePlayButton.IsEnabled=waveSeed is not null && waveCandidates.Count>0;bool selectedRadio=waveSeed is not null&&waveCandidates.Count>0&&queue.Select(t=>t.Identity).SequenceEqual(new[]{waveSeed.Identity}.Concat(waveCandidates.Select(t=>t.Identity)),StringComparer.OrdinalIgnoreCase);WavePlayButton.Content=selectedRadio?Localizer.Phrase("Волна включена","Radio enabled"):Localizer.T("Включить волну");WavePlayButton.ToolTip=selectedRadio?Localizer.Phrase("Очередь состоит из похожих треков.","Queue contains similar tracks."):null;
 }
  async void WavePlay_Click(object sender,RoutedEventArgs e)
 {
  if(waveSeed is null)return;
  WavePlayButton.IsEnabled=false;WavePlayButton.Content=Localizer.Phrase("Включаем…","Starting…");
  try{
   if(await StartLocalRadioAsync(waveSeed)){WavePlayButton.Content=Localizer.Phrase("Волна включена","Radio enabled");WavePlayButton.ToolTip=Localizer.Phrase("Текущий трек продолжает играть, далее — похожие треки из очереди.","Current track keeps playing, followed by similar queued tracks.");}
   else{WavePlayButton.Content=Localizer.T("Включить волну");WavePlayButton.ToolTip=StatusText.Text;}
  }finally{WavePlayButton.IsEnabled=waveSeed is not null&&waveCandidates.Count>0;}
 }
 async System.Threading.Tasks.Task PlayWaveSelectionAsync(){if(WaveList.SelectedItem is not Track track || waveSeed is null)return;queue=[waveSeed,..waveCandidates];RefreshQueue();await StartTrackAsync(track,false);PersistQueue();}
 async void Wave_DoubleClick(object sender,System.Windows.Input.MouseButtonEventArgs e){if(FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is not null)await PlayWaveSelectionAsync();}
 async void Wave_KeyDown(object sender,System.Windows.Input.KeyEventArgs e){if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;await PlayWaveSelectionAsync();}}
}
