using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;

public sealed class SmartPlaylist
{
 public string Id{get;set;}=Guid.NewGuid().ToString("N");
 public string Name{get;set;}="";public string Query{get;set;}="";public string Root{get;set;}="";
 public override string ToString()=>Name;
}

internal sealed class SmartPlaylistsWindow:StudioDialog
{
 readonly IList<SmartPlaylist> playlists;readonly Action changed;readonly Func<SmartPlaylist,Task> open;
 readonly ListBox list=new(){MinWidth=145,BorderThickness=new(0),Background=Brushes.Transparent};
 internal readonly TextBox NameBox=new(){MaxLength=100},QueryBox=new(){MaxLength=1024};
 readonly TextBlock source=new(){TextWrapping=TextWrapping.Wrap},notice=new(){TextWrapping=TextWrapping.Wrap};
 SmartPlaylist? selected;readonly string newRoot;bool loading;
 internal SmartPlaylistsWindow(IList<SmartPlaylist> values,string query,string root,Action changed,Func<SmartPlaylist,Task> open)
 {
  playlists=values;newRoot=root;this.changed=changed;this.open=open;
  Title=Localizer.T("Умные плейлисты — D’AIR Pro");Width=760;Height=520;MinWidth=610;MinHeight=470;
  var layout=new DockPanel{Margin=new(20)};Content=layout;
  var footer=new StackPanel{Margin=new(0,14,0,0)};DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);footer.Children.Add(notice);
  var actions=new WrapPanel{Margin=new(0,10,0,0)};footer.Children.Add(actions);
  Button Add(string label,Action action){var b=new Button{Content=label,Padding=new(12,8,12,8),Margin=new(0,0,8,5)};b.Click+=(_,_)=>action();actions.Children.Add(b);return b;}
  Add("Новый",()=>{list.SelectedIndex=-1;selected=null;NameBox.Clear();QueryBox.Clear();ShowSource();});
  Add("Сохранить",Save);Button apply=null!;apply=Add("Открыть",()=>{if(selected is null || selected.Name!=NameBox.Text.Trim() || selected.Query!=QueryBox.Text.Trim()){notice.Text=Localizer.T("Сначала сохрани условия поиска.");return;}applyOpen();});
  async void applyOpen(){apply.IsEnabled=false;try{await open(selected!);notice.Text=Localizer.T("Плейлист открыт. Новые подходящие треки появятся автоматически.");}catch(Exception ex){notice.Text=ex.Message;}finally{apply.IsEnabled=true;}}
  Add("Удалить",()=>{if(selected is null)return;playlists.Remove(selected);selected=null;changed();Refresh();notice.Text=Localizer.T("Плейлист удалён. Музыкальные файлы сохранены.");});
  var grid=new Grid();grid.ColumnDefinitions.Add(new(){Width=new(180)});grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});layout.Children.Add(grid);grid.Children.Add(list);
  var fields=new StackPanel{Margin=new(18,0,0,0)};Grid.SetColumn(fields,1);grid.Children.Add(new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});Grid.SetColumn(grid.Children[^1],1);
  fields.Children.Add(new TextBlock{Text=Localizer.T("Название"),Margin=new(0,0,0,5)});fields.Children.Add(NameBox);
  fields.Children.Add(new TextBlock{Text=Localizer.T("Условия поиска"),Margin=new(0,16,0,5)});fields.Children.Add(QueryBox);
  fields.Children.Add(new TextBlock{Text="жанр:ambient bits:>=24\nдобавлено:30д · год:>=2024 · 24/192",Foreground=(Brush)FindResource("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new(0,10,0,12)});
  fields.Children.Add(source);fields.Children.Add(new TextBlock{Text=Localizer.T("Сохраняются условия, а не копии треков. Состав обновляется при изменениях библиотеки. Для старого индекса дата добавления может быть неизвестна."),TextWrapping=TextWrapping.Wrap,Foreground=(Brush)FindResource("Muted"),Margin=new(0,14,0,0)});
  list.SelectionChanged+=(_,_)=>{if(loading)return;selected=list.SelectedItem as SmartPlaylist;NameBox.Text=selected?.Name??"";QueryBox.Text=selected?.Query??"";ShowSource();};
  Refresh();NameBox.Text=Localizer.T("Новая подборка");QueryBox.Text=query;ShowSource();
 }
 void ShowSource()=>source.Text=Localizer.T("Источник: ")+(string.IsNullOrEmpty(selected?.Root??newRoot)?"текущий список коллекции":selected?.Root??newRoot);
 void Refresh(){loading=true;list.ItemsSource=null;list.ItemsSource=playlists.ToArray();list.SelectedItem=selected;loading=false;}
 internal void Save()
 {
  string name=NameBox.Text.Trim(),query=QueryBox.Text.Trim();if(name.Length==0 || query.Length==0){notice.Text=Localizer.T("Укажи название и условия поиска.");return;}
  if(playlists.Any(p=>p!=selected && p.Name.Equals(name,StringComparison.CurrentCultureIgnoreCase))){notice.Text=Localizer.T("Плейлист с таким названием уже есть.");return;}
  if(selected is null){selected=new(){Root=newRoot};playlists.Add(selected);}selected.Name=name;selected.Query=query;changed();Refresh();ShowSource();notice.Text=Localizer.T("Условия сохранены.");
 }
}

public partial class MainWindow
{
 SmartPlaylistsWindow? smartPlaylistsWindow;readonly DispatcherTimer smartDateTimer=new(){Interval=TimeSpan.FromMinutes(1)};
 void InitializeSmartPlaylists()
 {
  preferences.SmartPlaylists??=[];preferences.SmartPlaylists.RemoveAll(p=>p is null || string.IsNullOrWhiteSpace(p.Name) || p.Query is null || p.Root is null);
  var menu=new MenuItem{Header=Localizer.T("Умные плейлисты")};LibraryButton.ContextMenu.Items.Add(new Separator());LibraryButton.ContextMenu.Items.Add(menu);
  menu.SubmenuOpened+=(_,_)=>{menu.Items.Clear();foreach(var playlist in preferences.SmartPlaylists){var item=new MenuItem{Header=playlist.Name};item.Click+=async(_,_)=>{try{await OpenSmartPlaylistAsync(playlist);}catch(Exception ex){StatusText.Text=ex.Message;}};menu.Items.Add(item);}if(menu.Items.Count>0)menu.Items.Add(new Separator());var manage=new MenuItem{Header=Localizer.T("Создать / изменить…")};manage.Click+=(_,_)=>ShowSmartPlaylists();menu.Items.Add(manage);};
  AddButton.ContextMenu.Items.Add(new Separator());var save=new MenuItem{Header=Localizer.T("Сохранить поиск как умный плейлист…")};save.Click+=(_,_)=>ShowSmartPlaylists();AddButton.ContextMenu.Items.Add(save);
  smartDateTimer.Tick+=(_,_)=>{if(!closing && musicSearch.RelativeDate)ApplySearch();};smartDateTimer.Start();
  SearchBox.ToolTip+="\nдобавлено:30д / added:30d — добавленные за последние 30 дней";
 }
 void ShowSmartPlaylists()
 {
  if(smartPlaylistsWindow is not null){smartPlaylistsWindow.Activate();return;}
  smartPlaylistsWindow=new(preferences.SmartPlaylists,SearchBox.Text,librarySession?displayedLibraryFolder:"",SavePreferences,OpenSmartPlaylistAsync){Owner=UtilityOwner};smartPlaylistsWindow.Closed+=(_,_)=>smartPlaylistsWindow=null;smartPlaylistsWindow.Show();
 }
 internal async Task OpenSmartPlaylistAsync(SmartPlaylist playlist)
 {
  if(importing || editingTags || committingArtwork)throw new InvalidOperationException("Дождись завершения текущей операции.");
  if(playlist.Root.Length>0 && (!librarySession || !displayedLibraryFolder.Equals(playlist.Root,StringComparison.OrdinalIgnoreCase)))
   if(!await OpenLibraryFolderAsync(playlist.Root))throw new IOException("Не удалось открыть источник плейлиста.");
  compactAlbumTracks=false;SetCategory("all",librarySession?"Библиотека":"Коллекция");SearchBox.Text=playlist.Query;ApplySearch();
  StatusText.Text=Localizer.T("Умный плейлист: ")+playlist.Name;
 }
}
