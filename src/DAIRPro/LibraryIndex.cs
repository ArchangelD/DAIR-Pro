using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
namespace DAIRPro;

internal sealed record LibraryScanProgress(int Found,int Checked,int Total);
// One worker owns an index. UI lists receive metadata copies, never its entries.
internal sealed partial class LibraryWatchIndex
{
 internal sealed record Row(Track Track,long? FileBytes);
 internal sealed record Entry(string Path,string Stamp,List<Row> Rows);
 internal sealed record Snapshot(int Version,string Root,List<Entry> Entries);
 readonly Dictionary<string,Entry> cache=new(StringComparer.OrdinalIgnoreCase);
 readonly HashSet<string> unreadableFolders=new(StringComparer.OrdinalIgnoreCase);
 static readonly JsonSerializerOptions json=CreateOptions();
 int revision,savedRevision=-1;
 internal int Reads{get;private set;}internal int Failures{get;private set;}
 internal bool LoadedFromDisk{get;private set;}
 internal int FullScans{get;private set;}internal int IncrementalScans{get;private set;}internal int ExaminedFiles{get;private set;}
 internal List<string> FailedPaths{get;}=[];
 static JsonSerializerOptions CreateOptions()
 {
  var resolver=new DefaultJsonTypeInfoResolver();resolver.Modifiers.Add(type=>
  {
   if(type.Type!=typeof(Track))return;
   foreach(var property in type.Properties.Where(p=>p.Name is nameof(Track.Number) or nameof(Track.IsFavorite) or nameof(Track.IsPlaying)).ToArray())type.Properties.Remove(property);
  });
  // In particular, never invoke Track.Thumbnail: it performs artwork I/O.
  return new(){IgnoreReadOnlyProperties=true,TypeInfoResolver=resolver};
 }
 internal static string NormalizeRoot(string root)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
 internal static string CachePath(string root)=>Path.Combine(App.DataDirectory,"Cache","LibraryIndexes",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("library-v1|"+NormalizeRoot(root).ToUpperInvariant())))+".json");
 static string Stamp(string path,IEnumerable<Track> tracks)=>string.Join("|",new[]{path}.Concat(tracks.Where(t=>t.CuePath is not null).Select(t=>t.Path)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).Select(p=>{var f=new FileInfo(p);return p+":"+f.Length+":"+f.LastWriteTimeUtc.Ticks;}));
 internal static LibraryWatchIndex Load(string root,CancellationToken token)
 {
  var result=new LibraryWatchIndex();root=NormalizeRoot(root);result.primaryRoot=root;string path=CachePath(root);
  using var pin=CacheMaintenance.Pin(path);
  try
  {
   // Only the local index is read here. No FileInfo/Exists/tag access on music.
   var info=new FileInfo(path);if(!info.Exists || info.Length>256L*1024*1024)return result;
   using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
   var snapshot=JsonSerializer.Deserialize<Snapshot>(file,json);
   if(snapshot is null || snapshot.Version!=1 || !root.Equals(snapshot.Root,StringComparison.OrdinalIgnoreCase) || snapshot.Entries is null)return result;
   foreach(var entry in snapshot.Entries)
   {
    token.ThrowIfCancellationRequested();
    if(entry is null || !Inside(entry.Path,root) || !Library.IsSupported(entry.Path) || string.IsNullOrEmpty(entry.Stamp) || entry.Rows is null || entry.Rows.Count==0)throw new InvalidDataException("Invalid library index entry.");
    foreach(var row in entry.Rows)
    {
     if(row is null)throw new InvalidDataException("Invalid library index row.");
     var t=row.Track;
     if(t is null || !Path.IsPathFullyQualified(t.Path) || !entry.Path.Equals(t.ImportPath,StringComparison.OrdinalIgnoreCase) || new[]{t.Title,t.Artist,t.Album,t.Genre,t.AlbumArtist,t.Edition,t.Format}.Any(s=>s is null) || !double.IsFinite(t.DurationSeconds) || t.DurationSeconds<0 || !double.IsFinite(t.StartSeconds) || t.EndSeconds is {} end && !double.IsFinite(end) || row.FileBytes<0)throw new InvalidDataException("Invalid library metadata.");
     t.IndexedFileSize=row.FileBytes;
    }
    if(!result.cache.TryAdd(entry.Path,entry))throw new InvalidDataException("Duplicate library index entry.");
   }
   result.LoadedFromDisk=true;result.savedRevision=0;CacheMaintenance.Touch(path);return result;
  }
  catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException){return new();}
 }
 static bool Inside(string path,string root)=>Path.IsPathFullyQualified(path) && Path.GetFullPath(path).StartsWith((Path.EndsInDirectorySeparator(root)?root:root+Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase);
 internal List<Track> Tracks()=>children is not null?CompositeTracks():Visible(cache.Values.SelectMany(e=>e.Rows.Select(r=>r.Track))).Select(t=>{var copy=t.MetadataCopy();copy.IsUnavailable=unreadableFolders.Any(folder=>t.ImportPath.Equals(folder,StringComparison.OrdinalIgnoreCase) || Inside(t.ImportPath,folder));return copy;}).ToList();
 IEnumerable<string> EnumerateIndexFiles(string root,CancellationToken token)
 {
  var pending=new Stack<string>();pending.Push(root);unreadableFolders.Clear();
  while(pending.TryPop(out var folder))
  {
   token.ThrowIfCancellationRequested();MediaWork.Checkpoint(token);string[] entries;
   try{entries=Directory.GetFileSystemEntries(folder);}
   catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
   {if(folder.Equals(root,StringComparison.OrdinalIgnoreCase))throw;unreadableFolders.Add(folder);continue;}
   foreach(string entry in entries)
   {
    token.ThrowIfCancellationRequested();FileAttributes attributes;
    try{attributes=File.GetAttributes(entry);}
    catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){unreadableFolders.Add(entry);continue;}
    if((attributes&(FileAttributes.ReparsePoint|FileAttributes.System))!=0)continue;
    if(attributes.HasFlag(FileAttributes.Directory))pending.Push(entry);else if(Library.IsSupported(entry))yield return entry;
   }
  }
 }
 static List<Track> Visible(IEnumerable<Track> tracks)
 {
  var rows=tracks.ToList();var sources=rows.Where(t=>t.CuePath is not null).Select(t=>t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
  return rows.Where(t=>t.CuePath is not null || !sources.Contains(t.Path)).DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToList();
 }
 internal void Seed(IEnumerable<Track> tracks)
 {
  foreach(var group in tracks.GroupBy(t=>t.ImportPath,StringComparer.OrdinalIgnoreCase))
  {
   var rows=group.Select(t=>t.MetadataCopy()).ToList();
   try{cache[group.Key]=new(group.Key,Stamp(group.Key,rows),rows.Select(t=>new Row(t,t.IndexedFileSize)).ToList());revision++;}catch(IOException){}catch(UnauthorizedAccessException){}
  }
 }
 internal List<Track> Scan(string folder,CancellationToken token,IProgress<LibraryScanProgress>? progress=null)
 {
  if(children is not null){FullScans++;return ScanRoots(token,progress);}
  MediaWork.Checkpoint(token);if(!Directory.Exists(folder))throw new DirectoryNotFoundException("Папка библиотеки временно недоступна.");
  FullScans++;ExaminedFiles=0;FailedPaths.Clear();var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var result=new List<Track>();Failures=0;var clock=Stopwatch.StartNew();
  foreach(var path in EnumerateIndexFiles(folder,token))
  {
   token.ThrowIfCancellationRequested();MediaWork.Checkpoint(token);paths.Add(path);
   if(clock.ElapsedMilliseconds>=150){progress?.Report(new(paths.Count,0,0));clock.Restart();}
  }
  progress?.Report(new(paths.Count,0,paths.Count));int count=0;
  foreach(var path in paths.Order(StringComparer.OrdinalIgnoreCase))
  {
   token.ThrowIfCancellationRequested();MediaWork.Checkpoint(token);cache.TryGetValue(path,out var old);
   try
   {
    ExaminedFiles++;string stamp=Stamp(path,old?.Rows.Select(r=>r.Track)??[]);
    if(old is not null && old.Stamp==stamp)result.AddRange(old.Rows.Select(r=>r.Track));
    else
    {
     using var stable=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
     var rows=Library.ReadTracks(path);Reads++;string after=Stamp(path,rows);
     if(Stamp(path,old?.Rows.Select(r=>r.Track)??[])!=stamp)throw new IOException("Файл изменился во время чтения.");
     foreach(var track in rows){track.IndexedFileSize=new FileInfo(track.Path).Length;track.AddedUtc=old is null?DateTimeOffset.UtcNow:old.Rows.FirstOrDefault(r=>r.Track.Identity.Equals(track.Identity,StringComparison.OrdinalIgnoreCase))?.Track.AddedUtc;}
     cache[path]=new(path,after,rows.Select(t=>new Row(t,t.IndexedFileSize)).ToList());revision++;result.AddRange(rows);
    }
   }
   catch(Exception ex) when(ex is not OperationCanceledException){Failures++;FailedPaths.Add(path);if(old is not null)result.AddRange(old.Rows.Select(r=>r.Track));}
   count++;if(clock.ElapsedMilliseconds>=150){progress?.Report(new(paths.Count,count,paths.Count));clock.Restart();}
  }
  token.ThrowIfCancellationRequested();
  foreach(var deleted in cache.Keys.Where(p=>!paths.Contains(p) && !unreadableFolders.Any(root=>p.Equals(root,StringComparison.OrdinalIgnoreCase) || Inside(p,root))).ToArray()){cache.Remove(deleted);revision++;}
  foreach(string unreadable in unreadableFolders){Failures++;FailedPaths.Add(unreadable);}
  progress?.Report(new(paths.Count,count,paths.Count));return Tracks();
 }
 internal List<Track> ScanChanges(string folder,IEnumerable<string> changes,CancellationToken token)
 {
  if(children is not null){IncrementalScans++;return ScanRoots(token,changes:changes);}
  MediaWork.Checkpoint(token);folder=NormalizeRoot(folder);if(!Directory.Exists(folder))throw new DirectoryNotFoundException("Папка библиотеки временно недоступна.");
  IncrementalScans++;ExaminedFiles=0;Failures=0;FailedPaths.Clear();var affected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(string change in changes.Distinct(StringComparer.OrdinalIgnoreCase))
  {
   token.ThrowIfCancellationRequested();string path=Path.GetFullPath(change);if(!Inside(path,folder) && !path.Equals(folder,StringComparison.OrdinalIgnoreCase))continue;
   foreach(var entry in cache.Values)
    if(entry.Path.Equals(path,StringComparison.OrdinalIgnoreCase) || Inside(entry.Path,path) || entry.Rows.Any(r=>r.Track.Path.Equals(path,StringComparison.OrdinalIgnoreCase) || Inside(r.Track.Path,path)))affected.Add(entry.Path);
   try
   {
    var attributes=File.GetAttributes(path);
    if(attributes.HasFlag(FileAttributes.ReparsePoint) || attributes.HasFlag(FileAttributes.System))continue;
    if(attributes.HasFlag(FileAttributes.Directory)){foreach(string child in Library.ScanFolder(path)){token.ThrowIfCancellationRequested();affected.Add(child);}}
    else if(Library.IsSupported(path))affected.Add(path);
   }
   catch(Exception ex) when(ex is FileNotFoundException or DirectoryNotFoundException){}
   catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Failures++;FailedPaths.Add(path);}
  }
  foreach(string path in affected.Order(StringComparer.OrdinalIgnoreCase))
  {
   token.ThrowIfCancellationRequested();MediaWork.Checkpoint(token);cache.TryGetValue(path,out var old);
   try
   {
    ExaminedFiles++;string stamp=Stamp(path,old?.Rows.Select(r=>r.Track)??[]);
    if(old is not null && old.Stamp==stamp)continue;
    using var stable=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
    var rows=Library.ReadTracks(path);Reads++;string after=Stamp(path,rows);
    if(Stamp(path,old?.Rows.Select(r=>r.Track)??[])!=stamp)throw new IOException("Файл изменился во время чтения.");
    foreach(var track in rows){track.IndexedFileSize=new FileInfo(track.Path).Length;track.AddedUtc=old is null?DateTimeOffset.UtcNow:old.Rows.FirstOrDefault(r=>r.Track.Identity.Equals(track.Identity,StringComparison.OrdinalIgnoreCase))?.Track.AddedUtc;}
    cache[path]=new(path,after,rows.Select(t=>new Row(t,t.IndexedFileSize)).ToList());revision++;
   }
   catch(Exception ex) when(ex is FileNotFoundException or DirectoryNotFoundException)
   {
    // A missing CUE source must not erase the CUE entry itself.
    if(!File.Exists(path)){if(cache.Remove(path))revision++;}else{Failures++;FailedPaths.Add(path);}
   }
   catch(Exception ex) when(ex is not OperationCanceledException){Failures++;FailedPaths.Add(path);}
  }
  token.ThrowIfCancellationRequested();return Tracks();
 }
 internal bool Save(string root,CancellationToken token)
 {
  if(children is not null){bool saved=true;foreach(var pair in children)saved=pair.Value.Save(pair.Key,token)&&saved;return saved;}
  if(revision==savedRevision)return true;
  string path=CachePath(root),temporary=path[..^5]+"."+Guid.NewGuid().ToString("N")+".tmp";
  using var pin=CacheMaintenance.Pin(path);
  try
  {
   token.ThrowIfCancellationRequested();Directory.CreateDirectory(Path.GetDirectoryName(path)!);
   using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
   {JsonSerializer.Serialize(file,new Snapshot(1,NormalizeRoot(root),cache.Values.ToList()),json);file.Flush(true);}
   token.ThrowIfCancellationRequested();File.Move(temporary,path,true);savedRevision=revision;CacheMaintenance.Schedule();return true;
  }
  catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException){return false;}
  finally{try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}}
 }
}
