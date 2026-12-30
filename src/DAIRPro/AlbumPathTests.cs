using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NAudio.Wave;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyAlbumPathAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  var f=new WaveFormat(96000,24,2);byte[] pcm=new byte[f.AverageBytesPerSecond];
  string Make(string folder,string album,int number,int bits,int rate,string edition="",string artist="Artist")
  {
   string dir=Path.Combine(directory,folder);Directory.CreateDirectory(dir);string path=Path.Combine(dir,$"Track {number}-{bits}-{rate}.wav");var format=new WaveFormat(rate,bits,2);
   using(var writer=new WaveFileWriter(path,format))writer.Write(new byte[format.AverageBytesPerSecond],0,format.AverageBytesPerSecond);
   using(var file=TagLib.File.Create(path)){file.Tag.Album=album;file.Tag.Performers=[artist];file.Tag.AlbumArtists=[artist];file.Tag.Title="Song "+number;file.Tag.Track=(uint)number;file.Tag.Year=edition.Length>0?2020u:2000u;if(edition.Length>0){var id3=(TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2,true);TagLib.Id3v2.UserTextInformationFrame.Get(id3,"EDITION",true).Text=[edition];}file.Save();}return path;
  }
  var files=new[]{Make("Original","Album",1,16,44100),Make("Original","Album",2,16,44100),Make("Remaster","Album (2020 Remastered)",1,24,96000,"Remastered 2020"),Make("Remaster","Album (2020 Remastered)",2,24,96000,"Remastered 2020")};
  var imported=files.Select(Library.ReadTrack).ToList();var hashes=files.Select(p=>SHA256.HashData(File.ReadAllBytes(p))).ToArray();
  Check(imported[2].Edition=="Remastered 2020","edition custom tag is read from the actual file");
  var copied=imported[0].MetadataCopy();Check(copied.Format=="WAV","a real metadata snapshot preserves its file format");
  copied.Format="";Check(copied.CopyMetadata(imported[0]) && copied.Format=="WAV" && !copied.CopyMetadata(imported[0]),"format-only changes are copied once and subsequent identical metadata stays stable");
  var legacy=imported[0].MetadataCopy();legacy.Format="";Check(legacy.MetadataCopy().Format=="WAV","an old snapshot with a blank format derives it from the path without opening music");
  var cards=AlbumVersions.Build(imported,new Dictionary<string,string>());Check(cards.Count==1 && cards[0].Versions.Count==2 && cards[0].Tracks.Count==2,"two folders/editions share one album cover and keep independent track lists");
  Check(cards[0].Versions[0].Label.Contains("16 бит") && cards[0].Versions[1].Label.Contains("96") && cards[0].Versions[1].Label.Contains("Remastered"),"version labels identify edition, bit depth, rate and location");
  Check(cards[0].SelectedVersion==cards[0].Versions[0],"first imported edition remains default instead of automatically favoring Hi-Res");
  var distinct=new Track{Path=files[0],Album="Album",Artist="Another Artist",AlbumArtist="Another Artist"};Check(AlbumVersions.Build(imported.Append(distinct),new Dictionary<string,string>()).Count==2,"same album name by different artists is not merged");
  Check(AlbumVersions.BaseTitle("Album (Live)")=="Album (Live)" && AlbumVersions.BaseTitle("Album [Deluxe Edition]")=="Album","only explicit edition suffixes are normalized; live album identity is retained");
  var unknown=imported.Select((t,i)=>new Track{Path=t.Path,Album="",Artist="Artist",Title="Unknown "+i}).ToArray();Check(AlbumVersions.Build(unknown,new Dictionary<string,string>()).Count==2,"unknown albums do not merge across folders");
  AlbumCard CaptionCard(params Track[] songs)=>new(){Tracks=songs.ToList()};
 Track Caption(string artist="",string album="",string title="")=>new(){Artist=artist,Album=album,Title=title,Path=Path.Combine(directory,"Ooyy - Tryck.flac")};
 var tagged=CaptionCard(Caption("Ooyy","Tryck","Tryck"));
 Check(tagged.GalleryCaption=="Ooyy","real artist stays in the library caption");
 var unknownAuthor=CaptionCard(Caption("Неизвестный исполнитель","Tryck","Different song"));
 Check(unknownAuthor.GalleryCaption=="Tryck"&&unknownAuthor.GalleryCaptionRepeatsTitle&&unknownAuthor.Tracks[0].Artist=="Неизвестный исполнитель","album replaces an absent artist only in the display; title duplicates are detectable");
 Check(CaptionCard(Caption("Unknown Artist","","Pink Mirrors")).GalleryCaption=="Pink Mirrors","track title replaces an absent artist if album is absent");
 Check(CaptionCard(Caption()).GalleryCaption=="Ooyy - Tryck","filename is the last fallback");
 Check(CaptionCard(Caption("Unknown Artist","Axiom"),Caption("Ooyy","Axiom")).GalleryCaption=="Ooyy","known performer beats a missing tag in another track");
 var mixed=new[]{new Track{Path=files[0],Album="Mixed",Artist="Artist",Title="One",TrackNumber=1,Format="FLAC",Bits=16,SampleRate=44100},new Track{Path=files[1],Album="Mixed",Artist="Artist",Title="Two",TrackNumber=2,Format="FLAC",Bits=24,SampleRate=96000}};
  Check(AlbumVersions.Build(mixed,new Dictionary<string,string>())[0].Versions.Count==1,"mixed-resolution unique tracks remain one complete edition");
  var duplicate=mixed[0];var sameFolderCopy=new Track{Path=Path.Combine(Path.GetDirectoryName(duplicate.Path)!,"Hi-Res.flac"),Album=duplicate.Album,Artist=duplicate.Artist,Title=duplicate.Title,TrackNumber=1,Format="FLAC",Bits=24,SampleRate=96000};
  Check(AlbumVersions.Build([duplicate,sameFolderCopy],new Dictionary<string,string>())[0].Versions.Count==2,"copies at different resolutions inside one folder are separate versions");
  var discs=new[]{new Track{Path=Path.Combine(directory,"Double","CD1","a.flac"),Album="Double",Artist="Artist",Title="Disc One",DiscNumber=1},new Track{Path=Path.Combine(directory,"Double","CD2","b.flac"),Album="Double",Artist="Artist",Title="Disc Two",DiscNumber=2}};
  Check(AlbumVersions.Build(discs,new Dictionary<string,string>())[0].Versions.Count==1 && AlbumVersions.Build(discs,new Dictionary<string,string>())[0].Tracks.Count==2,"CD1/CD2 folders form one multi-disc edition");
  Track Location(string branch)=>new(){Path=Path.Combine(directory,branch,"OOYY","2020","Same Album","one.flac"),Album="Same Album",Artist="OOYY",Format="FLAC",Bits=24,SampleRate=48000,Title="One"};
  var locations=AlbumVersions.Build([Location("Trance House"),Location("Trip Hop Bass")],new Dictionary<string,string>())[0].Versions;
  Check(locations.Count==2 && locations[0].Label.Contains("Trance House") && locations[1].Label.Contains("Trip Hop Bass") && locations.All(v=>v.Label.Contains("FLAC") && v.Label.Contains("24 бит")),"equal-named album folders identify their differing parent branch and real format/resolution");
  Check(locations.All(v=>v.SourceDescription.Contains(v.Folder)) && locations.Select(v=>v.Key).Distinct().Count()==2,"short location hints retain full path tooltips and independent stable version keys");
  var blank=Location("Blank");blank.Format="";Check(!new AlbumVersion{Tracks=[locations[0].Tracks[0],blank]}.Format.Contains(" /"),"missing format labels never create a dangling FLAC slash");
  var choices=new Dictionary<string,string>{{cards[0].Key,cards[0].Versions[1].Key}};Check(AlbumVersions.Build(imported,choices)[0].Tracks.SequenceEqual(imported.Skip(2)),"saved edition is restored without mixing originals into it");
  Check(AlbumVersions.Build(imported.Take(2),choices)[0].Tracks.SequenceEqual(imported.Take(2)),"missing saved edition falls back only to available tracks");
  Library.Save(new Preferences{Mode="WASAPI Shared",Volume=.5,Gapless=false});CollectionOutput? output=null;
  var window=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(pcm,f)),s=>output=new(s))){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  try
  {
   window.Show();await window.ImportPathsAsync(files);window.SetAlbumView(true,false);window.OpenAlbumTracks();
   Check(window.albums.Count==1 && window.AlbumVersionSelector.Visibility==Visibility.Visible && window.AlbumTracks.Items.Count==2,"actual WPF album drilldown exposes the version selector");
   await window.StartTrackAsync(imported[0],false);int starts=output!.Starts,stops=output.Stops;var current=window.current;
   window.AlbumVersionSelector.SelectedIndex=1;
   Check(window.AlbumTracks.Items.OfType<Track>().All(t=>t.Path.Contains("Remaster")) && window.current==current && output.Starts==starts && output.Stops==stops,"choosing an edition changes only browsing, without stopping/restarting current sound");
   window.SearchBox.Text="bits:16";window.ApplySearch();Check(window.albums.Count==1 && window.selectedAlbum!.Tracks.All(t=>t.Bits==16),"search excludes editions outside the filter");window.SearchBox.Clear();
   Check(window.selectedAlbum!.Tracks.All(t=>t.Bits==24),"clearing search restores the user's chosen edition");
   window.RenderPreview(Path.Combine(directory,"album-versions.png"),1140,790);window.RenderPreview(Path.Combine(directory,"album-versions-small.png"),700,540);
   Check(window.AlbumTracks.ActualHeight>25 && window.AlbumVersionSelector.ActualWidth>100 && window.AlbumVersionSelector.ActualHeight>20,"version selector and scrollable tracks fit a compact window");
   var saved=Library.Load();Check(saved.AlbumVersionChoices.Count==1,"chosen version is persisted independently of the visible track session");
   var snapshot=window.CaptureAudioPath();string joined=string.Join("\n",snapshot.Steps.Select(s=>s.Detail));
   Check(snapshot.Steps.Any(s=>s.Name=="Декодированный сигнал" && s.Detail.Contains("96")) && joined.Contains("50") && joined.Contains("Shared") && joined.Contains("Bluetooth-кодек"),"audio path uses decoded source, actual gain/output and explicit hardware uncertainty");
   window.AudioPathButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(window.audioPathWindow is not null && output.Starts==starts && output.Stops==stops,"clicking existing status opens the path without changing playback");
   var pathWindow=window.audioPathWindow!;pathWindow.RenderPreview(Path.Combine(directory,"audio-path.png"));pathWindow.Close();
   window.audio.Pause();output.Source.Read(new byte[f.BlockAlign*2000],0,f.BlockAlign*2000);window.CaptureAudioPath();
   window.EnterMiniPlayer();window.miniPlayer!.AudioPathButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(window.audioPathWindow?.Owner==window.miniPlayer && !window.IsVisible,"widget path opens as a widget-owned dialog without opening the full player");window.audioPathWindow!.Close();window.ReturnFromMini();
   window.audio.Stop();snapshot=window.CaptureAudioPath();Check(snapshot.Steps.Any(s=>s.Detail.Contains("Ещё не выполнено")) && !snapshot.Steps.Any(s=>s.Name=="Декодированный сигнал"),"selected but unopened files are not presented as active decoded playback");
   window.DisposePlayer();window.Hide();var fresh=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(pcm,f)),s=>new CollectionOutput(s))){Opacity=0,ShowInTaskbar=false};fresh.timer.Stop();try{await fresh.InitializeLibraryAsync([]);Check(fresh.tracks.Count==0 && fresh.albums.Count==0 && fresh.preferences.AlbumVersionChoices.Count==1,"normal startup remains empty while edition preferences survive");}finally{fresh.DisposePlayer();}
  }
  finally{window.Close();}
  for(int i=0;i<files.Length;i++)Check(hashes[i].SequenceEqual(SHA256.HashData(File.ReadAllBytes(files[i]))),"source file unchanged · "+i);
  var direct=new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(pcm,f)),s=>new CollectionOutput(s));using(direct)
  {
   var p=new Preferences{Mode="ASIO",Volume=1,EqualizerEnabled=true,EqualizerMode="parametric",ParametricBands=[new(){Frequency=1000,Gain=6,Q=1}]};await direct.OpenAsync(imported[2],p,CancellationToken.None);direct.Pause();var snapshot=AudioPathDetails.Capture(direct,imported[2],p,"Fixture",false,false,"");
   Check(snapshot.Steps.Any(s=>s.Detail.Contains("Активного формата выхода нет")) && !snapshot.Steps.Any(s=>s.Name=="Частота"),"released direct output does not show stale format or a preservation claim");
   Check(snapshot.State.Contains("выход неактивен") && snapshot.Steps.Any(s=>s.Name=="Эквалайзер" && s.Detail.Contains("будет рассчитан при запуске")),"released DSP is shown as planned settings with no invented zero headroom");
  }
  File.WriteAllText(Path.Combine(directory,"album-path.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real tagged files, conservative edition grouping/filter persistence, WPF handlers on main and widget, actual AudioPlayer state snapshots with an in-memory renderer. No physical listening or identification of Bluetooth codec."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
