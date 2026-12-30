namespace DAIRPro;

// Native callbacks only enqueue paths; all filesystem work stays on a worker.
internal sealed class LibraryChanges
{
 readonly object gate=new();readonly HashSet<string> paths=new(StringComparer.OrdinalIgnoreCase);bool full;
 internal void Add(string path){lock(gate){if(full)return;if(paths.Count>=4096){paths.Clear();full=true;}else paths.Add(path);}}
 internal void Audit(){lock(gate){full=true;paths.Clear();}}
 internal (bool Full,string[] Paths) Take(){lock(gate){var result=(full,paths.ToArray());full=false;paths.Clear();return result;}}
 internal bool Pending{get{lock(gate)return full || paths.Count>0;}}
}
