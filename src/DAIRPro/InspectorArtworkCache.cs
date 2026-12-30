using System.IO;
using System.Windows.Media.Imaging;
namespace DAIRPro;
internal static class InspectorArtworkCache
{
 // Memory only: at most 12 recent images, never cache a missing or failed read.
 static readonly object gate=new();static readonly LinkedList<Entry> entries=new();static long generation;
 sealed record Entry(string Path,string Key,int Width,BitmapImage Image);
 internal static void Invalidate(Track track){lock(gate){generation++;for(var node=entries.First;node!=null;){var next=node.Next;if(string.Equals(node.Value.Path,track.Path,StringComparison.OrdinalIgnoreCase))entries.Remove(node);node=next;}}}
 static string? Key(Track track){try{var key=PersistentThumbnails.Key(track);if(LocalCover.ImageFile(track) is {} local){var info=new FileInfo(local);key+=info.Exists?$"|{info.Length}|{info.LastWriteTimeUtc.Ticks}":"|missing";}return key;}catch(Exception ex)when(ex is not OutOfMemoryException){return null;}}
 internal static BitmapImage? Read(Track track,int width,CancellationToken token)
 {
  token.ThrowIfCancellationRequested();string? key=Key(track);long epoch;
  lock(gate){epoch=generation;if(key is not null){for(var n=entries.First;n!=null;n=n.Next){if(n.Value.Key==key&&n.Value.Width==width){var image=n.Value.Image;entries.Remove(n);entries.AddFirst(n);return image;}}}}
  var cover=Library.Cover(track,width);token.ThrowIfCancellationRequested();
  if(key is not null&&Key(track)!=key){token.ThrowIfCancellationRequested();return Library.Cover(track,width);}
  if(cover is null||key is null||(long)cover.PixelWidth*cover.PixelHeight>1500000)return cover;
  lock(gate){if(epoch!=generation)return cover;entries.AddFirst(new Entry(track.Path,key,width,cover));while(entries.Count>12)entries.RemoveLast();}
  return cover;
 }
}