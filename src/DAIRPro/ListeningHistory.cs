using System.IO;
using System.Text.Json;
namespace DAIRPro;

internal sealed record ListeningEntry(string Id,DateTimeOffset When,string Path,string? CuePath,int TrackNumber,string Title,string Artist,string Album,double Duration,double Position,bool Completed)
{
 internal string Identity=>CuePath is null?Path:$"{CuePath}|{TrackNumber}";
 public string Label=>$"{When.ToLocalTime():dd.MM.yyyy HH:mm}   {Title}\n{Artist} · {Album}   ·   {(Completed?"Прослушано":Library.Time(Position)+" / "+Library.Time(Duration))}";
}
internal sealed class ListeningHistory
{
 internal const int Limit=1000;readonly string path;readonly List<ListeningEntry> entries=[];Task pending=Task.CompletedTask;string? active;
 internal IReadOnlyList<ListeningEntry> Entries=>entries;
 internal string? ActiveId=>active;
 internal event Action? Changed;
 internal ListeningHistory(string directory)
 {
  path=System.IO.Path.Combine(directory,"listening-history.json");
  try{if(new FileInfo(path) is {Exists:true,Length:<4*1024*1024})entries.AddRange((JsonSerializer.Deserialize<List<ListeningEntry>>(File.ReadAllText(path))??[]).Where(e=>e is not null && !string.IsNullOrWhiteSpace(e.Path) && e.Title is not null && e.Artist is not null && e.Album is not null && double.IsFinite(e.Position) && double.IsFinite(e.Duration) && e.Position is >=0 and <=31536000 && e.Duration is >=0 and <=31536000).TakeLast(Limit));}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){}
 }
 internal void Begin(Track track,double position)
 {
  var entry=new ListeningEntry(Guid.NewGuid().ToString("N"),DateTimeOffset.UtcNow,track.Path,track.CuePath,track.TrackNumber,track.Title,track.Artist,track.Album,Math.Max(0,track.DurationSeconds),Math.Max(0,position),false);
  entries.Add(entry);active=entry.Id;if(entries.Count>Limit)entries.RemoveRange(0,entries.Count-Limit);Save();
 }
 internal void Capture(Track? track,double position,bool complete=false)
 {
  if(track is null || !double.IsFinite(position))return;int index=entries.FindLastIndex(e=>e.Id==active && e.Identity.Equals(track.Identity,StringComparison.OrdinalIgnoreCase));if(index<0)return;
  var old=entries[index];double next=Math.Clamp(position,0,Math.Max(old.Duration,position));bool ended=complete || old.Duration>0 && next>=old.Duration-.25;
  var replacement=old with{Position=complete?old.Duration:next,Completed=ended};if(replacement==old)return;entries[index]=replacement;Save();
 }
 internal void CompleteActive(){if(entries.LastOrDefault(e=>e.Id==active) is {} e){entries[entries.IndexOf(e)]=e with{Position=e.Duration,Completed=true};Save();}}
 internal void Relocate(IReadOnlyDictionary<string,string> links)
 {
  for(int i=0;i<entries.Count;i++){var e=entries[i];entries[i]=e with{Path=MusicRelocation.ResolvePath(e.Path,links),CuePath=e.CuePath is null?null:MusicRelocation.ResolvePath(e.CuePath,links)};}Save();
 }
 internal void Clear(){entries.Clear();active=null;Save();}
 void Save()
 {
  var snapshot=entries.ToArray();pending=pending.ContinueWith(_=>
  {
   string temp=path+".tmp";try{Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);File.WriteAllText(temp,JsonSerializer.Serialize(snapshot,new JsonSerializerOptions{IgnoreReadOnlyProperties=true}));File.Move(temp,path,true);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){App.Log(ex);}finally{try{File.Delete(temp);}catch{}}
  },CancellationToken.None,TaskContinuationOptions.None,TaskScheduler.Default);Changed?.Invoke();
 }
 internal Task FlushAsync()=>pending;
}
public partial class MainWindow
{
 readonly ListeningHistory listeningHistory=new(App.DataDirectory);long lastHistoryCapture;
 void CaptureListeningPosition(){if(audio.HasTrack && !openingTrack)listeningHistory.Capture(current,audio.Position);}
 void TickListeningHistory(){if(Environment.TickCount64-lastHistoryCapture<10000)return;lastHistoryCapture=Environment.TickCount64;CaptureListeningPosition();}
 internal async Task<(bool Started,string Message)> PlayHistoryAsync(ListeningEntry entry,bool resume)
 {
  if(importing || committingArtwork || editingTags || openingTrack)return (false,"Дождись завершения текущей операции.");
  entry=ResolveHistoryEntry(entry);
  List<Track> loaded;
  try{loaded=await Task.Run(()=>{string source=entry.CuePath??entry.Path;if(!File.Exists(source) || !File.Exists(entry.Path))throw new FileNotFoundException("Файл не найден",source);return Library.ReadTracks(source);});}
  catch(FileNotFoundException){return (false,"Файл недоступен. Подключи диск или проверь, не был ли файл перемещён.");}
  catch(DirectoryNotFoundException){return (false,"Папка недоступна. Подключи диск и повтори запуск.");}
  if(closing)return (false,"Плеер закрывается.");
  var fresh=loaded.FirstOrDefault(t=>t.Identity.Equals(entry.Identity,StringComparison.OrdinalIgnoreCase));if(fresh is null)return (false,"Запись не найдена в CUE. Проверь, не изменился ли файл.");
  var track=tracks.Concat(queue).FirstOrDefault(t=>t.Identity.Equals(fresh.Identity,StringComparison.OrdinalIgnoreCase))??fresh;
  if(deviceBlocked && !await ResumeSelectedOutputForHistory())return (false,"Подключи выбранное аудиоустройство и повтори запуск.");
  double position=resume && !entry.Completed && entry.Position<fresh.DurationSeconds-.25?entry.Position:0;
  string? previousSession=listeningHistory.ActiveId;await StartTrackAsync(track,false,position);
  bool started=audio.IsPlaying && ReferenceEquals(current,track) && listeningHistory.ActiveId!=previousSession;
  if(started)KeepHistoryPlaybackVisible(track);
  return (started,started?"Воспроизводится: "+track.Title+(position>0?" · с "+Library.Time(position):""):"Не удалось начать воспроизведение. Проверь аудиовыход.");
 }
 ListeningEntry ResolveHistoryEntry(ListeningEntry entry)=>entry with{Path=MusicRelocation.ResolvePath(entry.Path,preferences.RelocatedPaths),CuePath=entry.CuePath is null?null:MusicRelocation.ResolvePath(entry.CuePath,preferences.RelocatedPaths)};
 async Task<bool> ResumeSelectedOutputForHistory(){bool available=await Task.Run(()=>OutputAvailable(preferences.Mode,preferences.Device));if(!available || closing)return false;deviceBlocked=false;disconnectedWindow?.Close();return true;}
}
