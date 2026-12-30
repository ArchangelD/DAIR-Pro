using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyVolumeInputAsync(string directory)
 {
  var window=new MainWindow{ShowInTaskbar=false,ShowActivated=false,Opacity=0};var checks=new List<string>();
  void Check(bool condition,string name){if(!condition)throw new Exception(name);checks.Add(name);}
  void Begin(){window.VolumeText_GotKeyboardFocus(window.VolumeText,new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice,0,null,window.VolumeText));}
  void Commit(string text){Begin();window.VolumeText.Text=text;window.FinishVolumeEdit(true);}
  try
  {
   window.Show();window.timer.Stop();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   window.VolumeSlider.Value=3.666666666;double original=window.preferences.Volume;Begin();window.FinishVolumeEdit(true);
   Check(window.preferences.Volume==original,"focusing without editing preserves the exact volume");
   Commit("17");Check(window.VolumeSlider.Value==17 && Math.Abs(window.preferences.Volume-.17)<1e-10 && window.VolumeText.Text=="17%","numeric entry changes the real volume and synchronizes the slider");
   Commit("3,5");Check(window.VolumeSlider.Value==3.5 && Math.Abs(window.preferences.Volume-.035)<1e-10,"comma decimal input");
   Commit("4.25");Check(window.VolumeSlider.Value==4.25,"dot decimal input");
   foreach(string invalid in new[]{"", "-1", "100.01", "abc", "NaN", "1e4", "1,2,3"}){Commit(invalid);Check(window.VolumeSlider.Value==4.25,"invalid input leaves volume unchanged: "+invalid);}
   Begin();window.VolumeText.Text="90";window.FinishVolumeEdit(false);Check(window.VolumeSlider.Value==4.25,"cancel leaves the volume unchanged");
   Commit("0");Check(window.preferences.Volume==0,"zero mutes");window.Mute_Click(window,new());Check(window.VolumeSlider.Value==4.25,"mute restores last entered nonzero volume");
   Commit("100");Check(window.preferences.Volume==1,"100 percent accepted");
   window.VolumeSlider.Value=27;Check(window.VolumeText.Text=="27%" && window.preferences.Volume==.27,"slider changes update the field");
   Commit("12,5");window.SavePreferences();Check(Math.Abs(Library.Load().Volume-.125)<1e-10,"entered volume is saved");
   foreach(double width in new[]{850d,1140d}){window.Width=width;window.Height=650;await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();var p=window.VolumeText.TranslatePoint(new Point(),window.TitleBar);Check(p.X>=0 && p.X+window.VolumeText.ActualWidth<=window.TitleBar.ActualWidth+.5,"entry stays inside title bar at width "+width.ToString(CultureInfo.InvariantCulture));}
  }
  finally{window.DisposePlayer();window.Close();}
  File.WriteAllText(Path.Combine(directory,"volume-input.json"),JsonSerializer.Serialize(new{passed=true,checks,soundPlayed=false},new JsonSerializerOptions{WriteIndented=true}));
 }
}
