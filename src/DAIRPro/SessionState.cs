using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;
internal sealed record SessionSnapshot(int Version,List<Track> Tracks,List<string> Queue,string? Current,double Position,string Category,bool Albums,bool Library,bool History,string Query,string? Album,bool Detail,double Scroll,List<string>? Visible=null,string? SnapshotId=null);
internal sealed class SessionStore(string directory,string filename="last-session.json")
{
 readonly string path=Path.Combine(directory,filename);Task pending=Task.CompletedTask;readonly object gate=new();
 readonly string checkpointPath=Path.Combine(directory,filename+".checkpoint");
 readonly bool compact=filename=="last-session.json";
 SessionSnapshot? latest,committed;bool writing;
 sealed record Checkpoint(string SnapshotId,string? Current,double Position,string Category,bool Albums,bool Library,bool History,string Query,string? Album,bool Detail,double Scroll);
 Checkpoint Cursor(SessionSnapshot s,string id)=>new(id,s.Current,s.Position,s.Category,s.Albums,s.Library,s.History,s.Query,s.Album,s.Detail,s.Scroll);
 void WriteAtomic<T>(string destination,T value)
 {
  string temporary=destination+".tmp";
  try{Directory.CreateDirectory(directory);File.WriteAllText(temporary,JsonSerializer.Serialize(value,json));File.Move(temporary,destination,true);}
  finally{try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}}
 }
 static readonly JsonSerializerOptions json=new(){IgnoreReadOnlyProperties=true};
 internal SessionSnapshot? Load()
 {
  try
  {
   if(new FileInfo(path) is not {Exists:true,Length:<64*1024*1024})return null;
   var value=JsonSerializer.Deserialize<SessionSnapshot>(File.ReadAllText(path),json);
   if(value is null || value.Version!=1 || value.Tracks is null || value.Tracks.Count>50000 || value.Queue is null || value.Queue.Count>50000 || value.Queue.Any(string.IsNullOrEmpty) || value.Visible is {Count:>50000} || value.Visible?.Any(string.IsNullOrEmpty)==true || !double.IsFinite(value.Position) || value.Position<0 || !double.IsFinite(value.Scroll) || value.Scroll<0)return null;
   foreach(var row in value.Tracks)if(row is null || !Path.IsPathFullyQualified(row.Path) || row.CuePath is not null && !Path.IsPathFullyQualified(row.CuePath) || !double.IsFinite(row.DurationSeconds) || row.DurationSeconds<0 || !double.IsFinite(row.StartSeconds) || row.StartSeconds<0 || row.EndSeconds is {} end && (!double.IsFinite(end) || end<row.StartSeconds) || new[]{row.Title,row.Artist,row.Album,row.Genre,row.Format,row.AlbumArtist,row.Edition}.Any(s=>s is null))return null;
   if(compact && value.SnapshotId is {} id)
   {
    try
    {
     if(new FileInfo(checkpointPath) is {Exists:true,Length:<1024*1024} && JsonSerializer.Deserialize<Checkpoint>(File.ReadAllText(checkpointPath),json) is {} c && c.SnapshotId==id && double.IsFinite(c.Position) && c.Position>=0 && double.IsFinite(c.Scroll) && c.Scroll>=0 && c.Category is not null && c.Query is not null && (c.Current is null || value.Tracks.Any(t=>t.Identity.Equals(c.Current,StringComparison.OrdinalIgnoreCase))))
      value=value with{Current=c.Current,Position=c.Position,Category=c.Category,Albums=c.Albums,Library=c.Library,History=c.History,Query=c.Query,Album=c.Album,Detail=c.Detail,Scroll=c.Scroll};
    }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException){}
   }
   return value;
  }
  catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException){return null;}
 }
 internal void Save(SessionSnapshot value)
 {
  lock(gate)
  {
   latest=value;
   if(!writing){writing=true;pending=Task.Run(Drain);}
  }
 }
 void Drain()
 {
  while(true)
  {
   SessionSnapshot value;
   lock(gate){if(latest is null){writing=false;return;}value=latest;latest=null;}
   try
   {
    bool same=compact && committed is {} old && ReferenceEquals(old.Tracks,value.Tracks) && old.Queue.SequenceEqual(value.Queue,StringComparer.OrdinalIgnoreCase) &&
      ((old.Visible is null && value.Visible is null)||(old.Visible is not null && value.Visible is not null && old.Visible.SequenceEqual(value.Visible,StringComparer.OrdinalIgnoreCase)));
    if(!same)
    {
     var full=value with{SnapshotId=compact?Guid.NewGuid().ToString("N"):null};WriteAtomic(path,full);committed=full;
    }
    else
    {
     var cursor=Cursor(value,committed!.SnapshotId!);
     if(cursor!=Cursor(committed,committed.SnapshotId!)){WriteAtomic(checkpointPath,cursor);committed=value with{SnapshotId=committed.SnapshotId};}
    }
   }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){App.Log(ex);}
  }
 }

 internal Task FlushAsync(){lock(gate)return pending;}
}
public partial class MainWindow
{
 readonly SessionStore sessionStore=new(App.DataDirectory);long sessionSavedAt;bool sessionStarting=true,restoringSession,sessionRowsDirty=true;int sessionRevision;List<Track> sessionRows=[];double? sessionResumePosition;
 void InitializeSessionState()
 {
  tracks.CollectionChanged+=(_,_)=>{sessionRowsDirty=true;sessionRevision++;};
  var option=new MenuItem{Header=Localizer.T("Восстанавливать последний сеанс"),IsCheckable=true,IsChecked=preferences.RestoreLastSession};
  option.Click+=(_,_)=>{preferences.RestoreLastSession=option.IsChecked;sessionRowsDirty=true;SavePreferences();if(option.IsChecked)PersistSession();};OutputSettingsButton.ContextMenu??=new();OutputSettingsButton.ContextMenu.Items.Add(option);
 }
 void TickSession(){if(Environment.TickCount64-sessionSavedAt<20000)return;sessionSavedAt=Environment.TickCount64;PersistSession();PersistQueue();}
 static ScrollViewer? SessionScroll(DependencyObject parent)
 {
  if(parent is ScrollViewer scroll)return scroll;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var found=SessionScroll(VisualTreeHelper.GetChild(parent,i));if(found is not null)return found;}return null;
 }
 void PersistSession()
 {
  if(!preferences.RestoreLastSession || sessionStarting || restoringSession || importing)return;
  if(sessionRowsDirty){sessionRows=tracks.Concat(queue).Concat(new[]{current}.OfType<Track>()).DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).Take(50000).Select(t=>t.MetadataCopy()).ToList();sessionRowsDirty=false;}
  double position=sessionResumePosition??audio.Position;
  var area=preferences.AlbumView?(DependencyObject)(compactAlbumTracks?AlbumTracks:AlbumList):TrackPresentationSurface;
  sessionStore.Save(new(1,sessionRows,queue.Take(50000).Select(t=>t.Identity).ToList(),current?.Identity,Math.Max(0,position),category,preferences.AlbumView,librarySession,historyVisible,SearchBox.Text,selectedAlbum?.Key,compactAlbumTracks,SessionScroll(area)?.VerticalOffset??0,tracks.Take(50000).Select(t=>t.Identity).ToList()));
 }
 internal async Task<bool> RestoreSessionAsync()
 {
  if(!preferences.RestoreLastSession)return false;int revision=sessionRevision;var saved=await Task.Run(sessionStore.Load);if(saved is null || closing || importing || current is not null || revision!=sessionRevision)return false;
  restoringSession=true;
  try
  {
   foreach(var row in saved.Tracks)MusicRelocation.Remap(row,preferences.RelocatedPaths);
   saved=saved with{Queue=saved.Queue.Select(id=>MusicRelocation.ResolveIdentity(id,preferences.RelocatedPaths)).ToList(),Visible=saved.Visible?.Select(id=>MusicRelocation.ResolveIdentity(id,preferences.RelocatedPaths)).ToList(),Current=saved.Current is null?null:MusicRelocation.ResolveIdentity(saved.Current,preferences.RelocatedPaths)};
   var rows=saved.Tracks.DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToList();var known=rows.ToDictionary(t=>t.Identity,StringComparer.OrdinalIgnoreCase);
   var favoriteIds=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var row in rows)row.IsFavorite=favoriteIds.Contains(row.Identity);
   explorerSession=true;tracks.ReplaceAll((saved.Visible??rows.Select(t=>t.Identity).ToList()).Where(known.ContainsKey).Select(id=>known[id]));queue=preferences.RestoreQueue?saved.Queue.Where(known.ContainsKey).Select(id=>known[id]).ToList():[];RefreshQueue();
   if(saved.Library && preferences.LibraryMusicFolder.Length>0)
   {
    librarySession=true;displayedLibraryFolder=preferences.LibraryMusicFolder;
    var index=await Task.Run(()=>LibraryWatchIndex.LoadMany(ConfiguredLibraryRoots(),libraryFolderCancellation.Token));
    // Session metadata is also a fallback for a moved/unavailable disk; indexes
    // remain the authority for subsequent reconciliation.
    StartLibraryWatching(displayedLibraryFolder,index);
   }
   category=saved.Category is "hires" or "favorites"?saved.Category:"all";SetCategory(category,category=="hires"?"Hi-Res":category=="favorites"?"Избранное":"Коллекция");SetAlbumView(saved.Albums&&category=="all",false);UpdateCounts();
   selectedAlbum=albums.FirstOrDefault(a=>a.Key==saved.Album);if(selectedAlbum is not null){AlbumList.SelectedItem=selectedAlbum;if(saved.Detail)OpenAlbumTracks();}
   current=saved.Current is not null && known.TryGetValue(saved.Current,out var playing)?playing:null;
   if(current is not null){sessionResumePosition=Math.Clamp(saved.Position,0,Math.Max(0,current.DurationSeconds));UpdateInspector(current,true);TrackGrid.SelectedItem=current;DurationText.Text=Library.Time(current.DurationSeconds);}
   if(saved.History)ShowListeningHistory();SearchBox.Text=saved.Query??"";ApplySearch();RefreshLibraryTab();RefreshPlaybackPosition();SetPlayIcon();
   await Dispatcher.InvokeAsync(()=>{RootSurface.UpdateLayout();SessionScroll(preferences.AlbumView?(DependencyObject)(saved.Detail?AlbumTracks:AlbumList):TrackPresentationSurface)?.ScrollToVerticalOffset(saved.Scroll);},DispatcherPriority.Loaded);
   StatusText.Text=Localizer.T("Последний сеанс восстановлен · нажми Play для продолжения");sessionRowsDirty=true;return true;
  }
  finally{restoringSession=false;}
 }
}
