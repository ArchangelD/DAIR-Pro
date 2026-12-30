using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyPlaybackUiAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  byte[] Picture(Color color){var pixels=new byte[64*64*4];for(int i=0;i<pixels.Length;i+=4){pixels[i]=color.B;pixels[i+1]=color.G;pixels[i+2]=color.R;pixels[i+3]=255;}var image=BitmapSource.Create(64,64,96,96,PixelFormats.Bgra32,null,pixels,256);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var stream=new MemoryStream();encoder.Save(stream);return stream.ToArray();}
  var colors=new[]{Color.FromRgb(210,68,24),Color.FromRgb(18,105,220),Colors.White,Colors.Black};var items=new List<Track>();
  for(int i=0;i<colors.Length;i++){
   string path=Path.Combine(directory,$"track-{i}.wav");using(var writer=new WaveFileWriter(path,new WaveFormat(48000,24,2))){var bytes=new byte[48000*6*8];writer.Write(bytes,0,bytes.Length);}
   using(var file=TagLib.File.Create(path)){file.Tag.Title=i==0?"In the Eastern Wild — Where Light Pauses in the Silence of the Sun — Extended Album Version":"Event Horizon "+i;file.Tag.Performers=["DAIRPro test"];file.Tag.Album="Artwork palette";file.Tag.Genres=i==0?["Ambient","Electronic"]:[];file.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(Picture(colors[i]))){Type=TagLib.PictureType.FrontCover}];file.Save();}items.Add(Library.ReadTrack(path));
  }
  Check(items[0].Genre=="Ambient · Electronic" && items[1].Genre=="","all genre tags are read; absent tags stay absent");
  string cue=Path.Combine(directory,"genre.cue");File.WriteAllText(cue,"REM GENRE \"Jazz\"\nFILE \"track-0.wav\" WAVE\n TRACK 01 AUDIO\n INDEX 01 00:00:00\n TRACK 02 AUDIO\n REM GENRE \"Ambient\"\n INDEX 01 00:02:00\n");var cueTracks=CueSheet.Read(cue);Check(cueTracks[0].Genre=="Jazz" && cueTracks[1].Genre=="Ambient","CUE album genre and per-track override are carried independently");
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="test",Gapless=false,Volume=.2});CollectionOutput? output=null;var pending=new TaskCompletionSource<DecodedTrack>(TaskCreationOptions.RunContinuationsAsynchronously);string slow=Path.Combine(directory,"pending.wav");int decodes=0;
  var player=new AudioPlayer((path,_)=>{decodes++;return path==slow?pending.Task:Task.FromResult(new DecodedTrack(new WaveFileReader(path)));},source=>output=new(source));
  var window=new MainWindow(player){Opacity=0,ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();
  try{
   window.Show();window.tracks.AddRange(items);window.UpdateCounts();window.TrackGrid.SelectedItem=items[0];await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   await window.StartTrackAsync(items[0],true);await window.InspectorReady;await window.BackdropReady;await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();
   Check(window.InspectorTitle.Foreground is SolidColorBrush titleInk && titleInk.Color.R>=230,"marquee title keeps a readable foreground");
   Check(window.InspectorGenre.Text=="Жанр: Ambient · Electronic" && window.InspectorGenre.Visibility==Visibility.Visible,"genre appears directly below the track title");
   Check(window.InspectorGenre.TranslatePoint(new Point(),window).Y>=window.InspectorTitle.TranslatePoint(new Point(),window).Y+window.InspectorTitle.ActualHeight,"genre is positioned below the title without overlap");
   Check(!SystemParameters.ClientAreaAnimation || window.InspectorTitle.IsScrolling,"overflowing playing inspector title animates");
   await Task.Delay(2200);Check(!SystemParameters.ClientAreaAnimation || window.InspectorTitle.ScrollOffset<0,"marquee advances after its initial reading pause");
   var row=(DataGridRow)window.TrackGrid.ItemContainerGenerator.ContainerFromItem(items[0]);Check(row.IsSelected && row.Background is SolidColorBrush fill && fill.Color.A==0 && row.BorderBrush is SolidColorBrush edge && edge.Color.A==0,"selected playing row has no background band or vertical stripe: "+row.Background?.GetType().Name+" / "+row.BorderThickness);
   var activity=FindVisual<TrackActivity>(row)!;
   Check(activity.Active && activity.BarCount==9 && (!SystemParameters.ClientAreaAnimation || activity.IsAnimating),"actual playing table row replaces its number with a nine-bar waveform");
   double firstFrame=activity.WavePosition;await Task.Delay(137);Check(!SystemParameters.ClientAreaAnimation || Math.Abs(activity.WavePosition-firstFrame)>.005,"wave bars visibly advance during playback");
   int generation=activity.AnimationGeneration;var positions=activity.WavePositions;int samples=0;var waveSamples=new List<object>();var waveClock=System.Diagnostics.Stopwatch.StartNew();long lastMotion=0,longestHold=0;
   for(int frame=0;frame<60;frame++)
   {
    await Task.Delay(40);var next=activity.WavePositions;
    Check(next.Length==9 && positions.Length==9,$"wave lifecycle changed at frame {frame}: active={activity.Active}, visible={activity.IsVisible}, loaded={activity.IsLoaded}, size={activity.ActualWidth}/{activity.ActualHeight}, grid={window.TrackGrid.IsVisible}, row={row.IsVisible}, playing={player.IsPlaying}, track={items[0].IsPlaying}, state={window.WindowState}");
    double motion=next.Zip(positions,(a,b)=>Math.Abs(a-b)).Max();long sampleTime=waveClock.ElapsedMilliseconds;waveSamples.Add(new{frame,timeMs=sampleTime,motion,generation=activity.AnimationGeneration,positions=next});
    if(motion>.003){longestHold=Math.Max(longestHold,sampleTime-lastMotion);lastMotion=sampleTime;}
    positions=next;samples++;
    if(frame%10==0)window.UpdatePlayingPalette(Library.Cover(items[0],480));
   }
   longestHold=Math.Max(longestHold,waveClock.ElapsedMilliseconds-lastMotion);File.WriteAllText(Path.Combine(directory,"wave-samples.json"),JsonSerializer.Serialize(new{longestHoldMs=longestHold,samples=waveSamples},new JsonSerializerOptions{WriteIndented=true}));
   Check(!SystemParameters.ClientAreaAnimation || longestHold<180,"whole mini-wave has no recurring hold across cycle boundaries · maximum "+longestHold+" ms");
   Check(activity.AnimationGeneration==generation && samples==60,"palette refreshes repaint the wave without resetting any clock or phase");
   activity.Visibility=Visibility.Hidden;Check(!activity.IsAnimating && activity.BarCount==0,"hidden row retains no animation clocks or bar visuals");activity.Visibility=Visibility.Visible;
   var warm=(SolidColorBrush)window.Resources["PlayingRowMarker"];Check(warm.Color.R>warm.Color.B,"warm artwork produces a warm marker");
   window.RenderPreview(Path.Combine(directory,"playing-warm.png"),1400,900);
   window.Play_Click(window,new());await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Check(player.IsPaused && !window.InspectorTitle.IsScrolling && window.InspectorTitle.ScrollOffset==0,"pause resets scrolling without restarting audio");
   Check(activity.Active && activity.Paused && !activity.IsAnimating && activity.BarCount==9 && activity.LiveClockCount==0,"pause keeps exact current activity frame while releasing every clock");
   window.Play_Click(window,new());await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Check(activity.Active && activity.BarCount==9,"resume restores the same row's activity indicator");output!.Source.Read(new byte[12000],0,12000);window.RefreshPlaybackPosition();Check(player.Position>0,"fixture advanced before Stop");
   var queue=window.queue.ToArray();window.StopButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(!player.HasTrack && !player.HasOutput && !player.IsPlaying && !player.IsPaused && player.Position==0,"Stop releases renderer and decoder and resets transport");
   Check(window.PositionText.Text=="0:00" && window.SeekBar.Value==0 && window.current==items[0] && window.queue.SequenceEqual(queue) && !items[0].IsPlaying,"Stop preserves the track and queue while resetting time and playing mark");
   window.TrackGrid.SelectedItem=items[1];window.Play_Click(window,new());await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Check(player.ActiveTrack==items[0] && player.Position==0 && player.IsPlaying,"Play after Stop restarts the stopped track even if another row is selected");
   window.EnterMiniPlayer();var mini=window.miniPlayer!;await mini.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);mini.RenderPreview(Path.Combine(directory,"widget-stop.png"));
   foreach(double width in new[]{380d,420,560}){mini.Width=width;mini.RenderPreview(Path.Combine(directory,$"widget-stop-{width}.png"));var bounds=mini.StopButton.TransformToAncestor(mini.Surface).TransformBounds(new Rect(mini.StopButton.RenderSize));Check(bounds.Right<=mini.Surface.ActualWidth && bounds.Bottom<=mini.Surface.ActualHeight,"widget Stop fits at width "+width);}
   mini.StopButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(!player.HasTrack && !mini.TrackTitle.IsScrolling && mini.PositionText.Text=="0:00","widget Stop shares main transport and resets its title/time");window.ReturnFromMini();
   await window.StartTrackAsync(items[1],false);await window.InspectorReady;await window.BackdropReady;await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);var cool=(SolidColorBrush)window.Resources["PlayingRowMarker"];Check(cool.Color.B>cool.Color.R && cool.Color!=warm.Color,"switching to blue artwork updates the row palette");Check(window.InspectorGenre.Visibility==Visibility.Collapsed && !window.InspectorTitle.IsScrolling,"missing genre leaves no placeholder; fitting title stays stationary");window.RenderPreview(Path.Combine(directory,"playing-cool.png"),1400,900);
   Check(!activity.Active && !activity.IsAnimating,"switching tracks clears the previous row animation");
   var coloredDivider=((SolidColorBrush)window.Resources["MainDivider"]).Color;
   foreach(var item in items.Skip(2)){await window.StartTrackAsync(item,false);await window.InspectorReady;await window.BackdropReady;await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);var neutralRow=(DataGridRow)window.TrackGrid.ItemContainerGenerator.ContainerFromItem(item);Check(neutralRow.Background is SolidColorBrush neutralFill && neutralFill.Color.A==0,"white/black artwork never adds a playing background band");
    var divider=((SolidColorBrush)window.Resources["MainDivider"]).Color;
    Check(divider.A==0 && coloredDivider.A==0,"neutral and colourful covers retain transparent structural dividers");
    Check(ReferenceEquals(window.TitleBar.BorderBrush,window.Resources["MainDivider"]) && ReferenceEquals(window.InspectorPanel.BorderBrush,window.TitleBar.BorderBrush),"main horizontal and vertical panel lines update from the live divider resource");
   }
   window.preferences.Theme="graphite";window.ApplyTheme();Check(((SolidColorBrush)window.Resources["MainDivider"]).Color.A==0,"graphite theme keeps neutral baseline separators");window.preferences.Theme="album";window.ApplyTheme();Check(((SolidColorBrush)window.Resources["MainDivider"]).Color.A==0,"returning to cover theme restores neutral-cover contrast without reloading art");
   window.RenderPreview(Path.Combine(directory,"playing-neutral.png"),1400,900);
   window.UpdatePlayingPalette(null);Check(((SolidColorBrush)window.Resources["PlayingRowMarker"]).Color.R==204 && ((SolidColorBrush)window.Resources["MainDivider"]).Color.A==0,"missing cover uses a neutral mini-wave and baseline panel separators");
   var preparing=new Track{Path=slow,Title="Pending",DurationSeconds=8};window.tracks.Add(preparing);var start=window.StartTrackAsync(preparing,false);Check(window.openingTrack && window.StopButton.IsEnabled,"Stop remains available while the decoder is opening");window.StopPlayback();pending.SetResult(new DecodedTrack(new WaveFileReader(items[0].Path)));await start;Check(!player.HasTrack && !player.IsPlaying && window.PlayButton.IsEnabled && !window.openingTrack,"Stop cancels a pending decoder without delayed autoplay");
   await window.StartTrackAsync(items[0],false);await window.InspectorReady;await window.BackdropReady;window.Play_Click(window,new());window.HandleMediaCommand("Stop");Check(!player.HasTrack && window.PositionText.Text=="0:00","Windows media Stop uses the same complete stop action from pause");
   window.InspectorTitle.Text="Short";window.InspectorTitle.Active=true;await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Check(!window.InspectorTitle.IsScrolling,"short text does not allocate an animation");
   File.WriteAllText(Path.Combine(directory,"playback-ui.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real WPF layout and animations, tag-backed genre/CUE, artwork-derived highlights, and stop/restart/cancel with an in-memory output. No hardware sound."},new JsonSerializerOptions{WriteIndented=true}));
  }finally{window.Close();}
 }
}
