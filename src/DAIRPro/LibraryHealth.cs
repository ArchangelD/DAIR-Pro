using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
namespace DAIRPro;

[Flags] internal enum LibraryIssue {None=0,Missing=1,Cover=2,Tags=4,Read=8}
internal sealed record LibraryHealthRow(Track Track,LibraryIssue Issues,string Summary,string? AlbumTitle=null)
{
 public string Title=>AlbumTitle??Track.Title+" · "+Track.Artist;
 public string Path=>AlbumTitle is not null?AlbumVersions.Directory(Track):Track.CuePath is {} cue?Track.Path+"\nCUE: "+cue:Track.Path;
}
internal sealed record LibraryHealthResult(int Checked,List<LibraryHealthRow> Rows,List<LibraryHealthRow> AlbumsWithoutCover);
internal static class LibraryHealth
{
 internal static async Task<LibraryHealthResult> ScanAsync(IReadOnlyList<Track> input,IProgress<string>? progress,CancellationToken token)
 {
  using var lease=await MediaWork.AnalysisAsync(token);
  return await Task.Run(()=>
  {
   var result=new List<LibraryHealthRow>();var files=new Dictionary<string,(string[] Missing,bool Cover)>(StringComparer.OrdinalIgnoreCase);
   var cues=new Dictionary<string,List<Track>>(StringComparer.OrdinalIgnoreCase);int count=0;
   var unique=input.DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToArray();
   foreach(var track in unique)
   {
    MediaWork.Checkpoint(token);count++;if(count%16==1)progress?.Report($"Проверено: {count} / {input.Count} · {track.Title}");
    var missingPaths=new[]{track.Path,track.CuePath}.OfType<string>().Where(p=>!File.Exists(p)).ToArray();
    if(missingPaths.Length>0){result.Add(new(track,LibraryIssue.Missing,"Файл недоступен: "+string.Join("; ",missingPaths)));continue;}
    try
    {
     if(!files.TryGetValue(track.Path,out var data))
     {
      using var file=TagLib.File.Create(track.Path);var tag=file.Tag;var absent=new List<string>();
      if(string.IsNullOrWhiteSpace(tag.Title))absent.Add("Название");if(!tag.Performers.Any(s=>!string.IsNullOrWhiteSpace(s)))absent.Add("Исполнитель");
      if(string.IsNullOrWhiteSpace(tag.Album))absent.Add("Альбом");if(!tag.Genres.Any(s=>!string.IsNullOrWhiteSpace(s)))absent.Add("Жанр");
      data=(absent.ToArray(),Library.Cover(track,32) is not null);files[track.Path]=data;
     }
     string[] empty=data.Missing;
     if(track.CuePath is {} cue)
     {
      if(!cues.TryGetValue(cue,out var rows)){rows=CueSheet.Read(cue);cues[cue]=rows;}
      var fresh=rows.FirstOrDefault(t=>t.TrackNumber==track.TrackNumber)??throw new InvalidDataException("Трек не найден в CUE.");
      var absent=new List<string>();if(string.IsNullOrWhiteSpace(fresh.Title) || fresh.Title==$"Трек {fresh.TrackNumber:00}")absent.Add("Название");
      if(string.IsNullOrWhiteSpace(fresh.Artist) || fresh.Artist=="Неизвестный исполнитель")absent.Add("Исполнитель");if(string.IsNullOrWhiteSpace(fresh.Album))absent.Add("Альбом");if(string.IsNullOrWhiteSpace(fresh.Genre))absent.Add("Жанр");empty=absent.ToArray();
     }
     LibraryIssue issues=LibraryIssue.None;var details=new List<string>();
     if(!data.Cover){issues|=LibraryIssue.Cover;details.Add("Нет доступной обложки (в тегах или рядом с файлом)");}
     if(empty.Length>0){issues|=LibraryIssue.Tags;details.Add("Не заполнено: "+string.Join(", ",empty)+(track.CuePath is null?"":" · проверь CUE"));}
     if(issues!=LibraryIssue.None)result.Add(new(track,issues,string.Join("\n",details)));
    }
    catch(Exception ex) when(ex is not OperationCanceledException){result.Add(new(track,LibraryIssue.Read,"Не удалось прочитать: "+ex.Message));}
   }
   token.ThrowIfCancellationRequested();
   // An offline or unreadable edition is unknown, not an album proven to lack art.
   var withoutCover=result.Where(r=>r.Issues.HasFlag(LibraryIssue.Cover)).Select(r=>r.Track.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase);
   var albums=new List<LibraryHealthRow>();
   if(withoutCover.Count>0)
    foreach(var album in AlbumVersions.Build(unique,new Dictionary<string,string>()))
    {
     token.ThrowIfCancellationRequested();var members=album.Versions.SelectMany(v=>v.Tracks).ToArray();
     if(!members.Any(t=>!string.IsNullOrWhiteSpace(t.Album)) || !members.All(t=>withoutCover.Contains(t.Identity)))continue;
     albums.Add(new(album.Artwork,LibraryIssue.Cover,Localizer.Phrase("Нет обложек ни у одного проверенного трека · ","No artwork on any checked track · ")+Localizer.TrackCount(members.Length),album.Title+" · "+album.Artist));
    }
   return new LibraryHealthResult(count,result,albums);

  },token);
 }
 internal static void WriteReport(string path,LibraryHealthResult result)=>File.WriteAllText(path,"D’AIR Pro · проверка библиотеки\nПроверено: "+result.Checked+" · записей с замечаниями: "+result.Rows.Count+"\n\n"+string.Join("\n\n",result.Rows.Select(r=>r.Title+"\n"+r.Summary+"\n"+r.Path))+"\n\nАльбомы без обложки: "+result.AlbumsWithoutCover.Count+"\n"+string.Join("\n\n",result.AlbumsWithoutCover.Select(r=>r.Title+"\n"+r.Summary+"\n"+r.Path)),new UTF8Encoding(true));
}

internal sealed class LibraryHealthWindow:StudioDialog
{
 readonly Func<CancellationToken,Task<Track[]>> snapshot;readonly Action<Track> show,tags,cover;
 internal readonly ListBox Rows=new(){Background=Brushes.Transparent,BorderThickness=new(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
 internal readonly ComboBox Filter=new(){ItemsSource=new[]{Localizer.Phrase("Все замечания","All issues"),Localizer.Phrase("Файлы недоступны","Unavailable files"),Localizer.Phrase("Треки без обложки","Tracks without artwork"),Localizer.Phrase("Не заполнены теги","Incomplete tags"),Localizer.Phrase("Ошибки чтения","Read errors"),Localizer.Phrase("Альбомы без обложки","Albums without artwork")},SelectedIndex=0,Width=240};
 readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,10,0,10)};
 readonly Button scan=new(){Content=Localizer.T("Проверить снова")},cancel=new(){Content=Localizer.T("Закрыть")},export=new(){Content=Localizer.T("Сохранить отчёт…"),IsEnabled=false},editTags=new(){Content=Localizer.T("Теги…"),IsEnabled=false},editCover=new(){Content=Localizer.T("Обложка…"),IsEnabled=false},showFile=new(){Content=Localizer.T("Показать файл"),IsEnabled=false};
 internal LibraryHealthResult? Result{get;private set;}CancellationTokenSource? scanning;bool closed;
 internal LibraryHealthWindow(Func<CancellationToken,Task<Track[]>> snapshot,Action<Track> show,Action<Track> tags,Action<Track> cover,bool automatic=true)
 {
  this.snapshot=snapshot;this.show=show;this.tags=tags;this.cover=cover;Title=Localizer.T("Проверка библиотеки — D’AIR Pro");Width=900;Height=670;MinWidth=660;MinHeight=470;
  var root=new DockPanel{Margin=new(24)};Content=root;
  var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);header.Children.Add(new TextBlock{Text=Localizer.T("Проверка библиотеки"),FontSize=24});
  header.Children.Add(new TextBlock{Text=Localizer.T("Коллекция, очередь, сохранённый индекс библиотеки и известные недоступные файлы. Поиск и вкладки не ограничивают проверку. Файлы не изменяются."),TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new(0,8,0,12)});header.Children.Add(Filter);header.Children.Add(status);
  var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
  var fixes=new WrapPanel{Margin=new(0,10,0,8)};footer.Children.Add(fixes);foreach(var button in new[]{showFile,editTags,editCover}){button.Margin=new(0,0,8,6);fixes.Children.Add(button);}
  var actions=new WrapPanel();footer.Children.Add(actions);foreach(var button in new[]{scan,export,cancel}){button.Margin=new(0,0,8,6);actions.Children.Add(button);}
  Rows.ItemTemplate=(DataTemplate)XamlReader.Parse("""
  <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><StackPanel Margin="3,9"><TextBlock Text="{Binding Title}" FontSize="14" TextTrimming="CharacterEllipsis" ToolTip="{Binding Title}"/><TextBlock Text="{Binding Summary}" Margin="0,5,0,4" TextWrapping="Wrap"/><TextBlock Text="{Binding Path}" FontSize="11" Foreground="#BDBDBD" TextTrimming="CharacterEllipsis" ToolTip="{Binding Path}"/></StackPanel></DataTemplate>
  """);VirtualizingPanel.SetIsVirtualizing(Rows,true);VirtualizingPanel.SetVirtualizationMode(Rows,VirtualizationMode.Recycling);ScrollViewer.SetHorizontalScrollBarVisibility(Rows,ScrollBarVisibility.Disabled);root.Children.Add(Rows);
  Filter.SelectionChanged+=(_,_)=>ShowResults();Rows.SelectionChanged+=(_,_)=>UpdateActions();scan.Click+=async(_,_)=>await ScanAsync();
  cancel.Click+=(_,_)=>{if(scanning is not null)scanning.Cancel();else Close();};
  showFile.Click+=(_,_)=>{if(Rows.SelectedItem is LibraryHealthRow row)this.show(row.Track);};editTags.Click+=(_,_)=>{if(Rows.SelectedItem is LibraryHealthRow row)this.tags(row.Track);};editCover.Click+=(_,_)=>{if(Rows.SelectedItem is LibraryHealthRow row)this.cover(row.Track);};
  export.Click+=(_,_)=>{if(Result is null)return;var picker=new SaveFileDialog{Title=Localizer.T("Сохранить отчёт проверки"),Filter="Текстовый отчёт|*.txt",DefaultExt=".txt",FileName="D’AIR Pro library report.txt"};if(picker.ShowDialog(this)==true)try{LibraryHealth.WriteReport(picker.FileName,Result);}catch(Exception ex){status.Text=Localizer.T("Не удалось сохранить отчёт: ")+ex.Message;}};
  if(automatic)Loaded+=async(_,_)=>await ScanAsync();Closed+=(_,_)=>{closed=true;scanning?.Cancel();};
 }
 void UpdateActions()
 {
  var row=Rows.SelectedItem as LibraryHealthRow;bool available=scanning is null && row is {AlbumTitle:null} && !row.Issues.HasFlag(LibraryIssue.Missing) && !row.Issues.HasFlag(LibraryIssue.Read);
  showFile.IsEnabled=row is not null && scanning is null && File.Exists(row.Track.Path);editTags.IsEnabled=available && TagPatch.Supported(row!.Track);editCover.IsEnabled=available && ArtworkFile.Supported(row!.Track);
 }
 void ShowResults()
 {
  if(Result is null)return;LibraryIssue type=Filter.SelectedIndex switch{1=>LibraryIssue.Missing,2=>LibraryIssue.Cover,3=>LibraryIssue.Tags,4=>LibraryIssue.Read,_=>LibraryIssue.None};
  Rows.ItemsSource=Filter.SelectedIndex==5?Result.AlbumsWithoutCover.ToArray():Result.Rows.Where(r=>type==LibraryIssue.None || r.Issues.HasFlag(type)).ToArray();
  status.Text=Localizer.Phrase($"Проверено: {Result.Checked} · треков с замечаниями: {Result.Rows.Count} · альбомов без обложки: {Result.AlbumsWithoutCover.Count} · показано: {Rows.Items.Count}",$"Checked: {Result.Checked} · tracks with issues: {Result.Rows.Count} · albums without artwork: {Result.AlbumsWithoutCover.Count} · shown: {Rows.Items.Count}")+(Result.Checked==0?"\nОткрой папку библиотеки или добавь музыку.":Result.Rows.Count==0?"\nЗамечаний не найдено.":"");UpdateActions();
 }
 internal async Task ScanAsync()
 {
  if(scanning is not null)return;using var cancellation=new CancellationTokenSource();scanning=cancellation;scan.IsEnabled=export.IsEnabled=false;cancel.Content=Localizer.T("Отменить проверку");UpdateActions();status.Text=Localizer.T("Подготовка проверки…");
  try{var input=await snapshot(cancellation.Token);var result=await LibraryHealth.ScanAsync(input,new Progress<string>(s=>{if(!closed && !cancellation.IsCancellationRequested)status.Text=s;}),cancellation.Token);if(!closed){Result=result;ShowResults();}}
  catch(OperationCanceledException){if(!closed)status.Text=Localizer.T("Проверка отменена. Предыдущий отчёт сохранён.");}
  catch(Exception ex){App.Log(ex);if(!closed)status.Text=Localizer.T("Проверка не завершена: ")+ex.Message;}
  finally{scanning=null;if(!closed){scan.IsEnabled=true;export.IsEnabled=Result is not null;cancel.Content=Localizer.T("Закрыть");UpdateActions();}}
 }
}

public partial class MainWindow
{
 LibraryHealthWindow? libraryHealthWindow;
 void InitializeLibraryHealth()
 {
  LibraryHealthButton.ToolTip=Localizer.T("Проверить библиотеку…");
  foreach(var menu in new[]{LibraryButton.ContextMenu,AddButton.ContextMenu,ViewTitle.ContextMenu})
  {
   var item=new MenuItem{Header=Localizer.T("Проверить библиотеку…")};menu.Items.Add(new Separator());menu.Items.Add(item);
   item.Click+=OpenLibraryHealth;
  }
 }
 void OpenLibraryHealth(object sender,RoutedEventArgs e)
 {
  if(closing)return;
  if(libraryHealthWindow is not null){libraryHealthWindow.Activate();return;}
  libraryHealthWindow=new(HealthSnapshotAsync,ShowFile,EditHealthTags,t=>OpenArtworkEditor(t,true)){Owner=UtilityOwner};
  libraryHealthWindow.Closed+=(_,_)=>libraryHealthWindow=null;libraryHealthWindow.Show();
 }
 async Task<Track[]> HealthSnapshotAsync(CancellationToken token)
 {
  var known=tracks.Concat(queue).Select(t=>t.MetadataCopy()).Concat(preferences.MissingMusic.Select(m=>new Track{Path=m.Path,CuePath=m.CuePath,TrackNumber=m.TrackNumber,Title=m.Title,Artist=m.Artist,Album=m.Album,DurationSeconds=m.Duration})).ToArray();var roots=ConfiguredLibraryRoots().ToArray();
  return await Task.Run(()=>{token.ThrowIfCancellationRequested();var indexed=roots.Length>0?LibraryWatchIndex.LoadMany(roots,token).Tracks():[];return known.Concat(indexed).DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToArray();},token);
 }
 void EditHealthTags(Track track)
 {
  if(tagEditor is not null){tagEditor.Activate();return;}if(!TagPatch.Supported(track))return;Track[] selected=[track];
  tagEditor=new(selected,(patch,status,token)=>SaveTagsAsync(selected,patch,status,token)){Owner=UtilityOwner};tagEditor.Closed+=(_,_)=>tagEditor=null;tagEditor.ShowDialog();
 }
}
