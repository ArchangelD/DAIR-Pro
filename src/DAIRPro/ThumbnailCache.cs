namespace DAIRPro;

// Keep decoded covers bounded even after scrolling through thousands of albums.
internal static class ThumbnailCache
{
 internal const int Capacity=256;
 static readonly object gate=new();static readonly LinkedList<Track> recent=new();static readonly Dictionary<Track,LinkedListNode<Track>> entries=new();
 internal static int Count {get{lock(gate)return entries.Count;}}
 internal static void Touch(Track track)
 {
  lock(gate)
  {
   if(entries.TryGetValue(track,out var node)){recent.Remove(node);recent.AddFirst(node);}
   else entries[track]=recent.AddFirst(track);
   while(entries.Count>Capacity){var last=recent.Last!;recent.RemoveLast();entries.Remove(last.Value);last.Value.EvictThumbnail();}
  }
 }
}

// Cache reads must not queue behind tag extraction or audio-device I/O. Both lanes
// recheck viewport priority at dispatch, since a pending card can become visible.
internal sealed class ThumbnailQueue(int capacity)
{
 readonly object gate=new();
 readonly List<(Track track,Action run)> pending=[];
 int active;
 internal Task<T> Run<T>(Track track,Func<T> work)
 {
  var reply=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
  void Work(){try{reply.SetResult(work());}catch(Exception ex){reply.SetException(ex);}}
  lock(gate)
  {
   pending.Add((track,Work));
   if(active<capacity){active++;_=Task.Run(Drain);}
  }
  return reply.Task;
 }
 void Drain()
 {
  while(true)
  {
   Action run;
   lock(gate)
   {
    if(pending.Count==0){active--;return;}
    int best=0;long priority=Volatile.Read(ref pending[0].track.ThumbnailPriority);
    for(int i=1;i<pending.Count;i++)
    {
     long value=Volatile.Read(ref pending[i].track.ThumbnailPriority);
     if(value>priority){best=i;priority=value;}
    }
    run=pending[best].run;pending.RemoveAt(best);
   }
   run();
  }
 }
}