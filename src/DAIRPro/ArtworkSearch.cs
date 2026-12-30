using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.CompilerServices;
namespace DAIRPro;

internal sealed record ArtworkCandidate(string Id,string Kind,string Title,string Artist,string Year,string Provider="MusicBrainz / Cover Art Archive",Uri? DirectImage=null,Uri? DirectSource=null,string? Credit=null)
{
 public string Label=>Title+"\n"+Artist+(Year.Length>0?" · "+Year:"")+"\n"+Provider;
 internal Uri ImageUri(int size)=>DirectImage??new($"https://coverartarchive.org/{Kind}/{Id}/front-{size}");
 internal Uri SourceUri=>DirectSource??new($"https://musicbrainz.org/{Kind}/{Id}");
}
internal sealed partial class ArtworkSearch
{
 static readonly HttpClient shared=new(new HttpClientHandler{AutomaticDecompression=DecompressionMethods.All,UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(25)};
 static readonly ConditionalWeakTable<HttpClient,ArtworkRequestCache> caches=new();
 readonly HttpClient client;readonly ArtworkRequestCache cache;readonly string? audioDbKey;
 internal static string ContactUserAgent=>"DAIRPro/"+App.VersionLabel.TrimStart('v')+" (+https://github.com/ArchangelD)";
 internal ArtworkSearch(HttpClient? client=null,string? configuredAudioDbKey=null){this.client=client??shared;cache=caches.GetValue(this.client,_=>new());var key=(configuredAudioDbKey??Environment.GetEnvironmentVariable("DAIRPRO_AUDIODB_KEY"))?.Trim();audioDbKey=key is not null&&Regex.IsMatch(key,@"^[A-Za-z0-9_-]{4,128}$")?key:null;}
 internal static string AlbumTitle(string artist,string album)
 {
  album=album.Trim();artist=artist.Trim();
  if(artist.Length>0 && album.StartsWith(artist,StringComparison.OrdinalIgnoreCase))
  {
   string rest=album[artist.Length..].TrimStart();if(rest.Length>1 && rest[0] is '-' or '–' or '—')album=rest[1..].Trim();
  }
  return album;
 }
 internal static IReadOnlyList<(string Artist,string Album)> Queries(string artist,string album)
 {
  artist=artist.Trim();album=AlbumTitle(artist,album);
  string title=Regex.Replace(album,@"\s*[\(\[]\s*(radio\s+(edit|version)|single\s+version|original\s+mix)\s*[\)\]]\s*$","",RegexOptions.IgnoreCase).Trim();
  string lead=Regex.Split(artist,@"\s+(?:feat\.?|ft\.?|featuring)\s+",RegexOptions.IgnoreCase)[0].Trim();
  return new[]{(artist,album),(artist,title),(lead,title),(WordsArtist(artist),title),(DigitsArtist(artist),title),(StraightApostrophe(artist),StraightApostrophe(title))}.Where(p=>p.Item1.Length>0 && p.Item2.Length>0).Distinct().Take(5).ToArray();
 }
 static string Quote(string text)=>"\""+text.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";
 internal static Uri SearchUri(string artist,string album,string kind)
 {
  artist=artist.Trim();album=album.Trim();
  if(artist.Length==0 || artist=="Неизвестный исполнитель" || album.Length==0)throw new ArgumentException("Укажи исполнителя и название альбома или сингла.");
  if(artist.Length>256 || album.Length>256 || artist.Concat(album).Any(char.IsControl))throw new ArgumentException("Слишком длинные или некорректные теги поиска.");
  string field=kind=="release-group"?"releasegroup":"release";
  return new($"https://musicbrainz.org/ws/2/{kind}/?query={Uri.EscapeDataString("artist:"+Quote(artist)+" AND "+field+":"+Quote(album))}&fmt=json&limit=8");
 }
 async Task<byte[]?> DownloadAsync(Uri uri,int limit,bool json,CancellationToken token)
 {
  token.ThrowIfCancellationRequested();if(cache.TryGet(uri,out var saved))return saved;
  int redirects=0;var original=uri;for(int attempt=0;;attempt++)
  {
   await cache.WaitAsync(uri,token).ConfigureAwait(false);
   using var request=new HttpRequestMessage(HttpMethod.Get,uri);request.Headers.UserAgent.ParseAdd(ContactUserAgent);request.Headers.Accept.ParseAdd(json?"application/json":"image/jpeg, image/png");
   using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
   if((int)response.StatusCode is >=300 and <400 && response.Headers.Location is {} location){if(++redirects>5)throw new HttpRequestException("Too many artwork redirects");var next=new Uri(uri,location);if(next.Scheme=="http"&&AllowedRedirect(original,next))next=new UriBuilder(next){Scheme="https",Port=-1}.Uri;if(!AllowedRedirect(original,next)||next.Scheme!="https")throw new HttpRequestException("Artwork source redirect is not allowed");uri=next;attempt--;continue;}
   if(response.StatusCode==HttpStatusCode.NotFound){cache.Put(original,null,TimeSpan.FromMinutes(5));return null;}
   if(response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout)
   {
    TimeSpan delay=response.Headers.RetryAfter?.Delta??(response.Headers.RetryAfter?.Date-DateTimeOffset.UtcNow)??TimeSpan.FromSeconds(2*(attempt+1));
    delay=delay<TimeSpan.FromSeconds(1.1)?TimeSpan.FromSeconds(1.1):delay;
    cache.Pause(uri,delay);
    if(attempt<2 && delay<=TimeSpan.FromSeconds(8))continue;
    string service=ServiceName(uri);string reason=response.StatusCode==HttpStatusCode.TooManyRequests?"ограничивает частоту запросов":"временно недоступен или перегружен";
    throw new HttpRequestException($"{service} {reason}. Повторные попытки не помогли. Попробуй позже или выбери локальное изображение.",null,response.StatusCode);
   }
   response.EnsureSuccessStatusCode();
   if(response.Content.Headers.ContentLength is long size && size>limit)throw new InvalidDataException("Ответ сервиса превышает допустимый размер.");
   await using var stream=await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);using var buffer=new MemoryStream();byte[] chunk=new byte[32768];
   while(true){int n=await stream.ReadAsync(chunk,token).ConfigureAwait(false);if(n==0)break;if(buffer.Length+n>limit)throw new InvalidDataException("Ответ сервиса превышает допустимый размер.");buffer.Write(chunk,0,n);}
   byte[] bytes=buffer.ToArray();cache.Put(original,bytes,TimeSpan.FromMinutes(json?15:60));return bytes;
  }
 }
 internal async Task<IReadOnlyList<ArtworkCandidate>> ExactReleases(LocalCover.Album album,CancellationToken ct){
  var bytes=await DownloadAsync(SearchUri(album.Artist,album.Name,"release"),1024*1024,true,ct);
  return bytes==null?[]:Parse(bytes,"release").Where(r=>LocalCover.Same(album,new(r.Artist.Normalize(),r.Title.Normalize()))).ToArray();
 }
 internal async Task<ArtworkImage?> BatchImage(ArtworkCandidate c,CancellationToken ct){
  foreach(int size in new[]{1200,500}){var b=await DownloadAsync(c.ImageUri(size),3*1024*1024,false,ct);if(b!=null)return await Task.Run(()=>ArtworkImage.Read(b),ct);}return null;
 }
 internal async Task<IReadOnlyList<ArtworkCandidate>> FindAsync(string artist,string album,CancellationToken token)
 {
  _=SearchUri(artist,album,"release-group");
  foreach(var query in Queries(artist,album))
  foreach(string kind in new[]{"release-group","release"})
  {
   byte[]? data=await DownloadAsync(SearchUri(query.Artist,query.Album,kind),1024*1024,true,token);if(data is null)continue;
   var rows=RankMatches(Parse(data,kind),query.Artist,query.Album);if(rows.Count>0)return rows;
  }
  return [];
 }
 internal static IReadOnlyList<ArtworkCandidate> Parse(byte[] data,string kind)
 {
  using var doc=JsonDocument.Parse(data);string collection=kind=="release-group"?"release-groups":"releases";
  if(!doc.RootElement.TryGetProperty(collection,out var rows) || rows.ValueKind!=JsonValueKind.Array)return [];
  var result=new List<ArtworkCandidate>();
  static string Text(JsonElement item,string name)=>item.TryGetProperty(name,out var v) && v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
  foreach(var item in rows.EnumerateArray().Take(8))
  {
   string id=Text(item,"id"),title=Text(item,"title");if(!Guid.TryParse(id,out var guid) || title.Length==0)continue;
   string artist="";if(item.TryGetProperty("artist-credit",out var credits) && credits.ValueKind==JsonValueKind.Array)
    foreach(var credit in credits.EnumerateArray()){string name=Text(credit,"name");if(name.Length==0 && credit.TryGetProperty("artist",out var person))name=Text(person,"name");artist+=name+Text(credit,"joinphrase");}
   string date=Text(item,kind=="release-group"?"first-release-date":"date");result.Add(new(guid.ToString(),kind,title,artist,date.Length>=4?date[..4]:date));
  }
  return result.DistinctBy(r=>r.Id).ToArray();
 }
 internal async Task<ArtworkImage?> ImageAsync(ArtworkCandidate candidate,CancellationToken token)
 {
#if DAIRPRO_PERSONAL
  if(candidate.Kind==PersonalArtworkSource.Kind)return await PersonalArtworkSource.GetImageAsync(candidate,token);
#endif
  foreach(int size in candidate.DirectImage!=null?new[]{1200}:new[]{1200,500})
  {
   byte[]? data=await DownloadAsync(candidate.ImageUri(size),ArtworkImage.MaximumBytes,false,token);if(data is not null){var img=await Task.Run(()=>ArtworkImage.Read(data),token);return candidate.Credit is null?img:img with { Attribution=candidate.Credit+" · "+candidate.SourceUri.AbsoluteUri };}
  }
  return null;
 }
}
