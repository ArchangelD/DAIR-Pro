using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;

internal sealed record TagPatch(string? Title=null,string? Artist=null,string? Album=null,string? Genre=null)
{
 internal bool Any=>Title is not null || Artist is not null || Album is not null || Genre is not null;
 internal static string[] Parts(string text)=>text.Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
 internal void Apply(TagLib.Tag tag){if(Title is not null)tag.Title=Title.Trim();if(Artist is not null)tag.Performers=Parts(Artist);if(Album is not null)tag.Album=Album.Trim();if(Genre is not null)tag.Genres=Parts(Genre);}
 internal static string[] Read(TagLib.Tag tag)=>[tag.Title??"",string.Join("; ",tag.Performers),tag.Album??"",string.Join("; ",tag.Genres)];
 internal static bool Supported(Track t)=>t.CuePath is null && ArtworkFile.Supported(t);
 internal static Task<PreparedArtwork> PrepareAsync(Track track,TagPatch patch,CancellationToken token)
 {
  if(!Supported(track))throw new NotSupportedException("Редактор поддерживает FLAC, MP3, M4A, WAV, AIFF и WMA. Названия CUE-фрагментов задаются в самом CUE; отдельный AAC не поддерживается.");
  if(!patch.Any)throw new ArgumentException("Отметь хотя бы одно поле для изменения.");
  string[]? expected=null;string? preserved=null;
  string Other(TagLib.Tag tag)=>JsonSerializer.Serialize(new{tag.AlbumArtists,tag.Composers,tag.Comment,tag.Year,tag.Track,tag.TrackCount,tag.Disc,tag.DiscCount,Gain=new[]{tag.ReplayGainTrackGain,tag.ReplayGainTrackPeak,tag.ReplayGainAlbumGain,tag.ReplayGainAlbumPeak}.Select(x=>x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)),Pictures=tag.Pictures.Select(p=>new{p.Type,p.MimeType,p.Description,Hash=Convert.ToHexString(SHA256.HashData(p.Data.Data))})});
  return ArtworkFile.PrepareChangeAsync(track,file=>{preserved=Other(file.Tag);patch.Apply(file.Tag);expected=Read(file.Tag);},file=>{if(expected is null || !Read(file.Tag).SequenceEqual(expected) || Other(file.Tag)!=preserved)throw new InvalidDataException("Проверка тегов или сохранности остальных полей не пройдена. Исходный файл не изменён.");},token);
 }
}
internal sealed record TagSaveResult(int Saved,List<string> Errors,bool Cancelled=false);
internal sealed class TagEditorWindow:StudioDialog
{
 readonly Track[] tracks;readonly Func<TagPatch,Action<string>,CancellationToken,Task<TagSaveResult>> save;
 readonly CheckBox[] apply=Enumerable.Range(0,4).Select(_=>new CheckBox{VerticalAlignment=VerticalAlignment.Center}).ToArray();
 internal readonly TextBox[] Fields=Enumerable.Range(0,4).Select(_=>new TextBox{MaxLength=2048,IsEnabled=false}).ToArray();
 internal readonly Button SaveButton=new(){Content=Localizer.T("Записать в музыкальные файлы"),IsEnabled=false};
 readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new(0,12,0,8)};
 readonly TextBox issues=new(){IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=90,Visibility=Visibility.Collapsed};
 readonly CancellationTokenSource lifetime=new();CancellationTokenSource? writing;bool busy,closePending,loading;
 internal TagEditorWindow(Track[] tracks,Func<TagPatch,Action<string>,CancellationToken,Task<TagSaveResult>> save,bool automatic=true)
 {
  this.tracks=tracks;this.save=save;Title=Localizer.T("Редактор тегов — D’AIR Pro");Width=690;Height=600;MinWidth=570;MinHeight=520;
  var root=new DockPanel{Margin=new(24)};Content=root;var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);footer.Children.Add(status);footer.Children.Add(issues);
  var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,12,0,0)};actions.Children.Add(SaveButton);var cancel=new Button{Content=Localizer.T("Закрыть"),Margin=new(10,0,0,0)};cancel.Click+=(_,_)=>Close();actions.Children.Add(cancel);footer.Children.Add(actions);
  var body=new StackPanel();root.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});body.Children.Add(new TextBlock{Text=tracks.Length==1?"Теги трека":"Теги · "+tracks.Length+" файлов",FontSize=23,Margin=new(0,0,0,10)});
  body.Children.Add(new TextBlock{Text=Localizer.T("Отмеченные поля будут записаны во все выбранные файлы. Неотмеченные поля сохранятся. Пустое отмеченное поле очищает тег."),TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new(0,0,0,14)});
  string[] labels=["Название","Исполнитель","Альбом","Жанр"];
  for(int i=0;i<4;i++){int index=i;var row=new Grid{Margin=new(0,0,0,10)};row.ColumnDefinitions.Add(new(){Width=new(30)});row.ColumnDefinitions.Add(new(){Width=new(100)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.Children.Add(apply[i]);apply[i].ToolTip=Localizer.T("Записать поле «")+labels[i]+"»";var label=new TextBlock{Text=labels[i],VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(label,1);row.Children.Add(label);Grid.SetColumn(Fields[i],2);row.Children.Add(Fields[i]);body.Children.Add(row);apply[i].Checked+=(_,_)=>EnableSave();apply[i].Unchecked+=(_,_)=>EnableSave();Fields[i].TextChanged+=(_,_)=>{if(!loading){apply[index].IsChecked=true;EnableSave();}};}
  body.Children.Add(new TextBlock{Text=Localizer.T("Несколько исполнителей или жанров разделяй точкой с запятой (;). Для разных значений поле остаётся пустым, пока ты не задашь общее."),FontSize=10,TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,12)});
  body.Children.Add(new TextBox{Text=string.Join(Environment.NewLine,tracks.Select(t=>t.Path)),IsReadOnly=true,TextWrapping=TextWrapping.NoWrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Height=88});
  body.Children.Add(new TextBlock{Text=Localizer.T("Звук не перекодируется. Обложки и остальные теги сохраняются. Запись выполняется отдельно для каждого файла; отмена останавливает оставшиеся файлы."),FontSize=10,TextWrapping=TextWrapping.Wrap,Margin=new(0,12,0,0)});
  SaveButton.Click+=async(_,_)=>await SaveAsync();Closing+=(_,e)=>{if(busy){e.Cancel=true;closePending=true;writing?.Cancel();status.Text=Localizer.T("Завершаю текущую операцию…");}else lifetime.Cancel();};Closed+=(_,_)=>lifetime.Dispose();
  if(automatic)Loaded+=async(_,_)=>await LoadAsync();
 }
 void EnableSave()=>SaveButton.IsEnabled=!busy && Fields.All(f=>f.IsEnabled) && apply.Any(c=>c.IsChecked==true);
 internal async Task LoadAsync()
 {
  status.Text=Localizer.T("Читаю текущие теги…");var token=lifetime.Token;
  try{var rows=await Task.Run(()=>tracks.Select(t=>{token.ThrowIfCancellationRequested();using var file=TagLib.File.Create(t.Path);return TagPatch.Read(file.Tag);}).ToArray(),token);
   loading=true;for(int i=0;i<4;i++){var values=rows.Select(r=>r[i]).Distinct().ToArray();Fields[i].Text=values.Length==1?values[0]:"";Fields[i].ToolTip=values.Length>1?"Разные значения. Не отмечай поле, чтобы сохранить их.":values[0];Fields[i].IsEnabled=true;}loading=false;status.Text=Localizer.T("Измени нужные поля и нажми «Записать в музыкальные файлы».");EnableSave();
  }catch(OperationCanceledException){}catch(Exception ex){status.Text=Localizer.T("Не удалось прочитать теги: ")+ex.Message;}
 }
 internal async Task SaveAsync()
 {
  if(busy || !SaveButton.IsEnabled)return;string? Value(int i)=>apply[i].IsChecked==true?Fields[i].Text:null;var patch=new TagPatch(Value(0),Value(1),Value(2),Value(3));busy=true;writing=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);SaveButton.IsEnabled=false;foreach(var field in Fields)field.IsEnabled=false;foreach(var box in apply)box.IsEnabled=false;
  try{var result=await save(patch,text=>status.Text=text,writing.Token);status.Text=$"Записано: {result.Saved} · ошибок: {result.Errors.Count}"+(result.Cancelled?" · оставшиеся файлы отменены":"");issues.Text=string.Join(Environment.NewLine,result.Errors);issues.Visibility=result.Errors.Count>0?Visibility.Visible:Visibility.Collapsed;if(!result.Cancelled && result.Errors.Count==0)closePending=true;}
  catch(Exception ex){App.Log(ex);status.Text=Localizer.T("Запись не завершена: ")+ex.Message;}
  finally{busy=false;writing.Dispose();writing=null;foreach(var field in Fields)field.IsEnabled=true;foreach(var box in apply)box.IsEnabled=true;EnableSave();if(closePending)Close();}
 }
}
public partial class MainWindow
{
 TagEditorWindow? tagEditor;bool editingTags;
 void InitializeTagEditing()
 {
  void Menu(FrameworkElement control,Func<Track[]> selection){var menu=control.ContextMenu??=new ContextMenu();var item=new MenuItem{Header=Localizer.T("Редактировать теги…")};menu.Items.Add(new Separator());menu.Items.Add(item);menu.Opened+=(_,_)=>{var selected=selection();item.IsEnabled=selected.Length>0 && selected.All(TagPatch.Supported);item.ToolTip=item.IsEnabled?"Название, исполнитель, альбом и жанр. Ctrl/Shift — выбрать несколько треков.":"FLAC, MP3, M4A, WAV, AIFF, WMA; поля CUE задаются в самом CUE-файле.";};item.Click+=(_,_)=>{if(tagEditor is not null){tagEditor.Activate();return;}var selected=selection().DistinctBy(t=>t.Path,StringComparer.OrdinalIgnoreCase).ToArray();if(selected.Length==0)return;tagEditor=new(selected,(patch,status,token)=>SaveTagsAsync(selected,patch,status,token)){Owner=UtilityOwner};tagEditor.Closed+=(_,_)=>tagEditor=null;tagEditor.ShowDialog();};}
  Menu(TrackGrid,()=>TrackGrid.SelectedItems.OfType<Track>().ToArray());Menu(AlbumTracks,()=>AlbumTracks.SelectedItems.OfType<Track>().ToArray());Menu(QueueList,()=>QueueList.SelectedItems.OfType<Track>().ToArray());Menu(AlbumList,()=>selectedAlbum?.Tracks.ToArray()??[]);
 }
 internal async Task<TagSaveResult> SaveTagsAsync(IEnumerable<Track> selection,TagPatch patch,Action<string> status,CancellationToken token)
 {
  if(editingTags || committingArtwork)throw new InvalidOperationException("Уже выполняется запись в музыкальный файл.");editingTags=true;int saved=0;var errors=new List<string>();bool cancelled=false,entered=false;
  try{await shellOpenGate.WaitAsync(token);entered=true;var files=selection.DistinctBy(t=>t.Path,StringComparer.OrdinalIgnoreCase).ToArray();foreach(var track in files){
   try{
    token.ThrowIfCancellationRequested();status($"Записываю теги · {saved+errors.Count+1}/{files.Length} · {Path.GetFileName(track.Path)}");using var lease=await MediaWork.AnalysisAsync(token);using var prepared=await TagPatch.PrepareAsync(track,patch,token);
    await CommitMusicEditAsync(track,prepared,()=>RefreshEditedMetadata(track.Path),token);saved++;
   }catch(OperationCanceledException){cancelled=true;break;}catch(Exception ex){App.Log(ex);errors.Add(Path.GetFileName(track.Path)+": "+ex.Message);}
  }}catch(OperationCanceledException){cancelled=true;}finally{if(entered)shellOpenGate.Release();editingTags=false;if(librarySession)ScheduleLibraryRefresh();}
  return new(saved,errors,cancelled);
 }
 void RefreshEditedMetadata(string path)
 {
  var known=tracks.Concat(queue).Concat(new[]{current,inspectorTrack}.OfType<Track>()).Distinct().Where(t=>SameMusicPath(t.Path,path)).ToArray();
  var sources=new Dictionary<string,Track>(StringComparer.OrdinalIgnoreCase);foreach(var import in known.Select(t=>t.ImportPath).Distinct(StringComparer.OrdinalIgnoreCase))foreach(var row in Library.ReadTracks(import))sources[row.Identity]=row;
  foreach(var old in known)if(sources.TryGetValue(old.Identity,out var fresh)){old.CopyMetadata(fresh);old.InvalidateArtwork();}
  view?.Refresh();UpdateCounts();if(inspectorTrack is {} inspected)UpdateInspector(inspected,true);mediaControls?.InvalidateMetadata();SyncWindowsMedia(true);SyncMiniPlayer();SavePreferences();
 }
}
