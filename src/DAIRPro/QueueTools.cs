using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace DAIRPro;

public partial class MainWindow
{
 readonly SessionStore queueStore=new(App.DataDirectory,"last-queue.json");
 bool queueSnapshotDirty=true;int queueRevision;Track[] queueSavedRows=[];string? queueSavedCurrent;Track? queueResumeTrack;
 void InitializeQueueTools()
 {
  var body=(StackPanel)QueueList.Parent;
  var actions=new WrapPanel{Margin=new(0,12,0,8)};body.Children.Add(actions);
  var save=new Button{Content=Localizer.T("Сохранить очередь…"),Padding=new(9,6,9,6)};actions.Children.Add(save);
  save.Click+=(_,_)=>SaveQueuePlaylist();
  var clear=new Button{Content=Localizer.T("Очистить"),Padding=new(9,6,9,6),Margin=new(8,0,0,0)};actions.Children.Add(clear);
  clear.Click+=(_,_)=>{var before=tracks.ToArray();var previous=queue.ToArray();queue=current is null?[]:[current];RememberCollectionAction("очистка очереди",before,previous);RefreshQueue();PrepareFollowingTrack();PersistQueue();};
  var restore=new CheckBox{Content=Localizer.T("Восстанавливать очередь после закрытия"),IsChecked=preferences.RestoreQueue,Margin=new(0,0,0,7)};body.Children.Add(restore);
  restore.Click+=(_,_)=>{preferences.RestoreQueue=restore.IsChecked==true;queueSnapshotDirty=true;SavePreferences();PersistQueue();};
  body.Children.Add(new TextBlock{Text=Localizer.T("Перетащи треки, чтобы изменить порядок.\nВосстановление не запускает музыку автоматически."),FontSize=11,Foreground=(System.Windows.Media.Brush)FindResource("Muted"),TextWrapping=TextWrapping.Wrap});
  QueuePopup.Opened+=(_,_)=>{save.IsEnabled=clear.IsEnabled=queue.Count>0;restore.IsChecked=preferences.RestoreQueue;};
 }
 void SaveQueuePlaylist()
 {
  if(queue.Count==0)return;QueuePopup.IsOpen=false;
  var dialog=new SaveFileDialog{Title=Localizer.T("Сохранить очередь в плейлист"),Filter="Плейлист UTF-8|*.m3u8",DefaultExt=".m3u8",FileName="D’AIR Pro queue.m3u8"};
  if(dialog.ShowDialog(UtilityOwner)!=true)return;
  try{ExportQueue(dialog.FileName);StatusText.Text=Localizer.Language=="en"?$"Queue saved · {Localizer.TrackCount(queue.Count)}":$"Очередь сохранена · {Localizer.TrackCount(queue.Count)}";}
  catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.T("Не удалось сохранить очередь: ")+ex.Message;}
 }
 internal void ExportQueue(string path)=>PlaylistFile.Write(path,queue.ToArray());
 void PersistQueue(bool force=false)
 {
  if(!preferences.RestoreQueue || sessionStarting || restoringSession || importing)return;
  string? cursor=current is not null && queue.Contains(current)?current.Identity:queueResumeTrack?.Identity;
  if(!force && !queueSnapshotDirty && cursor==queueSavedCurrent && queue.SequenceEqual(queueSavedRows))return;
  queueSavedRows=queue.Take(50000).ToArray();queueSavedCurrent=cursor;queueSnapshotDirty=false;
  var rows=queueSavedRows.DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).Select(t=>t.MetadataCopy()).ToList();
  queueStore.Save(new(1,rows,queueSavedRows.Select(t=>t.Identity).ToList(),cursor,0,"all",false,false,false,"",null,false,0));
 }
 internal async Task<bool> RestoreQueueAsync()
 {
  if(!preferences.RestoreQueue || queue.Count>0 || current is not null)return false;
  int revision=sessionRevision,queueAtStart=queueRevision;var saved=await Task.Run(queueStore.Load);
  if(saved is null || closing || importing || queue.Count>0 || current is not null || revision!=sessionRevision || queueAtStart!=queueRevision)return false;
  var known=tracks.GroupBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
  var favoriteIds=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var row in saved.Tracks)
  {
   MusicRelocation.Remap(row,preferences.RelocatedPaths);row.IsFavorite=favoriteIds.Contains(row.Identity);known.TryAdd(row.Identity,row);
  }
  queue=saved.Queue.Select(id=>MusicRelocation.ResolveIdentity(id,preferences.RelocatedPaths)).Where(known.ContainsKey).Select(id=>known[id]).ToList();
  queueResumeTrack=saved.Current is {} id && known.TryGetValue(MusicRelocation.ResolveIdentity(id,preferences.RelocatedPaths),out var resume)?resume:queue.FirstOrDefault();
  RefreshQueue();QueueList.SelectedItem=queueResumeTrack;
  if(queue.Count>0)StatusText.Text=Localizer.Language=="en"?$"Queue restored · {Localizer.TrackCount(queue.Count)} · press Play":$"Очередь восстановлена · {Localizer.TrackCount(queue.Count)} · нажми Play";
  return queue.Count>0;
 }
}
