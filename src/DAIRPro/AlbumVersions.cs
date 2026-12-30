using System.ComponentModel;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;

public sealed class AlbumVersion
{
 public string Key {get;init;}="";
 public List<Track> Tracks {get;init;}=[];
 public string Edition {get;init;}="";
 public string Folder=>AlbumVersions.Directory(Tracks[0]);
 public string Format=>string.Join(" / ",Tracks.Select(t=>t.Format.Trim()).Where(s=>s.Length>0).Distinct(StringComparer.OrdinalIgnoreCase));
 public string Location {get;internal set;}="";
 public string SourceDescription=>Localizer.Phrase("Папка: ","Folder: ")+Folder+(Tracks[0].CuePath is {} cue?"\nCUE: "+Path.GetFileName(cue):"");
 public string Resolution=>string.Join(" / ",Tracks.Select(t=>t.Resolution).Where(s=>s.Length>0).Distinct());
 public string Label=>string.Join(" · ",new[]{Edition,Tracks[0].Year>0?Tracks[0].Year.ToString():"",Format,Resolution,Localizer.TrackCount(Tracks.Count),Localizer.Phrase("Папка: ","Folder: ")+(Location.Length>0?Location:Path.GetFileName(Folder))}.Where(s=>s.Length>0));
 public override string ToString()=>Label;
}

internal static class AlbumVersions
{
 static readonly Regex suffix=new(@"\s*[\[(](?<edition>[^\[\]()]*\b(?:remaster(?:ed)?|deluxe|expanded|anniversary|special edition|ремастер(?:инг)?|расширенное издание)[^\[\]()]*)[\])]\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
 internal static string BaseTitle(string title)=>suffix.Replace(title.Trim(),"").Trim();
 static string Edition(Track t)=>!string.IsNullOrWhiteSpace(t.Edition)?t.Edition.Trim():suffix.Match(t.Album).Groups["edition"].Value.Trim();
 static string Normalize(string s)=>Regex.Replace(s.Trim(),@"\s+"," ").ToUpperInvariant();
 internal static string Directory(Track t)
 {
  string folder=Path.GetDirectoryName(t.CuePath??t.Path)??"";
  if(t.CuePath is null && Regex.IsMatch(Path.GetFileName(folder),@"^(?:CD|Disc|Disk|Диск)[\s._-]*\d+$",RegexOptions.IgnoreCase))folder=Path.GetDirectoryName(folder)??folder;
  return folder;
 }
 internal static string SourceKey(Track t)=>(t.CuePath??Directory(t)).ToUpperInvariant()+"|"+Normalize(t.Album)+"|"+Normalize(t.Edition);
 static string Artist(IEnumerable<Track> tracks)
 {
  var list=tracks.ToArray();var artists=list.Select(t=>string.IsNullOrWhiteSpace(t.AlbumArtist)?t.Artist:t.AlbumArtist).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  return artists.Length==1?artists[0]:"Разные исполнители";
 }
 internal static void DescribeLocations(IReadOnlyList<AlbumVersion> versions)
 {
  foreach(var sameName in versions.GroupBy(v=>Path.GetFileName(v.Folder),StringComparer.OrdinalIgnoreCase))
  {
   var list=sameName.ToArray();var folders=list.Select(v=>v.Folder.Split([Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar],StringSplitOptions.RemoveEmptyEntries)).ToArray();
   int common=0;while(folders.All(parts=>parts.Length>common) && folders.Select(parts=>parts[common]).Distinct(StringComparer.OrdinalIgnoreCase).Count()==1)common++;
   int tail=0;while(folders.All(parts=>parts.Length-common>tail) && folders.Select(parts=>parts[parts.Length-1-tail]).Distinct(StringComparer.OrdinalIgnoreCase).Count()==1)tail++;
   for(int i=0;i<list.Length;i++)
   {
    var middle=folders[i].Skip(common).Take(folders[i].Length-common-tail).ToArray();
    list[i].Location=middle.Length>0?string.Join(Path.DirectorySeparatorChar,middle):Path.GetFileName(list[i].Folder);
    if(list.Select(v=>v.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Count()==1 && list[i].Tracks[0].CuePath is {} cue)list[i].Location+=Path.DirectorySeparatorChar+Path.GetFileName(cue);
   }
  }
 }
 internal static List<AlbumCard> Build(IEnumerable<Track> tracks,IReadOnlyDictionary<string,string> chosen)
 {
  var versions=new List<AlbumVersion>();
  foreach(var source in tracks.GroupBy(SourceKey))
  {
   // Mixed-resolution tracks are one edition unless the same track occurs
   // in multiple formats inside that folder. Different folders/CUEs always
   // remain separate editions. No musical file is removed or rewritten.
   bool copies=source.GroupBy(t=>Normalize(t.Title)+"|"+t.TrackNumber+"|"+t.DiscNumber).Any(g=>g.Select(t=>t.Format+"|"+t.Bits+"|"+t.SampleRate).Distinct().Count()>1);
   var groups=source.GroupBy(t=>copies?t.Format+"|"+t.Bits+"|"+t.SampleRate:"");
   foreach(var group in groups)versions.Add(new(){Key=source.Key+"|"+group.Key,Tracks=CollectionOrdering.AlbumTracks(group),Edition=Edition(group.First())});
  }
  string Family(AlbumVersion v)
  {
   var first=v.Tracks[0];string title=BaseTitle(first.Album),artist=Artist(v.Tracks);
   // Unknown metadata and compilations are deliberately kept by location.
   // This avoids merging unrelated generic "Greatest Hits" collections.
   bool unknown=string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist) || Normalize(artist) is "НЕИЗВЕСТНЫЙ ИСПОЛНИТЕЛЬ" or "РАЗНЫЕ ИСПОЛНИТЕЛИ" or "VARIOUS ARTISTS" or "VARIOUS" or "VA";
   return unknown?"source:"+SourceKey(first):"album:"+Normalize(artist)+"|"+Normalize(title);
  }
  return versions.GroupBy(Family).Select(g=>
  {
   var list=g.ToList();DescribeLocations(list);var card=new AlbumCard{Key=g.Key,Versions=list,Tracks=list[0].Tracks};
   card.SelectedVersion=chosen.TryGetValue(g.Key,out var key)?list.FirstOrDefault(v=>v.Key==key)??list[0]:list[0];return card;
  }).ToList();
 }
}

public partial class MainWindow
{
 bool choosingVersion;
 void RefreshVersionSelector()
 {
  choosingVersion=true;
  try{AlbumVersionSelector.ItemsSource=selectedAlbum?.Versions;AlbumVersionSelector.SelectedItem=selectedAlbum?.SelectedVersion;AlbumVersionSelector.Visibility=selectedAlbum?.Versions.Count>1?Visibility.Visible:Visibility.Collapsed;}
  finally{choosingVersion=false;}
 }
 void AlbumVersion_Changed(object sender,SelectionChangedEventArgs e)
 {
  if(choosingVersion || selectedAlbum is null || AlbumVersionSelector.SelectedItem is not AlbumVersion version)return;
  selectedAlbum.SelectedVersion=version;preferences.AlbumVersionChoices[selectedAlbum.Key]=version.Key;ShowAlbum();SavePreferences();
 }
}
