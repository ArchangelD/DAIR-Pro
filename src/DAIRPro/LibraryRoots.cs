using System.IO;
namespace DAIRPro;

internal sealed partial class LibraryWatchIndex
{
 Dictionary<string,LibraryWatchIndex>? children;string primaryRoot="";
 readonly HashSet<string> unavailable=new(StringComparer.OrdinalIgnoreCase);
 internal IReadOnlyList<string> Roots=>children?.Keys.ToArray()??(primaryRoot.Length>0?[primaryRoot]:[]);
 internal IReadOnlyList<string> UnavailableRoots=>unavailable.ToArray();
 internal static List<string> NormalizeRoots(IEnumerable<string> roots)
 {
  var all=roots.Where(s=>!string.IsNullOrWhiteSpace(s)).Select(NormalizeRoot).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  return all.Where(s=>!all.Any(parent=>!parent.Equals(s,StringComparison.OrdinalIgnoreCase) && Inside(s,parent))).ToList();
 }
 internal static LibraryWatchIndex LoadMany(IEnumerable<string> folders,CancellationToken token)
 {
  var roots=NormalizeRoots(folders);if(roots.Count==0)throw new ArgumentException("Выбери папку библиотеки");
  if(roots.Count==1)return Load(roots[0],token);
  var result=new LibraryWatchIndex{primaryRoot=roots[0],children=new(StringComparer.OrdinalIgnoreCase)};
  foreach(var root in roots){token.ThrowIfCancellationRequested();result.children.Add(root,Load(root,token));}
  result.LoadedFromDisk=result.children.Values.Any(v=>v.LoadedFromDisk);return result;
 }
 List<Track> CompositeTracks()
 {
  return children!.SelectMany(pair=>pair.Value.Tracks().Select(track=>{track.IsUnavailable|=unavailable.Contains(pair.Key);return track;})).DistinctBy(t=>t.Identity,StringComparer.OrdinalIgnoreCase).ToList();
 }
 List<Track> ScanRoots(CancellationToken token,IProgress<LibraryScanProgress>? progress=null,IEnumerable<string>? changes=null)
 {
  Failures=0;FailedPaths.Clear();var paths=changes?.ToArray();
  foreach(var pair in children!)
  {
   token.ThrowIfCancellationRequested();
   try
   {
    if(paths is null)pair.Value.Scan(pair.Key,token,progress);
    else pair.Value.ScanChanges(pair.Key,paths.Where(p=>p.Equals(pair.Key,StringComparison.OrdinalIgnoreCase) || Inside(p,pair.Key)),token);
    unavailable.Remove(pair.Key);Failures+=pair.Value.Failures;FailedPaths.AddRange(pair.Value.FailedPaths);
   }
   catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){unavailable.Add(pair.Key);Failures++;}
  }
  Reads=children.Values.Sum(c=>c.Reads);ExaminedFiles=children.Values.Sum(c=>c.ExaminedFiles);
  return CompositeTracks();
 }
}
