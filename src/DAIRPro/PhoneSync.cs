using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace DAIRPro;
internal sealed record SyncSpec(string ServerId,SyncTrack[] Tracks,string[] Favorites,SyncPlaylist[] Playlists,SyncHistory[] History);
internal sealed record SyncTrack(string Id,string Title,string Artist,string Album,long DurationMs,string? Path);
internal sealed record SyncPlaylist(string Id,string Name,string[] Tracks);
internal sealed record SyncHistory(string Id,string TrackId,long PlayedAtMs,long PositionMs,long DurationMs);

internal sealed class PhoneSync
{
 sealed class Stored{
  public string ServerId{get;set;}=Guid.NewGuid().ToString("N");public bool Enabled{get;set;} public string[] Marked{get;set;}=[];public SyncTrack[] Selected{get;set;}=[];
 }
 readonly string file;readonly Stored state;readonly HashSet<string> marked;readonly Dictionary<string,SyncTrack> selected=new(StringComparer.OrdinalIgnoreCase);
 internal PhoneSync(string data)
 {
  file=Path.Combine(data,"phone-sync-v1.json");try{state=new FileInfo(file) is {Exists:true,Length:<32*1024*1024}?JsonSerializer.Deserialize<Stored>(File.ReadAllText(file))??new():new();}catch(IOException){state=new();}catch(JsonException){state=new();}
  if(state.ServerId is null||state.ServerId.Length!=32||!state.ServerId.All(Uri.IsHexDigit))state.ServerId=Guid.NewGuid().ToString("N");
  marked=new((state.Marked??[]).Where(p=>p is {Length:>0 and <=4096}).Take(10000),StringComparer.OrdinalIgnoreCase);
  foreach(var t in state.Selected??[]){if(t?.Path is {Length:>0 and <=4096} path&&marked.Contains(path)&&t.Id==Id(path))selected[path]=t;}
 }
 internal bool Enabled=>state.Enabled;
 internal int Count=>marked.Count;
 internal bool IsMarked(Track t)=>marked.Contains(t.Identity);
 internal void Enable(bool value){state.Enabled=value;Save();}
 internal void Mark(IEnumerable<Track> tracks,bool value)
 {
  foreach(var t in tracks.Where(CanMark)){if(value){if(marked.Count<10000||marked.Contains(t.Identity)){marked.Add(t.Identity);selected[t.Identity]=Describe(t,t.Path);}}else{marked.Remove(t.Identity);selected.Remove(t.Identity);}}
  Save();
 }
 internal void UnmarkAll(){marked.Clear();selected.Clear();Save();}
 static bool CanMark(Track t)=>!t.IsUnavailable&&t.CuePath==null&&t.Identity.Length is >0 and <=4096;
 void Save()
 {
  state.Marked=marked.ToArray();state.Selected=selected.Values.ToArray();Directory.CreateDirectory(Path.GetDirectoryName(file)!);var temp=file+".tmp";
  File.WriteAllText(temp,JsonSerializer.Serialize(state));File.Move(temp,file,true);
 }
 internal static string Id(string identity)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToUpperInvariant())));
 static string Label(string? s)=>string.IsNullOrEmpty(s)?"":s[..Math.Min(s.Length,512)];
 static long Millis(double seconds)=>double.IsFinite(seconds)?(long)Math.Clamp(seconds*1000,0,31536000000L):0;
 static SyncTrack Describe(Track t,string? path)=>new(Id(t.Identity),Label(t.Title),Label(t.Artist),Label(t.Album),Millis(t.DurationSeconds),path);
 internal SyncSpec? Snapshot(Track[] collection,Track[] favorites,(string Id,string Name,Track[] Tracks)[] playlists,ListeningEntry[] history)
 {
  if(!Enabled)return null;
  var tracked=new Dictionary<string,SyncTrack>(StringComparer.Ordinal);
  foreach(var t in selected.Values)if(tracked.Count<10000)tracked.TryAdd(t.Id,t);
  string Add(Track t){var id=Id(t.Identity);if(tracked.Count<10000||tracked.ContainsKey(id)){if(!tracked.ContainsKey(id)||CanMark(t)&&IsMarked(t))tracked[id]=Describe(t,CanMark(t)&&IsMarked(t)?t.Path:null);}return id;}
  foreach(var t in collection.Where(IsMarked))Add(t);
  var fav=favorites.Select(Add).Distinct().Take(10000).ToArray();
  int remaining=30000;
  var lists=playlists.Take(256).Select(p=>{var ids=p.Tracks.Select(Add).Distinct().Take(remaining).ToArray();remaining-=ids.Length;return new SyncPlaylist(Id(p.Id),Label(p.Name),ids);}).ToArray();
  var events=history.TakeLast(1000).Select(e=>{
   var id=Id(e.Identity);
   if(!tracked.ContainsKey(id)&&tracked.Count<10000)tracked[id]=new(id,Label(e.Title),Label(e.Artist),Label(e.Album),Millis(e.Duration),null);
   return new SyncHistory(Id(e.Id),id,e.When.ToUnixTimeMilliseconds(),Millis(e.Position),Millis(e.Duration));
  }).ToArray();
  return new(state.ServerId,tracked.Values.ToArray(),fav,lists,events);
 }
 internal sealed record Choice(string Name,Track[] Tracks){public override string ToString()=>Name;}
 internal FrameworkElement Panel(Func<Track[]> collection,Func<(string Id,string Name,Track[] Tracks)[]> playlists)
 {
  var box=new StackPanel{Margin=new(0,12,0,6)};
  var enabled=new CheckBox{Content=Localizer.Phrase("Разрешить синхронизацию метаданных и выбранные файлы","Allow metadata sync and selected files"),IsChecked=Enabled,Margin=new(0,4,0,6)};
  box.Children.Add(enabled);
  box.Children.Add(new TextBlock{Text=Localizer.Phrase("Эксперимент: избранное, история и снимки плейлистов отправляются отдельно от аудио. На телефон копируются только отмеченные файлы и только после разрешения на телефоне. Изменения вступят в силу при следующем запуске доступа.","Experimental: favourites, history and playlist snapshots are independent of audio. Only marked files can be copied after opt-in on the phone. Changes apply when sharing restarts."),TextWrapping=TextWrapping.Wrap});
  var kind=new ComboBox{ItemsSource=new[]{Localizer.Phrase("Треки","Tracks"),Localizer.Phrase("Альбомы","Albums"),Localizer.Phrase("Плейлисты / очередь","Playlists / queue")},SelectedIndex=0,Margin=new(0,8,0,3)};
  var search=new TextBox{Name="PhoneSyncSearch",Margin=new(0,3,0,4),ToolTip=Localizer.Phrase("Поиск","Search"),Style=(Style)Application.Current.FindResource("NetworkRoundedTextBox")};var list=new ListBox{Name="PhoneSyncTrackList",Height=180,SelectionMode=SelectionMode.Extended,Style=(Style)Application.Current.FindResource("PhoneSyncRoundedList")};
  System.Windows.Automation.AutomationProperties.SetName(search,Localizer.Phrase("Поиск треков для телефона","Search tracks for phone"));System.Windows.Automation.AutomationProperties.SetName(list,Localizer.Phrase("Треки для синхронизации","Tracks to sync"));
  var summary=new TextBlock{TextWrapping=TextWrapping.Wrap};
  box.Children.Add(kind);box.Children.Add(search);box.Children.Add(list);
  var actions=new WrapPanel{Margin=new(0,4,0,4)};box.Children.Add(actions);box.Children.Add(summary);
  void Refresh(){var tracks=collection().Where(CanMark).DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToArray();
   IEnumerable<Choice> choices=kind.SelectedIndex switch{
    1=>tracks.GroupBy(t=>(t.Album,t.AlbumArtist.Length>0?t.AlbumArtist:t.Artist,Folder:Path.GetDirectoryName(t.Path))).Select(g=>new Choice($"{g.Key.Album} · {g.Key.Item2} ({g.Count()})",g.ToArray())),
    2=>playlists().Select(p=>new Choice(p.Name+" ("+p.Tracks.Length+")",p.Tracks.Where(CanMark).ToArray())),
    _=>tracks.Select(t=>new Choice($"{t.Title} · {t.Artist}",[t]))};
   list.ItemsSource=choices.Where(c=>c.Name.Contains(search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)).OrderBy(c=>c.Name).Select(c=>c with{Name=(c.Tracks.Length>0&&c.Tracks.All(IsMarked)?"✓ ":c.Tracks.Any(IsMarked)?"◐ ":"  ")+c.Name}).ToArray();
   summary.Text=Localizer.Phrase($"Отмечено файлов: {Count}. Выдели строки и нажми «Скачать на телефон».", $"{Count} marked files. Select rows and choose Download to phone.");}
  void Selected(bool value){var rows=list.SelectedItems.OfType<Choice>().SelectMany(c=>c.Tracks).ToArray();if(rows.Length==0)return;Mark(rows,value);Refresh();}
  void Button(string text,Action action){var b=new Button{Content=text,Margin=new(0,0,6,3),Padding=new(6)};b.Click+=(_,_)=>{try{action();}catch(Exception e){summary.Text=e.Message;}};actions.Children.Add(b);}
  Button(Localizer.Phrase("Скачать на телефон","Download to phone"),()=>Selected(true));Button(Localizer.Phrase("Снять отметку","Unmark"),()=>Selected(false));
  Button(Localizer.Phrase("Снять все отметки","Unmark all"),()=>{UnmarkAll();Refresh();});
  enabled.Checked+=(_,_)=>Enable(true);enabled.Unchecked+=(_,_)=>Enable(false);
  kind.SelectionChanged+=(_,_)=>Refresh();search.TextChanged+=(_,_)=>Refresh();Refresh();return box;
 }
}
public partial class MainWindow
{
 readonly PhoneSync phoneSync=new(App.DataDirectory);
 (string Id,string Name,Track[] Tracks)[] PhoneSyncPlaylists()
 {
  var all=HomeNetworkCollection();var result=new List<(string,string,Track[])>{("queue",Localizer.Phrase("Текущая очередь","Current queue"),queue.ToArray())};
  foreach(var p in preferences.SmartPlaylists.Take(255))
  {
   var query=MusicSearch.Parse(p.Query);
   var matched=all.Where(t=>query.Matches(t)&&(string.IsNullOrEmpty(p.Root)||t.Path.StartsWith(Path.TrimEndingDirectorySeparator(p.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))).ToArray();
   result.Add((p.Id,p.Name,matched));
  }
  return result.ToArray();
 }
 void InitializePhoneSyncMenus()
 {
  var seen=new HashSet<ContextMenu>();
  void Add(ContextMenu? menu,Func<Track[]> selection)
  {
   if(menu==null||!seen.Add(menu))return;
   var item=new MenuItem{Header=Localizer.Phrase("Скачать на телефон","Download to phone"),IsCheckable=true};
   menu.Opened+=(_,_)=>{var rows=selection().Where(t=>t.CuePath==null&&!t.IsUnavailable).ToArray();item.IsEnabled=rows.Length>0;item.IsChecked=rows.Length>0&&rows.All(phoneSync.IsMarked);};
   item.Click+=(_,_)=>{var rows=selection();phoneSync.Mark(rows,item.IsChecked);StatusText.Text=Localizer.Phrase("Отметки телефона сохранены. Для передачи включи синхронизацию в домашней сети.","Phone selection saved. Enable sync in Home network to transfer.");};
   menu.Items.Add(new Separator());menu.Items.Add(item);
  }
  Add(TrackGrid.ContextMenu,()=>TrackGrid.SelectedItems.OfType<Track>().ToArray());
  Add(AlbumTracks.ContextMenu,()=>AlbumTracks.SelectedItems.OfType<Track>().ToArray());
  Add(AlbumList.ContextMenu,()=>AlbumList.SelectedItem is AlbumCard a?a.Tracks.ToArray():[]);
  Add(QueueList.ContextMenu,()=>QueueList.SelectedItems.OfType<Track>().ToArray());
 }
 SyncSpec? PhoneSyncSnapshot()=>phoneSync.Snapshot(HomeNetworkCollection(),HomeNetworkFavorites(),PhoneSyncPlaylists(),listeningHistory.Entries.ToArray());
}
