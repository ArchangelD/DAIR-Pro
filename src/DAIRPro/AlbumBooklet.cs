using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
namespace DAIRPro;

internal sealed record BookletPage(string Title,Func<BitmapSource?> Decode);
internal static class AlbumBooklet
{
 internal static string NaturalKey(string text)=>Regex.Replace(text.ToUpperInvariant(),@"\d+",m=>m.Value.PadLeft(20,'0'));
 internal static List<BookletPage> Read(Track track)
 {
  var pages=new List<BookletPage>();var hashes=new HashSet<string>();
  void Add(string title,byte[] bytes,string? path=null)
  {
   if(bytes.Length==0 || bytes.Length>32*1024*1024 || !hashes.Add(Convert.ToHexString(SHA256.HashData(bytes))))return;
   if(path is null)pages.Add(new(title,()=>Decode(bytes)));else pages.Add(new(title,()=>{try{return new FileInfo(path).Length<=32*1024*1024?Decode(File.ReadAllBytes(path)):null;}catch{return null;}}));
  }
  try{using var file=TagLib.File.Create(track.Path);foreach(var p in file.Tag.Pictures.OrderBy(p=>p.Type==TagLib.PictureType.FrontCover?0:1))Add(string.IsNullOrWhiteSpace(p.Description)?p.Type==TagLib.PictureType.FrontCover?"Обложка":"Изображение из тегов":p.Description,p.Data.Data);}catch{}
  string? folder=Path.GetDirectoryName(track.Path);if(folder is null || !Directory.Exists(folder))return pages;
  var folders=new[]{folder}.Concat(Directory.EnumerateDirectories(folder).Where(p=>new[]{"booklet","scans","artwork","covers"}.Contains(Path.GetFileName(p),StringComparer.OrdinalIgnoreCase)));
  foreach(var directory in folders)
  {
   IEnumerable<string> paths;
   try{paths=Directory.GetFiles(directory).Where(p=>new[]{".jpg",".jpeg",".png",".bmp",".tif",".tiff"}.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase)).OrderBy(p=>Path.GetFileNameWithoutExtension(p).ToLowerInvariant() is "cover" or "front" or "folder"?0:1).ThenBy(p=>NaturalKey(Path.GetFileName(p)),StringComparer.Ordinal).ToArray();}catch{continue;}
   foreach(var path in paths){if(pages.Count>=128)return pages;try{if(new FileInfo(path).Length<=32*1024*1024)Add(Path.GetFileName(path),File.ReadAllBytes(path),path);}catch{}}
  }
  return pages;
 }
 internal static BitmapSource? Decode(byte[] bytes)
 {
  try{using var stream=new MemoryStream(bytes);var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();image.Freeze();return image;}catch{return null;}
 }
}
