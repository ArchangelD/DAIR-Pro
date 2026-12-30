using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyArtworkTransitionsAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  var format=new WaveFormat(48000,16,2);var tracks=new List<Track>();
  for(int i=0;i<5;i++)
  {
   string path=Path.Combine(directory,$"Artwork-{i}.wav");using(var writer=new WaveFileWriter(path,format))writer.Write(new byte[format.AverageBytesPerSecond*3],0,format.AverageBytesPerSecond*3);
   using(var file=TagLib.File.Create(path)){file.Tag.Title="Artwork "+i;file.Tag.Performers=["Transition fixture"];file.Tag.Album="Album "+i;if(i<3)file.Tag.Pictures=[new TagLib.Picture(EmbeddedArtworkTests.Picture((byte)(30+i*90))){Type=TagLib.PictureType.FrontCover}];file.Save();}tracks.Add(Library.ReadTrack(path));
  }
  var first=InspectorArtworkCache.Read(tracks[0],480,CancellationToken.None);var repeat=InspectorArtworkCache.Read(tracks[0],480,CancellationToken.None);
  Check(first is not null&&first.IsFrozen&&ReferenceEquals(first,repeat),"revisiting unchanged artwork reuses frozen decoded image");
  Check(!ReferenceEquals(first,InspectorArtworkCache.Read(tracks[0],1024,CancellationToken.None)),"different decode size has independent cache entry");
  tracks[0].InvalidateArtwork();Check(!ReferenceEquals(first,InspectorArtworkCache.Read(tracks[0],480,CancellationToken.None)),"explicit artwork invalidation evicts inspector cache");
  string fallbackDir=Path.Combine(directory,"fallback");Directory.CreateDirectory(fallbackDir);string fallback=Path.Combine(fallbackDir,"fixture.wav");File.Copy(tracks[3].Path,fallback);var fallbackTrack=Library.ReadTrack(fallback);
  Check(InspectorArtworkCache.Read(fallbackTrack,480,CancellationToken.None) is null,"missing artwork is not cached as an image");
  string corrupt=Path.Combine(fallbackDir,"cover.jpg"),sidecar=Path.Combine(fallbackDir,"folder.png");File.WriteAllBytes(corrupt,[1,2,3]);File.WriteAllBytes(sidecar,EmbeddedArtworkTests.Picture(45));
  var fallbackCover=InspectorArtworkCache.Read(fallbackTrack,480,CancellationToken.None);Check(fallbackCover is not null,"a newly added valid sidecar is found despite corrupt higher-priority art");
  File.WriteAllBytes(sidecar,EmbeddedArtworkTests.Picture(160));File.SetLastWriteTimeUtc(sidecar,DateTime.UtcNow.AddSeconds(3));Check(!ReferenceEquals(fallbackCover,InspectorArtworkCache.Read(fallbackTrack,480,CancellationToken.None)),"sidecar stamp prevents reuse of stale decoded art");
  File.Delete(sidecar);Check(InspectorArtworkCache.Read(fallbackTrack,480,CancellationToken.None) is null,"removing only valid cover never resurrects cached artwork");
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Theme="album",Gapless=false});
  CollectionOutput? output=null;var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),source=>output=new(source));
  var window=new MainWindow(player,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();
  AudioPathWindow? dialog=null;using var release=new ManualResetEventSlim(true);int entered=0;bool blockOnlyOld=false;
  bool watch=false;int neutralFrames=0,neutralNotifications=0,frames=0;var colors=new List<BitmapSource?>();
  void Changed(){if(watch){colors.Add(window.DialogBackdrop);if(window.DialogBackdrop is null)neutralNotifications++;}}
  void Render(object? sender,EventArgs e){if(watch){frames++;if(window.CoverImage.Source is null || window.AlbumBackground.Source is null || dialog?.SharedAlbumVisual is null)neutralFrames++;}}
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  async Task Ready(){await window.InspectorReady;await window.BackdropReady;await Idle();}
  async Task Entered(int expected){var timer=Stopwatch.StartNew();while(Volatile.Read(ref entered)<expected && timer.ElapsedMilliseconds<2000)await Task.Delay(10);Check(Volatile.Read(ref entered)>=expected,"cover read reached its asynchronous worker · "+expected);}
  try
  {
   window.Show();window.tracks.AddRange(tracks);window.UpdateCounts();window.UpdateInspector(tracks[0]);await Ready();
   dialog=new AudioPathWindow(window.CaptureAudioPath){Owner=window,Opacity=0,ShowInTaskbar=false,ShowActivated=false};dialog.Show();await Idle();
   var oldCover=window.CoverImage.Source;var oldBackdrop=window.DialogBackdrop;Check(oldCover is not null && oldBackdrop is not null,"initial artwork and shared backdrop are ready");
   window.DialogAppearanceChanged+=Changed;CompositionTarget.Rendering+=Render;
   window.InspectorCoverReader=(track,size)=>{Interlocked.Increment(ref entered);if(!blockOnlyOld||track==tracks[0])release.Wait(10000);if(track==tracks[4])throw new IOException("fixture artwork read failure");return Library.Cover(track,size);};
   release.Reset();watch=true;window.UpdateInspector(tracks[1]);await Entered(1);await Task.Delay(180);
   Check(ReferenceEquals(window.CoverImage.Source,oldCover) && ReferenceEquals(window.DialogBackdrop,oldBackdrop) && ReferenceEquals(dialog.SharedAlbumVisual,oldBackdrop),"a delayed new cover retains the previous image and shared dialog backdrop without a neutral frame");
   release.Set();await Ready();watch=false;
   Check(window.InspectorTitle.Text==tracks[1].Title && !ReferenceEquals(window.CoverImage.Source,oldCover) && !ReferenceEquals(window.DialogBackdrop,oldBackdrop),"new artwork replaces the retained image when ready");
   Check(frames>0 && neutralFrames==0 && neutralNotifications==0 && colors.All(c=>c is not null),"composition frames and appearance notifications contain no grey/empty intermediate state");
   var displayed=window.DialogBackdrop;oldCover=window.CoverImage.Source;blockOnlyOld=true;release.Reset();await window.StartTrackAsync(tracks[0],false);await Entered(2);var obsolete=window.InspectorReady;
   await window.StartTrackAsync(tracks[2],false);var latest=window.InspectorReady;await latest.WaitAsync(TimeSpan.FromSeconds(4));await window.BackdropReady;await Idle();Check(!obsolete.IsCompleted,"latest playback cover bypasses a blocked obsolete read");var latestImage=window.CoverImage.Source;release.Set();await obsolete;await Idle();Check(ReferenceEquals(window.CoverImage.Source,latestImage),"late obsolete completion cannot overwrite latest cover");blockOnlyOld=false;
   Check(ReferenceEquals(window.inspectorTrack,tracks[2]) && window.InspectorTitle.Text==tracks[2].Title && !ReferenceEquals(window.CoverImage.Source,oldCover) && !ReferenceEquals(window.DialogBackdrop,displayed),"rapid selection cancels the older cover and only the latest selection is displayed");
   oldCover=window.CoverImage.Source;oldBackdrop=window.DialogBackdrop;int before=entered;release.Reset();watch=true;window.UpdateInspector(tracks[2],true);await Entered(before+1);await Task.Delay(100);
   Check(ReferenceEquals(window.CoverImage.Source,oldCover) && ReferenceEquals(window.DialogBackdrop,oldBackdrop),"refreshing the same artwork on resize also retains the current visuals while reading");release.Set();await Ready();watch=false;
   Check(neutralFrames==0 && neutralNotifications==0,"same-track refresh emits no neutral background state");
   oldBackdrop=window.DialogBackdrop;before=entered;release.Reset();window.UpdateInspector(tracks[3]);await Entered(before+1);
   Check(ReferenceEquals(window.DialogBackdrop,oldBackdrop),"a possibly artwork-less track is not cleared before its read completes");release.Set();await Ready();
   Check(window.CoverImage.Source is null && window.DialogBackdrop is null && dialog.SharedAlbumVisual is null,"a confirmed missing cover clears the previous artwork instead of retaining a wrong cover indefinitely");
   window.UpdateInspector(tracks[0]);await Ready();window.UpdateInspector(tracks[4]);await Ready();
   Check(window.CoverImage.Source is null && window.DialogBackdrop is null,"an actual current cover-read failure ends in an honest neutral state");
   await window.StartTrackAsync(tracks[0],true);await window.NextTrackReady;await Ready();var renderer=output!;renderer.Source.Read(new byte[4096],0,4096);double position=player.Position;int starts=renderer.Starts;var queue=window.queue.ToArray();
   before=entered;release.Reset();window.UpdateInspector(tracks[0],true);await Entered(before+1);await Task.Delay(120);release.Set();await Ready();
   Check(player.IsPlaying && ReferenceEquals(renderer,player.OutputIdentity) && renderer.Starts==starts && renderer.Stops==0 && player.Position==position && window.queue.SequenceEqual(queue),"retaining and refreshing artwork preserves active audio output, exact position and queue");
   window.RenderPreview(Path.Combine(directory,"artwork-transition.png"),1140,790);dialog.RenderPreview(Path.Combine(directory,"artwork-dialog.png"));
   File.WriteAllText(Path.Combine(directory,"artwork-transition.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,frames,neutralFrames,neutralNotifications,soundPlayed=false,scope="Real embedded images and WPF composition frames, delayed/cancelled/latest artwork reads, shared audio-path background, same-cover refresh, confirmed no-art/error fallback and in-memory playback continuity."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{watch=false;release.Set();CompositionTarget.Rendering-=Render;window.DialogAppearanceChanged-=Changed;dialog?.Close();window.Close();}
 }
}
