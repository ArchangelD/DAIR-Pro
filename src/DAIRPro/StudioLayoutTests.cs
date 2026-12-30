using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyStudioAsync(string directory,IEnumerable<string> fixtures)
 {
  var files=fixtures.ToArray();if(files.Length<2)throw new Exception("Two music fixtures required");
  var checks=new List<string>();void Check(bool value,string label){if(!value)throw new Exception(label);checks.Add(label);}
  var p=new Preferences{Paths=[files[^1]],Favorites=[files[^1]],Volume=.43,EqualizerEnabled=true,EqualizerPresetName="Saved EQ",EqualizerBands=Enumerable.Repeat(.5,18).ToArray(),AlbumView=true};
  DeviceProfile.SeedDefaults(p);p.ActiveProfileId=p.DeviceProfiles[0].Id;Library.Save(p);
  string Settings(Preferences value)=>JsonSerializer.Serialize(new{value.Volume,value.Mode,value.Device,value.ChannelOffset,value.EqualizerEnabled,value.EqualizerBands,value.EqualizerPresetName,value.DeviceProfiles,value.ActiveProfileId,value.Favorites});
  var settings=Settings(Library.Load());
  MainWindow NewWindow(){var w=new MainWindow(new AudioPlayer((_,_)=>throw new Exception("Startup attempted to decode audio"),_=>throw new Exception("Startup attempted to open output")));w.timer.Stop();w.ShowInTaskbar=false;w.Opacity=0;w.Show();w.Hide();return w;}
  var cold=NewWindow();
  try
  {
   await cold.InitializeLibraryAsync([]);
   Check(cold.tracks.Count==0 && cold.queue.Count==0 && cold.current is null && cold.albums.Count==0,"normal startup has no history, queue or selection");
   Check(cold.CoverImage.Source is null && cold.AlbumBackground.Source is null && cold.EmptyState.Visibility==Visibility.Visible,"empty launch has no previous artwork");
   cold.SavePreferences();Check(Settings(Library.Load())==settings,"empty launch preserves volume, EQ, profiles and favorites");
   cold.RenderPreview(Path.Combine(directory,"startup-empty.png"),1140,790);
   Check(((Grid)cold.RootSurface.Child).RowDefinitions.Count==4,"collection layout restored without embedded bottom panels");
   await cold.ImportPathsAsync([files[0]]);
   Check(cold.tracks.Count==1 && cold.tracks[0].Path==files[0] && cold.tracks.All(t=>t.Path!=files[^1]),"Add imports only chosen files, without restoring old paths");
  }
  finally{cold.Close();}
  var again=NewWindow();
  try
  {
   await again.InitializeLibraryAsync([]);Check(again.tracks.Count==0 && again.queue.Count==0,"second normal launch also starts empty after Add");
   await again.ImportPathsAsync(files);again.SetAlbumView(true,false);
   foreach(var (width,height) in new[]{(1140,790),(1600,900),(2000,1080)})
   {
    again.RenderPreview(Path.Combine(directory,$"studio-albums-{width}.png"),width,height);await again.WaitVisibleThumbnailsAsync();again.RenderPreview(Path.Combine(directory,$"studio-albums-{width}.png"),width,height);
    Check(again.AlbumDetail.Visibility==Visibility.Collapsed && again.AlbumDetailColumn.Width.Value==0 && again.AlbumList.Visibility==Visibility.Visible,"album gallery has no permanent detail sidebar "+width);
    Check(again.AlbumList.ActualWidth>=again.AlbumSurface.ActualWidth-1,"covers use the full collection width "+width);
    Check(again.SearchSurface.Parent==again.LibraryHeader && again.ComparisonButton.Content.ToString()=="EQ A/B" && again.ComparisonButton.ActualWidth>=60,"header search and readable EQ A/B "+width);
    var boxes=again.albums.Select(a=>again.AlbumList.ItemContainerGenerator.ContainerFromItem(a)).OfType<ListBoxItem>().ToArray();
    Check(boxes.Length>0 && boxes.All(b=>b.TranslatePoint(new Point(),again.AlbumList).X+b.ActualWidth<=again.AlbumList.ActualWidth+1),"album cards fit their viewport "+width);
    if(boxes.Length>=5)Check(boxes.Take(5).Select(b=>Math.Round(b.TranslatePoint(new Point(),again.AlbumList).Y)).Distinct().Count()==1,"more than four covers fit each wide row "+width);
    Check(again.AllButton.Background==Brushes.Transparent && again.CountLabel.Visibility==Visibility.Collapsed,"album tab has a single active state "+width);
   }
   var other=again.albums.Last();again.AlbumList.SelectedItem=other;Check(again.AlbumTitle.Text==other.Title && again.InspectorTitle.Text==other.Artwork.Title && again.AlbumList.Visibility==Visibility.Visible,"selection updates inspector without closing gallery");
   again.OpenAlbumTracks();again.RenderPreview(Path.Combine(directory,"studio-tracks-1600.png"),1600,900);
   Check(again.AlbumDetail.Visibility==Visibility.Visible && again.AlbumList.Visibility==Visibility.Collapsed && again.AlbumTracks.Items.Count==other.Tracks.Count && again.AlbumTracks.ActualWidth>500,"selected album opens a full-width track list");
   Check(again.current is null && !again.audio.IsPlaying,"opening an album does not start playback");
   again.RenderPreview(Path.Combine(directory,"studio-albums-760.png"),760,650);Check(again.AlbumDetail.Visibility==Visibility.Visible && again.AlbumBackButton.Visibility==Visibility.Visible,"compact selected album fills collection area");
   again.AlbumBack_Click(again,new());again.RenderPreview(Path.Combine(directory,"studio-covers-760.png"),760,650);Check(again.AlbumList.Visibility==Visibility.Visible && again.AlbumDetail.Visibility==Visibility.Collapsed,"compact back returns to cover grid");
   Check(ReferenceEquals(again.AlbumList.SelectedItem,other),"back preserves the selected album");
   for(int i=0;i<40;i++)
   {
    var fixture=again.albums[i%files.Length].Artwork;
    again.albums.Add(new AlbumCard{Key="gallery-"+i,Tracks=[new Track{Path=fixture.Path,Title=fixture.Title,Album="Album "+(i+1),Artist=fixture.Artist}]});
   }
   again.RenderPreview(Path.Combine(directory,"gallery-many-1600.png"),1600,900);await again.WaitVisibleThumbnailsAsync();again.RenderPreview(Path.Combine(directory,"gallery-many-1600.png"),1600,900);
   var many=again.albums.Select(a=>again.AlbumList.ItemContainerGenerator.ContainerFromItem(a)).OfType<ListBoxItem>().ToArray();
   var viewport=FindVisual<ScrollViewer>(again.AlbumList)!;
   Check(viewport.ComputedVerticalScrollBarVisibility==Visibility.Visible,"large gallery scrolls vertically");
   Check(many.All(b=>b.TranslatePoint(new Point(),again.AlbumList).X+b.ActualWidth<=again.AlbumList.ActualWidth+1),"extra gallery rows fit with the scrollbar present");
   Check(many.Count(b=>b.TranslatePoint(new Point(),again.AlbumList).Y==many[0].TranslatePoint(new Point(),again.AlbumList).Y)>=6,"released sidebar space holds at least six album columns at 1600");
  }
  finally{again.Close();}
  File.WriteAllText(Path.Combine(directory,"studio-verification.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real startup/import handlers, repeated cold launch and actual WPF layout; metadata and covers read without opening audio output."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
