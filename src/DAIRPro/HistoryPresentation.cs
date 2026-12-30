using System.Collections.ObjectModel;
using System.IO;
using System.Text.RegularExpressions;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace DAIRPro;

internal sealed class HistoryRow(ListeningEntry entry,Track artwork):INotifyPropertyChanged
{
 internal ListeningEntry Entry {get;private set;}=entry;
 public Track Artwork {get;}=artwork;
 internal Track SearchRecord {get;}=new(){Path=entry.Path,Title=entry.Title,Artist=entry.Artist,Album=entry.Album,DurationSeconds=entry.Duration,Format=artwork.Format};
 public string Title=>Entry.Title;
 public string ArtistAlbum=>string.IsNullOrWhiteSpace(Entry.Album)?Entry.Artist:Entry.Artist+" · "+Entry.Album;
 public string WhenLabel=>Entry.When.ToLocalTime().ToString("dd.MM.yyyy · HH:mm");
 public string PositionLabel=>Entry.Completed?"Прослушано":Library.Time(Entry.Position)+" / "+Library.Time(Entry.Duration);
 PlaybackIndicatorState indicator;
 public bool IsPlaying=>indicator.IsPlaying;
 public bool IsActiveTile=>indicator.IsActiveTile;
 public bool IsPausedTile=>indicator.IsPausedTile;
 internal void SetPlaybackActivity(bool playing,bool paused)=>indicator.Set(playing,paused,name=>PropertyChanged?.Invoke(this,new(name)));
 internal void Update(ListeningEntry value){if(Entry==value)return;Entry=value;PropertyChanged?.Invoke(this,new(null));}
 public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class MainWindow
{
 bool historyVisible,historyBusy;string historySavedQuery="",historySavedTitle="";
 readonly ObservableCollection<HistoryRow> historyRows=[];
 readonly Dictionary<string,HistoryRow> historyById=[];
 readonly Dictionary<string,Track> historyArtwork=new(StringComparer.OrdinalIgnoreCase);
 HistoryRow? playingHistoryRow;
 public static readonly DependencyProperty HistoryCoverSizeProperty=DependencyProperty.Register(nameof(HistoryCoverSize),typeof(double),typeof(MainWindow),new PropertyMetadata(52d));
 public double HistoryCoverSize{get=>(double)GetValue(HistoryCoverSizeProperty);set=>SetValue(HistoryCoverSizeProperty,value);}
 void InitializeHistory()
 {
  HistoryGrid.ItemsSource=historyRows;listeningHistory.Changed+=RefreshHistoryRows;HistorySurface.SizeChanged+=(_,_)=>FitHistoryLayout();
  HistoryGrid.PreviewMouseRightButtonDown+=(_,e)=>{if(FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject) is {} row && row.Item is HistoryRow item)HistoryGrid.SelectedItem=item;};
  InitializePlayingRevealInput();UpdateHistoryActions();
 }
 void FitHistoryLayout(){bool compact=HistorySurface.ActualHeight<180;HistoryCoverSize=compact?42:52;HistoryGrid.RowHeight=compact?54:82;HistoryGrid.HeadersVisibility=compact?DataGridHeadersVisibility.None:DataGridHeadersVisibility.Column;}
 void History_Click(object sender,RoutedEventArgs e){if(historyVisible)return;CancelAlbumFlight();ShowListeningHistory();AnimateSection(HistorySurface);}
 void ShowListeningHistory()
 {
  HideWave();CaptureListeningPosition();bool entering=!historyVisible;
  if(entering){historySavedQuery=SearchBox.Text;historySavedTitle=ViewTitle.Text;historyVisible=true;SearchBox.Clear();}
  RefreshHistoryRows();UpdateHistoryPresentation();
  if(entering && audio.HasTrack && listeningHistory.ActiveId is {} id && historyById.TryGetValue(id,out var active) && historyRows.Contains(active)){HistoryGrid.SelectedItem=active;HistoryGrid.ScrollIntoView(active);}
  else if(HistoryGrid.SelectedItem is null && historyRows.Count>0){HistoryGrid.SelectedItem=historyRows[0];HistoryGrid.ScrollIntoView(historyRows[0]);}
 }
 void HideHistory()
 {
  if(!historyVisible)return;historyVisible=false;HistorySurface.Visibility=Visibility.Collapsed;HistoryButton.Background=Brushes.Transparent;
  ViewTitle.Text=historySavedTitle;SearchPlaceholder.Text=Localizer.T("Поиск по коллекции");SearchBox.Text=historySavedQuery;
  TrackGrid.Visibility=preferences.AlbumView?Visibility.Collapsed:Visibility.Visible;CountLabel.Visibility=preferences.AlbumView?Visibility.Collapsed:Visibility.Visible;
  var selected=(Brush)FindResource("Line");HiResButton.Background=category=="hires"?selected:Brushes.Transparent;FavButton.Background=category=="favorites"?selected:Brushes.Transparent;
  AllButton.Background=category=="all" && !preferences.AlbumView && !librarySession?selected:Brushes.Transparent;AlbumsButton.Background=preferences.AlbumView && !librarySession?selected:Brushes.Transparent;
  UpdateCounts();LibraryActivityText.Visibility=LibraryActivityText.Text.Length>0?Visibility.Visible:Visibility.Collapsed;RefreshHistoryActivity();
 }
 void UpdateHistoryPresentation()
 {
  HistorySurface.Visibility=historyVisible?Visibility.Visible:Visibility.Collapsed;SyncNavigationSelection();
  if(!historyVisible){UpdateWavePresentation();return;}
  ViewTitle.Text=Localizer.T("История");SearchPlaceholder.Text=Localizer.T("Поиск по истории");
  TrackGrid.Visibility=AlbumSurface.Visibility=EmptyState.Visibility=CountLabel.Visibility=LibraryFolderBar.Visibility=LibraryActivityText.Visibility=Visibility.Collapsed;
  foreach(var button in new[]{AllButton,AlbumsButton,HiResButton,FavButton,LibraryButton})button.Background=Brushes.Transparent;
 }
 void RefreshHistoryRows()
 {
  if(!historyVisible || closing)return;
  var ids=listeningHistory.Entries.Select(e=>e.Id).ToHashSet();foreach(var id in historyById.Keys.Where(id=>!ids.Contains(id)).ToArray())historyById.Remove(id);
  var identities=listeningHistory.Entries.Select(e=>e.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var id in historyArtwork.Keys.Where(id=>!identities.Contains(id)).ToArray())historyArtwork.Remove(id);
  string? selection=(HistoryGrid.SelectedItem as HistoryRow)?.Entry.Id;var query=MusicSearch.Parse(SearchBox.Text.Trim());
  var wanted=new List<HistoryRow>();
  foreach(var entry in listeningHistory.Entries.Reverse())
  {
   if(!historyById.TryGetValue(entry.Id,out var row))
   {
    if(!historyArtwork.TryGetValue(entry.Identity,out var artwork))historyArtwork[entry.Identity]=artwork=new Track{Path=entry.Path,CuePath=entry.CuePath,TrackNumber=entry.TrackNumber,Title=entry.Title,Artist=entry.Artist,Album=entry.Album,DurationSeconds=entry.Duration,Format=System.IO.Path.GetExtension(entry.Path).TrimStart('.').ToUpperInvariant()};
    historyById[entry.Id]=row=new(entry,artwork);
   }
   row.Update(entry);if(query.Matches(row.SearchRecord) && MatchesHistoryFilters(entry))wanted.Add(row);
  }
  // Position-only updates leave the items and scroll offset untouched.
  if(!historyRows.SequenceEqual(wanted))
  {
   var keep=wanted.ToHashSet();for(int i=historyRows.Count-1;i>=0;i--)if(!keep.Contains(historyRows[i]))historyRows.RemoveAt(i);
   for(int i=0;i<wanted.Count;i++){if(i<historyRows.Count && ReferenceEquals(historyRows[i],wanted[i]))continue;int old=historyRows.IndexOf(wanted[i]);if(old>=0)historyRows.Move(old,i);else historyRows.Insert(i,wanted[i]);}
   HistoryGrid.SelectedItem=historyRows.FirstOrDefault(r=>r.Entry.Id==selection)??historyRows.FirstOrDefault();
  }
  HistorySummary.Text=SearchBox.Text.Length==0 && HistoryDateFilter.SelectedIndex==0 && string.IsNullOrWhiteSpace(HistoryArtistFilter.Text)?(Localizer.Language=="en"?$"{historyRows.Count} entries · last 1,000 plays":$"{historyRows.Count} записей · последние 1000 запусков"):(Localizer.Language=="en"?$"Found: {historyRows.Count} of {listeningHistory.Entries.Count}":$"Найдено: {historyRows.Count} из {listeningHistory.Entries.Count}");
  HistoryEmpty.Visibility=historyRows.Count==0?Visibility.Visible:Visibility.Collapsed;
  HistoryEmptyTitle.Text=Localizer.T(listeningHistory.Entries.Count==0?"История пока пуста":"Нет подходящих записей");HistoryEmptyHint.Text=Localizer.T(listeningHistory.Entries.Count==0?"Запусти музыку — прослушанные треки появятся здесь":"Попробуй другое название, исполнителя или альбом");
  UpdateHistoryActions();RefreshHistoryActivity();
 }
 void RefreshHistoryActivity()
 {
  HistoryRow? next=null;
  // Match the exact active listening-session ID, not its shared artwork/path.
  if(historyVisible && !openingTrack && audio.HasTrack && (audio.IsPlaying||audio.IsPaused) && current is not null && audio.ActiveTrack?.Identity.Equals(current.Identity,StringComparison.OrdinalIgnoreCase)==true && listeningHistory.ActiveId is {} id && historyById.TryGetValue(id,out var row) && row.Entry.Identity.Equals(current.Identity,StringComparison.OrdinalIgnoreCase))next=row;
  if(!ReferenceEquals(next,playingHistoryRow)){playingHistoryRow?.SetPlaybackActivity(false,false);playingHistoryRow=next;}
  next?.SetPlaybackActivity(audio.IsPlaying,audio.IsPaused);
 }
 void UpdateHistoryActions(){bool selected=HistoryGrid.SelectedItem is HistoryRow;HistoryResumeButton.IsEnabled=HistoryRestartButton.IsEnabled=HistoryAlbumButton.IsEnabled=selected && !historyBusy;HistoryClearButton.IsEnabled=listeningHistory.Entries.Count>0 && !historyBusy;}
 void History_SelectionChanged(object sender,SelectionChangedEventArgs e){UpdateHistoryActions();if(historyVisible && current is null && HistoryGrid.SelectedItem is HistoryRow row)UpdateInspector(row.Artwork);}
 async Task PlaySelectedHistoryAsync(bool resume=false)
 {
  if(historyBusy || HistoryGrid.SelectedItem is not HistoryRow row)return;historyBusy=true;UpdateHistoryActions();
  try{var result=await PlayHistoryAsync(row.Entry,resume);if(result.Started)UpdateOutputLabels();else StatusText.Text=result.Message;if(historyVisible && listeningHistory.ActiveId is {} id && historyById.TryGetValue(id,out var active)){HistoryGrid.SelectedItem=active;HistoryGrid.ScrollIntoView(active);}}
  catch(Exception ex){App.Log(ex);StatusText.Text=ex.Message;}
  finally{historyBusy=false;UpdateHistoryActions();}
 }
 async void HistoryResume_Click(object sender,RoutedEventArgs e)=>await PlaySelectedHistoryAsync(true);
 async void HistoryRestart_Click(object sender,RoutedEventArgs e)=>await PlaySelectedHistoryAsync(false);
 async void History_DoubleClick(object sender,MouseButtonEventArgs e){if(FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject) is not null){e.Handled=true;await PlaySelectedHistoryAsync();}}
 async void History_KeyDown(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;await PlaySelectedHistoryAsync();}}
 internal bool MatchesHistoryFilters(ListeningEntry entry)
 {
  string artist=HistoryArtistFilter.Text.Trim();if(artist.Length>0 && !entry.Artist.Contains(artist,StringComparison.CurrentCultureIgnoreCase))return false;
  var day=entry.When.ToLocalTime().Date;var today=DateTime.Now.Date;
  return HistoryDateFilter.SelectedIndex switch{1=>day==today,2=>day>=today.AddDays(-6) && day<=today,3=>day>=today.AddDays(-29) && day<=today,4=>HistoryDatePicker.SelectedDate is not DateTime selected || day==selected.Date,_=>true};
 }
 void HistoryFilter_Changed(object sender,RoutedEventArgs e)
 {
  if(HistoryDatePicker is null || HistoryDateFilter is null || HistoryArtistFilter is null)return;
  HistoryDatePicker.Visibility=HistoryDateFilter.SelectedIndex==4?Visibility.Visible:Visibility.Collapsed;if(historyVisible)RefreshHistoryRows();
 }
 void HistoryFilters_Click(object sender,RoutedEventArgs e)=>HistoryFiltersPopup.IsOpen=!HistoryFiltersPopup.IsOpen;
 void HistoryFilterReset_Click(object sender,RoutedEventArgs e){HistoryArtistFilter.Clear();HistoryDatePicker.SelectedDate=null;HistoryDateFilter.SelectedIndex=0;}
 async void HistoryAlbum_Click(object sender,RoutedEventArgs e)=>await OpenHistoryAlbumAsync();
 // Resolve the original source/version rather than guessing by album title.
 // Restrict the disk search to this album's directory and numbered disc folders.
 static List<Track> ReadHistoryAlbum(ListeningEntry entry)
 {
  string source=entry.CuePath??entry.Path;
  if(!File.Exists(source)||!File.Exists(entry.Path))throw new FileNotFoundException("File unavailable",source);
  var original=Library.ReadTracks(source).ToList();
  var target=original.FirstOrDefault(t=>t.Identity.Equals(entry.Identity,StringComparison.OrdinalIgnoreCase));
  if(target is null)return [];
  if(target.CuePath is not null)return original.Where(t=>AlbumKey(t)==AlbumKey(target)).ToList();
  string folder=AlbumVersions.Directory(target);
  var paths=Library.ScanFolder(folder,false).Append(source).ToList();
  foreach(var disc in Directory.EnumerateDirectories(folder).Where(d=>Regex.IsMatch(Path.GetFileName(d),@"^(?:CD|Disc|Disk|Диск)[\s._-]*\d+$",RegexOptions.IgnoreCase)))
   paths.AddRange(Library.ScanFolder(disc,false));
  var found=ReadInputTracks(paths).Where(t=>AlbumKey(t)==AlbumKey(target)).ToList();
  if(!found.Any(t=>t.Identity.Equals(target.Identity,StringComparison.OrdinalIgnoreCase)))found.Add(target);
  return found;
 }
 internal Task<bool> OpenHistoryAlbumAsync()
 {
  if(HistoryGrid.SelectedItem is not HistoryRow row)return Task.FromResult(false);
  return OpenAlbumForEntryAsync(row.Entry,()=>historyVisible && ReferenceEquals(HistoryGrid.SelectedItem,row));
 }
 internal Task<bool> OpenCurrentAlbumAsync()
 {
  if(current is not {} track)return Task.FromResult(false);
  var tab=ActiveNavigationTab();
  var entry=new ListeningEntry("",DateTimeOffset.UtcNow,track.Path,track.CuePath,track.TrackNumber,track.Title,track.Artist,track.Album,track.DurationSeconds,0,false);
  return OpenAlbumForEntryAsync(entry,()=>ReferenceEquals(current,track) && ReferenceEquals(ActiveNavigationTab(),tab));
 }
 async Task<bool> OpenAlbumForEntryAsync(ListeningEntry selected,Func<bool> stillRequested)
 {
  if(historyBusy || importing || closing)return false;
  historyBusy=true;UpdateHistoryActions();
  try
  {
   var entry=ResolveHistoryEntry(selected);string identity=entry.Identity;
   var track=tracks.FirstOrDefault(t=>t.Identity.Equals(identity,StringComparison.OrdinalIgnoreCase));
   // Existing full album stays instant. A standalone/history-started record can
   // be expanded from its own source without changing playback or the queue.
   if(track is null || (explorerSession && !librarySession || tracks.Count(t=>AlbumKey(t)==AlbumKey(track))<=1) && File.Exists(entry.CuePath??entry.Path))
   {
    var loaded=await Task.Run(()=>ReadHistoryAlbum(entry));
    if(closing || !stillRequested())return false;
    if(track is null && !loaded.Any(t=>t.Identity.Equals(identity,StringComparison.OrdinalIgnoreCase))){StatusText.Text=Localizer.Phrase("Альбом не найден. Проверь файл или CUE.","Album not found. Check the file or CUE.");return false;}
    var unknown=loaded.Where(t=>!tracks.Any(x=>x.Identity.Equals(t.Identity,StringComparison.OrdinalIgnoreCase))).ToArray();
    // Do not insert out-of-root items into the active watched library. An
    // explicit Open Album action may instead browse them in the collection.
    if(unknown.Length>0 && librarySession)ExitLibrarySession();
    var favorites=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);
    var known=tracks.Select(t=>t.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase);var additions=new List<Track>();
    foreach(var item in unknown)
    {
     if(!known.Add(item.Identity))continue;
     var member=current?.Identity.Equals(item.Identity,StringComparison.OrdinalIgnoreCase)==true?current:item;
     member.IsFavorite=favorites.Contains(member.Identity);additions.Add(member);
    }
    if(additions.Count>0)tracks.AddRange(additions);
    track=tracks.FirstOrDefault(t=>t.Identity.Equals(identity,StringComparison.OrdinalIgnoreCase));
   }
   if(track is null)return false;
   CancelExplorerExpansion();HideHistory();CancelAlbumFlight();ForgetAlbumReturn();compactAlbumTracks=false;SearchBox.Clear();
   if(missingArtworkOnly)StopMissingArtworkFilter();
   SetCategory("all","Коллекция");SetAlbumView(true);RefreshAlbums();
   if(!albumByTrack.TryGetValue(identity,out var album)){StatusText.Text=Localizer.Phrase("Альбом не найден в текущем списке.","Album not found in the current list.");return false;}
   var version=album.Versions.FirstOrDefault(v=>v.Tracks.Any(t=>t.Identity.Equals(identity,StringComparison.OrdinalIgnoreCase)));if(version is not null)album.SelectedVersion=version;
   AlbumList.SelectedItem=album;selectedAlbum=album;OpenAlbumTracks();AlbumTracks.SelectedItem=album.Tracks.FirstOrDefault(t=>t.Identity.Equals(identity,StringComparison.OrdinalIgnoreCase));
   CancelPendingPlayingReveal();
   if(AlbumTracks.SelectedItem is Track target)AlbumTracks.ScrollIntoView(target);return true;
  }
  catch(FileNotFoundException){StatusText.Text=Localizer.Phrase("Файл недоступен. Подключи диск или проверь путь.","File unavailable. Connect the drive or check the location.");return false;}
  catch(DirectoryNotFoundException){StatusText.Text=Localizer.Phrase("Папка альбома недоступна.","Album folder unavailable.");return false;}
  catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.Phrase("Не удалось открыть альбом: ","Could not open album: ")+ex.Message;return false;}
  finally{historyBusy=false;UpdateHistoryActions();}
 }
 void HistoryClear_Click(object sender,RoutedEventArgs e){listeningHistory.Clear();StatusText.Text=Localizer.T("История очищена. Музыкальные файлы сохранены.");}
}
