using System.Globalization;
using System.IO;
using System.Text;

namespace DAIRPro;
internal sealed record PlaylistResult(List<Track> Tracks,List<string> Issues);
internal static class PlaylistFile
{
 // Legacy CUE marker remains writable so playlists survive program-only rollback.
 const string LegacyCueMarker="#\u0053\u004f\u004e\u0041-CUE-TRACK:";
 internal static bool IsPlaylist(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".m3u" or ".m3u8";
 internal static PlaylistResult Read(string path,IReadOnlyDictionary<string,string>? relocated=null)
 {
  var tracks=new List<Track>();var issues=new List<string>();var visiting=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  ReadFile(Path.GetFullPath(path),0);return new(tracks,issues);
  void ReadFile(string file,int depth){
   if(depth>8 || !visiting.Add(file)){issues.Add("Циклический или слишком вложенный плейлист: "+file);return;}
   try{
    string text;var bytes=File.ReadAllBytes(file);
    try{text=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF');}catch(DecoderFallbackException){if(Path.GetExtension(file).Equals(".m3u8",StringComparison.OrdinalIgnoreCase))throw;Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);text=Encoding.GetEncoding(1251).GetString(bytes);}
    int? cueTrack=null;
    foreach(string raw in text.Split('\n')){
     string line=raw.Trim();if(line.Length==0)continue;
     if(line.StartsWith(LegacyCueMarker,StringComparison.Ordinal)){cueTrack=int.TryParse(line[LegacyCueMarker.Length..],NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)?n:null;continue;}
     if(line.StartsWith('#'))continue;
     int? selected=cueTrack;cueTrack=null;
     try{
      string target;
      if(Uri.TryCreate(line,UriKind.Absolute,out var uri) && !Path.IsPathRooted(line)){if(!uri.IsFile){issues.Add("Сетевой адрес пропущен: "+line);continue;}target=uri.LocalPath;}
      else target=Path.GetFullPath(Path.IsPathRooted(line)?line:Path.Combine(Path.GetDirectoryName(file)!,line));
      if(!File.Exists(target) && relocated is not null)target=MusicRelocation.ResolvePath(target,relocated);
      if(!File.Exists(target)){issues.Add("Файл не найден: "+target);continue;}
      if(IsPlaylist(target)){ReadFile(target,depth+1);continue;}
      if(!Library.IsSupported(target)){issues.Add("Формат пропущен: "+target);continue;}
      var loaded=Library.ReadTracks(target);if(selected is int index){var match=loaded.FirstOrDefault(t=>t.TrackNumber==index);if(match is null)issues.Add("CUE-трек не найден: "+target);else tracks.Add(match);}else tracks.AddRange(loaded);
     }catch(Exception ex){issues.Add(line+": "+ex.Message);}
    }
   }finally{visiting.Remove(file);}
  }
 }
 internal static void Write(string path,IEnumerable<Track> tracks)
 {
  var lines=new List<string>{"#EXTM3U"};string directory=Path.GetDirectoryName(Path.GetFullPath(path))!;
  foreach(var track in tracks){
   lines.Add("#EXTINF:"+((int)Math.Max(0,track.DurationSeconds)).ToString(CultureInfo.InvariantCulture)+","+(track.Artist+" - "+track.Title).Replace('\r',' ').Replace('\n',' '));
   if(track.CuePath is not null)lines.Add(LegacyCueMarker+track.TrackNumber.ToString(CultureInfo.InvariantCulture));
   string relative=Path.GetRelativePath(directory,track.ImportPath);lines.Add(Path.IsPathRooted(relative)?relative:".\\"+relative);
  }
  // Atomic replacement keeps the previous playlist if saving is interrupted.
  string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{File.WriteAllLines(temporary,lines,new UTF8Encoding(true));File.Move(temporary,path,true);}finally{if(File.Exists(temporary))File.Delete(temporary);}
 }
}
