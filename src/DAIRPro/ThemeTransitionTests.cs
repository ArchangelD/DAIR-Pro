using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.Wave;

namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyThemeTransitionAsync(string directory)
 {
  if(Environment.GetEnvironmentVariable("DAIR_QA_THEME_NATIVE")=="1"){await VerifyThemeNativeTransition246Async(directory);return;}
  var checks=new List<string>();void Check(bool value,string label){if(!value)throw new Exception(label);checks.Add(label);}
  var path=Path.Combine(directory,"silent.wav");var format=new WaveFormat(48000,16,2);
  using(var writer=new WaveFileWriter(path,format))writer.Write(new byte[format.AverageBytesPerSecond*4],0,format.AverageBytesPerSecond*4);
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Theme="graphite",Gapless=false});
  CollectionOutput? renderer=null;var audio=new AudioPlayer((file,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(file))),source=>renderer=new(source));
  var window=new MainWindow(audio,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false,forceThemeAnimationForTests=true};window.timer.Stop();
  try
  {
   window.Show();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();
   var track=Library.ReadTrack(path);await audio.OpenAsync(track,window.preferences,CancellationToken.None);var output=audio.OutputIdentity;int starts=renderer!.Starts;
   window.ChangeTheme("album");await Task.Delay(100);
   var overlay=window.themeTransition;Check(overlay is not null && !overlay.IsHitTestVisible,"transition overlay is visible without intercepting input");
   Check(overlay!.Clip is CombinedGeometry{GeometryCombineMode:GeometryCombineMode.Exclude,Geometry2:EllipseGeometry},"a circular opening reveals the new theme");
   double first=((EllipseGeometry)((CombinedGeometry)overlay.Clip).Geometry2).RadiusX;await Task.Delay(200);
   double next=((EllipseGeometry)((CombinedGeometry)overlay.Clip).Geometry2).RadiusX;
   Check(next>first,"circular opening expands over time");
   await Task.Delay(600);Check(window.themeTransition is null && window.preferences.Theme=="album","overlay is removed after the new theme is revealed");
   Check(audio.IsPlaying && ReferenceEquals(output,audio.OutputIdentity) && renderer.Starts==starts && renderer.Stops==0,"theme animation leaves the active audio output unchanged");
   window.ChangeTheme("graphite");await Task.Delay(90);window.ChangeTheme("album");await Task.Delay(90);window.ChangeTheme("graphite");await Task.Delay(900);
   Check(window.preferences.Theme=="graphite" && window.themeTransition is null,"rapid theme changes settle on the latest selection");
   window.ChangeTheme("album");await Task.Delay(80);window.Width=900;window.UpdateLayout();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(window.themeTransition is null && window.preferences.Theme=="album","resizing cancels the overlay without losing the selected theme");
   window.ChangeTheme("graphite");await Task.Delay(850);window.SavePreferences();Check(Library.Load().Theme=="graphite","selected theme persists");
   window.OpenAppearance();var appearance=window.appearanceWindow!;
   foreach(var expected in new[]{"album","glass","graphite"})
   {
    window.ShowThemePicker(window.ThemeButton);
    var tile=Children<Button>(window.themePicker!.Child).Single(b=>Equals(b.Tag,expected));tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    for(int wait=0;window.preferences.Theme!=expected&&wait<200;wait++)await Task.Delay(5);
    Check(window.preferences.Theme==expected,"clicking its preview applies "+expected);
    Check(appearance.SelectedThemeIndex==Array.FindIndex(Appearance.Themes,t=>t.Id==expected),"open appearance dialog follows "+expected);
    await Task.Delay(50);
   }
   await Task.Delay(900);Check(window.themeTransition is null && window.preferences.Theme=="graphite","rapid clicks finish on the correct theme and release the animation");
   window.SavePreferences();Check(Library.Load().Theme=="graphite","cycled theme persists");
   window.ChangeTheme("glass");await Task.Delay(900);
   var oldBackground=window.Resources["MainBg"];window.ChangeTheme("graphite");
   Check(window.themeTransitionPendingApply && ReferenceEquals(oldBackground,window.Resources["MainBg"]),"glass stays visible while the old frame is prepared for the compositor");
   await Task.Delay(150);Check(!window.themeTransitionPendingApply && !ReferenceEquals(oldBackground,window.Resources["MainBg"]),"dark theme is applied after the old frame has been presented");
   await Task.Delay(700);Check(window.themeTransition is null && window.preferences.Theme=="graphite","glass-to-dark transition completes without a stuck overlay");
   window.ChangeTheme("glass");await Task.Delay(850);window.ChangeTheme("graphite");window.Width=940;window.UpdateLayout();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(!window.themeTransitionPendingApply && window.themeTransition is null && window.preferences.Theme=="graphite" && ((SolidColorBrush)window.Resources["MainBg"]).Color.A==255,"resize during the preparation frame applies the requested dark theme");
  }
  finally{window.Close();}
  File.WriteAllText(Path.Combine(directory,"theme-transition.json"),JsonSerializer.Serialize(new{passed=true,checks,soundPlayed=false,scope="Real WPF animation, timing and layout; audio exercised using an in-memory renderer, not physical audio or monitor frame rate."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
