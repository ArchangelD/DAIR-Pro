namespace DAIRPro;

// Exact ordered metadata snapshots avoid expensive key creation on a cache hit.
// Track reference is part of each key because views and queue use those objects.
internal sealed class TrackInputSnapshot<T>(Func<Track,T> key) where T:struct,IEquatable<T>
{
 T[]? previous;
 internal bool Matches(IEnumerable<Track> tracks)
 {
  if(previous is null)return false;
  int i=0;
  foreach(var track in tracks)
   if(i>=previous.Length||!previous[i++].Equals(key(track)))return false;
  return i==previous.Length;
 }
 internal void Capture(IEnumerable<Track> tracks)=>previous=tracks.Select(key).ToArray();
 internal void Clear()=>previous=null;
}
