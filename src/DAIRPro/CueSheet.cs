using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NAudio.Wave;
namespace DAIRPro;

public static class CueSheet
{
 sealed class Entry {public string File="",Title="",Artist="",Genre="";public int Number;public double? Start,Gain,Peak;}
 static string Value(string text){text=text.Trim();return text.StartsWith('"')?text[1..text.LastIndexOf('"')]:text;}
 static string ReadText(string path)
 {
  var bytes=File.ReadAllBytes(path);
  try{return new UTF8Encoding(false,true).GetString(bytes);}
  catch(DecoderFallbackException){Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);return Encoding.GetEncoding(1251).GetString(bytes);}
 }
 internal static bool ReferencesAudioFile(string cue,string audio)
 {
  foreach(var raw in ReadText(cue).Split('\n'))
  {
   var line=raw.Trim().TrimStart('\uFEFF');int space=line.IndexOf(' ');if(space<0 || !line[..space].Equals("FILE",StringComparison.OrdinalIgnoreCase))continue;
   var value=line[(space+1)..].Trim();var match=Regex.Match(value,"^(?:\"(?<name>[^\"]+)\"|(?<name>\\S+))\\s+\\S+$");
   if(match.Success && Path.GetFullPath(Path.Combine(Path.GetDirectoryName(cue)!,match.Groups["name"].Value)).Equals(audio,StringComparison.OrdinalIgnoreCase))return true;
  }
  return false;
 }
 public static List<Track> Read(string path)
 {
  path=Path.GetFullPath(path);string text=ReadText(path);
  var entries=new List<Entry>();Entry? current=null;string file="",album="",artist="",genre="";double? albumGain=null,albumPeak=null;
  foreach(var raw in text.Split('\n'))
  {
   var line=raw.Trim().TrimStart('\uFEFF');int space=line.IndexOf(' ');if(space<0)continue;
   string command=line[..space].ToUpperInvariant(),value=line[(space+1)..].Trim();
   if(command=="FILE")
   {
    var match=Regex.Match(value,"^(?:\"(?<name>[^\"]+)\"|(?<name>\\S+))\\s+\\S+$");
    if(!match.Success)throw new InvalidDataException("Не удалось прочитать FILE в CUE.");
    file=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!,match.Groups["name"].Value));current=null;
   }
   else if(command=="TRACK")
   {var parts=value.Split(' ',StringSplitOptions.RemoveEmptyEntries);if(parts.Length==2 && parts[1].Equals("AUDIO",StringComparison.OrdinalIgnoreCase)){current=new(){File=file,Number=int.Parse(parts[0])};entries.Add(current);}else current=null;}
   else if(command=="TITLE"){if(current is null)album=Value(value);else current.Title=Value(value);}
   else if(command=="PERFORMER"){if(current is null)artist=Value(value);else current.Artist=Value(value);}
   else if(command=="REM")
   {
    int split=value.IndexOf(' ');if(split>0 && value[..split].Equals("GENRE",StringComparison.OrdinalIgnoreCase)){if(current is null)genre=Value(value[(split+1)..]);else current.Genre=Value(value[(split+1)..]);}
    if(split>0 && double.TryParse(value[(split+1)..].Replace("dB","",StringComparison.OrdinalIgnoreCase).Trim(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out double number))
    {
     switch(value[..split].ToUpperInvariant())
     {
      case "REPLAYGAIN_ALBUM_GAIN":albumGain=ReplayGain.ValidGain(number);break;
      case "REPLAYGAIN_ALBUM_PEAK":albumPeak=ReplayGain.ValidPeak(number);break;
      case "REPLAYGAIN_TRACK_GAIN":if(current is not null)current.Gain=ReplayGain.ValidGain(number);break;
      case "REPLAYGAIN_TRACK_PEAK":if(current is not null)current.Peak=ReplayGain.ValidPeak(number);break;
     }
    }
   }
   else if(command=="INDEX" && current is not null)
   {
    var match=Regex.Match(value,"^01\\s+(\\d+):(\\d{2}):(\\d{2})$");
    if(match.Success){int seconds=int.Parse(match.Groups[2].Value),frames=int.Parse(match.Groups[3].Value);if(seconds>=60 || frames>=75)throw new InvalidDataException("Неверное время INDEX в CUE.");current.Start=int.Parse(match.Groups[1].Value)*60+seconds+frames/75d;}
   }
  }
  if(entries.Count==0)throw new InvalidDataException("CUE не содержит аудиотреков.");
  var sources=new Dictionary<string,Track>(StringComparer.OrdinalIgnoreCase);var result=new List<Track>();
  for(int i=0;i<entries.Count;i++)
  {
   var entry=entries[i];if(entry.Start is null || !File.Exists(entry.File) || !Library.Extensions.Contains(Path.GetExtension(entry.File)))throw new InvalidDataException("CUE: отсутствует файл или INDEX 01 для трека "+entry.Number);
   if(!sources.TryGetValue(entry.File,out var source)){source=Library.ReadTrack(entry.File);sources[entry.File]=source;}
   double end=i+1<entries.Count && string.Equals(entry.File,entries[i+1].File,StringComparison.OrdinalIgnoreCase)?entries[i+1].Start??throw new InvalidDataException("CUE: отсутствует INDEX 01."):source.DurationSeconds;
   if(end<=entry.Start || end>source.DurationSeconds+.05)throw new InvalidDataException("CUE: границы трека вне аудиофайла.");
   result.Add(new(){Path=entry.File,CuePath=path,TrackNumber=entry.Number,StartSeconds=entry.Start.Value,EndSeconds=end,DurationSeconds=end-entry.Start.Value,Title=entry.Title.Length>0?entry.Title:$"Трек {entry.Number:00}",Artist=entry.Artist.Length>0?entry.Artist:artist.Length>0?artist:source.Artist,Album=album.Length>0?album:source.Album,Format=source.Format+" · CUE",SampleRate=source.SampleRate,Bits=source.Bits,Channels=source.Channels,DiscNumber=source.DiscNumber,Year=source.Year,Bitrate=source.Bitrate,AlbumArtist=string.IsNullOrWhiteSpace(source.AlbumArtist)?artist:source.AlbumArtist,Edition=source.Edition,Genre=entry.Genre.Length>0?entry.Genre:genre.Length>0?genre:source.Genre,ReplayGainTrackGain=entry.Gain,ReplayGainTrackPeak=entry.Peak,ReplayGainAlbumGain=albumGain??source.ReplayGainAlbumGain,ReplayGainAlbumPeak=albumPeak??source.ReplayGainAlbumPeak});
  }
  return result;
 }
}

// CUE boundaries are rounded to PCM frames, never to arbitrary byte offsets.
internal sealed class CueSegmentStream : WaveStream,IChannelLayout
{
 readonly DecodedTrack owner;readonly long start,length;
 internal string? ReusableWavePath=>owner.ReusableWavePath;
 public CueSegmentStream(DecodedTrack owner,Track track)
 {
  this.owner=owner;var f=owner.Stream.WaveFormat;
  start=(long)Math.Round(track.StartSeconds*f.SampleRate)*f.BlockAlign;
  long end=track.EndSeconds is double seconds?(long)Math.Round(seconds*f.SampleRate)*f.BlockAlign:owner.Stream.Length;
  if(start<0 || end<=start || end>owner.Stream.Length+f.BlockAlign)throw new InvalidDataException("Границы CUE вне декодированной записи.");
  length=Math.Min(end,owner.Stream.Length)-start;Position=0;
 }
 public override WaveFormat WaveFormat=>owner.Stream.WaveFormat;
 public int ChannelMask=>owner.Stream.ChannelMask;
 public override long Length=>length;
 public override long Position{get=>owner.Stream.Position-start;set=>owner.Stream.Position=start+Math.Clamp(value,0,length)/WaveFormat.BlockAlign*WaveFormat.BlockAlign;}
 public override int Read(byte[] buffer,int offset,int count)=>owner.Stream.Read(buffer,offset,(int)Math.Min(count,Length-Position));
 protected override void Dispose(bool disposing){if(disposing)owner.Dispose();base.Dispose(disposing);}
}
