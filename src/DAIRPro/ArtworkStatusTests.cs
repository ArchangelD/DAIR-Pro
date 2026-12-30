using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 sealed class ArtworkStatusFixture(byte[] picture):HttpMessageHandler
 {
  internal bool Success;
  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
  {
   string host=req.RequestUri!.Host;
   if(host=="musicbrainz.org"&&!Success)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
   string json=host=="musicbrainz.org"?"{\"release-groups\":[{\"id\":\"e147f950-e22b-4aba-8a5d-19b0f8983de1\",\"title\":\"Album Batch Fixture\",\"first-release-date\":\"2025-01-01\",\"artist-credit\":[{\"name\":\"Synthetic Artist\"}]}]}":host.Contains("theaudiodb")?"{\"album\":null}":"{\"query\":{\"pages\":{}}}";
   return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=host.Contains("coverartarchive")?new ByteArrayContent(picture):new StringContent(json,Encoding.UTF8,"application/json")});
  }
 }
 internal static async Task VerifyArtworkStatusAsync(string dir)
 {
  Directory.CreateDirectory(dir);var checks=new List<string>();void Assert(bool yes,string s){if(!yes)throw new InvalidOperationException(s);checks.Add(s);}
  string music=Path.Combine(dir,"Fixture");Directory.CreateDirectory(music);string path=EmbeddedArtworkTests.Wave(music,44100,16),second=Path.Combine(music,"Second.wav");File.Copy(path,second);
  foreach(var (f,i) in new[]{(path,1),(second,2)}){using var tags=TagLib.File.Create(f);tags.Tag.Title="Synthetic track "+i;tags.Tag.Performers=["Synthetic Artist"];tags.Tag.AlbumArtists=["Synthetic Artist"];tags.Tag.Album="Album Batch Fixture";tags.Tag.Track=(uint)i;tags.Save();}
  var rows=new[]{path,second}.Select(Library.ReadTrack).ToArray();var hashes=new[]{path,second}.Select(EmbeddedArtworkTests.Hash).ToArray();
  Library.Save(new Preferences{Theme="graphite",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var w=new MainWindow(){Width=1140,Height=790,Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
  using var handler=new ArtworkStatusFixture(EmbeddedArtworkTests.Picture(177));using var trackClient=new HttpClient(handler,false);using var albumClient=new HttpClient(handler,false);w.albumArtworkSearchForTest=new ArtworkSearch(albumClient);w.trackArtworkSearchForTest=new ArtworkSearch(trackClient);
  EventManager.RegisterClassHandler(typeof(ArtworkWindow),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,e)=>{if(sender is ArtworkWindow d){d.Opacity=0;d.ShowInTaskbar=false;}}),true);
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(60);w.artworkWindow?.UpdateLayout();await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  IEnumerable<DependencyObject> Desc(DependencyObject parent){yield return parent;for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)foreach(var ch in Desc(VisualTreeHelper.GetChild(parent,i)))yield return ch;}
  Rect Bounds(FrameworkElement el,FrameworkElement parent)=>new(el.TranslatePoint(new Point(),parent),el.RenderSize);
  try{
   w.Show();w.tracks.AddRange(rows);w.UpdateCounts();await Idle();w.SetAlbumView(false,false);w.TrackGrid.SelectedItem=rows[0];await Idle();var trackSearch=w.TrackGrid.ContextMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"Обложка трека")).Items.OfType<MenuItem>().First();
   foreach(bool isAlbum in new[]{false,true}){
    handler.Success=false;MenuItem menu;if(isAlbum){w.SetAlbumView(true,false);await Idle();var card=w.albums.Single(a=>a.Tracks.Count==2);w.AlbumList.SelectedItem=card;w.selectedAlbum=card;w.ShowAlbum(false);await Idle();menu=w.AlbumList.ContextMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Tag,"album-artwork"));}else menu=trackSearch;
    w.Dispatcher.BeginInvoke(new Action(()=>menu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent))));for(int i=0;i<60&&w.artworkWindow is null;i++){await Task.Delay(50);await Idle();}var d=w.artworkWindow??throw new InvalidOperationException("Actual context command did not open chooser");
    string prefix=isAlbum?"album":"track";
    try{
     await Idle();d.ProviderChoice.SelectedIndex=0;await d.SearchAsync();await Idle();
     Assert(d.Title.Contains(isAlbum?"альбома":"трека"),prefix+" actual context entry");
     var statuses=Desc(d).OfType<StackPanel>().Single(t=>t.Name=="ArtworkSourceStatuses");var scroll=Desc(d).OfType<ScrollViewer>().Single(t=>t.Name=="ArtworkSourceStatusScroll");var frame=Desc(d).OfType<Border>().Single(t=>t.Name=="ArtworkPreviewFrame");var body=Desc(d).OfType<Grid>().Single(t=>t.Name=="ArtworkBody");
     Assert(statuses.Children.Count==3&&scroll.IsVisible&&d.ChosenImage==null&&!d.SaveButton.IsEnabled,prefix+" all three provider status entries when no matching image");
     string[] names=[ArtworkSearch.MbLabel,ArtworkSearch.AudioDbLabel,ArtworkSearch.CommonsLabel];int n=0;
     foreach(var row in statuses.Children.OfType<StackPanel>()){var lines=row.Children.OfType<TextBlock>().ToArray();Assert(lines.Length==2&&lines[0].Text==names[n++]&&lines[1].Text.Length>0&&lines[0].FontWeight==FontWeights.SemiBold&&lines[1].Margin.Top>=3&&row.Margin.Bottom>=8&&lines.All(x=>x.TextWrapping==TextWrapping.Wrap),prefix+" readable provider heading + detail with spacing");}
     Assert(!d.Status.Text.Contains(ArtworkSearch.MbLabel),prefix+" footer contains no duplicate provider details");
     foreach(var size in new[]{(620d,620d),(680d,660d),(900d,760d)}){d.Width=size.Item1;d.Height=size.Item2;await Idle();Assert(Bounds(frame,body).Right<=body.ActualWidth+.5&&frame.ActualHeight>=150&&scroll.ActualHeight>50&&scroll.ViewportHeight>0,prefix+" bounded preview and diagnostics "+size);d.RenderPreview(Path.Combine(dir,prefix+"-failure-"+size.Item1+".png"),1.5);}
     handler.Success=true;d.ProviderChoice.SelectedIndex=0;await d.SearchAsync();await Idle();Assert(d.ChosenImage is not null&&d.SaveButton.IsEnabled&&statuses.Children.Count==3&&d.Results.Items.Count>0,prefix+" successful search retains source diagnostics and result selection");
     d.Width=900;d.Height=760;await Idle();Assert(frame.ActualWidth>300&&d.Preview.ActualHeight>=250&&d.Preview.ActualWidth>300&&scroll.MaxHeight<=body.ActualHeight*.49,prefix+" larger preview surface uses space while results remain reachable");
     d.RenderPreview(Path.Combine(dir,prefix+"-success-wide.png"),1.5);d.Width=620;d.Height=620;await Idle();Assert(d.Results.ActualHeight>=50&&d.Preview.ActualHeight>=120&&d.SaveButton.ActualHeight>20,prefix+" compact success keeps result, preview and save accessible");d.RenderPreview(Path.Combine(dir,prefix+"-success-compact.png"),1.5);
     string local=Path.Combine(dir,"synthetic.png");File.WriteAllBytes(local,EmbeddedArtworkTests.Picture(17));await d.LocalAsync(local);await Idle();Assert(statuses.Children.Count==0&&scroll.Visibility==Visibility.Collapsed&&d.ChosenImage!=null&&d.SaveButton.IsEnabled,prefix+" local selection clears obsolete diagnostics");
    }finally{d.Close();await Idle();}
   }
   Assert(new[]{path,second}.Select(EmbeddedArtworkTests.Hash).SequenceEqual(hashes),"fixture audio unchanged");File.WriteAllLines(Path.Combine(dir,"artwork-status-236.txt"),checks);
  }finally{w.artworkWindow?.Close();w.Close();w.DisposePlayer();}
 }
}