using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
namespace DAIRPro;
internal static class PersistentThumbnails
{
 static readonly string[] names=["cover.jpg","folder.jpg","front.jpg","cover.png","folder.png","cover.jpeg"];
 internal static string Key(Track track)
 {
  var source=new FileInfo(track.Path);var text=new StringBuilder($"thumb-v1|{source.FullName.ToUpperInvariant()}|{source.Length}|{source.LastWriteTimeUtc.Ticks}|{Library.ThumbnailDecodeWidth}");
  foreach(string name in names){var cover=new FileInfo(Path.Combine(source.DirectoryName!,name));if(cover.Exists)text.Append($"|{name}:{cover.Length}:{cover.LastWriteTimeUtc.Ticks}");}
  if(LocalCover.ImageFile(track) is {} libraryArt)text.Append("|"+libraryArt);
  return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
 }
 internal static BitmapImage? Get(Track track,Func<Track,BitmapImage?>? extract=null)
  =>TryRead(track,out var path)??ExtractAndStore(track,path,extract);
 internal static BitmapImage? TryRead(Track track,out string? path)
 {
  path=null;
  try
  {
   path=Path.Combine(App.DataDirectory,"Cache","Thumbnails",Key(track)+".png");using var pin=CacheMaintenance.Pin(path);
   var info=new FileInfo(path);
   if(info.Exists&&info.Length<4*1024*1024)
   {
    var bitmap=Library.Bitmap(File.ReadAllBytes(path),Library.ThumbnailDecodeWidth);
    if(bitmap.PixelHeight<=4096){CacheMaintenance.Touch(path);return bitmap;}
   }
  }
  catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException){}
  return null;
 }
 internal static BitmapImage? ExtractAndStore(Track track,string? path,Func<Track,BitmapImage?>? extract=null)
 {
  var image=extract is null?Library.Cover(track,Library.ThumbnailDecodeWidth):extract(track);
  if(image is null||path is null)return image;
  using var pin=CacheMaintenance.Pin(path);
  string temporary=path[..^4]+"."+Guid.NewGuid().ToString("N")+".tmp";
  try
  {
   Directory.CreateDirectory(Path.GetDirectoryName(path)!);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
   using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))encoder.Save(file);
   File.Move(temporary,path,true);CacheMaintenance.Schedule();
  }
  catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException){}
  finally{try{if(File.Exists(temporary))File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}}
  return image;
 }
}
