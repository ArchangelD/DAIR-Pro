using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
namespace DAIRPro;

internal readonly record struct LyricCue(int Offset,double At,double? End=null,int? Length=null);
internal sealed record LyricRow(double At,string Text,double? End=null,LyricCue[]? Cues=null);
internal sealed partial record LyricSheet(string Raw,LyricRow[] Rows,bool Timed)
{
 const int Limit=256*1024;
 static readonly Regex Stamp=new(@"\[(\d{1,4}):([0-5]\d)(?:[.:](\d{1,3}))?\]",RegexOptions.CultureInvariant);
 static readonly Regex Meta=new(@"^\s*\[[a-z]+:.*\]\s*$",RegexOptions.IgnoreCase);
 static readonly Regex Offset=new(@"(?im)^\s*\[offset:([+-]?\d+)\]\s*$");
 internal static LyricSheet Parse(string raw)
 {
  if(raw.Length>Limit)throw new InvalidDataException("Lyrics are too large.");
  raw=raw.TrimStart('\uFEFF');if(IsTtml(raw))return ParseTtml(raw);var plain=new List<LyricRow>();var timed=new List<LyricRow>();
  double offset=int.TryParse(Offset.Match(raw).Groups[1].Value,out int ms)?ms/1000d:0;
  foreach(string line in raw.Replace("\r","").Split('\n')){
   var matches=Stamp.Matches(line);var body=Stamp.Replace(line,"").Trim();
   if(matches.Count==0){if(!Meta.IsMatch(line)&&body.Length>0)plain.Add(new(-1,body));continue;}
   if(body.Length==0)continue;
   var parsed=ParseWordLrc(body,offset);
   foreach(Match m in matches){
    if(Clock(m.Value[1..^1]) is not double at||parsed.Text.Length==0)continue;
    double begin=Math.Max(0,at+offset);
    timed.Add(new(begin,parsed.Text,parsed.End,parsed.Cues.Where(c=>c.At>=begin-.001).ToArray()));
   }
  }
  return timed.Count>0?new(raw,timed.OrderBy(r=>r.At).Take(2000).ToArray(),true):new(raw,plain.Take(2000).ToArray(),false);
 }
 internal bool Ttml=>IsTtml(Raw);
 static bool IsTtml(string value)=>value.TrimStart().StartsWith("<tt",StringComparison.OrdinalIgnoreCase)||value.TrimStart().StartsWith("<?xml",StringComparison.OrdinalIgnoreCase);
 internal int Timing=>Rows.Any(x=>x.Cues is {Length:>0})?2:Timed?1:0;
 static double? Clock(string? value)
 {
  if(value is null)return null;
  string s=value.Trim();
  if(s.EndsWith("ms",StringComparison.Ordinal) && double.TryParse(s[..^2],NumberStyles.Float,CultureInfo.InvariantCulture,out double ms) && double.IsFinite(ms))return Math.Max(0,ms/1000);
  if(s.EndsWith('s') && double.TryParse(s[..^1],NumberStyles.Float,CultureInfo.InvariantCulture,out double sec) && double.IsFinite(sec))return Math.Max(0,sec);
  string[] parts=s.Split(':');double result=0;
  if(parts.Length==3 && !s.Contains('.') && parts[2].Length==3 && parts[0].Length<=2) return Clock(parts[0]+":"+parts[1]+"."+parts[2]);
  if(parts.Length is not (2 or 3))return null;
  foreach(string part in parts){if(!double.TryParse(part,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double n)||!double.IsFinite(n)||n<0)return null;result=result*60+n;}
  return result;
 }
 static LyricSheet ParseTtml(string raw)
 {
  try{
   using var reader=XmlReader.Create(new StringReader(raw),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Limit});
   var xml=XDocument.Load(reader,LoadOptions.PreserveWhitespace);
   if(xml.Root?.Name.LocalName!="tt")return new(raw,[],false);
   var rows=new List<LyricRow>();
   foreach(var p in xml.Descendants().Where(x=>x.Name.LocalName=="p").Take(2000)){
    var content=new StringBuilder();var cues=new List<LyricCue>();
    void Text(XElement element){
     var begin=element.Name.LocalName=="span"?Clock((string?)element.Attribute("begin")):null;int start=content.Length;
     foreach(var node in element.Nodes())if(node is XText t)content.Append(t.Value);else if(node is XElement sub){if(sub.Name.LocalName=="br")content.Append(' ');else Text(sub);}
     if(begin is double wordTime && content.Length>start)cues.Add(new(start,wordTime,Clock((string?)element.Attribute("end")),content.Length-start));
    }
    Text(p);string line=content.ToString();if(string.IsNullOrWhiteSpace(line))continue;
    double? at=Clock((string?)p.Attribute("begin"))??(cues.Count>0?cues.Min(x=>x.At):null);
    var end=Clock((string?)p.Attribute("end"));
    rows.Add(new(at??-1,line,end,cues.GroupBy(x=>x.Offset).Select(g=>g.OrderBy(x=>x.Length).First()).OrderBy(x=>x.Offset).ToArray()));
   }
   bool timed=rows.Any(x=>x.At>=0);
   return new(raw,timed?rows.Where(x=>x.At>=0).OrderBy(x=>x.At).ToArray():rows.ToArray(),timed);
  }catch(XmlException){return new(raw,[],false);}
 }
 internal static double Sweep(LyricRow row,double now,double next)
 {
  double end=Math.Max(row.At+.05,row.End??next);
  double progress=Math.Clamp((now-row.At)/Math.Max(.05,end-row.At),0,1);
  if(row.Cues is not {Length:>0} cues||row.Text.Length==0)return progress;
  int offset=0;double at=row.At;
  foreach(var cue in cues){
   if(cue.At<=at||cue.Offset<offset)continue;
   if(now<cue.At)return (offset+(cue.Offset-offset)*Math.Clamp((now-at)/(cue.At-at),0,1))/row.Text.Length;
   offset=cue.Offset;at=cue.At;
  }
  return (offset+(row.Text.Length-offset)*Math.Clamp((now-at)/Math.Max(.05,end-at),0,1))/row.Text.Length;
 }
 internal int At(double seconds)
 {
  if(!Timed)return -1;
  int lo=0,hi=Rows.Length;
  while(lo<hi){int mid=(lo+hi)/2;if(Rows[mid].At<=seconds)lo=mid+1;else hi=mid;}
  return lo-1;
 }
 internal static string Cache(Track t)=>Path.Combine(App.DataDirectory,"Lyrics",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(t.Identity)))+".txt");
 internal static string Sidecar(Track t,bool timed)=>Path.ChangeExtension(t.Path,timed?".lrc":".txt");
 internal static LyricSheet? Load(Track t)
 {
  var paths=t.CuePath is null?new[]{Sidecar(t,true),Path.ChangeExtension(t.Path,".ttml"),Cache(t),Sidecar(t,false)}:new[]{Cache(t)};
  LyricSheet? best=null;
  void Keep(LyricSheet sheet){if(sheet.Rows.Length>0&&(best is null||sheet.Timing>best.Timing))best=sheet;}
  foreach(var file in paths)try{var info=new FileInfo(file);bool lrc=Path.GetExtension(file).Equals(".lrc",StringComparison.OrdinalIgnoreCase);if(info.Exists&&info.Length<=(lrc?Limit*4:Limit)){Keep(Parse(lrc?LrcExchange.Read(file):File.ReadAllText(file)));if(best?.Timing==2)return best;}}catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}
  if(t.CuePath is not null)return best;
  try{using var f=TagLib.File.Create(t.Path);if(!string.IsNullOrWhiteSpace(f.Tag.Lyrics))Keep(Parse(f.Tag.Lyrics));}catch(Exception ex){if(ex is not IOException)App.Log(ex);}
  return best;
 }
 static readonly HttpClient Http=new(){Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=1024*1024};
 internal static bool Matches(Track t,JsonElement record)
 {
  static string Name(string? s)=>Regex.Replace((s??"").Normalize(NormalizationForm.FormKC).Trim(),@"\s+"," ").ToUpperInvariant();
  string Field(string key)=>record.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
  return record.ValueKind==JsonValueKind.Object&&Name(t.Title).Length>0&&Name(t.Artist).Length>0&&
   Name(t.Title)==Name(Field("trackName"))&&Name(t.Artist)==Name(Field("artistName"))&&
   (Name(t.Album).Length==0||Name(t.Album)==Name(Field("albumName")))&&
   double.IsFinite(t.DurationSeconds)&&t.DurationSeconds>0&&record.TryGetProperty("duration",out var duration)&&duration.TryGetDouble(out var seconds)&&Math.Abs(seconds-t.DurationSeconds)<=2;
 }
 internal static async Task<(LyricSheet? Sheet,string Source)> FindWithFallback(Track t,CancellationToken cancel)
 {
  if(string.IsNullOrWhiteSpace(t.Title)||string.IsNullOrWhiteSpace(t.Artist)||!(t.DurationSeconds>0))return (null,"");
  string url="https://lrclib.net/api/get?track_name="+Uri.EscapeDataString(t.Title)+"&artist_name="+Uri.EscapeDataString(t.Artist);
  if(!string.IsNullOrWhiteSpace(t.Album))url+="&album_name="+Uri.EscapeDataString(t.Album);
  url+="&duration="+Math.Round(t.DurationSeconds).ToString(CultureInfo.InvariantCulture);
  var sheet=await Lookup(url,["syncedLyrics","plainLyrics"],t,cancel);
  return (sheet,sheet is null?"":"LRCLIB");
 }
 static async Task<LyricSheet?> Lookup(string url,string[] keys,Track t,CancellationToken cancel)
 {
  using var request=new HttpRequestMessage(HttpMethod.Get,url);
  request.Headers.UserAgent.ParseAdd(ArtworkSearch.ContactUserAgent);
  using var response=await Http.SendAsync(request,cancel);
  if(response.StatusCode==HttpStatusCode.NotFound)return null;
  response.EnsureSuccessStatusCode();
  using var result=JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
  if(!Matches(t,result.RootElement))return null;
  return FromRecord(result.RootElement,keys);
 }
 internal static LyricSheet? FromRecord(JsonElement record,string[] keys){
  if(keys.Contains("syncedLyrics") && record.TryGetProperty("hasWordSync",out var sync) && sync.ValueKind==JsonValueKind.True
     && record.TryGetProperty("lyricsfile",out var file) && file.ValueKind==JsonValueKind.String
     && ParseLyricsfile(file.GetString()!) is {} timed)return timed;
  foreach(var name in keys)
   if(record.TryGetProperty(name,out var value)&&value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:>0} words){
    var sheet=Parse(words);if(sheet.Rows.Length>0)return sheet;
   }
  return null;
 }
 internal static void SaveText(string file,string raw,bool overwrite)
 {
  Directory.CreateDirectory(Path.GetDirectoryName(file)!);
  string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{File.WriteAllText(temp,raw,new UTF8Encoding(false));File.Move(temp,file,overwrite);}
  finally{if(File.Exists(temp))File.Delete(temp);}
 }
}
