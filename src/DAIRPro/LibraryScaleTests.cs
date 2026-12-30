using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;

public partial class MainWindow
{
 static T? FindScaleVisual<T>(DependencyObject root) where T:DependencyObject
 {
  if(root is T match)return match;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)if(FindScaleVisual<T>(VisualTreeHelper.GetChild(root,i)) is T found)return found;return null;
 }
 internal static async Task VerifyLibraryScaleAsync(string directory)
 {
  if(Environment.GetEnvironmentVariable("AURA_QA_CATALOG_CACHE")=="1"){await VerifyCatalogCacheAsync(directory);return;}
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  var media=Path.Combine(directory,"media");Directory.CreateDirectory(media);string a=Path.Combine(media,"a.wav"),b=Path.Combine(media,"b.wav"),c=Path.Combine(media,"c.wav");
  var format=new WaveFormat(48000,24,2);using(var writer=new WaveFileWriter(a,format))writer.Write(new byte[format.AverageBytesPerSecond],0,format.AverageBytesPerSecond);
  byte[] pixels=new byte[96*96*4];for(int i=0;i<pixels.Length;i+=4){pixels[i]=50;pixels[i+1]=100;pixels[i+2]=160;pixels[i+3]=255;}var bitmap=BitmapSource.Create(96,96,96,96,PixelFormats.Bgra32,null,pixels,96*4);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var imageStream=new MemoryStream();encoder.Save(imageStream);
  using(var file=TagLib.File.Create(a)){file.Tag.Title="One Song";file.Tag.Performers=["Artist"];file.Tag.Album="Album";file.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(imageStream.ToArray())){Type=TagLib.PictureType.FrontCover}];file.Save();}
  File.Copy(a,b);var different=File.ReadAllBytes(a);
  for(int chunk=12;chunk+8<different.Length;)
  {
   int size=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(different.AsSpan(chunk+4,4));
   if(different.AsSpan(chunk,4).SequenceEqual("data"u8)){different[chunk+8]^=1;break;}
   if(size<0 || chunk+8L+size>different.Length)throw new Exception("Invalid generated WAVE chunk");chunk+=8+size+(size&1);
  }
  File.WriteAllBytes(c,different);
  var items=new[]{Library.ReadTrack(a),Library.ReadTrack(b),Library.ReadTrack(c),Library.ReadTrack(a),new Track{Path=a,CuePath="album.cue",TrackNumber=1,DurationSeconds=.4,Artist="Artist",Title="Part one"},new Track{Path=a,CuePath="album.cue",TrackNumber=2,DurationSeconds=.4,Artist="Artist",Title="Part two"},new Track{Path=Path.Combine(media,"missing.wav"),Title="Missing"}};
  var beforeHash=SHA256.HashData(File.ReadAllBytes(a));var result=await DuplicateSearch.ScanAsync(items,null,CancellationToken.None);
  Check(result.Exact.Count==1 && result.Exact[0].Entries.Select(e=>e.Index).SequenceEqual(new[]{0,1,3}),"exact comparison finds copied bytes and repeated playlist entry, excluding different audio and CUE segments");
  Check(result.Similar.Count==1 && result.Similar[0].Entries.Count==4 && result.Issues.Count==1,"similar recordings stay candidates and inaccessible files are reported");
  Check(!DuplicateSearch.CanRemove(result.Exact,new HashSet<int>{0,1,3}) && DuplicateSearch.CanRemove(result.Exact,new HashSet<int>{1,3}),"every duplicate group must retain at least one entry");
  using(var cancelled=new CancellationTokenSource()){cancelled.Cancel();bool stopped=false;try{await DuplicateSearch.ScanAsync(items,null,cancelled.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped,"duplicate hashing honors cancellation");}
  var duplicateUi=new DuplicateWindow(()=>items,(_,_)=>true){Opacity=0,ShowInTaskbar=false};await duplicateUi.ScanForTestAsync();Check(duplicateUi.Rows.Items.OfType<DuplicateRow>().All(r=>!r.Marked),"duplicate dialog makes no automatic removal selections");duplicateUi.RenderPreview(Path.Combine(directory,"duplicates.png"));duplicateUi.Close();
  Library.Save(new Preferences{Mode="WASAPI Shared",Volume=1,Gapless=false});CollectionOutput? output=null;var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),p=>output=new(p));var window=new MainWindow(player){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  double groupingMs=0,searchMs=0,scrollMs=0;int realized=0;
  try
  {
   window.Show();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.tracks.AddRange(items);window.UpdateCounts();await window.StartTrackAsync(items[0],false);int starts=output!.Starts;
   var snapshot=window.tracks.ToArray();Check(window.RemoveDuplicateEntries(snapshot,new(){1,3}) && player.IsPlaying && output.Starts==starts && window.tracks.Contains(items[0]),"removing inactive duplicates preserves current playback");
   Check(!window.RemoveDuplicateEntries(snapshot,new(){2}),"changed session cannot be cleaned with a stale duplicate snapshot");Check(File.Exists(b) && SHA256.HashData(File.ReadAllBytes(a)).SequenceEqual(beforeHash),"manual cleanup never deletes or rewrites music files");
   player.Stop();window.current=null;window.tracks.Clear();var large=Enumerable.Range(0,20000).Select(i=>new Track{Path=a,Title="Song "+i.ToString("00000"),Artist="Artist "+(i%31),Album="Album "+(i/4).ToString("00000"),SampleRate=192000,Bits=24,DurationSeconds=180,TrackNumber=i%4+1}).ToArray();window.tracks.AddRange(large);
   var watch=Stopwatch.StartNew();window.UpdateCounts();groupingMs=watch.Elapsed.TotalMilliseconds;Check(window.albums.Count==5000,"large library groups twenty thousand tracks into five thousand albums");
   window.SetAlbumView(true,false);window.RenderPreview(Path.Combine(directory,"large-albums.png"),1140,790);await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.RootSurface.UpdateLayout();var panel=FindVisual<AlbumVirtualPanel>(window.AlbumList)!;Check(panel is not null && panel.RealizedCount>0 && panel.RealizedCount<100,"album view realizes only visible rows instead of all five thousand covers");realized=panel!.RealizedCount;
   watch.Restart();window.AlbumList.ScrollIntoView(window.albums[4000]);await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.RootSurface.UpdateLayout();scrollMs=watch.Elapsed.TotalMilliseconds;Check(window.AlbumList.ItemContainerGenerator.ContainerFromIndex(4000) is not null && panel.RealizedCount<100,"scrolling to a distant album generates its row and releases old rows");
   panel.SetVerticalOffset(double.PositiveInfinity);window.RootSurface.UpdateLayout();Check(window.AlbumList.ItemContainerGenerator.ContainerFromIndex(4999) is not null && panel.RealizedCount<100,"last album stays reachable with bounded containers");
   foreach(var (width,height) in new[]{(700d,540d),(1536d,864d),(1280d,720d),(960d,540d),(1600d,900d)})
   {
    window.RenderPreview(Path.Combine(directory,$"albums-{width}-{height}.png"),width,height);await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.RootSurface.UpdateLayout();
    Check(panel.RealizedCount>0 && panel.RealizedCount<120 && panel.ViewportWidth<=window.AlbumList.ActualWidth+1,$"album grid remains bounded after compact and DPI-equivalent viewport changes · {width}/{height} · realized={panel.RealizedCount} viewport={panel.ViewportWidth}/{panel.ViewportHeight} actual={window.AlbumList.ActualWidth} offset={panel.VerticalOffset} extent={panel.ExtentHeight} diagnostic={panel.LayoutDiagnostic}");
   }
   foreach(double scale in new[]{1.25,1.5,2})
   {
    var preview=new RenderTargetBitmap((int)(window.RootSurface.ActualWidth*scale),(int)(window.RootSurface.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);preview.Render(window.RootSurface);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(preview));using var file=File.Create(Path.Combine(directory,$"albums-render-scale-{scale}.png"));png.Save(file);
   }
   watch.Restart();window.SearchBox.Text="Song 19999";window.ApplySearch();searchMs=watch.Elapsed.TotalMilliseconds;Check(window.view!.Cast<Track>().Count()==1 && window.albums.Count==1,"search filters both tracks and album grid in a large collection");window.SearchBox.Text="";window.SetAlbumView(false,false);window.RootSurface.UpdateLayout();Check(FindVisual<DataGridRowsPresenter>(window.TrackGrid)?.Children.Count<100,"track table retains row virtualization");
   var thumbnails=Enumerable.Range(0,ThumbnailCache.Capacity+40).Select(_=>Library.ReadTrack(a)).ToArray();await Task.WhenAll(thumbnails.Select(t=>t.EnsureThumbnailAsync()));Check(ThumbnailCache.Count<=ThumbnailCache.Capacity,"decoded cover cache stays bounded after scrolling through many albums");Check(await thumbnails[0].EnsureThumbnailAsync() is not null,"evicted artwork loads again when revisited");
   Check(groupingMs<10000 && searchMs<10000 && scrollMs<10000,"large library operations complete within the integration timeout budget");
  }
  finally{window.DisposePlayer();window.Close();}
  foreach(int rate in new[]{44100,192000})foreach(int bits in new[]{16,24,32})
  {
   var pcmFormat=new WaveFormat(rate,bits,2);var raw=new byte[pcmFormat.AverageBytesPerSecond*3];int bytes=bits/8;
   for(int frame=0;frame<rate*3;frame++)for(int channel=0;channel<2;channel++)DspProvider.Encode(raw.AsSpan(frame*pcmFormat.BlockAlign+channel*bytes,bytes),pcmFormat,frame<rate?.25:-.25);
   using var stream=MemoryTrack(raw,pcmFormat);var source=AudioPlayer.CreateAsioSource(stream.Stream,new Preferences(),out var paused,out var dsp);int fade=(int)Math.Round(rate*.008);var buffer=new byte[(fade*2+30)*source.WaveFormat.BlockAlign];source.TrySeek(2);int read=source.Read(buffer,0,buffer.Length);
   Check(read==buffer.Length && source.Position>=2 && source.Position<2.02,$"ASIO packed source seeks inside the existing renderer · {bits}/{rate}");double previous=.25;double largest=0;
   for(int frame=0;frame<fade*2+30;frame++){double value=DspProvider.Decode(buffer.AsSpan(frame*8,4),source.WaveFormat);largest=Math.Max(largest,Math.Abs(value-previous));previous=value;}
   Check(largest<.01 && DspProvider.Decode(buffer.AsSpan(fade*8,4),source.WaveFormat)==0,$"ASIO seek meets at silence and has no abrupt sample jump · {bits}/{rate}");
   for(int click=0;click<100;click++)source.TrySeek(.5+click*.005);source.Read(buffer,0,buffer.Length);Check(source.Position>.99 && source.Position<1.02,$"rapid ASIO seeks keep the latest destination · {bits}/{rate}");
  }
  File.WriteAllText(Path.Combine(directory,"library-scale.json"),JsonSerializer.Serialize(new{passed=true,checks,trackCount=20000,albumCount=5000,realizedAlbums=realized,thumbnailCapacity=ThumbnailCache.Capacity,groupingMs,searchMs,scrollMs,soundPlayed=false,scope="Generated metadata stress test with real WPF virtualization and file-backed artwork; SHA-256 duplicate checks and production ASIO PCM packing/continuous seek. No audible hardware latency measurement."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
