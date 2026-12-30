using System.IO;
using System.Text.Json;
using System.Windows;

namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyLocalizationAsync(string directory)
 {
  var checks=new List<string>();void Check(bool condition,string label){if(!condition)throw new Exception(label);checks.Add(label);}
  Check(new Preferences().Language=="ru" && Localizer.Normalize("unexpected")=="ru","existing and unknown language preferences use Russian");Check(Library.FreshPreferences().Language=="en","fresh installation uses English");
  var settings=new Preferences{Language="en",Mode="WASAPI Shared",Device="fixture",Volume=.27,EqualizerEnabled=true};
  settings.EqualizerPresets["Библиотека"]=new EqualizerPreset();Library.Save(settings);
  var saved=Library.Load();Check(saved.Language=="en" && saved.Device=="fixture" && saved.Volume==.27 && saved.EqualizerPresets.ContainsKey("Библиотека"),"language persists alongside audio settings and a Cyrillic user preset");
  Check(SettingsBackup.Clone(saved).Language=="en","settings backup retains the language");
  string sample=Path.Combine(directory,"language-test.wav");var format=new NAudio.Wave.WaveFormat(48000,16,2);
  using(var file=new NAudio.Wave.WaveFileWriter(sample,format))file.Write(new byte[format.AverageBytesPerSecond*5],0,format.AverageBytesPerSecond*5);
  CollectionOutput? output=null;var player=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new NAudio.Wave.WaveFileReader(sample))),source=>output=new CollectionOutput(source));
  var window=new MainWindow(player,_=>[]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  try
  {
   window.Show();await window.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   Check((string)window.AllButton.Content=="Tracks" && (string)window.AlbumsButton.Content=="Albums" && (string)window.LibraryButton.Content=="Library","English translates main navigation from XAML");
   Check(window.ViewTitle.Text=="Collection" && Localizer.T("Включить эквалайзер")=="Enable equalizer","English translates dynamic section headings and equalizer controls");
   Check(PresetInventory.DisplayName(saved,"Мягкий бас")=="Soft bass" && PresetInventory.DisplayName(saved,"Библиотека")=="Библиотека","built-in preset names are translated while custom names remain unchanged");
   var track=Library.ReadTrack(sample);track.Title="Библиотека";track.Artist="Избранное";track.Album="История";track.Genre="Треки";window.UpdateInspector(track);
   Check(window.InspectorTitle.Text==track.Title && window.InspectorArtist.Text==track.Artist && window.InspectorAlbum.Text==track.Album && window.InspectorGenre.Text.EndsWith(track.Genre),"track names and tags are never translated");
   var album=new AlbumCard{Tracks=[track]};Check(album.Details.StartsWith("1 track · ") && album.Title==track.Album && album.Artist==track.Artist,"album details use English counts while preserving album and artist names");
   var path=window.CaptureAudioPath();Check(path.Title==track.Title && path.Steps[0].Name=="File → output" && path.Steps[1].Name=="File" && path.Steps[2].Name=="Decoding","English signal path preserves track metadata and translates diagnostic stages");
   var store=new SessionStore(directory,"last-queue.json");store.Save(new(1,[track],[track.Identity],track.Identity,0,"all",false,false,false,"",null,false,0));await store.FlushAsync();
   Check(await window.RestoreQueueAsync() && window.StatusText.Text=="Queue restored · 1 track · press Play" && !player.IsPlaying && window.queue[0].Title==track.Title,"restored queue status is English, preserves track metadata and does not start playback");
   window.queue.Clear();window.RefreshQueue();
   window.tracks.Add(track);window.UpdateCounts();await window.StartTrackAsync(track,true);await window.NextTrackReady;
   Check(player.IsPlaying && output is not null && output.Starts==1 && window.CaptureAudioPath().Steps.Any(s=>s.Name=="Audio output"),"English signal path works while synthetic playback remains active");
   string status=AudioTract.Describe(new NAudio.Wave.WaveFormat(48000,16,2),new NAudio.Wave.WaveFormat(48000,16,2),"ASIO",true,"Громкость 27 % · EQ включён");Check(status.Contains("File 16/48") && status.Contains("Original sample rate preserved") && status.Contains("Volume 27 % · EQ on"),"English signal summary translates generated audio labels");
   var dialog=new OutputSettings(saved);Check(dialog.Title=="Playback — D’AIR Pro" && dialog.InterfaceLanguage=="en","playback settings expose and reflect the saved language");dialog.Close();
   var eq=new EqualizerWindow(saved,()=>{},()=> (0,0));Check(eq.Title=="Equalizer — D’AIR Pro","equalizer dialog is translated");eq.Close();
   string chosen="";var catalog=new PresetCatalogWindow(saved,(name,_)=>chosen=name,()=>{});catalog.SearchForPreviewTest("Soft bass");catalog.SelectForPreviewTest("Мягкий бас");catalog.ApplySelected();Check(chosen=="Мягкий бас","English preset search and selection preserve the original stored preset identity");catalog.Close();
   window.Shuffle_Click(window,new());Check(window.StatusText.Text=="Shuffle on","shuffle feedback is English");window.Repeat_Click(window,new());Check(window.RepeatButton.ToolTip.ToString()=="Repeat queue","repeat feedback is English");
  }
  finally{window.Close();}
  settings.Language="ru";Library.Save(settings);var russian=new MainWindow(new AudioPlayer(),_=>[]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};russian.timer.Stop();
  try{russian.Show();await russian.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);Check((string)russian.AllButton.Content=="Треки" && russian.ViewTitle.Text=="Коллекция","restarting with Russian restores Russian navigation");}
  finally{russian.Close();Localizer.Configure("ru");}
  File.WriteAllText(Path.Combine(directory,"localization.json"),JsonSerializer.Serialize(new{passed=true,checks,soundPlayed=false},new JsonSerializerOptions{WriteIndented=true}));
 }
}
