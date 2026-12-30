using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace DAIRPro;
internal enum ArtworkProvider { Auto,MusicBrainz,AudioDb,Commons,Direct
#if DAIRPRO_PERSONAL
,PersonalAuthorized
#endif
}
internal sealed record ArtworkLookup(IReadOnlyList<ArtworkCandidate> Rows,string Status);
internal sealed partial class ArtworkSearch
{
 internal const string MbLabel="MusicBrainz / Cover Art Archive",AudioDbLabel="TheAudioDB",CommonsLabel="Wikimedia Commons";
 static readonly string[] small=["zero","one","two","three","four","five","six","seven","eight","nine","ten","eleven","twelve","thirteen","fourteen","fifteen","sixteen","seventeen","eighteen","nineteen"];
 static readonly string[] tens=["","","twenty","thirty","forty","fifty","sixty","seventy","eighty","ninety"];
 static string Word(int n)=>n<20?small[n]:tens[n/10]+(n%10==0?"":" "+small[n%10]);
 internal static string WordsArtist(string s)=>Regex.Replace(s,@"\b[0-9]{1,2}\b",m=>Word(int.Parse(m.Value,CultureInfo.InvariantCulture)));
 internal static string DigitsArtist(string s){
  foreach(int n in Enumerable.Range(0,100).Reverse())s=Regex.Replace(s,@"\b"+Regex.Escape(Word(n)).Replace(@"\ ",@"[ -]")+@"\b",n.ToString(CultureInfo.InvariantCulture),RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  return s;
 }
 internal static string StraightApostrophe(string s)=>s.Normalize(NormalizationForm.FormKC).Replace('’','\'').Replace('‘','\'').Replace('ʼ','\'');
 static string Comparable(string s)
 {
  var b=new StringBuilder();foreach(char c in WordsArtist(StraightApostrophe(s)).Normalize(NormalizationForm.FormD).ToLowerInvariant()){
   if(CharUnicodeInfo.GetUnicodeCategory(c)==UnicodeCategory.NonSpacingMark||c=='\'')continue;b.Append(char.IsLetterOrDigit(c)?c:' ');
  }
  return Regex.Replace(b.ToString(),@"\s+"," ").Trim();
 }
 static string ComparableAlbum(string title)=>Comparable(Regex.Replace(AlbumVersions.BaseTitle(title),@"\s*[\(\[]\s*(?:radio\s+(?:edit|version)|original\s+mix|single\s+version|deluxe(?:\s+edition)?|expanded(?:\s+edition)?|remaster(?:ed)?(?:\s+[0-9]{4})?|anniversary(?:\s+edition)?)\s*[\)\]]\s*$","",RegexOptions.IgnoreCase));
 internal static IReadOnlyList<ArtworkCandidate> RankMatches(IEnumerable<ArtworkCandidate> rows,string artist,string album)
 {
  string a=Comparable(artist),t=Comparable(AlbumTitle(artist,album)),baseTitle=ComparableAlbum(AlbumTitle(artist,album));
  string lead=Comparable(Regex.Split(artist,@"\s+(?:feat\.?|ft\.?|featuring)\s+",RegexOptions.IgnoreCase)[0]);
  return rows.Where(r=>Comparable(r.Artist)==a||Comparable(r.Artist)==lead||a==Comparable(Regex.Split(r.Artist,@"\s+(?:feat\.?|ft\.?|featuring)\s+",RegexOptions.IgnoreCase)[0]))
    .Where(r=>Comparable(r.Title)==t||ComparableAlbum(r.Title)==baseTitle).OrderByDescending(r=>Comparable(r.Title)==t).ThenByDescending(r=>Comparable(r.Artist)==a).DistinctBy(r=>r.Provider+"|"+r.Id).Take(12).ToArray();
 }
 static bool Host(Uri u,string host)=>u.Host.Equals(host,StringComparison.OrdinalIgnoreCase)||u.Host.EndsWith("."+host,StringComparison.OrdinalIgnoreCase);
 static bool SafeUri(Uri u)=>u.IsAbsoluteUri&&u.IsDefaultPort&&u.UserInfo.Length==0&&(u.Scheme=="https"||u.Scheme=="http")&&u.HostNameType==UriHostNameType.Dns;
 static bool AllowedRedirect(Uri original,Uri next){
  if(!SafeUri(next))return false;
  if(Host(original,"coverartarchive.org")||Host(original,"archive.org"))return Host(next,"coverartarchive.org")||Host(next,"archive.org");
  if(Host(original,"theaudiodb.com"))return Host(next,"theaudiodb.com");
  if(Host(original,"wikimedia.org"))return Host(next,"wikimedia.org");
  return original.Host.Equals(next.Host,StringComparison.OrdinalIgnoreCase);
 }
 static string ServiceName(Uri uri)=>Host(uri,"musicbrainz.org")?"MusicBrainz":Host(uri,"theaudiodb.com")?AudioDbLabel:Host(uri,"wikimedia.org")?CommonsLabel:"Cover Art Archive";
 static string Text(JsonElement item,string name)=>item.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
 static string Plain(string value)=>WebUtility.HtmlDecode(Regex.Replace(value,"<[^>]+>"," ")).Trim();
 static Uri? ImageUri(string value,string provider)
 {
  if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||!SafeUri(uri)||uri.Scheme!="https")return null;
  bool allowed=provider==AudioDbLabel?Host(uri,"theaudiodb.com")&&uri.AbsolutePath.StartsWith("/images/media/album/",StringComparison.Ordinal):uri.Host=="upload.wikimedia.org"&&uri.AbsolutePath.StartsWith("/wikipedia/commons/",StringComparison.Ordinal);
  return allowed?uri:null;
 }
 internal static IReadOnlyList<ArtworkCandidate> ParseAudioDb(byte[] bytes,string artist,string album)
 {
  using var doc=JsonDocument.Parse(bytes);if(!doc.RootElement.TryGetProperty("album",out var list)||list.ValueKind!=JsonValueKind.Array)return [];
  var rows=new List<ArtworkCandidate>();foreach(var item in list.EnumerateArray().Take(16)){
   var id=Text(item,"idAlbum");var title=Text(item,"strAlbum");var name=Text(item,"strArtist");var uri=ImageUri(Text(item,"strAlbumThumb"),AudioDbLabel);
   if(!long.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out long n)||n<=0||uri==null||title.Length==0||name.Length==0)continue;
   rows.Add(new(id,"audiodb",title,name,Text(item,"intYearReleased"),AudioDbLabel,uri,new Uri("https://www.theaudiodb.com/album/"+id),AudioDbLabel+" · "+name+" — "+title));
  }
  return RankMatches(rows,artist,album);
 }
 internal async Task<IReadOnlyList<ArtworkCandidate>> AudioDbAsync(string artist,string album,CancellationToken ct)
 {
  if(audioDbKey is null)throw new InvalidOperationException(Localizer.Phrase("TheAudioDB: требуется собственный разрешённый ключ DAIRPRO_AUDIODB_KEY. Тестовые ключи не используются.","TheAudioDB: a separately authorized DAIRPRO_AUDIODB_KEY is required. Test keys are not used."));
  _=SearchUri(artist,album,"release-group");
  foreach(string name in new[]{artist.Trim(),WordsArtist(artist),DigitsArtist(artist)}.Distinct(StringComparer.OrdinalIgnoreCase).Take(3)){
   var uri=new Uri("https://www.theaudiodb.com/api/v1/json/"+Uri.EscapeDataString(audioDbKey)+"/searchalbum.php?s="+Uri.EscapeDataString(name)+"&a="+Uri.EscapeDataString(AlbumTitle(artist,album)));
   var data=await DownloadAsync(uri,1024*1024,true,ct);if(data is null)continue;var result=ParseAudioDb(data,artist,album);if(result.Count>0)return result;
  }return [];
 }
 static string Meta(JsonElement info,string name)=>info.TryGetProperty("extmetadata",out var meta)&&meta.TryGetProperty(name,out var obj)?Plain(Text(obj,"value")):"";
 internal static IReadOnlyList<ArtworkCandidate> ParseCommons(byte[] bytes,string artist,string album)
 {
  using var doc=JsonDocument.Parse(bytes);if(!doc.RootElement.TryGetProperty("query",out var q)||!q.TryGetProperty("pages",out var pages)||pages.ValueKind!=JsonValueKind.Object)return [];
  var rows=new List<ArtworkCandidate>();foreach(var pair in pages.EnumerateObject().Take(12)){
   var item=pair.Value;string title=Text(item,"title");var comparable=Comparable(title);if(!comparable.Contains(Comparable(artist),StringComparison.Ordinal)||!comparable.Contains(ComparableAlbum(album),StringComparison.Ordinal))continue;
   if(!item.TryGetProperty("imageinfo",out var images)||images.ValueKind!=JsonValueKind.Array||images.GetArrayLength()==0)continue;
   var info=images[0];if(Text(info,"mime") is not ("image/jpeg" or "image/png"))continue;
   if(!info.TryGetProperty("width",out var wi)||!info.TryGetProperty("height",out var he)||!wi.TryGetInt32(out int w)||!he.TryGetInt32(out int h)||Math.Min(w,h)<200||Math.Max(w,h)>1.6*Math.Min(w,h))continue;
   string license=Meta(info,"LicenseShortName"),licenseUrl=Meta(info,"LicenseUrl"),creator=Meta(info,"Attribution");if(creator.Length==0)creator=Meta(info,"Artist");
   if(Meta(info,"NonFree").Equals("true",StringComparison.OrdinalIgnoreCase))continue;
   bool pd=license.Equals("Public domain",StringComparison.OrdinalIgnoreCase)||license.StartsWith("CC0",StringComparison.OrdinalIgnoreCase);
   bool cc=Regex.IsMatch(license,@"^CC BY(?:-SA)? [1-4]\.[05](?: |$)",RegexOptions.IgnoreCase)&&creator.Length>0&&Uri.TryCreate(licenseUrl,UriKind.Absolute,out var lu)&&Host(lu,"creativecommons.org");
   if(!pd&&!cc)continue;
   var image=ImageUri(Text(info,"thumburl"),CommonsLabel)??ImageUri(Text(info,"url"),CommonsLabel);
   if(image is null||!Uri.TryCreate(Text(info,"descriptionurl"),UriKind.Absolute,out var page)||!SafeUri(page)||page.Scheme!="https"||page.Host!="commons.wikimedia.org")continue;
   string credit=(creator.Length>0?creator+" · ":"")+license+(licenseUrl.Length>0?" · "+licenseUrl:"");
   rows.Add(new(pair.Name,"commons",album,artist,"",CommonsLabel,image,page,credit));
  }
  return rows;
 }
 internal async Task<IReadOnlyList<ArtworkCandidate>> CommonsAsync(string artist,string album,CancellationToken ct)
 {
  _=SearchUri(artist,album,"release-group");
  char quote=(char)34;var query=Uri.EscapeDataString(quote+WordsArtist(artist).Replace(quote.ToString(),"")+quote+" "+quote+AlbumTitle(artist,album).Replace(quote.ToString(),"")+quote);
  var uri=new Uri("https://commons.wikimedia.org/w/api.php?action=query&generator=search&gsrnamespace=6&gsrlimit=8&gsrsearch="+query+"&prop=imageinfo&iiprop=url%7Cmime%7Csize%7Cextmetadata&iiurlwidth=1200&format=json");
  var data=await DownloadAsync(uri,1024*1024,true,ct);return data is null?[]:ParseCommons(data,artist,album);
 }
 internal static IReadOnlyList<ArtworkCandidate> DirectRelease(string artist,string value)
 {
  value=value.Trim();string kind="release";string id=value;
  if(Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&!string.IsNullOrEmpty(uri.Host)&&(uri.Host=="musicbrainz.org"||uri.Host=="coverartarchive.org")&&SafeUri(uri)){
   var parts=uri.AbsolutePath.Trim('/').Split('/');if(parts.Length>=2&&parts[0] is "release" or "release-group"){kind=parts[0];id=parts[1];}
  }
  if(!Guid.TryParse(id,out var guid))throw new ArgumentException(Localizer.Phrase("В поле альбома вставьте ссылку MusicBrainz/CAA на release или release-group.","Paste a MusicBrainz/CAA release or release-group link in the album field."));
  return [new(guid.ToString(),kind,Localizer.Phrase("Выбранный релиз","Selected release"),artist,"")];
 }
 // The browser-only services are never queried, authenticated or scraped by the player.
 internal static Uri YandexMusicSearchUri(string artist,string album)=>new("https://music.yandex.ru/search?text="+Uri.EscapeDataString((artist.Trim()+" "+album.Trim()).Trim()));
 internal async Task<ArtworkLookup> FindAcrossAsync(string artist,string album,ArtworkProvider provider,CancellationToken token,TimeSpan? providerTimeout=null)
 {
  token.ThrowIfCancellationRequested();
  if(provider==ArtworkProvider.Direct)return new(DirectRelease(artist,album),Localizer.Phrase("По ссылке на релиз","Direct release lookup"));
#if DAIRPRO_PERSONAL
  if(provider==ArtworkProvider.PersonalAuthorized)return await PersonalArtworkSource.FindAsync(artist,album,token);
#endif
  if(provider!=ArtworkProvider.Auto&&provider!=ArtworkProvider.MusicBrainz&&provider!=ArtworkProvider.AudioDb&&provider!=ArtworkProvider.Commons)throw new ArgumentOutOfRangeException(nameof(provider));
  _=SearchUri(artist,album,"release-group");
  async Task<(IReadOnlyList<ArtworkCandidate> Rows,string Status)> One(ArtworkProvider p)
  {
   string label=p==ArtworkProvider.MusicBrainz?MbLabel:p==ArtworkProvider.AudioDb?AudioDbLabel:CommonsLabel;
   using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
   deadline.CancelAfter(providerTimeout??TimeSpan.FromSeconds(18));
   try{
    var query=p==ArtworkProvider.MusicBrainz?FindAsync(artist,album,deadline.Token):p==ArtworkProvider.AudioDb?AudioDbAsync(artist,album,deadline.Token):CommonsAsync(artist,album,deadline.Token);
    var rows=await query.WaitAsync(deadline.Token).ConfigureAwait(false);
    return(rows,label+": "+(rows.Count>0?$"{rows.Count}":Localizer.Phrase("нет подходящих изображений","no matching artwork")));
   }
   catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
   catch(OperationCanceledException)when(deadline.IsCancellationRequested){return([],label+": "+Localizer.Phrase("время ожидания истекло","source timed out"));}
   catch(Exception ex)when(ex is not OutOfMemoryException){return ([],label+": "+Localizer.Phrase("источник недоступен","source unavailable")+" ("+ex.Message+")");}
  }
  if(provider!=ArtworkProvider.Auto){var single=await One(provider);token.ThrowIfCancellationRequested();return new(single.Rows,single.Status);}
  var result=await Task.WhenAll(One(ArtworkProvider.MusicBrainz),One(ArtworkProvider.AudioDb),One(ArtworkProvider.Commons));
  token.ThrowIfCancellationRequested();
  // Interleave independently ranked sources; keep distinct editions, remove repeated IDs or identical image URLs.
  var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var images=new HashSet<string>(StringComparer.Ordinal);
  var rows=Enumerable.Range(0,result.Max(r=>r.Rows.Count)).SelectMany(i=>result.Where(r=>r.Rows.Count>i).Select(r=>r.Rows[i]))
     .Where(r=>ids.Add(r.Provider+"|"+r.Kind+"|"+r.Id)&&images.Add(r.ImageUri(1200).AbsoluteUri)).Take(24).ToArray();
  return new(rows,string.Join("\n",result.Select(r=>r.Status)));
 }
}
