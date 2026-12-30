using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace DAIRPro;

public partial class MainWindow
{
 bool librarySession;string displayedLibraryFolder="";CancellationTokenSource? libraryOpenCancellation;
 readonly CancellationTokenSource libraryFolderCancellation=new();
 internal Func<string?>? LibraryFolderPickerForTest;
 void InitializeFolderLibrary()
 {
  preferences.LibraryMusicFolder??="";preferences.LibraryMusicFolders??=[];
  var browser=new MenuItem{Header=Localizer.Phrase("Проводник…","File browser…")};browser.Click+=(_,_)=>OpenFileBrowser();AddButton.ContextMenu.Items.Insert(0,browser);
  var menu=new ContextMenu();LibraryButton.ContextMenu=menu;
  var choose=new MenuItem{Header=Localizer.T("Выбрать папку библиотеки…")};choose.Click+=async(_,_)=>await PickLibraryFolderAsync();menu.Items.Add(choose);
  var roots=new MenuItem{Header=Localizer.T("Папки библиотеки…")};roots.Click+=async(_,_)=>await ManageLibraryRootsAsync();menu.Items.Add(roots);
  var refresh=new MenuItem{Header=Localizer.T("Обновить библиотеку")};refresh.Click+=async(_,_)=>await OpenLibraryFolderAsync(preferences.LibraryMusicFolder);menu.Items.Add(refresh);
  menu.Opened+=(_,_)=>{choose.IsEnabled=!importing;refresh.IsEnabled=!importing && preferences.LibraryMusicFolder.Length>0;};
  PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape && importing && libraryOpenCancellation is {IsCancellationRequested:false}){e.Handled=true;libraryOpenCancellation.Cancel();}};
  RefreshLibraryTab();
 }
 void SetLibraryActivity(string text)
 {LibraryActivityText.Text=text;LibraryActivityText.Visibility=text.Length==0 || historyVisible?Visibility.Collapsed:Visibility.Visible;}
 async void Library_Click(object sender,RoutedEventArgs e)
 {
  if(ShowingCollectionContent && librarySession && preferences.AlbumView && category=="all" && !compactAlbumTracks)return;
  if(importing){StatusText.Text=Localizer.T("Дождись завершения добавления.");return;}
  HideWave();HideHistory();if(librarySession){var frame=compactAlbumTracks?CaptureAlbumMotion(AlbumHeaderArtwork):null;ReturnToLibraryAlbums();InterfaceMotion.Fade(AlbumList,preferences,.76,210);AnimateAlbumCover(frame,false);return;}
  CancelAlbumFlight();
  if(string.IsNullOrWhiteSpace(preferences.LibraryMusicFolder))await PickLibraryFolderAsync();
  else await OpenLibraryFolderAsync(preferences.LibraryMusicFolder);
  AnimateSection(AlbumSurface);if(!compactAlbumTracks)InterfaceMotion.RevealRows(AlbumList,preferences);
 }
 async Task PickLibraryFolderAsync()
 {
  if(importing){StatusText.Text=Localizer.T("Дождись завершения добавления.");return;}
  string? folder;
  if(audio.UsesTestOutput && LibraryFolderPickerForTest is not null)folder=LibraryFolderPickerForTest();
  else
  {
   var dialog=new OpenFolderDialog{Title=Localizer.T("Папка библиотеки D’AIR Pro"),Multiselect=false};
   if(Directory.Exists(preferences.LibraryMusicFolder))dialog.InitialDirectory=preferences.LibraryMusicFolder;
   folder=dialog.ShowDialog(UtilityOwner)==true?dialog.FolderName:null;
  }
  if(folder is null)return;
  await OpenLibraryFolderAsync(folder,true);
 }
 async void LibraryFolder_Choose(object sender,System.Windows.Input.MouseButtonEventArgs e){e.Handled=true;await PickLibraryFolderAsync();}
 async void LibraryFolder_Refresh(object sender,RoutedEventArgs e)=>await OpenLibraryFolderAsync(preferences.LibraryMusicFolder);
 void ExitLibrarySession()
 {
  CancelExplorerExpansion();bool wasLibrary=librarySession;librarySession=false;StopLibraryWatching();AddPendingHistoryTrack();
  if(wasLibrary)ForgetAlbumReturn();
  if(wasLibrary && category=="all")
  {
   ViewTitle.Text=Localizer.T("Коллекция");AllButton.Background=!preferences.AlbumView?(Brush)FindResource("Line"):Brushes.Transparent;
   AlbumsButton.Background=preferences.AlbumView?(Brush)FindResource("Line"):Brushes.Transparent;
  }
  if(wasLibrary)RefreshLibraryTab();else SyncNavigationSelection();
 }
 void RefreshLibraryTab()
 {
  SyncNavigationSelection();
  LibraryButton.ToolTip=librarySession && compactAlbumTracks?"Вернуться к альбомам библиотеки":preferences.LibraryMusicFolder.Length==0?"Выбрать папку с музыкой и запомнить её":"Открыть папку: "+preferences.LibraryMusicFolder+"\nПравый щелчок — изменить папку или обновить список";
  LibraryFolderBar.Visibility=librarySession?Visibility.Visible:Visibility.Collapsed;
  LibraryFolderText.Text=watchIndex?.Roots.Count>1?string.Join("  ·  ",watchIndex.Roots):displayedLibraryFolder;LibraryFolderText.ToolTip=displayedLibraryFolder+"\nНажми, чтобы выбрать другую папку";
  LibraryRefreshButton.IsEnabled=!importing;
  if(controlsReady && preferences.AlbumView && ShowingCollectionContent)LayoutAlbums(albumWidth);UpdateHistoryPresentation();
 }
 internal async Task<bool> OpenLibraryFolderAsync(string folder,bool remember=false)
 {
  if(importing){StatusText.Text=Localizer.T("Дождись завершения добавления.");return false;}
  bool entered=false,loading=false;
  using var cancellation=CancellationTokenSource.CreateLinkedTokenSource(libraryFolderCancellation.Token);var token=cancellation.Token;using var operation=BeginBackgroundOperation("Открытие библиотеки…",cancellation.Cancel);
  try
  {
   if(string.IsNullOrWhiteSpace(folder)){await PickLibraryFolderAsync();return false;}
   folder=LibraryWatchIndex.NormalizeRoot(folder);
   await shellOpenGate.WaitAsync(token);entered=true;if(closing)return false;
   if(librarySession && folder.Equals(displayedLibraryFolder,StringComparison.OrdinalIgnoreCase) && watchIndex is not null)
   {
    if(remember){preferences.LibraryMusicFolder=folder;SearchBox.Clear();SavePreferences();}
    if(category!="all")SetCategory("all","Библиотека");if(!preferences.AlbumView)SetAlbumView(true,false);RefreshLibraryTab();
    shellOpenGate.Release();entered=false;watchDebounce.Stop();SetLibraryActivity("Библиотека открыта · проверяю изменения в фоне…");
    if(watchRefreshingGeneration==watchGeneration && libraryRefreshTask is {} pending)await pending;
    await RefreshLibraryAutomaticallyAsync();return true;
   }
   importing=loading=true;libraryOpenCancellation=cancellation;importCompleted=new(TaskCreationOptions.RunContinuationsAsynchronously);RefreshLibraryTab();
   SetLibraryActivity("Открываю сохранённый индекс библиотеки…");
   var restored=await Task.Run(()=>{var roots=folder.Equals(preferences.LibraryMusicFolder,StringComparison.OrdinalIgnoreCase)?ConfiguredLibraryRoots():new List<string>{folder};var value=LibraryWatchIndex.LoadMany(roots,token);return (Index:value,Tracks:value.LoadedFromDisk?value.Tracks():null);},token);
   var index=restored.Index;List<Track> loaded;
   if(restored.Tracks is not null)loaded=restored.Tracks;
   else
   {
    SetLibraryActivity("Первое сканирование библиотеки · Esc — отменить");
    var progress=new Progress<LibraryScanProgress>(value=>
    {
     operation.Report(value.Total>0?$"Чтение библиотеки · {value.Checked:N0} / {value.Total:N0}":$"Поиск музыки · найдено {value.Found:N0}");
     if(!closing && !token.IsCancellationRequested && ReferenceEquals(libraryOpenCancellation,cancellation))
      SetLibraryActivity(value.Total>0?$"Читаю теги · {value.Checked:N0} / {value.Total:N0} · Esc — отменить":$"Ищу музыкальные файлы · найдено {value.Found:N0} · Esc — отменить");
    });
    loaded=await Task.Run(()=>{var rows=index.Scan(folder,token,progress);index.Save(folder,token);return rows;},token);
   }
   token.ThrowIfCancellationRequested();if(closing)return false;
   ShowLibrarySnapshot(folder,loaded,remember);StartLibraryWatching(folder,index);
   importing=loading=false;libraryOpenCancellation=null;importCompleted.TrySetResult();RefreshLibraryTab();
   shellOpenGate.Release();entered=false;
   if(index.LoadedFromDisk)
   {
    SetLibraryActivity("Индекс загружен · проверяю изменения в фоне…");watchDebounce.Stop();await RefreshLibraryAutomaticallyAsync();
   }
   else SetLibraryActivity(index.Failures>0?$"Библиотека открыта · не прочитано файлов: {index.Failures}":"");
   return true;
  }
  catch(OperationCanceledException){if(!closing)SetLibraryActivity("Сканирование отменено · список сохранён");return false;}
  catch(Exception ex){App.Log(ex);if(!closing){SetLibraryActivity("Не удалось открыть библиотеку · "+ex.Message);StatusText.Text=Localizer.T("Не удалось открыть папку библиотеки: ")+ex.Message;}return false;}
  finally
  {
   if(ReferenceEquals(libraryOpenCancellation,cancellation))libraryOpenCancellation=null;
   if(loading){importing=false;importCompleted?.TrySetResult();RefreshLibraryTab();}
   if(entered)shellOpenGate.Release();
  }
 }
 void ShowLibrarySnapshot(string folder,List<Track> loaded,bool remember)
 {
  var favoriteIds=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var track in loaded)track.IsFavorite=favoriteIds.Contains(track.Identity);
  // Cached metadata may be older than the playing track. Keep the live object
  // intact; only the subsequent filesystem reconciliation may refresh it.
  if(current is not null){int index=loaded.FindIndex(t=>t.Identity.Equals(current.Identity,StringComparison.OrdinalIgnoreCase));if(index>=0)loaded[index]=current;}
  explorerSession=true;librarySession=true;displayedLibraryFolder=folder;
  if(remember){preferences.LibraryMusicFolder=folder;preferences.LibraryMusicFolders=[folder];}
  tracks.ReplaceAll(loaded.OrderBy(t=>t.AlbumArtist.Length>0?t.AlbumArtist:t.Artist).ThenBy(t=>t.Album).ThenBy(t=>t.DiscNumber).ThenBy(t=>t.TrackNumber).ThenBy(t=>t.Title));
  ForgetAlbumReturn();compactAlbumTracks=false;SearchBox.Clear();SetCategory("all","Библиотека");SetAlbumView(true,false);RefreshLibraryTab();
  if(current is null)
  {
   TrackGrid.SelectedItem=tracks.FirstOrDefault();
   if((preferences.AlbumView?selectedAlbum?.Artwork:TrackGrid.SelectedItem as Track) is {} initial)UpdateInspector(initial);
   if(tracks.Count==0){inspectorTrack=null;InspectorTitle.Text=Localizer.T("Выбери трек");InspectorGenre.Text="";InspectorGenre.Visibility=Visibility.Collapsed;InspectorArtist.Text="";InspectorAlbum.Text="";SourceText.Text="—";CoverImage.Source=null;backdrop=null;RefreshBackdrop();ResetWaveform();}
  }
   SavePreferences();UpdateOutputLabels();SetPlayIcon();QueueRevealPlayingItem(true);StatusText.Text=Localizer.T("Библиотека")+" · "+Localizer.TrackCount(tracks.Count);
 }
}
