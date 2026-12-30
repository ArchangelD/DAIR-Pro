using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows;
namespace DAIRPro;
internal static class ArtworkProviderTests
{
 sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond):HttpMessageHandler{protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)=>Task.FromResult(respond(req));}
 sealed class AsyncHandler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> respond):HttpMessageHandler{protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)=>respond(req,ct);}
 internal static async Task Run(string dir,bool live)
 {
  Directory.CreateDirectory(dir);var checks=new List<string>();void Check(bool ok,string s){if(!ok)throw new InvalidOperationException(s);checks.Add(s);}
  const string artist="30 Seconds to Mars",album="This Is War";using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(110));
  if(live){
   var search=new ArtworkSearch();var lookup=await search.FindAcrossAsync(artist,album,ArtworkProvider.Auto,timeout.Token);File.WriteAllText(Path.Combine(dir,"provider-status.txt"),lookup.Status);
   var c=lookup.Rows.FirstOrDefault(x=>x.Provider==ArtworkSearch.AudioDbLabel&&x.Title.Equals(album,StringComparison.OrdinalIgnoreCase));
   Check(c!=null,"TheAudioDB exact match via real public catalog from the numeric artist tag");var image=await search.ImageAsync(c!,timeout.Token);Check(image is {Width:>100,Height:>100}&&Math.Abs(image.Width/(double)image.Height-1)<.25,"Real square cover downloaded and decoded from allowed HTTPS image host (no music, no files edited)");checks.Add($"Verified {c!.Provider}, {c.Title}, {c.Artist}, {image!.Width}×{image.Height}, {c.SourceUri}");
   File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);return;
  }
  int unexpected=0;using(var disabled=new HttpClient(new Handler(req=>{unexpected++;throw new Exception("No network allowed");}))){
   var noKey=new ArtworkSearch(disabled,"123");var status=await noKey.FindAcrossAsync(artist,album,ArtworkProvider.AudioDb,timeout.Token);
   Check(status.Rows.Count==0&&unexpected==0,"test key 123 rejected before any API request");
  }
  Check(ArtworkSearch.Queries(artist,album).Any(q=>q.Artist.Equals("thirty Seconds to Mars",StringComparison.OrdinalIgnoreCase)),"Numeric artist alias");
  Check(ArtworkSearch.Queries("Thirty Seconds to Mars",album).Any(q=>q.Artist.Equals(artist,StringComparison.OrdinalIgnoreCase)),"Word artist alias");
  var candidates=new[]{new ArtworkCandidate("1","release",album,"Thirty Seconds to Mars","2009"),new ArtworkCandidate("2","release",album,"Wrong Artist","2009"),new ArtworkCandidate("3","release","This Is War (Deluxe)","Thirty Seconds to Mars","2009")};
  var ranked=ArtworkSearch.RankMatches(candidates,artist,album);Check(ranked.Count==2&&ranked[0].Id=="1"&&ranked.All(x=>x.Id!="2"),"Exact title ranks above editions and unrelated artist is excluded");
  Check(ArtworkSearch.RankMatches([new("4","release","Album","D’Angelo","2020")],"D'Angelo","Album").Count==1,"Unicode apostrophe match");
  string db="{\"album\":[{\"idAlbum\":\"2116055\",\"strAlbum\":\"This Is War\",\"strArtist\":\"Thirty Seconds to Mars\",\"intYearReleased\":\"2009\",\"strAlbumThumb\":\"https://r2.theaudiodb.com/images/media/album/thumb/test.jpg\"},{\"idAlbum\":\"2\",\"strAlbum\":\"This Is War\",\"strArtist\":\"Wrong Artist\",\"strAlbumThumb\":\"https://r2.theaudiodb.com/images/media/album/thumb/bad.jpg\"},{\"idAlbum\":\"3\",\"strAlbum\":\"This Is War\",\"strArtist\":\"Thirty Seconds to Mars\",\"strAlbumThumb\":\"https://evil.example/cover.jpg\"}]}";
  Check(ArtworkSearch.ParseAudioDb(Encoding.UTF8.GetBytes(db),artist,album).Single().Id=="2116055","AudioDB exact candidate only; untrusted image host rejected");
  string commons="{\"query\":{\"pages\":{\"1\":{\"title\":\"File:30 Seconds to Mars This Is War.jpg\",\"imageinfo\":[{\"mime\":\"image/jpeg\",\"width\":600,\"height\":600,\"url\":\"https://upload.wikimedia.org/wikipedia/commons/a/a0/Test.jpg\",\"descriptionurl\":\"https://commons.wikimedia.org/wiki/File:Test.jpg\",\"extmetadata\":{\"LicenseShortName\":{\"value\":\"CC BY 4.0\"},\"LicenseUrl\":{\"value\":\"https://creativecommons.org/licenses/by/4.0/\"},\"Artist\":{\"value\":\"Fixture Author\"}}}]}}}}";
  Check(ArtworkSearch.ParseCommons(Encoding.UTF8.GetBytes(commons),artist,album).Single().Credit!.Contains("Fixture Author"),"Commons approved free license and attribution preserved");
  Check(ArtworkSearch.ParseCommons(Encoding.UTF8.GetBytes(commons.Replace("\"height\":600","\"height\":160")),artist,album).Count==0,"Non-square wordmark not mistaken for cover");
  Check(ArtworkSearch.ParseCommons(Encoding.UTF8.GetBytes(commons.Replace("CC BY 4.0","Non-free")),artist,album).Count==0,"Non-free or unknown Commons rights excluded");
  Check(ArtworkSearch.DirectRelease(artist,"https://musicbrainz.org/release/86295be6-2290-4f75-a52b-034fe95431f6").Single().ImageUri(500).Host=="coverartarchive.org","Direct release lookup bypasses unavailable catalog search");
  try{ArtworkSearch.DirectRelease(artist,"https://evil.example/release/86295be6-2290-4f75-a52b-034fe95431f6");throw new Exception("untrusted direct URL accepted");}catch(ArgumentException){checks.Add("untrusted direct URL rejected");}
  var yandex=ArtworkSearch.YandexMusicSearchUri("Artist & title","Album #1");
  Check(yandex.Scheme=="https"&&yandex.Host=="music.yandex.ru"&&yandex.AbsolutePath=="/search"&&Uri.UnescapeDataString(yandex.Query)=="?text=Artist & title Album #1"&&yandex.Fragment=="","Manual Yandex browser link escapes artist/title and targets only the music search site");
  const string mb="""{"release-groups":[{"id":"86295be6-2290-4f75-a52b-034fe95431f6","title":"This Is War","artist-credit":[{"name":"Thirty Seconds to Mars"}],"first-release-date":"2009"}]}""";
  var duplicateDb=db.Replace("{\"idAlbum\":\"2\",\"strAlbum\":\"This Is War\",\"strArtist\":\"Wrong Artist\",\"strAlbumThumb\":\"https://r2.theaudiodb.com/images/media/album/thumb/bad.jpg\"}","{\"idAlbum\":\"4\",\"strAlbum\":\"This Is War\",\"strArtist\":\"Thirty Seconds to Mars\",\"strAlbumThumb\":\"https://r2.theaudiodb.com/images/media/album/thumb/test.jpg\"}");
  HttpResponseMessage Reply(string host)=>new(HttpStatusCode.OK){Content=new StringContent(host switch{"musicbrainz.org"=>mb,"www.theaudiodb.com"=>duplicateDb,"commons.wikimedia.org"=>commons,_=>throw new Exception("Unexpected API host "+host)})};
  var started=new HashSet<string>();var concurrent=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  using(var simultaneous=new HttpClient(new AsyncHandler(async(req,ct)=>{string host=req.RequestUri!.Host;lock(started){started.Add(host);if(started.Count==3)concurrent.TrySetResult();}await concurrent.Task.WaitAsync(ct);return Reply(host);}))){
   var all=await new ArtworkSearch(simultaneous,"fixture-key").FindAcrossAsync(artist,album,ArtworkProvider.Auto,timeout.Token,TimeSpan.FromSeconds(4));
   Check(started.SetEquals(new[]{"musicbrainz.org","www.theaudiodb.com","commons.wikimedia.org"})&&all.Rows.Select(c=>c.Provider).SequenceEqual(new[]{ArtworkSearch.MbLabel,ArtworkSearch.AudioDbLabel,ArtworkSearch.CommonsLabel}),"All three API sources reach the concurrency gate and contribute even when MB and AudioDB already found artwork");
   Check(all.Rows.Count==3&&all.Rows.Select(c=>c.ImageUri(1200)).Distinct().Count()==3,"Repeated image URLs are deduplicated without discarding distinct sources");
   Check(all.Status.Contains(ArtworkSearch.MbLabel)&&all.Status.Contains(ArtworkSearch.AudioDbLabel)&&all.Status.Contains(ArtworkSearch.CommonsLabel),"Per-source results are independently reported");
  }
  using(var slow=new HttpClient(new AsyncHandler(async(req,ct)=>{string host=req.RequestUri!.Host;if(host=="musicbrainz.org")await Task.Delay(Timeout.Infinite,ct);return Reply(host);}))){
   var watch=System.Diagnostics.Stopwatch.StartNew();var all=await new ArtworkSearch(slow,"fixture-key").FindAcrossAsync(artist,album,ArtworkProvider.Auto,timeout.Token,TimeSpan.FromMilliseconds(250));
   Check(watch.Elapsed<TimeSpan.FromSeconds(3)&&all.Rows.Count==2&&all.Rows.Any(c=>c.Provider==ArtworkSearch.CommonsLabel)&&all.Status.Contains(Localizer.Phrase("время ожидания истекло","source timed out")),"A hanging provider has an independent deadline and other results survive");
  }
  using(var canceled=new HttpClient(new AsyncHandler(async(req,ct)=>{await Task.Delay(Timeout.Infinite,ct);return Reply(req.RequestUri!.Host);}))){
   var svc=new ArtworkSearch(canceled,"fixture-key");using var stop=new CancellationTokenSource(100);bool observed=false;
   try{await svc.FindAcrossAsync(artist,album,ArtworkProvider.Auto,stop.Token);}catch(OperationCanceledException){observed=true;}Check(observed,"User cancellation propagates through all parallel API requests");
   var cancelWindow=new ArtworkWindow(new(){Title="Fixture",Artist=artist,Album=album,Path="fixture.flac"},true,(_,_,_)=>Task.CompletedTask,svc,automatic:false){Opacity=0,ShowInTaskbar=false};
   var pending=cancelWindow.SearchAsync();Check(cancelWindow.SearchButton.IsEnabled&&Equals(cancelWindow.SearchButton.Content,Localizer.Phrase("Отменить поиск","Cancel search")),"Actual search button remains enabled as Cancel while requests run");
   cancelWindow.SearchButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));await pending.WaitAsync(TimeSpan.FromSeconds(3));Check(cancelWindow.SearchButton.IsEnabled&&cancelWindow.ChosenImage==null&&!cancelWindow.SaveButton.IsEnabled&&cancelWindow.Status.Text==Localizer.Phrase("Поиск отменён.","Search canceled."),"Click cancels search, restores Find command and never enables saving an unchosen image");cancelWindow.Close();
  }
  byte[] imageBytes=EmbeddedArtworkTests.Picture(188);var requests=new List<Uri>();
  using var client=new HttpClient(new Handler(req=>{lock(requests)requests.Add(req.RequestUri!);var host=req.RequestUri!.Host;if(host=="musicbrainz.org"){var bad=new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);bad.Headers.RetryAfter=new(TimeSpan.FromSeconds(30));return bad;}if(host=="www.theaudiodb.com")return new(HttpStatusCode.OK){Content=new StringContent(db)};if(host=="commons.wikimedia.org")return new(HttpStatusCode.OK){Content=new StringContent("{\"query\":{\"pages\":{}}}")};if(host=="r2.theaudiodb.com")return new(HttpStatusCode.OK){Content=new ByteArrayContent(imageBytes)};throw new Exception("Unexpected host "+host);}));
  var service=new ArtworkSearch(client,"fixture-key");var fallback=await service.FindAcrossAsync(artist,album,ArtworkProvider.Auto,timeout.Token);Check(fallback.Rows.Single().Provider==ArtworkSearch.AudioDbLabel&&fallback.Status.Contains("MusicBrainz")&&fallback.Status.Contains("TheAudioDB")&&fallback.Status.Contains(ArtworkSearch.CommonsLabel),"Real fallback flow handles MB outage and returns independent exact candidate");
  var img=await service.ImageAsync(fallback.Rows[0],timeout.Token);Check(img!=null&&img.Bytes.SequenceEqual(imageBytes)&&img.Attribution!.Contains("theaudiodb.com/album/2116055"),"Image validation and attribution transfer");
  int writes=0;var win=new ArtworkWindow(new(){Title="Fixture",Artist=artist,Album=album,Path="fixture.flac"},true,(_,_,_)=>{writes++;return Task.CompletedTask;},service,automatic:false){Opacity=0,ShowInTaskbar=false};
  await win.SearchAsync();Check(win.ChosenImage!=null&&win.OnlineImage&&win.SaveButton.IsEnabled&&writes==0,"Actual chooser shows fallback preview with explicit save only");win.RenderPreview(Path.Combine(dir,"fallback-window.png"),1.0);win.Width=win.MinWidth;win.Height=win.MinHeight;win.RenderPreview(Path.Combine(dir,"fallback-window-narrow.png"),1.0);Check(win.Preview.ActualHeight>=100&&win.Results.ActualHeight>=100,"Track cover minimum-size window preserves its preview and list area");await win.SaveAsync();Check(writes==1,"Explicit existing save callback invoked");Check(requests.Any(r=>r.Host=="commons.wikimedia.org")&&requests.All(r=>r.Host is "musicbrainz.org" or "www.theaudiodb.com" or "r2.theaudiodb.com" or "commons.wikimedia.org"),"Allowed cover API hosts only; browser links cause no API calls");
  int albumWrites=0;var albumWindow=new ArtworkWindow(new(){Title="Fixture",Artist=artist,Album=album,Path="fixture.flac"},true,(_,_,_)=>{albumWrites++;return Task.CompletedTask;},service,automatic:false,albumScope:"Fixture album"){Opacity=0,ShowInTaskbar=false};
  await albumWindow.SearchAsync();Check(albumWindow.ChosenImage!=null&&albumWindow.SaveButton.IsEnabled&&albumWrites==0,"Album cover chooser retains explicit selection and write confirmation callback");
  albumWindow.RenderPreview(Path.Combine(dir,"album-cover-window.png"));albumWindow.Width=albumWindow.MinWidth;albumWindow.Height=albumWindow.MinHeight;albumWindow.RenderPreview(Path.Combine(dir,"album-cover-window-narrow.png"));Check(albumWindow.Preview.ActualHeight>=100&&albumWindow.Results.ActualHeight>=100,"Album cover minimum-size window preserves its preview and list area");
  await albumWindow.SaveAsync();Check(albumWrites==1,"Album save invokes only the existing explicit write callback");albumWindow.Close();
  File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);
 }
}
