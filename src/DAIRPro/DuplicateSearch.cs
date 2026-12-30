using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
namespace DAIRPro;

internal sealed record DuplicateEntry(int Index,Track Track);
internal sealed record DuplicateGroup(string Label,List<DuplicateEntry> Entries);
internal sealed record DuplicateResult(List<DuplicateGroup> Exact,List<DuplicateGroup> Similar,List<string> Issues);
internal static class DuplicateSearch
{
 internal static string Normalize(string text)=>Regex.Replace(text.Normalize(NormalizationForm.FormKC).ToUpperInvariant(),@"[^\p{L}\p{N}]+"," ").Trim();
 internal static async Task<DuplicateResult> ScanAsync(IReadOnlyList<Track> tracks,IProgress<string>? progress,CancellationToken token)
 {
  var entries=tracks.Select((t,i)=>new DuplicateEntry(i,t)).ToList();var exact=new List<DuplicateGroup>();var similar=new List<DuplicateGroup>();var issues=new List<string>();
  foreach(var group in entries.Where(e=>e.Track.CuePath is not null).GroupBy(e=>e.Track.Identity,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1))exact.Add(new("Повтор одного CUE-фрагмента",group.ToList()));
  var files=new Dictionary<string,(long Size,DateTime Stamp)>(StringComparer.OrdinalIgnoreCase);
  foreach(var path in entries.Where(e=>e.Track.CuePath is null).Select(e=>e.Track.Path).Distinct(StringComparer.OrdinalIgnoreCase))
  {
   token.ThrowIfCancellationRequested();try{var info=new FileInfo(path);files[path]=(info.Length,info.LastWriteTimeUtc);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){issues.Add(path+": "+ex.Message);}
  }
  var normal=entries.Where(e=>e.Track.CuePath is null && files.ContainsKey(e.Track.Path)).ToList();int scanned=0;
  foreach(var sizes in normal.GroupBy(e=>files[e.Track.Path].Size).Where(g=>g.Count()>1))
  {
   var paths=sizes.Select(e=>e.Track.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
   if(paths.Length==1){exact.Add(new("Повтор одного файла в списке",sizes.ToList()));continue;}
   var hashes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(var path in paths)
   {
    token.ThrowIfCancellationRequested();progress?.Report($"Сравниваю файлы: {++scanned} · {Path.GetFileName(path)}");
    try{await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,128*1024,FileOptions.Asynchronous|FileOptions.SequentialScan);var hash=await SHA256.HashDataAsync(stream,token);var info=new FileInfo(path);if(info.Length!=files[path].Size || info.LastWriteTimeUtc!=files[path].Stamp){issues.Add(path+": файл изменился во время проверки");continue;}hashes[path]=Convert.ToHexString(hash);}
    catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){issues.Add(path+": "+ex.Message);}
   }
   foreach(var group in sizes.Where(e=>hashes.ContainsKey(e.Track.Path)).GroupBy(e=>hashes[e.Track.Path]).Where(g=>g.Count()>1))exact.Add(new("Точные копии · одинаковые байты файла (SHA-256)",group.ToList()));
  }
  foreach(var names in entries.Where(e=>e.Track.DurationSeconds>0 && !string.IsNullOrWhiteSpace(e.Track.Title) && !string.IsNullOrWhiteSpace(e.Track.Artist) && e.Track.Artist!="Неизвестный исполнитель").GroupBy(e=>Normalize(e.Track.Artist)+"|"+Normalize(e.Track.Title)))
  {
   token.ThrowIfCancellationRequested();List<DuplicateEntry> cluster=[];double start=0;
   void Finish(){if(cluster.Count>1)similar.Add(new("Похожие записи · исполнитель, название и длительность ±1 с",cluster.ToList()));cluster.Clear();}
   foreach(var entry in names.OrderBy(e=>e.Track.DurationSeconds)){if(cluster.Count>0 && entry.Track.DurationSeconds-start>1)Finish();if(cluster.Count==0)start=entry.Track.DurationSeconds;cluster.Add(entry);}Finish();
  }
  return new(exact,similar,issues);
 }
 internal static bool CanRemove(IEnumerable<DuplicateGroup> groups,IReadOnlySet<int> marked)=>marked.Count>0 && groups.All(g=>g.Entries.Any(e=>!marked.Contains(e.Index)));
}

internal sealed class DuplicateRow:INotifyPropertyChanged
{
 public required DuplicateEntry Entry {get;init;}public string Group {get;init;}="";public string Title=>Entry.Track.Title+" · "+Entry.Track.Artist;
 public string Details=>$"{Entry.Track.Format} · {Entry.Track.Resolution} · {Entry.Track.Duration}\n{Entry.Track.Path}"+(Entry.Track.CuePath is null?"":$"\nCUE · трек {Entry.Track.TrackNumber}: {Entry.Track.CuePath}");
 bool marked;public bool Marked {get=>marked;set{marked=value;PropertyChanged?.Invoke(this,new(nameof(Marked)));}}public event PropertyChangedEventHandler? PropertyChanged;
}

internal sealed class DuplicateWindow:StudioDialog
{
 readonly Func<Track[]> snapshot;readonly Func<Track[],HashSet<int>,bool> remove;Track[] original=[];DuplicateResult? result;List<DuplicateGroup>? audioGroups,chromaprintGroups;List<string> audioIssues=[],chromaprintIssues=[];CancellationTokenSource? scanCancellation;bool closed;
 readonly ListBox list=new(){BorderThickness=new Thickness(0),Background=Brushes.Transparent,HorizontalContentAlignment=HorizontalAlignment.Stretch};
 readonly ComboBox mode=new(){Width=285,ItemsSource=new[]{"Точные копии / повторы","Похожие записи","Одинаковый звук (PCM)",Localizer.Phrase("Похожий звук (Chromaprint)","Similar audio (Chromaprint)")},SelectedIndex=0};
 readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,12)};
 readonly Button apply=new(){Content=Localizer.T("Убрать отмеченные из списка"),Padding=new Thickness(14,9,14,9),IsEnabled=false};
 readonly Button rescan=new(){Content=Localizer.T("Проверить снова"),Padding=new Thickness(14,9,14,9),Margin=new Thickness(10,0,0,0)};
 internal ListBox Rows=>list;
 internal ComboBox ModeSelector=>mode;
 internal Task ScanForTestAsync()=>ScanAsync();
 internal DuplicateWindow(Func<Track[]> snapshot,Func<Track[],HashSet<int>,bool> remove)
 {
  this.snapshot=snapshot;this.remove=remove;Title=Localizer.T("Поиск дублей — D’AIR Pro");Width=900;Height=650;MinWidth=620;MinHeight=420;
  var root=new Grid{Margin=new Thickness(24),Background=(Brush)FindResource("Bg")};Content=root;foreach(var height in new[]{GridLength.Auto,GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto})root.RowDefinitions.Add(new(){Height=height});
  var header=new StackPanel();header.Children.Add(new TextBlock{Text=Localizer.T("Поиск дублей"),FontSize=23});header.Children.Add(new TextBlock{Text=Localizer.T("Проверяется текущий список. Отметь записи, которые хочешь убрать. Музыкальные файлы сохраняются."),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,12)});header.Children.Add(mode);root.Children.Add(header);root.Children.Add(status);Grid.SetRow(status,1);root.Children.Add(list);Grid.SetRow(list,2);
  list.ItemTemplate=(DataTemplate)XamlReader.Parse("""
  <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><StackPanel Margin="0,8,0,8"><TextBlock Text="{Binding Group}" Foreground="#C5A16A" TextTrimming="CharacterEllipsis"/><CheckBox IsChecked="{Binding Marked,Mode=TwoWay}" Margin="0,6,0,0"><StackPanel><TextBlock Text="{Binding Title}" TextTrimming="CharacterEllipsis"/><TextBlock Text="{Binding Details}" FontSize="11" Foreground="#AAAAAA" TextWrapping="Wrap" ToolTip="{Binding Details}"/></StackPanel></CheckBox></StackPanel></DataTemplate>
  """);
  VirtualizingPanel.SetIsVirtualizing(list,true);VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);ScrollViewer.SetCanContentScroll(list,true);ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
  var footer=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,14,0,0)};Grid.SetRow(footer,3);root.Children.Add(footer);footer.Children.Add(apply);footer.Children.Add(rescan);
  var cancel=new Button{Content=Localizer.T("Закрыть"),Padding=new Thickness(14,9,14,9),Margin=new Thickness(10,0,0,0)};footer.Children.Add(cancel);cancel.Click+=(_,_)=>Close();rescan.Click+=async(_,_)=>await ScanAsync();mode.SelectionChanged+=async(_,_)=>{if(mode.SelectedIndex==2 && result is not null && audioGroups is null)await ScanAudioAsync();else if(mode.SelectedIndex==3 && result is not null && chromaprintGroups is null)await ScanChromaprintAsync();else ShowResults();};
  apply.Click+=(_,_)=>{var marked=list.Items.OfType<DuplicateRow>().Where(r=>r.Marked).Select(r=>r.Entry.Index).ToHashSet();var groups=ActiveGroups();if(!DuplicateSearch.CanRemove(groups,marked)){status.Text=Localizer.T("В каждой группе оставь хотя бы одну запись.");return;}if(remove(original,marked))Close();else{status.Text=Localizer.T("Список изменился. Нажми «Проверить снова».");apply.IsEnabled=false;}};
  Loaded+=async(_,_)=>await ScanAsync();Closed+=(_,_)=>{closed=true;scanCancellation?.Cancel();};
 }
 List<DuplicateGroup> ActiveGroups()=>result is null?[]:mode.SelectedIndex==0?result.Exact:mode.SelectedIndex==1?result.Similar:mode.SelectedIndex==2?audioGroups??[]:chromaprintGroups??[];
 void ShowResults()
 {
  if(result is null)return;var rows=new List<DuplicateRow>();int number=0;
  foreach(var group in ActiveGroups()){number++;bool first=true;foreach(var entry in group.Entries){var row=new DuplicateRow{Entry=entry,Group=first?$"Группа {number} · {group.Entries.Count} записей · {group.Label}":""};first=false;row.PropertyChanged+=(_,_)=>apply.IsEnabled=rows.Any(r=>r.Marked);rows.Add(row);}}
  list.ItemsSource=rows;apply.IsEnabled=false;status.Text=$"Точных групп: {result.Exact.Count} · похожих: {result.Similar.Count}"+(result.Issues.Count>0?$" · не проверено: {result.Issues.Count}":"")+"\n"+(mode.SelectedIndex==0?"Совпадение байтов файла или повтор записи в списке.":mode.SelectedIndex==1?"Это кандидаты: разные мастеринги и версии могут иметь одинаковые теги. Решение принимаешь ты.":mode.SelectedIndex==2?$"Одинаковых PCM-групп: {audioGroups?.Count??0}. Совпадают отсчёты, частота, разрядность и каналы; теги, обложки и сжатие не учитываются. Не проверено: {audioIssues.Count}.":$"Возможных совпадений: {chromaprintGroups?.Count??0}. Сравниваются первые 120 секунд: версии могут отличаться, проверь вручную. Не проверено: {chromaprintIssues.Count}.");status.ToolTip=mode.SelectedIndex==3 && chromaprintIssues.Count>0?string.Join(Environment.NewLine,chromaprintIssues):mode.SelectedIndex==2 && audioIssues.Count>0?string.Join(Environment.NewLine,audioIssues):result.Issues.Count>0?string.Join(Environment.NewLine,result.Issues):status.Text;
  if(mode.SelectedIndex==3 && Localizer.Language=="en")status.Text=$"Possible matches: {chromaprintGroups?.Count??0}. The first 120 seconds are compared; versions can differ, so review them manually. Not checked: {chromaprintIssues.Count}.";
 }
 internal async Task ScanChromaprintAsync()
 {
  var token=scanCancellation?.Token??CancellationToken.None;apply.IsEnabled=rescan.IsEnabled=mode.IsEnabled=false;list.ItemsSource=null;status.Text=Localizer.Phrase("Сравниваю звук локально; первый проход может занять время. Закрыть — отменить.","Comparing audio locally; the first scan may take time. Close to cancel.");
  try{var scan=await ChromaprintDuplicates.ScanAsync(original,new Progress<string>(text=>{if(!closed && !token.IsCancellationRequested)status.Text=text;}),token);if(!closed){chromaprintGroups=scan.Groups;chromaprintIssues=scan.Issues;ShowResults();}}
  catch(OperationCanceledException){}catch(Exception ex){App.Log(ex);if(!closed)status.Text="Сравнение не завершено: "+ex.Message;}
  finally{if(!closed)rescan.IsEnabled=mode.IsEnabled=true;}
 }
 internal async Task ScanAudioAsync()
 {
  var token=scanCancellation?.Token??CancellationToken.None;apply.IsEnabled=rescan.IsEnabled=mode.IsEnabled=false;list.ItemsSource=null;status.Text=Localizer.T("Декодирую записи без DSP и сравниваю PCM. Первый проход может занять время; результаты кэшируются. Закрыть — отменить.");
  try{var scan=await AudioDuplicates.ScanAsync(original,new Progress<string>(text=>{if(!closed && !token.IsCancellationRequested)status.Text=text;}),token);if(!closed){audioGroups=scan.Groups;audioIssues=scan.Issues;ShowResults();}}
  catch(OperationCanceledException){}catch(Exception ex){App.Log(ex);if(!closed)status.Text=Localizer.T("Сравнение не завершено: ")+ex.Message;}
  finally{if(!closed)rescan.IsEnabled=mode.IsEnabled=true;}
 }
 async Task ScanAsync()
 {
  scanCancellation?.Cancel();scanCancellation=new();var token=scanCancellation.Token;result=null;audioGroups=null;chromaprintGroups=null;audioIssues=[];chromaprintIssues=[];list.ItemsSource=null;original=snapshot();apply.IsEnabled=rescan.IsEnabled=mode.IsEnabled=false;status.Text=$"Проверяю {original.Length} записей…";
  try{result=await Task.Run(()=>DuplicateSearch.ScanAsync(original,new Progress<string>(s=>Dispatcher.BeginInvoke(new Action(()=>{if(!closed && result is null && !token.IsCancellationRequested)status.Text=s;}))),token),token);if(!closed){ShowResults();if(mode.SelectedIndex==2)await ScanAudioAsync();else if(mode.SelectedIndex==3)await ScanChromaprintAsync();}}
  catch(OperationCanceledException){}catch(Exception ex){App.Log(ex);if(!closed)status.Text=Localizer.T("Не удалось завершить проверку: ")+ex.Message;}
  finally{if(!closed)rescan.IsEnabled=mode.IsEnabled=true;}
 }
}

public partial class MainWindow
{
 DuplicateWindow? duplicatesWindow;
 void InitializeDuplicateSearch()
 {
  foreach(var menu in new[]{AddButton.ContextMenu,ViewTitle.ContextMenu,TrackGrid.ContextMenu,AlbumList.ContextMenu}){menu.Items.Add(new Separator());var item=new MenuItem{Header=Localizer.T("Найти дубли…")};item.Click+=(_,_)=>{if(duplicatesWindow is not null){duplicatesWindow.Activate();return;}duplicatesWindow=new(()=>tracks.ToArray(),RemoveDuplicateEntries){Owner=UtilityOwner};duplicatesWindow.Closed+=(_,_)=>duplicatesWindow=null;duplicatesWindow.Show();};menu.Items.Add(item);}
 }
 internal bool RemoveDuplicateEntries(Track[] snapshot,HashSet<int> marked)
 {
  if(marked.Count==0 || !tracks.SequenceEqual(snapshot) || marked.Any(i=>i<0 || i>=snapshot.Length))return false;
  var removed=marked.Select(i=>snapshot[i]).ToHashSet();bool stop=current is not null && removed.Contains(current) && !snapshot.Where((t,i)=>!marked.Contains(i)).Contains(current);
  if(stop){playCancellation?.Cancel();audio.Stop();current=null;openingTrack=false;pendingSeek=null;ResetWaveform();}
  foreach(int index in marked.OrderByDescending(i=>i))tracks.RemoveAt(index);
  queue.RemoveAll(t=>removed.Contains(t) && !tracks.Contains(t));RefreshQueue();Renumber();UpdateCounts();PrepareFollowingTrack();SavePreferences();UpdateOutputLabels();SetPlayIcon();
  if(stop){TrackGrid.SelectedItem=tracks.FirstOrDefault();if(tracks.Count>0)UpdateInspector(tracks[0]);}
  StatusText.Text=$"Убрано из списка: {marked.Count} · файлы сохранены";return true;
 }
}
