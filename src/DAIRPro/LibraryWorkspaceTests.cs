using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyLibraryWorkspaceAsync(string directory,bool diagnosticsOnly=false)
 {
  var checks=new List<string>();void Check(bool value,string text){if(!value)throw new Exception(text);checks.Add(text);}
  var bitmap=BitmapSource.Create(16,16,96,96,PixelFormats.Bgr24,null,Enumerable.Repeat((byte)110,16*16*3).ToArray(),16*3);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var bytes=new MemoryStream();png.Save(bytes);var picture=bytes.ToArray();
  string Make(string folder,string name,bool tags,bool art,string album="Album")
  {
   Directory.CreateDirectory(folder);string path=Path.Combine(folder,name+".wav");var format=new WaveFormat(48000,16,2);using(var writer=new WaveFileWriter(path,format))writer.Write(new byte[format.AverageBytesPerSecond*2],0,format.AverageBytesPerSecond*2);
   using(var file=TagLib.File.Create(path)){if(tags){file.Tag.Title=name;file.Tag.Performers=["Artist"];file.Tag.Album=album;file.Tag.Genres=["Ambient"];}if(art)file.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(picture)){Type=TagLib.PictureType.FrontCover,MimeType="image/png"}];file.Save();}return path;
  }
  string root=Path.Combine(directory,"Music"),good=Make(Path.Combine(root,"Good"),"First",true,true),bare=Make(Path.Combine(root,"Bare"),"Fallback filename",false,false),external=Make(Path.Combine(root,"External"),"Second",true,false);
  File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(external)!,"cover.png"),picture);
  string cue=Path.Combine(Path.GetDirectoryName(good)!,"Album.cue");File.WriteAllText(cue,"PERFORMER \"Artist\"\nTITLE \"Album\"\nREM GENRE \"Ambient\"\nFILE \"First.wav\" WAVE\n TRACK 01 AUDIO\n TITLE \"Cue song\"\n INDEX 01 00:00:00\n");
  var first=Library.ReadTrack(good);var second=Library.ReadTrack(external);var noTags=Library.ReadTrack(bare);var cueTrack=CueSheet.Read(cue).Single();
  var missing=new Track{Path=Path.Combine(root,"Missing.wav"),Title="Missing",Artist="Artist"};
  var missingCue=cueTrack.MetadataCopy();missingCue.CuePath=Path.Combine(root,"Missing.cue");
  string broken=Path.Combine(root,"Broken.wav");File.WriteAllText(broken,"invalid audio");var unreadable=new Track{Path=broken,Title="Broken",Artist="Artist"};
  var coverless=Library.ReadTrack(Make(Path.Combine(root,"No artwork"),"Bare album",true,false,"Uncovered Album"));
  var input=new[]{first,noTags,second,cueTrack,missing,missingCue,unreadable,coverless};var hashes=input.Select(t=>t.Path).Where(File.Exists).Distinct().ToDictionary(p=>p,p=>SHA256.HashData(File.ReadAllBytes(p)));
  var report=await LibraryHealth.ScanAsync(input,null,CancellationToken.None);
  Check(report.Checked==8 && report.Rows.Count==5,"library scan checks every unique identity including distinct CUE segments without reporting healthy embedded/external covers");
  Check(report.AlbumsWithoutCover.Count==1 && report.AlbumsWithoutCover[0].Title.Contains("Uncovered Album"),"only an album whose tagged tracks all lack artwork is grouped; unnamed tracks and covered albums do not become false album warnings");
  var empty=report.Rows.Single(r=>r.Track==noTags);Check(empty.Issues.HasFlag(LibraryIssue.Tags) && empty.Issues.HasFlag(LibraryIssue.Cover) && empty.Summary.Contains("Название") && empty.Summary.Contains("Исполнитель") && noTags.Title=="Fallback filename","raw empty tags are detected even when a filename is used as display title");
  Check(report.Rows.Count(r=>r.Issues.HasFlag(LibraryIssue.Missing))==2 && report.Rows.Any(r=>r.Track==missingCue && r.Summary.Contains("Missing.cue")),"missing audio and missing CUE paths are classified separately from tag/cover problems");
  Check(report.Rows.Single(r=>r.Track==unreadable).Issues==LibraryIssue.Read,"corrupt metadata is reported as a read error rather than missing tags");
  using(var cancel=new CancellationTokenSource()){cancel.Cancel();bool stopped=false;try{await LibraryHealth.ScanAsync(input,null,cancel.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped,"library scan honors cancellation before opening files");}
  void CheckHealthMatte(LibraryHealthWindow dialog,string name){
   Check(dialog.StudioTintBrush!=null&&dialog.Content is Grid {Background:SolidColorBrush surface}&&(surface.Color.A==255||surface.Color.A==1&&dialog.CompositionHost?.Visible==true),name+" uses common matte compositor or solid fallback, never an uncovered interior");
   string filename=Path.Combine(directory,name+".png");dialog.RenderPreview(filename);var decoder=new PngBitmapDecoder(new Uri(filename),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);var image=new FormatConvertedBitmap(decoder.Frames[0],PixelFormats.Bgra32,null,0);byte[] pixel=new byte[4];image.CopyPixels(new Int32Rect(image.PixelWidth-12,image.PixelHeight/2,1,1),pixel,4,0);Check(pixel[3]==255,name+" preview has an opaque interior and readable control surface");
  }
  var health=new LibraryHealthWindow(_=>Task.FromResult(input),_=>{},_=>{},_=>{},false){Opacity=0,ShowInTaskbar=false,ShowActivated=false};
  try{health.Show();await health.ScanAsync();CheckHealthMatte(health,"library-health-matte");Check(health.Rows.Items.Count==5,"actual health dialog displays the scan report");health.Filter.SelectedIndex=1;Check(health.Rows.Items.Count==2,"missing-file filter includes both missing music and CUE");health.Filter.SelectedIndex=3;Check(health.Rows.Items.Count==1,"tag filter contains only raw missing-tag results");health.Filter.SelectedIndex=5;Check(health.Rows.Items.Count==1 && ((LibraryHealthRow)health.Rows.Items[0]).Title.Contains("Uncovered Album"),"actual library health dialog exposes an albums-without-artwork filter");health.Filter.SelectedIndex=0;health.RenderPreview(Path.Combine(directory,"library-health.png"));}
  finally{health.Close();}
  string text=Path.Combine(directory,"library-report.txt");LibraryHealth.WriteReport(text,report);Check(File.ReadAllText(text).Contains(bare) && File.ReadAllText(text).Contains(missingCue.CuePath!),"saved report retains full paths and all issue types");
  Check(hashes.All(pair=>SHA256.HashData(File.ReadAllBytes(pair.Key)).SequenceEqual(pair.Value)),"library verification never rewrites the source music files");
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="test",Gapless=false,RestoreLastSession=false,RestoreQueue=true,AlbumScale=.8});
  int decodes=0;CollectionOutput? output=null;AudioPlayer Player()=>new((path,_)=>{decodes++;return Task.FromResult(new DecodedTrack(new WaveFileReader(path)));},source=>output=new(source));
  var player=Player();var window=new MainWindow(player,_=>[new("test","Test")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();window.mainContrast?.UpdateNow();}
  try
  {
   window.Show();await window.InitializeLibraryAsync([],false);window.tracks.AddRange([first,second,noTags]);window.UpdateCounts();window.SetAlbumView(true,false);await Idle();
   var ownerHealth=new LibraryHealthWindow(_=>Task.FromResult(input),_=>{},_=>{},_=>{},false){Owner=window,Opacity=0,ShowInTaskbar=false,ShowActivated=false};
   try{ownerHealth.Show();await ownerHealth.ScanAsync();Check(ownerHealth.AppearanceOwner==window&&window.IsEnabled,"real owner follows matte theme and remains enabled during modeless health scan");CheckHealthMatte(ownerHealth,"library-health-owner-matte");Check(ownerHealth.Result?.Checked==8&&ownerHealth.Rows.Items.Count==5,"owned library health scan retains synthetic report");}finally{ownerHealth.Close();}
   if(diagnosticsOnly)
   {
    window.All_Click(window,new()); await window.StartTrackAsync(first,true);await window.NextTrackReady;var activeRenderer=output!;int activeStarts=activeRenderer.Starts;double activePosition=player.Position;
    var different=AudioPathDetails.Compare(new Track{SampleRate=44100,Bits=24,Channels=6},new WaveFormat(48000,32,2),true);
    Check(different.Replace(',','.').Contains("44.1 kHz → 48 kHz") && different.Contains("24 bit → 32 bit") && different.Contains("6 ch. → 2 ch."),"comparison shows actual differences in rate, depth and channels");
    Check(AudioPathDetails.Compare(new Track(),null,true).Contains("No active output"),"inactive output remains unknown, without presenting the configured device as measured");
    window.AudioPathButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();
    var snapshot=window.CaptureAudioPath();
    Check(window.audioPathWindow?.IsVisible==true && snapshot.Steps[0].Name=="Файл → выход" && snapshot.Steps[0].Detail.Contains("без изменений") && ReferenceEquals(activeRenderer,player.OutputIdentity),"clicking the footer opens a live comparison without replacing the audio renderer");
    window.audioPathWindow!.Close();
    var during=await LibraryHealth.ScanAsync(input,null,CancellationToken.None);
    Check(during.Rows.Count==5 && player.IsPlaying && ReferenceEquals(activeRenderer,player.OutputIdentity) && activeRenderer.Starts==activeStarts && activeRenderer.Stops==0 && player.Position==activePosition,"library inspection preserves active playback and exact position");
    File.WriteAllText(Path.Combine(directory,"library-diagnostics.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false},new JsonSerializerOptions{WriteIndented=true}));
    return;
   }
   Check(window.preferences.AlbumFullscreenScale==.8,"legacy cover scale is migrated to the fullscreen setting without changing the window setting");
   window.SetAlbumScale(.65);window.fullscreen=true;window.SetAlbumScale(1.3);window.LayoutAlbums(950);double large=window.AlbumTileSize;window.fullscreen=false;window.LayoutAlbums(950);double small=window.AlbumTileSize;
   Check(window.preferences.AlbumScale==.65 && window.preferences.AlbumFullscreenScale==1.3 && large>small,"windowed and fullscreen cover controls are independent and change the realized tile geometry");
   window.SavePreferences();var persisted=Library.Load();Check(persisted.AlbumScale==.65 && persisted.AlbumFullscreenScale==1.3,"both cover scales persist across preferences reload");
   var appearance=new AppearanceWindow(window.preferences,()=>{},()=>window.LayoutAlbums(window.albumWidth)){Opacity=0,ShowInTaskbar=false,ShowActivated=false};
   try{appearance.Show();appearance.UpdateLayout();var sliders=Descendants<Slider>(appearance).ToArray();Check(sliders.Length==4,"appearance dialog exposes two independent cover sliders beside brightness and glass");sliders[2].Value=.9;sliders[3].Value=1.5;Check(window.preferences.AlbumScale==.9 && window.preferences.AlbumFullscreenScale==1.5,"both real slider controls edit the correct persisted setting");appearance.RenderPreview(Path.Combine(directory,"cover-scale.png"));}
   finally{appearance.Close();}
   window.All_Click(window,new());await window.StartTrackAsync(first,true);await window.NextTrackReady;var renderer=output!;renderer.Source.Read(new byte[4096],0,4096);double position=player.Position;int starts=renderer.Starts,decoded=decodes;
   window.queue=[first,second,noTags];window.RefreshQueue();window.MoveQueueTrack(noTags,1);
   Check(window.queue.SequenceEqual(new[]{first,noTags,second}),"queue move reorders the actual next-track sequence");
   window.QueuePopup.IsOpen=true;await Idle();var row=(ListBoxItem)window.QueueList.ItemContainerGenerator.ContainerFromItem(second);var data=new DataObject(window.queueDragFormat,first);
   Check(window.DropQueueTrack(data,second,false) && window.queue.SequenceEqual(new[]{noTags,first,second}),"queue Drop routing accepts the internal drag format and updates playback order");
   Check(!window.DropQueueTrack(new DataObject(DataFormats.FileDrop,new[]{good}),second,false),"queue reordering rejects unrelated file-drop payloads");
   var popup=(FrameworkElement)window.QueuePopup.Child;popup.UpdateLayout();var queueImage=new RenderTargetBitmap((int)Math.Ceiling(popup.ActualWidth),(int)Math.Ceiling(popup.ActualHeight),96,96,PixelFormats.Pbgra32);queueImage.Render(popup);var queuePng=new PngBitmapEncoder();queuePng.Frames.Add(BitmapFrame.Create(queueImage));using(var image=File.Create(Path.Combine(directory,"queue-tools.png")))queuePng.Save(image);
   window.RenderPreview(Path.Combine(directory,"queue-main.png"));window.QueuePopup.IsOpen=false;
   string playlist=Path.Combine(directory,"queue.m3u8");window.ExportQueue(playlist);Check(PlaylistFile.Read(playlist).Tracks.Select(t=>t.Path).SequenceEqual(window.queue.Select(t=>t.Path)),"queue export uses queue order rather than the visible library order");
   await window.NextTrackReady;Check(player.IsPlaying && ReferenceEquals(renderer,player.OutputIdentity) && renderer.Starts==starts && renderer.Stops==0 && player.Position==position,"queue edits preserve the active renderer and exact playback position");decoded=decodes;
   var scan=await LibraryHealth.ScanAsync(input,null,CancellationToken.None);Check(scan.Rows.Count==5 && player.IsPlaying && ReferenceEquals(renderer,player.OutputIdentity) && renderer.Starts==starts && renderer.Stops==0 && player.Position==position && decodes==decoded,"library inspection preserves the renderer, exact position and decoder count");
   window.PersistQueue(true);await window.queueStore.FlushAsync();var saved=window.queueStore.Load();Check(saved is not null && saved.Queue.SequenceEqual(window.queue.Select(t=>t.Identity)) && saved.Current==first.Identity,"queue snapshot persists order and current cursor independently from full-session restore");
  }
  finally{window.fullscreen=false;window.Close();}
  int before=decodes;var restoredPlayer=Player();var restored=new MainWindow(restoredPlayer,_=>[new("test","Test")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};restored.timer.Stop();
  try
  {
   restored.Show();await restored.InitializeLibraryAsync([]);Check(restored.tracks.Count==0 && restored.queue.Select(t=>t.Path).SequenceEqual(new[]{bare,good,external}) && restored.queueResumeTrack?.Path==good,"queue-only restart restores order and cursor while keeping the visible collection independent");
   Check(decodes==before && !restoredPlayer.HasOutput && !restoredPlayer.IsPlaying,"queue restore never opens audio or starts playback automatically");
   restored.Play_Click(restored.PlayButton,new());for(int i=0;i<100 && !restoredPlayer.IsPlaying;i++)await Task.Delay(20);await restored.NextTrackReady;
   Check(restoredPlayer.IsPlaying && restored.current?.Path==good && restored.queue.Select(t=>t.Path).SequenceEqual(new[]{bare,good,external}),"explicit Play starts the saved queue cursor without resetting the restored order");
   restored.preferences.RestoreQueue=false;
  }
  finally{restored.Close();}
  var disabled=new MainWindow(Player(),_=>[new("test","Test")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};disabled.timer.Stop();
  try{disabled.Show();await disabled.InitializeLibraryAsync([]);Check(disabled.queue.Count==0,"disabling queue restore is respected on the next startup");}
  finally{disabled.Close();}
  var fullPreferences=Library.Load();fullPreferences.RestoreLastSession=true;Library.Save(fullPreferences);var fullStore=new SessionStore(directory);
  fullStore.Save(new(1,[first.MetadataCopy(),second.MetadataCopy()],[second.Identity,first.Identity],first.Identity,.5,"all",false,false,false,"",null,false,0));await fullStore.FlushAsync();
  var full=new MainWindow(Player(),_=>[new("test","Test")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};full.timer.Stop();
  try{full.Show();await full.InitializeLibraryAsync([]);Check(full.queue.Count==0 && full.current?.Path==good && full.sessionResumePosition==.5,"disabled queue restore also overrides a full-session snapshot while retaining its track and saved position");}
  finally{full.Close();}
  File.WriteAllText(Path.Combine(directory,"last-queue.json"),"{broken");Check(new SessionStore(directory,"last-queue.json").Load() is null,"corrupt queue snapshots are rejected safely");
  File.WriteAllText(Path.Combine(directory,"library-workspace.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Isolated real tagged WAV/CUE/embedded and external artwork, missing/corrupt files, raw tag detection, health dialog filters/report/read-only scan, actual sliders, queue drop/reorder/M3U8 export, queue-only restart/disabled restore/corrupt snapshot, explicit playback via in-memory output. No user-library or extended load test."},new JsonSerializerOptions{WriteIndented=true}));
 }
 static IEnumerable<T> Descendants<T>(DependencyObject root) where T:DependencyObject
 {
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var child=VisualTreeHelper.GetChild(root,i);if(child is T match)yield return match;foreach(var nested in Descendants<T>(child))yield return nested;}
 }
}
