using System.Globalization;
using System.IO;
using System.Text;
namespace DAIRPro;

// Local sidecar exchange. No audio/tag writes and no provider calls.
internal static class LrcExchange
{
 const int Limit=256*1024;
 static readonly UTF8Encoding Utf8=new(false,true);
 internal static string Target(Track t)=>Path.GetFullPath(LyricSheet.Sidecar(t,true));static string? TryTarget(Track t){try{return string.IsNullOrEmpty(t.Path)?null:Target(t);}catch(ArgumentException){return null;}catch(NotSupportedException){return null;}}
 internal static string? Reason(Track t,IEnumerable<Track> library)
 {
  if(t.CuePath is not null)return "cue";
  if(!File.Exists(t.Path)||t.IsUnavailable)return "missing";
  string target=Target(t);
  return library.Any(x=>!StringComparer.OrdinalIgnoreCase.Equals(x.Identity,t.Identity)
   && StringComparer.OrdinalIgnoreCase.Equals(TryTarget(x),target))?"shared":null;
 }
 internal static string Read(string path)
 {
  using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
  if(f.Length>Limit*4)throw new InvalidDataException("LRC too large");
  byte[] bytes=new byte[(int)f.Length];f.ReadExactly(bytes);
  string decoded;
  try{
   if(bytes.AsSpan().StartsWith(new byte[]{0xff,0xfe,0,0}))decoded=new UTF32Encoding(false,true,true).GetString(bytes,4,bytes.Length-4);
   else if(bytes.AsSpan().StartsWith(new byte[]{0,0,0xfe,0xff}))decoded=new UTF32Encoding(true,true,true).GetString(bytes,4,bytes.Length-4);
   else if(bytes.AsSpan().StartsWith(new byte[]{0xff,0xfe}))decoded=new UnicodeEncoding(false,true,true).GetString(bytes,2,bytes.Length-2);
   else if(bytes.AsSpan().StartsWith(new byte[]{0xfe,0xff}))decoded=new UnicodeEncoding(true,true,true).GetString(bytes,2,bytes.Length-2);
   else if(bytes.AsSpan().StartsWith(new byte[]{0xef,0xbb,0xbf}))decoded=Utf8.GetString(bytes,3,bytes.Length-3);
   else{
    try{decoded=Utf8.GetString(bytes);}
    catch(DecoderFallbackException){Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);decoded=Encoding.GetEncoding(1251,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback).GetString(bytes);}
   }
  }catch(DecoderFallbackException ex){throw new InvalidDataException("Invalid LRC encoding",ex);}
  if(decoded.Contains('\0')||Utf8.GetByteCount(decoded)>Limit)throw new InvalidDataException("Invalid or oversized LRC text");
  return decoded;
 }
 internal static LyricSheet Import(string path)
 {
  if(!string.Equals(Path.GetExtension(path),".lrc",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Expected an LRC file");
  var sheet=LyricSheet.Parse(Read(path));
  if(sheet.Ttml||!sheet.Timed||sheet.Rows.Length==0)throw new InvalidDataException("No synchronized LRC lines");
  return sheet;
 }
 static string Stamp(double seconds,char open,char close)
 {
  if(!double.IsFinite(seconds)||seconds<0||seconds>=600000)throw new InvalidDataException("LRC timestamp out of range");
  var ms=(long)Math.Round(seconds*1000,MidpointRounding.AwayFromZero);
  if(ms>=600000000)throw new InvalidDataException("LRC timestamp out of range");
  return open+string.Create(CultureInfo.InvariantCulture,$"{ms/60000:00}:{ms/1000%60:00}.{ms%1000:000}")+close;
 }
 internal static string ExportText(LyricSheet sheet)
 {
  if(!sheet.Timed||sheet.Rows.Length==0)throw new InvalidDataException("No synchronized LRC lines");
  // Preserve enhanced LRC literally: timestamps, tags, offsets, line endings and grouping.
  if(!sheet.Ttml){if(Utf8.GetByteCount(sheet.Raw)>Limit)throw new InvalidDataException("LRC too large");return sheet.Raw;}
  // TTML has richer independent word/end/line timing; LRC can represent row and word starts.
  var result=new StringBuilder();
  foreach(var row in sheet.Rows)
  {
   result.Append(Stamp(row.At,'[',']'));
   var line=row.Text.Replace('\r',' ').Replace('\n',' ').Trim();
   // Trimming alters positions: take offsets against the untrimmed row and keep whitespace.
   var text=row.Text.Replace('\r',' ').Replace('\n',' ');
   var cues=(row.Cues??[]).Where(x=>x.Offset>=0&&x.Offset<text.Length&&x.At>=row.At&&double.IsFinite(x.At))
    .GroupBy(x=>x.Offset).Select(g=>g.First()).OrderBy(x=>x.Offset).ToArray();
   if(cues.Length==0)result.Append(line);
   else{
    int cursor=0;double lastStart=row.At;
    foreach(var cue in cues){
     if(cue.At<lastStart)throw new InvalidDataException("Non-monotonic word timestamps");
     result.Append(text.AsSpan(cursor,cue.Offset-cursor));result.Append(Stamp(cue.At,'<','>'));
     cursor=cue.Offset;lastStart=cue.At;
    }
    result.Append(text.AsSpan(cursor));
    var last=cues[^1];var end=last.End??row.End;
    if(end is double until&&until>last.At)result.Append(Stamp(until,'<','>'));
   }
   result.Append('\n');
  }
  var raw=result.ToString();
  if(Utf8.GetByteCount(raw)>Limit||!LyricSheet.Parse(raw).Timed)throw new InvalidDataException("Cannot export LRC");
  return raw;
 }
 internal static bool IsSame(string path,string raw){try{return File.Exists(path)&&string.Equals(Read(path),raw,StringComparison.Ordinal);}catch(InvalidDataException){return false;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
 internal static void Save(string path,string raw,bool overwrite)=>LyricSheet.SaveText(path,raw,overwrite);
 internal sealed record Summary(int Total,int Written,int Existing,int NoText,int Unsupported,int Failed,int Converted)
 {
  internal string Text=>Localizer.Language=="en"
   ?$"{Written}/{Total} saved · {Existing} already exist · {NoText} no synced text · {Unsupported} skipped · {Failed} errors · {Converted} converted from TTML"
   :$"{Written}/{Total} сохранено · {Existing} уже есть · {NoText} без синхронного текста · {Unsupported} пропущено · {Failed} ошибок · {Converted} из TTML";
 }
 internal static Summary ExportLibrary(Track[] library,IProgress<string>? progress,CancellationToken cancel)
 {
  // Compute shared-sidecar keys once, not once per track.
  var tracks=library.DistinctBy(x=>x.Identity,StringComparer.OrdinalIgnoreCase).ToArray();
  var shared=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(var track in tracks){
   cancel.ThrowIfCancellationRequested();
   try{if(!seen.Add(Target(track)))shared.Add(Target(track));}catch(ArgumentException){}catch(NotSupportedException){}
  }
  int written=0,existing=0,noText=0,unsupported=0,failed=0,converted=0,done=0;
  Summary Current()=>new(tracks.Length,written,existing,noText,unsupported,failed,converted);
  foreach(var track in tracks){
   cancel.ThrowIfCancellationRequested();
   try{
    if(track.CuePath is not null||track.IsUnavailable||!File.Exists(track.Path)){unsupported++;continue;}
    string target=Target(track);
    if(shared.Contains(target)){unsupported++;continue;}
    if(File.Exists(target)){existing++;continue;}
    var sheet=LyricSheet.Load(track);
    if(sheet is not {Timed:true,Rows.Length:>0}){noText++;continue;}
    string raw=ExportText(sheet);cancel.ThrowIfCancellationRequested();
    try{Save(target,raw,false);written++;if(sheet.Ttml)converted++;}
    catch(IOException) when(File.Exists(target)){existing++;}
   }catch(InvalidDataException){failed++;}catch(IOException){failed++;}catch(UnauthorizedAccessException){failed++;}catch(ArgumentException){failed++;}catch(NotSupportedException){failed++;}
   finally{if(++done%20==0||done==tracks.Length)progress?.Report(Current().Text);}
  }
  return Current();
 }
}
