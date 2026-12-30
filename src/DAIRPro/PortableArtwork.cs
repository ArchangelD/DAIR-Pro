using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace DAIRPro;
internal static class PortableArtwork{
 [StructLayout(LayoutKind.Sequential)]struct Info{public uint attrs;public System.Runtime.InteropServices.ComTypes.FILETIME create,access,write;public uint volume,high,low,links,indexHigh,indexLow;}
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFileInformationByHandle(SafeFileHandle file,out Info info);
 internal static void Guard(Track t){if(t.CuePath!=null)throw new IOException("Фрагмент CUE: общий файл не изменён.");if(!ArtworkFile.Supported(t))throw new NotSupportedException("Для этого формата нет безопасной записи.");
 var file=new FileInfo(t.Path);if(!file.Exists)throw new FileNotFoundException("Файл недоступен.");if((file.Attributes&(FileAttributes.ReadOnly|FileAttributes.ReparsePoint))!=0)throw new IOException("Только чтение или ссылка.");
 using var handle=File.OpenHandle(t.Path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);if(!GetFileInformationByHandle(handle,out var info)||info.links!=1)throw new IOException("Не подтверждён отдельный физический файл.");
 foreach(var cue in Directory.EnumerateFiles(file.DirectoryName!,"*.cue")){var ci=new FileInfo(cue);if(ci.Length>256*1024)throw new IOException("Не удалось проверить соседний CUE.");foreach(var line in File.ReadLines(cue)){var x=line.TrimStart();if(!x.StartsWith("FILE ",StringComparison.OrdinalIgnoreCase)&&!x.StartsWith("FILE\t",StringComparison.OrdinalIgnoreCase))continue;x=x[4..].TrimStart();string path=x.StartsWith('"')?x[1..].Split('"')[0]:(x.LastIndexOf(' ')>0?x[..x.LastIndexOf(' ')]:x);if(!path.All(char.IsAscii)||Path.GetFullPath(path,file.DirectoryName!).Equals(file.FullName,StringComparison.OrdinalIgnoreCase))throw new IOException("В папке есть CUE, который может использовать этот файл.");}}
 }
 internal static async Task Embed(Track t,ArtworkImage img,LocalCover.Album? album,Func<Track,string?>? busy,CancellationToken ct){
 void Available(){ct.ThrowIfCancellationRequested();if(busy?.Invoke(t) is string reason)throw new IOException(reason);}
 Available();await Task.Run(()=>Guard(t),ct);using var prepared=await ArtworkFile.PrepareAsync(t,img,ct,true,album);Available();await Task.Run(()=>Guard(t),ct);Available();await prepared.CommitAsync(ct,()=>{Available();using var actual=TagLib.File.Create(t.Path);if(actual.Tag.Pictures.Length>0)throw new IOException("В файле уже есть обложка.");if(album!=null&&(LocalCover.Missing(t) is not {} m||!LocalCover.Same(m,album)))throw new IOException("Состав альбома или обложка изменились.");});
 }
}
