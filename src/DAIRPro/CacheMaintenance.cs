using System.IO;
using System.Text.RegularExpressions;
namespace DAIRPro;
internal static class CacheMaintenance
{
 internal const long LimitBytes=512L*1024*1024;
 static readonly object gate=new();static readonly Dictionary<string,int> pinned=new(StringComparer.OrdinalIgnoreCase);static Task? pending;static long lastRun;
 sealed class PinLease(string path):IDisposable
 {bool disposed;public void Dispose(){lock(gate){if(disposed)return;disposed=true;if(--pinned[path]==0)pinned.Remove(path);}}}
 internal static IDisposable Pin(string path){path=Path.GetFullPath(path);lock(gate)pinned[path]=pinned.GetValueOrDefault(path)+1;return new PinLease(path);}
 internal static void Touch(string path){try{File.SetLastAccessTimeUtc(path,DateTime.UtcNow);}catch(IOException){}catch(UnauthorizedAccessException){}}
 internal static void Schedule(bool force=false)
 {
  lock(gate)
  {
   if(pending is {IsCompleted:false} || !force && Environment.TickCount64-lastRun<60000)return;
   lastRun=Environment.TickCount64;pending=Task.Run(()=>{try{Prune(Path.Combine(App.DataDirectory,"Cache"),LimitBytes,DateTime.UtcNow);}catch(IOException){}catch(UnauthorizedAccessException){}});
  }
 }
 internal static (long Retained,int Removed) Prune(string root,long limit,DateTime now)
 {
  root=Path.GetFullPath(root);if(!Directory.Exists(root) || (File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)return (0,0);
  var results=new List<FileInfo>();int removed=0;
  foreach(string folder in new[]{"Waveforms","Loudness","Thumbnails","AudioHashes","Chromaprint"})
  {
   string path=Path.Combine(root,folder);if(!Directory.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
   foreach(var file in new DirectoryInfo(path).EnumerateFiles())
   {
    if((file.Attributes&FileAttributes.ReparsePoint)!=0)continue;
    if(Regex.IsMatch(file.Name,folder=="Thumbnails"?"^[A-Fa-f0-9]{64}\\.png$":"^[A-Fa-f0-9]{64}\\.json$"))results.Add(file);
    else if(Regex.IsMatch(file.Name,"^[A-Fa-f0-9]{64}\\.[A-Fa-f0-9]{32}\\.tmp$") && now-file.LastWriteTimeUtc>TimeSpan.FromDays(1) && Delete(file))removed++;
   }
  }
  long total=results.Sum(f=>f.Length);
  // Rebuildable waveform/images give way to the persistent library catalogue.
  foreach(var file in results.OrderBy(f=>f.LastAccessTimeUtc>f.LastWriteTimeUtc?f.LastAccessTimeUtc:f.LastWriteTimeUtc))
  {if(total<=limit)break;long bytes=file.Length;if(Delete(file)){total-=bytes;removed++;}}
  foreach(var file in new DirectoryInfo(root).EnumerateFiles("*.wav"))
   if(Regex.IsMatch(file.Name,"^[A-Fa-f0-9]{32}\\.wav$") && now-file.LastWriteTimeUtc>TimeSpan.FromDays(1) && Delete(file))removed++;
  return(total,removed);
 }
 static bool Delete(FileInfo file)
 {
  lock(gate)
  {
   if(pinned.ContainsKey(file.FullName) || (file.Attributes&FileAttributes.ReparsePoint)!=0)return false;
   try
   {
    // Delete via the exclusive handle: live decoder/read handles keep their file.
    using var exclusive=new FileStream(file.FullName,FileMode.Open,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);return true;
   }
   catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
  }
 }
}
