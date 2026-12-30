using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;

public sealed partial class EqualizerWindow
{
 internal static async Task VerifyNumericInputAsync(string directory)
 {
  var checks=new List<string>();void Check(bool value,string label){if(!value)throw new Exception(label);checks.Add(label);}
  var p=new Preferences{EqualizerEnabled=false,EqualizerBands=Enumerable.Repeat(0d,18).ToArray(),EqualizerPresetName="Ровно"};int changes=0;
  var window=new EqualizerWindow(p,()=>changes++,()=> (0,0)){Opacity=0,ShowActivated=false,ShowInTaskbar=false};
  void SendKey(int index,Key key)=>window.labels[index].RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,key){RoutedEvent=Keyboard.KeyDownEvent});
  void Blur(int index)=>window.labels[index].RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice,0,window.labels[index],window.presets){RoutedEvent=Keyboard.LostKeyboardFocusEvent});
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  var culture=CultureInfo.CurrentCulture;
  try
  {
   window.Show();await Idle();Check(changes==0 && !p.EqualizerEnabled && window.labels.All(box=>box.Text=="0.0"),"opening numeric EQ fields does not alter processing or zero values");
   window.labels[5].Text="-2,35";Check(p.EqualizerBands[4]==0 && changes==0,"typing a decimal gain never applies a partial number");SendKey(5,Key.Enter);
   Check(p.EqualizerBands[4]==-2.35 && window.bands[4].Value==-2.35 && changes==1 && !p.EqualizerEnabled && p.EqualizerPresetName=="","comma input commits the exact band gain, clears preset identity, and preserves disabled EQ");
   Blur(5);Check(changes==1,"Enter followed by focus loss does not apply the same change twice");
   CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");window.labels[6].Text=" -1.75 ";Blur(6);Check(p.EqualizerBands[5]==-1.75 && window.labels[6].Text=="-1.75","dot decimals and whitespace work under Russian culture on focus loss");
   window.labels[0].Text="−3,25";SendKey(0,Key.Enter);Check(p.EqualizerPreamp==-3.25 && window.parametricPreamp.Value==-3.25,"typed preamp accepts a Unicode minus and updates both EQ tabs");
   foreach(var invalid in new[]{"", "-", "abc", "NaN", "Infinity", "1e309", "20.01", "-20.01", "1,2,3"})
   {int before=changes;double gain=p.EqualizerBands[4];window.labels[5].Text=invalid;SendKey(5,Key.Enter);Check(changes==before && p.EqualizerBands[4]==gain && window.labels[5].BorderBrush==Brushes.IndianRed,"invalid band input leaves the sound unchanged: "+invalid);}
   int savedChanges=changes;window.labels[0].Text="+1";Blur(0);Check(p.EqualizerPreamp==-3.25 && changes==savedChanges && window.labels[0].BorderBrush==Brushes.IndianRed,"positive preamp is rejected rather than silently clamped");
   SendKey(0,Key.Escape);Check(window.labels[0].Text=="-3.25" && window.IsVisible && changes==savedChanges && window.labels[0].BorderBrush!=Brushes.IndianRed,"Escape restores the applied gain and clears validation without closing EQ");
   window.labels[5].Text="+5";SendKey(5,Key.Escape);Blur(5);Check(p.EqualizerBands[4]==-2.35 && changes==savedChanges,"canceling a pending valid edit never changes gain even after focus loss");
   window.enabled.IsChecked=true;
   for(int i=1;i<19;i++){double expected=i%2==0?-20:20;window.labels[i].Text=expected.ToString(CultureInfo.InvariantCulture);SendKey(i,Key.Enter);Check(p.EqualizerBands[i-1]==expected && window.bands[i-1].Value==expected,"numeric editor maps to the correct band and accepts its boundary: "+Equalizer.Frequencies[i-1]);}
   foreach(double expected in new[]{-20d,0}){window.labels[0].Text=expected.ToString(CultureInfo.InvariantCulture);SendKey(0,Key.Enter);Check(p.EqualizerPreamp==expected,"preamp accepts boundary "+expected);}
   window.bands[4].Value=-2.5;Check(window.labels[5].Text=="-2.5","dragging a slider updates its numeric field");
   window.bands[4].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=System.Windows.Controls.Control.MouseDoubleClickEvent});Check(window.labels[5].Text=="0.0" && p.EqualizerBands[4]==0,"double-click reset also refreshes the numeric field");
   window.labels[5].Text="invalid";SendKey(5,Key.Enter);window.ResetPreset();Check(window.labels.All(box=>box.Text=="0.0" && box.BorderBrush!=Brushes.IndianRed),"reset refreshes even unchanged zero sliders and removes abandoned invalid text");
   window.labels[5].Text="-2.375";SendKey(5,Key.Enter);window.labels[0].Text="-1.125";SendKey(0,Key.Enter);window.presetName.Text="Exact numeric values";window.SaveOwn();Library.Save(p);
   var saved=Library.Load();Check(saved.EqualizerBands[4]==-2.375 && saved.EqualizerPreamp==-1.125 && saved.EqualizerPresets["Exact numeric values"].Bands[4]==-2.375,"typed precision survives preferences and custom preset persistence");
   window.RenderPreview(Path.Combine(directory,"equalizer-numeric.png"));window.Width=window.MinWidth;window.Height=window.MinHeight;await Idle();
   Check(window.labels.All(box=>box.ActualWidth>=30 && box.ActualHeight>=24 && ((FrameworkElement)box.Parent).ActualWidth>=box.ActualWidth-.01),"all nineteen entry targets remain inside their strips at minimum window size");
   window.RenderPreview(Path.Combine(directory,"equalizer-numeric-compact.png"));
   var reopened=new EqualizerWindow(saved,()=>{},()=> (0,0));try{Check(reopened.labels[5].Text=="-2.375" && reopened.labels[0].Text=="-1.125" && reopened.presets.SelectedItem=="Exact numeric values","reopening restores precise input and the saved preset name");}finally{reopened.Close();}
  }
  finally{CultureInfo.CurrentCulture=culture;window.Close();}
  File.WriteAllText(Path.Combine(directory,"equalizer-numeric.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real WPF numeric fields, routed Enter/Escape/focus loss, invalid/finite/range validation, all bands and preamp, slider/reset synchronization, exact settings/preset persistence and compact rendered layout. No hardware audio."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
