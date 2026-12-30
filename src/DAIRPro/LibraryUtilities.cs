using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;

namespace DAIRPro;
public sealed class TrackBookmark
{
 public string Id {get;set;}=Guid.NewGuid().ToString("N");public string TrackId {get;set;}="";public string Name {get;set;}="";public double Seconds {get;set;}
 public string Time=>Library.Time(Seconds);
}
internal static class ExplorerSelection
{
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern int SHParseDisplayName(string name,IntPtr bind,out IntPtr pidl,uint attributes,out uint actual);
 [DllImport("shell32.dll")]static extern IntPtr ILFindLastID(IntPtr pidl);
 [DllImport("shell32.dll")]static extern int SHOpenFolderAndSelectItems(IntPtr folder,uint count,[MarshalAs(UnmanagedType.LPArray,SizeParamIndex=1)]IntPtr[] children,uint flags);
 internal static void Show(string path)
 {
  if(!File.Exists(path))throw new FileNotFoundException("Файл не найден.",path);
  IntPtr file=IntPtr.Zero,folder=IntPtr.Zero;
  try{Marshal.ThrowExceptionForHR(SHParseDisplayName(Path.GetFullPath(path),IntPtr.Zero,out file,0,out _));Marshal.ThrowExceptionForHR(SHParseDisplayName(Path.GetDirectoryName(Path.GetFullPath(path))!,IntPtr.Zero,out folder,0,out _));Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(folder,1,[ILFindLastID(file)],0));}
  finally{if(file!=IntPtr.Zero)Marshal.FreeCoTaskMem(file);if(folder!=IntPtr.Zero)Marshal.FreeCoTaskMem(folder);}
 }
}
public partial class MainWindow
{
 readonly CancellationTokenSource utilitiesCancellation=new();FlacCheckWindow? integrityWindow;
 Window UtilityOwner=>miniPlayer is null?this:miniPlayer;
 void InitializeLibraryUtilities()
 {
  preferences.Bookmarks??=[];
  preferences.Bookmarks.RemoveAll(b=>!double.IsFinite(b.Seconds) || b.Seconds<0);
  SourceInitialized+=(_,_)=>{HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(MediaCommandHook);if(!audio.UsesTestOutput)InitializeWindowsMedia();};
  AddButton.ContextMenu.Items.Add(new Separator());
  var open=new MenuItem{Header=Localizer.T("Открыть плейлист…"),InputGestureText="Ctrl+Shift+P"};open.Click+=OpenPlaylist_Click;AddButton.ContextMenu.Items.Add(open);
  var save=new MenuItem{Header=Localizer.T("Сохранить текущий список…"),InputGestureText="Ctrl+Shift+S"};save.Click+=SavePlaylist_Click;AddButton.ContextMenu.Items.Add(save);
  AddButton.ContextMenu.Opened+=(_,_)=>save.IsEnabled=view?.Cast<Track>().Any()==true;
  AddTrackUtilities(TrackGrid,()=>TrackGrid.SelectedItem as Track);AddTrackUtilities(AlbumTracks,()=>AlbumTracks.SelectedItem as Track);AddTrackUtilities(QueueList,()=>QueueList.SelectedItem as Track);
  AlbumList.PreviewMouseRightButtonDown+=(_,e)=>{if(FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is ListBoxItem row)AlbumList.SelectedItem=row.DataContext;};
  var albumMenu=new ContextMenu();var showTracks=new MenuItem{Header=Localizer.T("Треки и версии альбома…")};showTracks.Click+=(_,_)=>OpenAlbumTracks();albumMenu.Items.Add(showTracks);var checkAlbum=new MenuItem{Header=Localizer.T("Проверить FLAC альбома…")};checkAlbum.Click+=(_,_)=>{if(AlbumList.SelectedItem is AlbumCard album)CheckFlac(album.Tracks);};albumMenu.Items.Add(checkAlbum);
  albumMenu.Opened+=(_,_)=>{showTracks.IsEnabled=AlbumList.SelectedItem is AlbumCard;checkAlbum.IsEnabled=AlbumList.SelectedItem is AlbumCard album && album.Tracks.Any(IsFlac);};AlbumList.ContextMenu=albumMenu;
  AttachBookmarkMenu(SeekBar);
 }
 static bool IsFlac(Track t)=>Path.GetExtension(t.Path).Equals(".flac",StringComparison.OrdinalIgnoreCase);
 void AddTrackUtilities(FrameworkElement control,Func<Track?> selected)
 {
  var menu=control.ContextMenu??=new ContextMenu();if(menu.Items.Count>0)menu.Items.Add(new Separator());
  var show=new MenuItem{Header=Localizer.T("Показать файл в проводнике")};show.Click+=(_,_)=>{if(selected() is Track t)ShowFile(t);};
  var check=new MenuItem{Header=Localizer.T("Проверить FLAC…")};check.Click+=(_,_)=>{if(selected() is Track t)CheckFlac([t]);};menu.Items.Add(show);menu.Items.Add(check);var passport=new MenuItem{Header=Localizer.T("Паспорт трека…")};passport.Click+=async(_,_)=>{if(selected() is Track t)await ShowTrackPassportAsync(t);};menu.Items.Add(passport);
  menu.Opened+=(_,_)=>{passport.IsEnabled=selected() is not null;show.IsEnabled=selected() is Track t && File.Exists(t.Path);check.IsEnabled=selected() is Track f && IsFlac(f);};
  if(control is ListBox list)list.PreviewMouseRightButtonDown+=(_,e)=>{if(FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is ListBoxItem row && !list.SelectedItems.Contains(row.DataContext))list.SelectedItem=row.DataContext;};
 }
 void ShowFile(Track track){try{ExplorerSelection.Show(track.Path);}catch(Exception ex){App.Log(ex);MessageBox.Show(UtilityOwner,ex.Message,"Проводник",MessageBoxButton.OK,MessageBoxImage.Information);}}
 async void OpenPlaylist_Click(object sender,RoutedEventArgs e)
 {
  var dialog=new OpenFileDialog{Title=Localizer.T("Открыть плейлист"),Filter="Плейлисты|*.m3u8;*.m3u"};if(dialog.ShowDialog(UtilityOwner)!=true)return;
  try{var result=await LoadPlaylistAsync(dialog.FileName);if(result.Issues.Count>0)ShowUtilityText("Плейлист · пропущенные записи",string.Join(Environment.NewLine,result.Issues));}
  catch(OperationCanceledException){}catch(Exception ex){App.Log(ex);MessageBox.Show(UtilityOwner,ex.Message,"Не удалось открыть плейлист",MessageBoxButton.OK,MessageBoxImage.Information);}
 }
 internal async Task<PlaylistResult> LoadPlaylistAsync(string path)
 {
  await shellOpenGate.WaitAsync(utilitiesCancellation.Token);
  try{
   while(importing && importCompleted is not null)await importCompleted.Task;
   importing=true;importCompleted=new(TaskCreationOptions.RunContinuationsAsynchronously);
   var result=await Task.Run(()=>PlaylistFile.Read(path,new Dictionary<string,string>(preferences.RelocatedPaths,StringComparer.OrdinalIgnoreCase)),utilitiesCancellation.Token);if(closing)return result;
   playCancellation?.Cancel();audio.Stop();current=null;openingTrack=false;pendingSeek=null;ResetWaveform();
   var favoriteIds=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var t in result.Tracks)t.IsFavorite=favoriteIds.Contains(t.Identity);
   ExitLibrarySession();explorerSession=true;tracks.Clear();tracks.AddRange(result.Tracks);queue=result.Tracks.ToList();RefreshQueue();Renumber();SearchBox.Text="";SetAlbumView(false);SetCategory("all","Коллекция");TrackGrid.SelectedItem=tracks.FirstOrDefault();
   if(tracks.Count==0){inspectorTrack=null;InspectorTitle.Text=Localizer.T("Выбери музыку");InspectorGenre.Text="";InspectorGenre.Visibility=Visibility.Collapsed;InspectorArtist.Text="";InspectorAlbum.Text="";SourceText.Text="";CoverImage.Source=null;backdrop=null;RefreshBackdrop();}
   PlayButton.IsEnabled=true;UpdateOutputLabels();SetPlayIcon();StatusText.Text=$"Плейлист · {tracks.Count} треков"+(result.Issues.Count>0?$" · пропущено: {result.Issues.Count}":"");return result;
  }finally{importing=false;importCompleted?.TrySetResult();shellOpenGate.Release();}
 }
 void SavePlaylist_Click(object sender,RoutedEventArgs e)
 {
  var list=CurrentPlaylistTracks();if(list.Count==0){StatusText.Text=Localizer.T("Сначала добавь музыку в список.");return;}
  var dialog=new SaveFileDialog{Title=Localizer.T("Сохранить текущий список"),Filter="Плейлист UTF-8|*.m3u8",DefaultExt=".m3u8",FileName="D’AIR Pro playlist.m3u8"};if(dialog.ShowDialog(UtilityOwner)!=true)return;
  try{PlaylistFile.Write(dialog.FileName,list);StatusText.Text=$"Сохранён плейлист · {list.Count} треков";}catch(Exception ex){App.Log(ex);MessageBox.Show(UtilityOwner,ex.Message,"Не удалось сохранить плейлист",MessageBoxButton.OK,MessageBoxImage.Information);}
 }
 List<Track> CurrentPlaylistTracks()=>preferences.AlbumView && compactAlbumTracks && selectedAlbum is not null?selectedAlbum.Tracks.ToList():view?.Cast<Track>().ToList()??[];
 void AttachBookmarkMenu(Slider slider)
 {
  double requested=0;var menu=new ContextMenu();slider.ContextMenu=menu;
  slider.PreviewMouseRightButtonDown+=(_,e)=>requested=slider.Minimum+Math.Clamp(e.GetPosition(slider).X/Math.Max(1,slider.ActualWidth),0,1)*(slider.Maximum-slider.Minimum);
  menu.Opened+=(_,_)=>{
   menu.Items.Clear();bool available=current is not null && (audio.HasTrack || openingTrack);if(!available){menu.Items.Add(new MenuItem{Header=Localizer.T("Сначала открой трек"),IsEnabled=false});return;}
   var add=new MenuItem{Header=Localizer.T("Добавить закладку в ")+Library.Time(requested)+"…"};add.Click+=(_,_)=>PromptBookmark(requested);menu.Items.Add(add);
   var marks=BookmarksFor(current!).ToArray();if(marks.Length>0){menu.Items.Add(new Separator());foreach(var b in marks){var item=new MenuItem{Header=b.Time+" · "+b.Name};item.Click+=(_,_)=>{SafeSeek(b.Seconds);SeekBar.Value=b.Seconds;SyncMiniPlayer();};menu.Items.Add(item);}menu.Items.Add(new Separator());}
   var manage=new MenuItem{Header=Localizer.T("Управлять закладками…"),IsEnabled=marks.Length>0};manage.Click+=(_,_)=>ManageBookmarks();menu.Items.Add(manage);
   AddSegmentMenu(menu,requested);
  };
 }
 IEnumerable<TrackBookmark> BookmarksFor(Track track)=>preferences.Bookmarks.Where(b=>b.TrackId.Equals(track.Identity,StringComparison.OrdinalIgnoreCase)).OrderBy(b=>b.Seconds);
 internal TrackBookmark StoreBookmark(Track track,double seconds,string name)
 {
  if(!double.IsFinite(seconds))throw new ArgumentException("Некорректное время закладки.");
  double duration=double.IsFinite(track.DurationSeconds)?Math.Max(0,track.DurationSeconds):0;
  var bookmark=new TrackBookmark{TrackId=track.Identity,Seconds=Math.Clamp(seconds,0,duration),Name=string.IsNullOrWhiteSpace(name)?"Момент "+Library.Time(seconds):name.Trim()};preferences.Bookmarks.Add(bookmark);SavePreferences();return bookmark;
 }
 void PromptBookmark(double seconds)
 {
  if(current is not Track track)return;string? label=PromptName("Добавить закладку · "+Library.Time(seconds),"Момент "+Library.Time(seconds));if(label is null)return;StoreBookmark(track,seconds,label);StatusText.Text=Localizer.T("Закладка сохранена · ")+Library.Time(seconds);
 }
 string? PromptName(string title,string initial)
 {
  var dialog=new StudioDialog{Title=title,Owner=UtilityOwner,Width=410,Height=180,ResizeMode=ResizeMode.NoResize};var stack=new StackPanel{Margin=new Thickness(20)};var box=new TextBox{Text=initial,MaxLength=160,Margin=new Thickness(0,0,0,16)};stack.Children.Add(box);var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};var cancel=new Button{Content=Localizer.T("Отмена"),IsCancel=true,Margin=new Thickness(0,0,8,0)};var save=new Button{Content=Localizer.T("Сохранить"),IsDefault=true};save.Click+=(_,_)=>dialog.DialogResult=true;row.Children.Add(cancel);row.Children.Add(save);stack.Children.Add(row);dialog.Content=stack;dialog.Loaded+=(_,_)=>{box.Focus();box.SelectAll();};return dialog.ShowDialog()==true?box.Text:null;
 }
 void ManageBookmarks()
 {
  if(current is not Track track)return;var dialog=new StudioDialog{Title=Localizer.T("Закладки · ")+track.Title,Owner=UtilityOwner,Width=520,Height=370,MinWidth=420,MinHeight=270};var panel=new DockPanel{Margin=new Thickness(20)};var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
  var list=new ListBox{DisplayMemberPath="Name"};void Refresh()=>list.ItemsSource=BookmarksFor(track).Select(b=>new BookmarkRow(b)).ToList();list.DisplayMemberPath=nameof(BookmarkRow.Label);Refresh();panel.Children.Add(list);
  foreach(string label in new[]{"Перейти","Переименовать","Удалить"}){var button=new Button{Content=Localizer.T(label),Margin=new Thickness(6,0,0,0)};buttons.Children.Add(button);button.Click+=(_,_)=>{if(list.SelectedItem is not BookmarkRow selected)return;var mark=selected.Bookmark;if(label=="Перейти"){if(current?.Identity==track.Identity)SafeSeek(mark.Seconds);}else if(label=="Удалить"){preferences.Bookmarks.Remove(mark);SavePreferences();Refresh();}else{string? name=PromptName("Переименовать закладку",mark.Name);if(name is not null){mark.Name=name.Trim();SavePreferences();Refresh();}}};}
  dialog.Content=panel;dialog.ShowDialog();
 }
 sealed record BookmarkRow(TrackBookmark Bookmark){public string Label=>Bookmark.Time+" · "+Bookmark.Name;}
 void ShowUtilityText(string title,string text){var dialog=new StudioDialog{Title=title,Owner=UtilityOwner,Width=650,Height=390,MinWidth=420,MinHeight=240,Content=new TextBox{Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(16)}};dialog.ShowDialog();}
 void CheckFlac(IEnumerable<Track> selection)
 {
  if(integrityWindow is not null){integrityWindow.Activate();return;}
  var paths=selection.Where(IsFlac).Select(t=>t.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();if(paths.Length==0)return;
  integrityWindow=new(paths){Owner=UtilityOwner};integrityWindow.Closed+=(_,_)=>integrityWindow=null;integrityWindow.Show();
 }
 void DisposeLibraryUtilities(){utilitiesCancellation.Cancel();integrityWindow?.Close();mediaControls?.Dispose();mediaControls=null;}
}
