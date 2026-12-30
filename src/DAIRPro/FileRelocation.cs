using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace DAIRPro;

public sealed record MissingMusic(string Path,string? CuePath,int TrackNumber,string Title,string Artist,string Album,double Duration,long? Bytes)
{
 public string Identity=>CuePath is null?Path:$"{CuePath}|{TrackNumber}";
 internal static MissingMusic From(Track t)=>new(t.Path,t.CuePath,t.TrackNumber,t.Title,t.Artist,t.Album,t.DurationSeconds,t.IndexedFileSize);
}
internal sealed record RelocationMatch(MissingMusic Missing,Track Found)
{
 public string Description=>$"{Missing.Artist} · {Missing.Title}\n{Missing.CuePath??Missing.Path}\n→ {Found.ImportPath}";
}
internal static class MusicRelocation
{
 internal static string ResolvePath(string path,IReadOnlyDictionary<string,string> links)
 {
  var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  while(visited.Add(path) && links.TryGetValue(path,out var next)){if(string.IsNullOrWhiteSpace(next))break;path=next;}return path;
 }
 internal static string ResolveIdentity(string id,IReadOnlyDictionary<string,string> links)
 {int separator=id.LastIndexOf('|');return separator>=0 && int.TryParse(id[(separator+1)..],out _)?ResolvePath(id[..separator],links)+id[separator..]:ResolvePath(id,links);}
 internal static void Remap(Track track,IReadOnlyDictionary<string,string> links)
 {string path=ResolvePath(track.Path,links),cue=track.CuePath is null?"":ResolvePath(track.CuePath,links);if(path==track.Path && (track.CuePath is null || cue==track.CuePath))return;track.Path=path;if(track.CuePath is not null)track.CuePath=cue;track.IsUnavailable=false;track.InvalidateArtwork();}
 static string Key(string value)=>value.Normalize(NormalizationForm.FormKC).Trim().ToUpperInvariant();
 internal static bool Matches(MissingMusic missing,Track fresh)
 {
  if((missing.CuePath is null)!=(fresh.CuePath is null) || missing.CuePath is not null && missing.TrackNumber!=fresh.TrackNumber)return false;
  if(Key(missing.Title)!=Key(fresh.Title) || Key(missing.Artist)!=Key(fresh.Artist) || Key(missing.Album)!=Key(fresh.Album))return false;
  if(missing.Duration<=0 || Math.Abs(missing.Duration-fresh.DurationSeconds)>.15 || string.IsNullOrWhiteSpace(missing.Artist))return false;
  if(!System.IO.Path.GetExtension(missing.Path).Equals(System.IO.Path.GetExtension(fresh.Path),StringComparison.OrdinalIgnoreCase))return false;
  return missing.Bytes is not {} size || fresh.IndexedFileSize==size;
 }
 internal static List<RelocationMatch> Find(IEnumerable<MissingMusic> missing,IEnumerable<Track> found)
 {
  var groups=found.GroupBy(t=>Key(t.Title)+"\0"+Key(t.Artist)).ToDictionary(g=>g.Key,g=>g.ToArray());var result=new List<RelocationMatch>();
  foreach(var old in missing.DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase))
  {
   if(File.Exists(old.Path) && (old.CuePath is null || File.Exists(old.CuePath)))continue;
   if(!groups.TryGetValue(Key(old.Title)+"\0"+Key(old.Artist),out var candidates))continue;
   var matches=candidates.Where(t=>Matches(old,t)).DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToArray();if(matches.Length==1)result.Add(new(old,matches[0]));
  }
  // Several former copies must not silently collapse onto a single file.
  var ambiguous=result.GroupBy(m=>m.Found.Identity,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
  return result.Where(m=>!ambiguous.Contains(m.Found.Identity)).ToList();
 }
}
public partial class MainWindow
{
 bool relocating;CancellationTokenSource? relocationCancellation;
 void InitializeRelocation()
 {
  preferences.RelocatedPaths=new(preferences.RelocatedPaths??[],StringComparer.OrdinalIgnoreCase);preferences.MissingMusic??=[];
  foreach(var menu in new[]{LibraryButton.ContextMenu,AddButton.ContextMenu}){var item=new MenuItem{Header=Localizer.T("Найти перемещённую музыку…")};item.Click+=async(_,_)=>await FindRelocatedMusicAsync();menu.Items.Add(item);}
 }
 void RememberMissingMusic(IEnumerable<Track> before,IEnumerable<Track> after)
 {
  var present=after.Select(t=>t.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase);
  var missing=preferences.MissingMusic.ToDictionary(t=>t.Identity,StringComparer.OrdinalIgnoreCase);
  foreach(var track in before)if(!present.Contains(track.Identity))missing[track.Identity]=MissingMusic.From(track);
  preferences.MissingMusic=missing.Values.Where(t=>!present.Contains(t.Identity)).TakeLast(10000).ToList();saveTimer.Stop();saveTimer.Start();
 }
 List<MissingMusic> RelocationSources()
 {
  var known=preferences.MissingMusic.Concat(tracks.Concat(queue).Concat(new[]{current}.OfType<Track>()).Select(MissingMusic.From)).ToList();
  known.AddRange(listeningHistory.Entries.Select(e=>new MissingMusic(e.Path,e.CuePath,e.TrackNumber,e.Title,e.Artist,e.Album,e.Duration,null)));
  return known.DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToList();
 }
 async Task FindRelocatedMusicAsync()
 {
  if(relocating || importing || committingArtwork || editingTags){StatusText.Text=Localizer.T("Дождись завершения текущей операции.");return;}
  var picker=new OpenFolderDialog{Title=Localizer.T("Где теперь находится музыка?"),Multiselect=false};if(picker.ShowDialog(UtilityOwner)!=true)return;
  relocating=true;using var cancellation=CancellationTokenSource.CreateLinkedTokenSource(libraryFolderCancellation.Token);relocationCancellation=cancellation;
  using var operation=BeginBackgroundOperation("Поиск перемещённой музыки…",cancellation.Cancel);var token=cancellation.Token;
  try
  {
   var sources=RelocationSources();var progress=new Progress<LibraryScanProgress>(p=>operation.Report(p.Total>0?$"Поиск перемещённой музыки · {p.Checked:N0} / {p.Total:N0}":$"Поиск перемещённой музыки · найдено файлов: {p.Found:N0}"));
   var matches=await Task.Run(()=>{var session=sessionStore.Load();if(session is not null)sources.AddRange(session.Tracks.Select(MissingMusic.From));var index=LibraryWatchIndex.Load(picker.FolderName,token);var loaded=index.Scan(picker.FolderName,token,progress);index.Save(picker.FolderName,token);return MusicRelocation.Find(sources,loaded);},token);token.ThrowIfCancellationRequested();if(closing)return;
   if(matches.Count==0){StatusText.Text=Localizer.T("Однозначных совпадений не найдено. Проверь папку, теги и доступность диска.");return;}
   var dialog=new StudioDialog{Title=Localizer.T("Проверь новые пути — D’AIR Pro"),Owner=UtilityOwner,Width=780,Height=540};var root=new DockPanel{Margin=new(22)};dialog.Content=root;
   var explanation=new TextBlock{Text=Localizer.T("Совпали название, исполнитель, альбом, длительность и формат; размер файла проверен, если был сохранён. Это сопоставление по метаданным. Отметь только верные соответствия. Музыкальные файлы и исходные плейлисты не перезаписываются."),TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,14)};DockPanel.SetDock(explanation,Dock.Top);root.Children.Add(explanation);
   var apply=new Button{Content=Localizer.T("Восстановить выбранные связи"),HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,12,0,0),Padding=new(12,8,12,8)};DockPanel.SetDock(apply,Dock.Bottom);root.Children.Add(apply);
   var addFolder=new CheckBox{Content=Localizer.T("Добавить выбранную папку в библиотеку, сохранив существующие папки"),Margin=new(0,8,0,8)};DockPanel.SetDock(addFolder,Dock.Bottom);root.Children.Add(addFolder);
   var rows=new StackPanel();var selected=new List<(CheckBox Box,RelocationMatch Match)>();foreach(var match in matches){var box=new CheckBox{Content=new TextBlock{Text=match.Description,TextWrapping=TextWrapping.Wrap},IsChecked=true,Margin=new(0,0,0,16)};selected.Add((box,match));rows.Children.Add(box);}root.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   apply.Click+=(_,_)=>dialog.DialogResult=true;
   operation.Report($"Найдено соответствий: {matches.Count} · ожидаю проверки");
   if(dialog.ShowDialog()!=true || closing || token.IsCancellationRequested)return;
   var choices=selected.Where(x=>x.Box.IsChecked==true).Select(x=>x.Match).ToArray();
   await Task.Run(()=>{foreach(var match in choices){token.ThrowIfCancellationRequested();if(File.Exists(match.Missing.Path) && (match.Missing.CuePath is null || File.Exists(match.Missing.CuePath)))throw new IOException("Исходный файл снова доступен. Повтори поиск.");var fresh=Library.ReadTracks(match.Found.ImportPath).FirstOrDefault(t=>t.Identity.Equals(match.Found.Identity,StringComparison.OrdinalIgnoreCase));if(fresh is null)throw new IOException("Найденный файл изменился.");fresh.IndexedFileSize=new FileInfo(fresh.Path).Length;if(!MusicRelocation.Matches(match.Missing,fresh))throw new IOException("Найденный файл изменился. Повтори поиск.");}},token);
   token.ThrowIfCancellationRequested();if(closing)return;ApplyRelocations(choices);
   if(choices.Length>0 && addFolder.IsChecked==true){var roots=LibraryWatchIndex.NormalizeRoots(ConfiguredLibraryRoots().Append(picker.FolderName));preferences.LibraryMusicFolders=roots;preferences.LibraryMusicFolder=roots[0];ExitLibrarySession();SavePreferences();await OpenLibraryFolderAsync(roots[0]);}
  }
  catch(OperationCanceledException){if(!closing)StatusText.Text=Localizer.T("Поиск перемещённой музыки отменён.");}
  catch(Exception ex){App.Log(ex);if(!closing)StatusText.Text=Localizer.T("Не удалось восстановить связи: ")+ex.Message;}
  finally{relocating=false;relocationCancellation=null;}
 }
 void ApplyRelocations(IEnumerable<RelocationMatch> matches)
 {
  var list=matches.ToArray();if(list.Length==0)return;CaptureListeningPosition();musicEditEpoch++;audio.CancelPreparedNext();collectionUndo.Clear();
  var links=preferences.RelocatedPaths;
  foreach(var match in list){if(!match.Missing.Path.Equals(match.Found.Path,StringComparison.OrdinalIgnoreCase)){links.Remove(match.Found.Path);links[match.Missing.Path]=match.Found.Path;}if(match.Missing.CuePath is {} oldCue && match.Found.CuePath is {} cue && !oldCue.Equals(cue,StringComparison.OrdinalIgnoreCase)){links.Remove(cue);links[oldCue]=cue;}}
  preferences.Favorites=preferences.Favorites.Select(id=>MusicRelocation.ResolveIdentity(id,links)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  preferences.Paths=preferences.Paths.Select(p=>MusicRelocation.ResolvePath(p,links)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  foreach(var bookmark in preferences.Bookmarks)bookmark.TrackId=MusicRelocation.ResolveIdentity(bookmark.TrackId,links);
  foreach(var track in tracks.Concat(queue).Concat(new[]{current,inspectorTrack}.OfType<Track>()).Distinct())MusicRelocation.Remap(track,links);
  historyById.Clear();historyArtwork.Clear();playingHistoryRow=null;listeningHistory.Relocate(links);preferences.MissingMusic.RemoveAll(m=>list.Any(r=>r.Missing.Identity.Equals(m.Identity,StringComparison.OrdinalIgnoreCase)));
  sessionRowsDirty=true;view?.Refresh();UpdateCounts();RefreshQueue();SetPlayIcon();PrepareFollowingTrack();SavePreferences();PersistSession();if(inspectorTrack is {} selected)UpdateInspector(selected,true);
  StatusText.Text=$"Восстановлено связей: {list.Length}. Для старых плейлистов новые пути применяются при открытии в D’AIR Pro.";
 }
}
