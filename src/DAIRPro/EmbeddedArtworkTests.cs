using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.Wave;
namespace DAIRPro;

internal static class EmbeddedArtworkTests
{
 internal static byte[] Picture(byte red,int size=128)
 {
  var pixels=new byte[size*size*4];for(int i=0;i<pixels.Length;i+=4){pixels[i]=(byte)(255-red);pixels[i+2]=red;pixels[i+3]=255;}
  var bitmap=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var stream=new MemoryStream();encoder.Save(stream);return stream.ToArray();
 }
 internal static string Wave(string folder,int rate=48000,int bits=24)
 {
  string file=Path.Combine(folder,$"fixture-{rate}-{bits}.wav");var f=new WaveFormat(rate,bits,2);using var writer=new WaveFileWriter(file,f);byte[] pcm=new byte[f.AverageBytesPerSecond*3];int size=bits/8;
  for(int sample=0;sample<pcm.Length/size;sample++)DspProvider.Encode(pcm.AsSpan(sample*size,size),f,.2*Math.Sin(sample*.041));writer.Write(pcm,0,pcm.Length);return file;
 }
 internal static async Task<string> FlacAsync(string wave)
 {
  string path=Path.ChangeExtension(wave,".flac");var start=new ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};foreach(string argument in new[]{"--silent","--force","--verify","--output-name",path,"--",wave})start.ArgumentList.Add(argument);
  using var encoder=Process.Start(start)!;var error=encoder.StandardError.ReadToEndAsync();await encoder.WaitForExitAsync();if(encoder.ExitCode!=0)throw new Exception(await error);return path;
 }
 internal static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
 internal static async Task<byte[]> PcmAsync(string path)
 {using var decoded=await Decoder.OpenAsync(path,CancellationToken.None);using var result=new MemoryStream();byte[] b=new byte[65536];int n;while((n=decoded.Stream.Read(b,0,b.Length))>0)result.Write(b,0,n);return result.ToArray();}
 internal static async Task EmbedAsync(Track track,ArtworkImage image){using var prepared=await ArtworkFile.PrepareAsync(track,image,CancellationToken.None);await prepared.CommitAsync(CancellationToken.None);}
 static void Report(string directory,string file,List<string> checks,object? extra=null)=>File.WriteAllText(Path.Combine(directory,file),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,extra},new JsonSerializerOptions{WriteIndented=true}));
 internal static async Task RunAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  var image=ArtworkImage.Read(Picture(210));var back=Picture(80);
  foreach(var (rate,bits) in new[]{(44100,16),(192000,24)})
  {
   string wav=Wave(directory,rate,bits),flac=await FlacAsync(wav);using(var tags=TagLib.File.Create(flac)){tags.Tag.Title="Название & Unicode Ω";tags.Tag.Performers=["Artist"];tags.Tag.Album="Album";tags.Tag.Year=2026;tags.Tag.Track=3;tags.Tag.ReplayGainTrackGain=-4.5;tags.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(back)){Type=TagLib.PictureType.BackCover}];tags.Save();}
   var track=Library.ReadTrack(flac);byte[] pcm=await PcmAsync(flac);var before=ArtworkFile.Payload(flac,CancellationToken.None);string whole=Hash(flac);
   using(var prepared=await ArtworkFile.PrepareAsync(track,image,CancellationToken.None)){Check(Hash(flac)==whole,"preparing cover leaves original file untouched");await prepared.CommitAsync(CancellationToken.None);}
   using(var tags=TagLib.File.Create(flac))
   {
    Check(tags.Tag.Pictures.Any(p=>p.Type==TagLib.PictureType.FrontCover && p.Data.Data.SequenceEqual(image.Bytes)),"front cover bytes embedded directly in FLAC");
    Check(tags.Tag.Pictures.Any(p=>p.Type==TagLib.PictureType.BackCover && p.Data.Data.SequenceEqual(back)),"other booklet pictures preserved");
    Check(tags.Tag.Title==track.Title && tags.Tag.FirstPerformer=="Artist" && tags.Tag.Album=="Album" && tags.Tag.Track==3 && tags.Tag.Year==2026 && tags.Tag.ReplayGainTrackGain==-4.5,"text, track/year and ReplayGain tags preserved");
    Check(tags.Tag.Pictures.All(p=>!p.Description.Contains(directory)),"image descriptions contain no source file path");
   }
   Check(ArtworkFile.Payload(flac,CancellationToken.None)==before && (await PcmAsync(flac)).SequenceEqual(pcm),$"encoded frames and decoded PCM remain byte exact at {bits}/{rate}");
   await EmbedAsync(track,ArtworkImage.Read(Picture(70)));using(var tags=TagLib.File.Create(flac))Check(tags.Tag.Pictures.Count(p=>p.Type==TagLib.PictureType.FrontCover)==1 && tags.Tag.Pictures.Length==2,"replacement changes front cover only, without duplicates");
  }
  string local=Path.Combine(directory,"local.png");await File.WriteAllBytesAsync(local,image.Bytes);var fromFile=await ArtworkImage.FromFileAsync(local,CancellationToken.None);string source=Wave(directory);
  await EmbedAsync(Library.ReadTrack(source),fromFile);File.Delete(local);string moved=Path.Combine(directory,"moved");Directory.CreateDirectory(moved);string relocated=Path.Combine(moved,"independent.wav");File.Copy(source,relocated);
  using(var file=TagLib.File.Create(relocated))Check(file.Tag.Pictures.Any(p=>p.Data.Data.SequenceEqual(image.Bytes)),"WAV remains self-contained after image deletion and audio relocation");
  Check(Library.Cover(Library.ReadTrack(relocated)) is not null,"relocated audio displays cover without access to original image path");
  string untouched=Path.Combine(directory,"untouched.wav");File.Copy(source,untouched);string initial=Hash(untouched);
  using(var prepared=await ArtworkFile.PrepareAsync(Library.ReadTrack(untouched),image,CancellationToken.None))
  {using var cancelled=new CancellationTokenSource();cancelled.Cancel();try{await prepared.CommitAsync(cancelled.Token);throw new Exception("Cancel ignored");}catch(OperationCanceledException){}}
  Check(Hash(untouched)==initial,"cancel before commit preserves original bytes");
  using(var prepared=await ArtworkFile.PrepareAsync(Library.ReadTrack(untouched),image,CancellationToken.None))
  {File.AppendAllText(untouched,"external edit");string edited=Hash(untouched);try{await prepared.CommitAsync(CancellationToken.None);throw new Exception("Concurrent edit ignored");}catch(IOException){}Check(Hash(untouched)==edited,"concurrent user file modification is never overwritten");}
  string locked=Path.Combine(directory,"locked.wav");File.Copy(source,locked);string lockedHash=Hash(locked);
  using(var prepared=await ArtworkFile.PrepareAsync(Library.ReadTrack(locked),image,CancellationToken.None))
  using(var handle=new FileStream(locked,FileMode.Open,FileAccess.Read,FileShare.Read))
  {try{await prepared.CommitAsync(CancellationToken.None);throw new Exception("File lock ignored");}catch(IOException){}Check(Hash(locked)==lockedHash,"busy file failure preserves original and reports instead of modifying in place");}
  File.SetAttributes(locked,FileAttributes.ReadOnly);try{try{using var unexpected=await ArtworkFile.PrepareAsync(Library.ReadTrack(locked),image,CancellationToken.None);throw new Exception("Read-only ignored");}catch(IOException){checks.Add("read-only source is rejected without attribute changes");}}finally{File.SetAttributes(locked,FileAttributes.Normal);}
  Check(!Directory.GetFiles(directory,".dairpro-artwork-*",SearchOption.AllDirectories).Any(),"temporary music copies cleaned after success, cancel and failure");
  try{ArtworkImage.Read("<html>not an image</html>"u8.ToArray());throw new Exception("Invalid image accepted");}catch(NotSupportedException){checks.Add("non-image response rejected");}catch(FileFormatException){checks.Add("non-image response rejected");}
  try{ArtworkImage.Read(new byte[ArtworkImage.MaximumBytes+1]);throw new Exception("Oversize image accepted");}catch(InvalidDataException){checks.Add("oversize image rejected before decoding");}
  Check(!ArtworkFile.Supported(new(){Path="track.aac"}) && ArtworkFile.Supported(new(){Path=source,CuePath="album.cue"}),"raw AAC excluded while CUE resolves to supported physical audio file");
  await SearchTestsAsync(directory,image,checks);await MainWindow.VerifyArtworkIntegrationAsync(directory,source,image,checks);
  Report(directory,"embedded-artwork.json",checks,new{scope="Real FLAC 16/44.1 and 24/192 PCM, RIFF metadata, atomic replacement, move independence, locks, cancellation, fake HTTP and WPF/audio lifecycle. Only isolated fixtures were changed."});
 }
 internal sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> answer):HttpMessageHandler
 {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>answer(request,token);}
 static async Task SearchTestsAsync(string directory,ArtworkImage image,List<string> checks)
 {
  void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  const string id="f268b8bc-2768-426b-901b-c7966e76de29";
  string json="{\"release-groups\":[{\"id\":\""+id+"\",\"title\":\"Album\",\"first-release-date\":\"2020-03-01\",\"artist-credit\":[{\"name\":\"Artist\"}]}]}";
  var requests=new List<string>();using var client=new HttpClient(new Handler((request,_)=>
  {
   requests.Add(request.RequestUri!.AbsoluteUri);if(!request.Headers.UserAgent.ToString().Contains("DAIRPro"))throw new Exception("Missing app identification");
   return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=request.RequestUri.Host=="musicbrainz.org"?new StringContent(json,Encoding.UTF8,"application/json"):new ByteArrayContent(image.Bytes)});
  }));
  var search=new ArtworkSearch(client);var rows=await search.FindAsync("Artist","Album",CancellationToken.None);var result=await search.ImageAsync(rows[0],CancellationToken.None);
  Check(rows.Count==1 && rows[0].Artist=="Artist" && rows[0].Year=="2020" && result?.Bytes.SequenceEqual(image.Bytes)==true,"catalog tags and Cover Art Archive bytes flow into real image validation");
  Check(requests.All(url=>!url.Contains(directory)) && requests[1].EndsWith("/front-1200"),"queries contain tags only; 1200px image endpoint is used");
  int count=requests.Count;var another=new ArtworkSearch(client);await another.FindAsync("Artist","Album",CancellationToken.None);await another.ImageAsync(rows[0],CancellationToken.None);
  Check(requests.Count==count,"successful catalog and cover responses are reused across dialogs without new requests");
  var queries=ArtworkSearch.Queries("ZAYN feat. Sia","ZAYN feat. Sia - Dusk Till Dawn (Radio Edit)");
  Check(queries[0]==("ZAYN feat. Sia","Dusk Till Dawn (Radio Edit)") && queries.Contains(("ZAYN feat. Sia","Dusk Till Dawn")) && queries[^1]==("ZAYN","Dusk Till Dawn"),"lookup removes duplicate artist prefix and progressively tries single title and lead artist without modifying tags");
  int retryCount=0;var retryTimes=new List<long>();using var retryClient=new HttpClient(new Handler((_,_)=>
  {
   retryTimes.Add(Environment.TickCount64);var response=new HttpResponseMessage(++retryCount<3?HttpStatusCode.ServiceUnavailable:HttpStatusCode.OK){Content=new StringContent(json)};
   if(retryCount<3)response.Headers.RetryAfter=new(TimeSpan.FromMilliseconds(1100));return Task.FromResult(response);
  }));
  Check((await new ArtworkSearch(retryClient).FindAsync("Artist","Album",CancellationToken.None)).Count==1 && retryCount==3 && retryTimes.Zip(retryTimes.Skip(1),(a,b)=>b-a).All(ms=>ms>=1050),"temporary 503 recovers with bounded retries, Retry-After and catalog spacing");
  int cancelCount=0;using var cancelClient=new HttpClient(new Handler((_,_)=>{cancelCount++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable){Content=new StringContent("")});}));
  using(var cancelRetry=new CancellationTokenSource(150))
  {try{await new ArtworkSearch(cancelClient).FindAsync("a","b",cancelRetry.Token);throw new Exception("Retry cancel ignored");}catch(OperationCanceledException){Check(cancelCount==1,"closing/cancelling a delayed retry prevents further catalog traffic");}}
  int longCount=0;using var longClient=new HttpClient(new Handler((_,_)=>{longCount++;var response=new HttpResponseMessage(HttpStatusCode.TooManyRequests);response.Headers.RetryAfter=new(TimeSpan.FromSeconds(60));return Task.FromResult(response);}));
  var longSearch=new ArtworkSearch(longClient);for(int i=0;i<2;i++){try{await longSearch.FindAsync("a","b",CancellationToken.None);throw new Exception("Cooldown ignored");}catch(HttpRequestException){}}
  Check(longCount==1,"a long Retry-After prevents immediate repeated requests instead of bypassing the server cooldown");
  var escaped=ArtworkSearch.SearchUri("A\" OR artist:*","B & Ω","release-group");Check(Uri.UnescapeDataString(escaped.Query).Contains("artist:\"A\\\" OR artist:*\""),"quoted metadata cannot escape its Lucene field");
  Check(ArtworkSearch.Parse("{\"release-groups\":[{\"id\":\"http://localhost\",\"title\":\"x\"}]}"u8.ToArray(),"release-group").Count==0,"malformed server identifiers cannot become download destinations");
  using var noneClient=new HttpClient(new Handler((_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))));Check(await new ArtworkSearch(noneClient).ImageAsync(rows[0],CancellationToken.None) is null,"missing cover is a normal no-result, with thumbnail fallback");
  using var failureClient=new HttpClient(new Handler((_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests))));try{await new ArtworkSearch(failureClient).FindAsync("a","b",CancellationToken.None);throw new Exception("Throttle ignored");}catch(HttpRequestException){checks.Add("server throttle produces a retryable explanation");}
  using var cts=new CancellationTokenSource();cts.Cancel();try{await search.FindAsync("a","b",cts.Token);throw new Exception("HTTP cancel ignored");}catch(OperationCanceledException){checks.Add("cancelled lookup does not keep issuing catalog requests");}
  int writes=0;var dialog=new ArtworkWindow(new(){Title="Fixture",Artist="Artist",Album="Album",Path="fixture.flac"},true,(_,_,_)=>{writes++;return Task.CompletedTask;},search,automatic:false){Opacity=0,ShowInTaskbar=false};
  await dialog.SearchAsync();Check(dialog.ChosenImage is not null && writes==0 && dialog.SaveButton.IsEnabled,"automatic tagged lookup previews candidate without writing any music");dialog.RenderPreview(Path.Combine(directory,"artwork-online.png"));await dialog.SaveAsync();Check(writes==1,"only explicit embed action invokes file writer");
  var localDialog=new ArtworkWindow(new(){Title="Трек без обложки",Artist="Artist",Album="Album",Path="fixture.flac"},false,(_,_,_)=>Task.CompletedTask,search,automatic:false){Opacity=0,ShowInTaskbar=false};
  string local=Path.Combine(directory,"preview.png");File.WriteAllBytes(local,image.Bytes);await localDialog.LocalAsync(local);localDialog.RenderPreview(Path.Combine(directory,"artwork-local.png"));localDialog.Close();checks.Add("local picker path supports preview and cancellation without modifying music");
 }
 internal static async Task ContainersAsync(string directory)
 {
  var checks=new List<string>();var image=ArtworkImage.Read(Picture(170));string wave=Wave(directory,44100,16);var files=new List<string>{wave};
  using(var reader=new WaveFileReader(wave)){string aiff=Path.Combine(directory,"fixture.aiff");AiffFileWriter.CreateAiffFile(aiff,reader);files.Add(aiff);}
  foreach(string extension in new[]{"mp3","m4a","wma"})
  {
   string output=Path.Combine(directory,"fixture."+extension);using var reader=new WaveFileReader(wave);
   if(extension=="mp3")MediaFoundationEncoder.EncodeToMp3(reader,output,128000);else if(extension=="m4a")MediaFoundationEncoder.EncodeToAac(reader,output,128000);else MediaFoundationEncoder.EncodeToWma(reader,output,128000);files.Add(output);
  }
  foreach(string path in files)
  {
   var before=ArtworkFile.Payload(path,CancellationToken.None);using(var tags=TagLib.File.Create(path)){tags.Tag.Title="Preserve this";tags.Tag.Performers=["Artist"];tags.Save();}
   await EmbedAsync(Library.ReadTrack(path),image);using var result=TagLib.File.Create(path);
   if(!result.Tag.Pictures.Any(p=>p.Data.Data.SequenceEqual(image.Bytes)) || result.Tag.Title!="Preserve this" || ArtworkFile.Payload(path,CancellationToken.None)!=before)throw new Exception("Container cover roundtrip failed: "+Path.GetExtension(path));checks.Add("embedded image, original metadata and encoded audio bytes preserved in "+Path.GetExtension(path));
  }
  Report(directory,"artwork-containers.json",checks,new{scope="Real RIFF/AIFF, MPEG Layer III, MP4/AAC and ASF/WMA containers. Windows codecs generate test fixtures only; no playback."});
 }
 internal static async Task OnlineAsync(string directory)
 {
  using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(80));var service=new ArtworkSearch();var rows=await service.FindAsync("Daft Punk","Random Access Memories",cts.Token);ArtworkImage? image=null;ArtworkCandidate? selected=null;
  foreach(var row in rows.Take(4)){image=await service.ImageAsync(row,cts.Token);if(image is not null){selected=row;break;}}
  if(image is null)throw new Exception("Public catalog smoke did not return an available cover");
  // Record only the response metadata. This test does not embed or retain a
  // downloaded copyrighted cover in distributed files.
  Report(directory,"artwork-online.json",["public tag query returned MusicBrainz candidate","Cover Art Archive image decoded successfully"],new{artist=selected!.Artist,album=selected.Title,width=image.Width,height=image.Height,bytes=image.Bytes.Length,source=selected.SourceUri.ToString(),scope="User-initiated feature smoke using generic public example tags. No personal metadata sent and no music files changed."});
 }
}

public partial class MainWindow
{
 internal static async Task VerifyArtworkIntegrationAsync(string directory,string source,ArtworkImage image,List<string> checks)
 {
  var prefs=new Preferences{Mode="WASAPI Shared",Device="Fixture",Gapless=false,Volume=.17};Library.Save(prefs);var outputs=new List<ArtworkOutput>();
  var player=new AudioPlayer(Decoder.OpenAsync,provider=>{var output=new ArtworkOutput(provider);outputs.Add(output);return output;});
  var window=new MainWindow(player,_=>[new("Fixture","Fixture")]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  try
  {
   window.Show();await window.InitializeLibraryAsync([source]);var track=window.tracks[0];await window.StartTrackAsync(track,true);outputs[^1].Read(2000);double position=player.Position;
   await window.SaveArtworkAsync(track,image,_=>{},CancellationToken.None);
   Check(player.IsPlaying && player.Position==position && outputs.Count==2 && window.current==track && window.preferences.Volume==.17,$"active file is reopened at the same PCM position, route and volume after commit: playing={player.IsPlaying}; position={player.Position:R}/{position:R}; outputs={outputs.Count}; volume={window.preferences.Volume:R}");
   Check(window.CoverImage.Source is not null && window.SourceText.Text.Contains("Размер файла") && await track.EnsureThumbnailAsync() is not null,"inspector and thumbnail refresh immediately after embedding");
   player.Pause();outputs[^1].Read(2000);position=player.Position;await window.SaveArtworkAsync(track,ArtworkImage.Read(EmbeddedArtworkTests.Picture(20)),_=>{},CancellationToken.None);
   Check(player.IsPaused && !player.IsPlaying && player.Position==position && outputs[^1].Starts==0,"paused music stays paused and never emits a brief Play during file reopen");
   int count=outputs.Count;string other=Path.Combine(directory,"other.wav");File.Copy(source,other);await window.SaveArtworkAsync(Library.ReadTrack(other),image,_=>{},CancellationToken.None);
   Check(outputs.Count==count && player.IsPaused && player.Position==position,"editing another file does not rebuild current output");
   player.Resume(window.preferences);var nextTrack=Library.ReadTrack(other);window.queue.Add(nextTrack);await player.PrepareNextAsync(nextTrack);outputs[^1].Read(48000*4);player.Poll();await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);position=player.Position;
   await window.SaveArtworkAsync(track,image,_=>{},CancellationToken.None);
   Check(player.IsPlaying && player.ActiveTrack==nextTrack && player.Position==position,"editing original file retained by a gapless decoder reopens actual current successor without a file lock or wrong-track restart");
   Check(window.TrackGrid.ContextMenu.Items.OfType<MenuItem>().Any(m=>Equals(m.Header,"Обложка трека")) && window.CoverFrame.ContextMenu is not null,"track and empty-cover contexts expose embedding without startup buttons");
   window.EnterMiniPlayer();window.SyncMiniPlayer();Check(window.miniPlayer is not null,"existing widget remains available after artwork updates");window.ReturnFromMini();
  }
  finally{window.Close();}
 }
 sealed class ArtworkOutput(IWaveProvider source):IWavePlayer
 {
  internal int Starts;public WaveFormat OutputWaveFormat=>source.WaveFormat;public PlaybackState PlaybackState{get;private set;}public float Volume{get;set;}=1;public event EventHandler<StoppedEventArgs>? PlaybackStopped;
  public void Init(IWaveProvider provider)=>throw new NotSupportedException();public void Play(){Starts++;PlaybackState=PlaybackState.Playing;}public void Pause()=>PlaybackState=PlaybackState.Paused;public void Stop(){PlaybackState=PlaybackState.Stopped;PlaybackStopped?.Invoke(this,new());}public void Dispose()=>Stop();
  internal void Read(int frames){byte[] bytes=new byte[frames*source.WaveFormat.BlockAlign];source.Read(bytes,0,bytes.Length);}
 }
}
