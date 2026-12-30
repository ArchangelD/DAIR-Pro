using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyMissingArtworkFilterAsync(string dir)
 {
  var checks=new List<string>();void Check(bool ok,string s){if(!ok)throw new Exception(s);checks.Add(s);}
  Directory.CreateDirectory(dir);
  string Make(string name){string folder=Path.Combine(dir,name);Directory.CreateDirectory(folder);return EmbeddedArtworkTests.Wave(folder,44100,16);}
  string absent=Make("missing"),embedded=Make("embedded"),sidecar=Make("sidecar"),local=Make("local"),newFile=Make("new");
  var picture=EmbeddedArtworkTests.Picture(119);
  using(var file=TagLib.File.Create(embedded)){file.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(picture)){Type=TagLib.PictureType.FrontCover,MimeType="image/png"}];file.Save();}
  File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(sidecar)!,"cover.png"),picture);
  Track Row(string p,string title){var t=Library.ReadTrack(p);t.Title=title;return t;}
  var a=Row(absent,"Missing Alpha");var b=Row(embedded,"Embedded");var c=Row(sidecar,"Sidecar");var d=Row(local,"Local library image");var e=Row(newFile,"New missing");
  var cue=new Track{Path=absent,CuePath=Path.Combine(dir,"test.cue"),TrackNumber=1,Title="Missing Cue"};
  var unavailable=new Track{Path=Path.Combine(dir,"offline.wav"),Title="Offline",IsUnavailable=true};
  string link=LocalCover.Link(d);Directory.CreateDirectory(Path.GetDirectoryName(link)!);
  string hash=new string('A',64);File.WriteAllText(link,hash);File.WriteAllBytes(Path.Combine(App.DataDirectory,"LibraryArt",hash+".art"),picture);
  Library.Save(new Preferences{Theme="glass",Mode="WASAPI Shared",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var player=new AudioPlayer((_,_)=>throw new InvalidOperationException("No audio"),_=>throw new InvalidOperationException("No output"));
  var w=new MainWindow(player,_=>[new("fixture","Fixture")]){Width=1100,Height=760,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
  async Task Idle()=>await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Wait(){for(int i=0;i<200&&(w.missingArtworkScan!=null||w.missingArtworkRefresh.IsEnabled);i++){await Task.Delay(25);await Idle();}Check(w.missingArtworkScan==null&&!w.missingArtworkRefresh.IsEnabled,"Background scan completed");}
  Track[] Visible()=>w.view!.Cast<Track>().ToArray();
  try{
   w.Show();await Idle();w.tracks.AddRange([a,b,c,d,cue,unavailable]);w.queue=[b,c];w.UpdateCounts();await Idle();
   Check(Visible().Length==6,"Filter starts disabled");
   w.missingArtworkFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Wait();
   Check(w.missingArtworkOnly&&Visible().Length==2&&Visible().Contains(a)&&Visible().Contains(cue),"Missing only: no embedded, folder, local cover, or unavailable tracks");
   Check(w.queue.SequenceEqual(new[]{b,c})&&!player.HasTrack,"Queue and playback untouched");
   w.GalleryQuick.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(w.TrackCards.Visibility==Visibility.Visible&&w.TrackCards.Items.Cast<Track>().SequenceEqual(Visible()),"Cover grid uses active missing-artwork filter");w.GalleryQuick.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(w.TrackGrid.Visibility==Visibility.Visible&&w.queue.SequenceEqual(new[]{b,c}),"Return to list preserves filter and queue");
   w.SearchBox.Text="Alpha";w.ApplySearch();Check(Visible().SequenceEqual(new[]{a}),"Text search composes with missing artwork filter");w.SearchBox.Clear();w.ApplySearch();
   w.tracks.AddRange([e]);await Wait();Check(Visible().Contains(e)&&Visible().Length==3,"Newly added track appears after background refresh");
   using(var file=TagLib.File.Create(absent)){file.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(picture)){Type=TagLib.PictureType.FrontCover,MimeType="image/png"}];file.Save();}
   a.InvalidateArtwork();cue.InvalidateArtwork();await Wait();Check(Visible().SequenceEqual(new[]{e}),"Newly embedded artwork removes tracks from active filter");
   w.RenderPreview(Path.Combine(dir,"missing-artwork-filter.png"),1100,760);
   Check(w.missingArtworkFilter.IsVisible&&w.missingArtworkFilter.ActualWidth>20,"Filter button visible at normal width");
   w.missingArtworkFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(!w.missingArtworkOnly&&Visible().Length==7,"One click clears filter without removing tracks");
   w.missingArtworkFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.missingArtworkFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(!w.missingArtworkOnly&&Visible().Length==7,"Rapid cancellation leaves unfiltered list");
   Check(w.missingArtworkObserved.Count==0,"Disabled filter releases track subscriptions");
  }finally{w.Close();player.Dispose();}
  File.WriteAllLines(Path.Combine(dir,"missing-artwork-filter-result.txt"),checks);
 }
}
