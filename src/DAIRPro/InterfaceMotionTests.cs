using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyInterfaceMotionAsync(string directory)
 {
  var checks=new List<string>();
  void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);checks.Add(label);}
  File.WriteAllText(Path.Combine(App.DataDirectory,"library.json"),"{\"ArtworkRevealSeconds\":1.05}");Check(Library.Load().ArtworkRevealSeconds==2,"old default migrates to two seconds");File.WriteAllText(Path.Combine(App.DataDirectory,"library.json"),"{\"ArtworkRevealSeconds\":.8}".Replace(":.8",":0.8"));Check(Library.Load().ArtworkRevealSeconds==.8,"custom old setting retained");var prefs=new Preferences{Mode="WASAPI Shared",Device="fixture",Theme="graphite",InterfaceAnimations=true,InterfaceAnimationSpeed=1.25};Library.Save(prefs);
  var player=new AudioPlayer((_,_)=>throw new InvalidOperationException("No audio should be opened"),_=>throw new InvalidOperationException("No output should be opened"));
  var w=new MainWindow(player,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
  BitmapSource Pixel(byte value){var image=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{value,value,value,255},4);image.Freeze();return image;}
  try
  {
   w.Show();await w.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   Check(w.preferences.InterfaceAnimations && Math.Abs(w.preferences.InterfaceAnimationSpeed-1.25)<.001,"animation preferences restored");
   Check(w.preferences.ArtworkRevealSeconds==2 && ArtworkDissolve.NormalizeSeconds(double.NaN)==2 && ArtworkDissolve.NormalizeSeconds(-1)==.3 && ArtworkDissolve.NormalizeSeconds(5)==4,"artwork reveal default and bounds");
   var appearance=new AppearanceWindow(w.preferences,()=>{});appearance.Navigation.Select(4);
   System.Windows.Controls.Slider? FindDuration(DependencyObject node){if(node is System.Windows.Controls.Slider slider && System.Windows.Automation.AutomationProperties.GetName(slider)==Localizer.Phrase("Появление обложки","Artwork reveal duration"))return slider;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){var found=FindDuration(VisualTreeHelper.GetChild(node,i));if(found is not null)return found;}return null;}
   appearance.Opacity=0;appearance.ShowActivated=false;appearance.Show();appearance.UpdateLayout();var durationSlider=FindDuration(appearance);Check(durationSlider is not null && durationSlider.Minimum==.3 && durationSlider.Maximum==4,"artwork duration slider bounds in real settings");durationSlider!.Value=4;Check(w.preferences.ArtworkRevealSeconds==4,"duration slider updates preference");w.SavePreferences();Check(Library.Load().ArtworkRevealSeconds==4,"duration persisted");durationSlider.Value=.3;Check(w.preferences.ArtworkRevealSeconds==.3,"minimum duration applied");durationSlider.Value=1.05;w.SavePreferences();Check(Library.Load().ArtworkRevealSeconds==1.05,"new explicit 1.05 setting retained");durationSlider.Value=4;appearance.Close();
   var one=Pixel(40);var two=Pixel(180);w.animateInspectorCover=false;w.SetInspectorArtwork(one);w.animateInspectorCover=true;w.SetInspectorArtwork(two);
   Check(ReferenceEquals(w.CoverImage.Source,two),"new cover displayed immediately");
   if(InterfaceMotion.Enabled(w.preferences))
   {
    Check(ReferenceEquals(w.PreviousCoverImage.Source,one),"old cover retained for fade");
    Check(w.CoverImage.OpacityMask is ImageBrush && w.CoverImage.Effect is System.Windows.Media.Effects.BlurEffect,"incoming artwork uses a mask and blur, not a uniform opacity fade");
    // Active frames must have darker and lighter patches, not a global fade.
    bool spatial=false;for(int sample=0;sample<60 && w.CoverImage.OpacityMask is ImageBrush{ImageSource:BitmapSource mask};sample++){
     var pixels=new uint[mask.PixelWidth*mask.PixelHeight];mask.CopyPixels(pixels,mask.PixelWidth*4,0);
     if((pixels.Max()>>24)-(pixels.Min()>>24)>128){spatial=true;break;}await Task.Delay(35);
    }
    Check(spatial,"actual WPF mask reveals different areas of the artwork at different times");
    await Task.Delay(TimeSpan.FromSeconds(w.preferences.ArtworkRevealSeconds)+TimeSpan.FromMilliseconds(200));Check(w.PreviousCoverImage.Source is null && w.CoverImage.OpacityMask is null && w.CoverImage.Effect is null,"old cover and dissolve resources released");
    InterfaceMotion.Favorite(w.FavoriteHeart,w.preferences);Check(w.FavoriteHeart.RenderTransform is ScaleTransform,"favorite animation uses visual scale");
   }
   w.SetTransportSymbol(false);w.SetTransportSymbol(true);
   Check(w.PlayButton.Content is TransportSymbol,"Play/Pause uses a single morphing vector");
   if(InterfaceMotion.Enabled(w.preferences))Check(((TransportSymbol)w.PlayButton.Content).HasAnimatedProperties,"Play/Pause transition starts a WPF animation");
   w.preferences.EconomicalMotion=true;w.SetTransportSymbol(false);
   Check(w.PlayButton.Content is TransportSymbol {Progress:0,HasAnimatedProperties:false},"economy mode applies Play immediately");w.preferences.EconomicalMotion=false;
   var feedback=new SeekFeedback(w.SeekBar,w.preferences);w.SeekBar.Maximum=180;w.SeekBar.Value=62;feedback.SetActive(true);Check(feedback.IsOpen && Equals(feedback.Label,Library.Time(62)),"seek feedback opens at current position");w.SeekBar.Value=75;Check(Equals(feedback.Label,Library.Time(75)),"seek feedback follows position");feedback.SetActive(false);Check(!feedback.IsOpen,"seek feedback closes after gesture");
   // Mouse hover still gives a timestamp but never draws a wave over the comet.
   w.SeekBar.Tag=new WaveformData(Enumerable.Repeat(.8f,512).ToArray(),[]);
   w.SeekBar.Value=62;w.SeekBar.UpdateLayout();await w.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   var wave=(WaveformPresenter)w.SeekBar.Template.FindName("WaveVisual",w.SeekBar);
   wave.SmoothMotion=false;wave.SetCometState(false,false);
   byte[] CaptureSeek(){
    int width=Math.Max(1,(int)Math.Ceiling(wave.ActualWidth)),height=Math.Max(1,(int)Math.Ceiling(wave.ActualHeight));
    var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(wave);
    var raw=new byte[width*height*4];bitmap.CopyPixels(raw,width*4,0);return raw;
   }
   var before=CaptureSeek();w.SeekBar.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseMoveEvent});
   await w.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   Check(before.SequenceEqual(CaptureSeek()),"hover leaves the progress strip unchanged");
   w.SeekBar.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseLeaveEvent});
   Check(!feedback.IsOpen,"hover tooltip closes on leaving the progress strip");
   w.preferences.InterfaceAnimations=false;feedback.SetActive(true);Check(feedback.IsOpen,"seek feedback remains available without motion");feedback.SetActive(false);   w.preferences.InterfaceAnimations=false;w.SetInspectorArtwork(one);Check(w.PreviousCoverImage.Source is null,"disabling animations stops cover fade");
   w.preferences.InterfaceAnimations=true;w.Opacity=1;w.SetInspectorArtwork(two);await w.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   if(InterfaceMotion.Enabled(w.preferences) && w.CoverImage.IsVisible && w.CoverImage.ActualWidth>0)
   {
    w.EnterMiniPlayer();await Task.Delay(130);Check(w.miniPlayer is not null && w.miniCoverMotion is not null,"cover flight starts towards mini-player");var flight=Application.Current.Windows.OfType<FullscreenCoverMotionWindow>().FirstOrDefault();Check(flight is not null,"mini-player cover overlay is present");var early=flight!.VisualBounds;await Task.Delay(150);var later=flight.VisualBounds;Check(early!=later,"mini-player cover changes position or size during animation");
    w.ReturnFromMini();await Task.Delay(900);Check(w.miniPlayer is null && w.miniCoverMotion is null && w.CoverImage.Opacity==1,"rapid return completes and restores main cover");
   }
   w.queue=[new Track{Title="One",Artist="A"},new Track{Title="Two",Artist="B"}];w.QueueList.ItemsSource=w.queue;w.QueuePopup.IsOpen=true;await Task.Delay(250);
   Check(w.QueuePopup.IsOpen && w.QueuePopup.Child is FrameworkElement popup && popup.RenderTransform is TranslateTransform,"queue opens with horizontal motion");w.QueuePopup.IsOpen=false;
   w.preferences.InterfaceAnimations=false;w.SavePreferences();var saved=Library.Load();Check(!saved.InterfaceAnimations && Math.Abs(saved.InterfaceAnimationSpeed-1.25)<.001,"animation settings persist");
   File.WriteAllText(Path.Combine(directory,"interface-motion.json"),JsonSerializer.Serialize(checks,new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{w.Close();}
 }
}




