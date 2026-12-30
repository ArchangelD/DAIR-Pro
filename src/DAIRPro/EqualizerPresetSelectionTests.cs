using System.IO;
using System.Text.Json;
using System.Windows;
namespace DAIRPro;
public sealed partial class EqualizerWindow
{
 internal static void VerifyPresetSelection(string directory)
 {
  var checks=new List<string>();string bundledName=Equalizer.WidePrefix+"воздух";
  var value=Equalizer.BuiltIns()[bundledName];
  var settings=new Preferences{EqualizerBands=value.Bands.ToArray(),EqualizerPreamp=value.Preamp,AutoHeadroom=value.AutoHeadroom,EqualizerStereoWidth=value.StereoWidth,EqualizerEnabled=false};
  int callbacks=0;EqualizerWindow Open(Preferences p)=>new(p,()=>callbacks++,()=> (0,0));
  void Check(bool condition,string label){if(!condition)throw new Exception("Preset selection: "+label);checks.Add(label);}
  var window=Open(settings);
  Check((string?)window.presets.SelectedItem==bundledName && settings.EqualizerPresetName==bundledName,"legacy curve restores its full preset name");
  Check(callbacks==0 && !settings.EqualizerEnabled && window.Snapshot().Bands.SequenceEqual(value.Bands),"opening preserves DSP settings and disabled state");
  Library.Save(settings);window.Close();settings=Library.Load();window=Open(settings);
  Check((string?)window.presets.SelectedItem==bundledName,"bundled selection survives JSON save and reopening");
  window.RenderPreview(Path.Combine(directory,"equalizer-restored.png"));
  settings.EqualizerPresets["Same curve A"]=value.Copy();settings.EqualizerPresets["Same curve B"]=value.Copy();
  window.updating=true;window.RefreshChoices();window.updating=false;window.presets.SelectedItem="Same curve B";
  Library.Save(settings);window.Close();settings=Library.Load();callbacks=0;window=Open(settings);
  Check((string?)window.presets.SelectedItem=="Same curve B" && callbacks==0,"exact selected name survives identical curves without reapplying DSP");
  window.enabled.IsChecked=false;
  Check(settings.EqualizerPresetName=="Same curve B" && (string?)window.presets.SelectedItem=="Same curve B","disabling EQ retains preset identity");
  window.enabled.IsChecked=true;
  window.bands[0].Value+=.1;
  Check(settings.EqualizerPresetName=="" && window.presets.SelectedItem is null && window.presetHint.Visibility==Visibility.Visible,"manual band change displays custom settings");
  window.bands[0].Value=value.Bands[0];Library.Save(settings);window.Close();settings=Library.Load();window=Open(settings);
  Check(window.presets.SelectedItem is null && settings.EqualizerPresetName=="","manual settings stay custom after reopening even if curve matches a preset");
  window.presets.SelectedItem=bundledName;window.preamp.Value=-1;
  Check(settings.EqualizerPresetName=="","manual preamp change clears preset identity");
  window.presets.SelectedItem=bundledName;window.stereoWidth.Value=111;
  Check(settings.EqualizerPresetName=="","manual stereo width change clears preset identity");
  window.presets.SelectedItem=bundledName;window.automatic.IsChecked=false;
  Check(settings.EqualizerPresetName=="","headroom option change clears preset identity");
  window.presetName.Text="My edited preset";window.SaveOwn();Library.Save(settings);window.Close();settings=Library.Load();window=Open(settings);
  Check((string?)window.presets.SelectedItem=="My edited preset" && window.automatic.IsChecked==false,"saved custom preset restores its name and options");
  var beforeDelete=window.Snapshot();window.DeleteOwn();
  Check(window.presets.SelectedItem is null && settings.EqualizerPresetName=="" && Matches(window.Snapshot(),beforeDelete),"deleting active user preset keeps curve and displays custom settings");
  window.ResetPreset();Check((string?)window.presets.SelectedItem=="Ровно" && settings.EqualizerPresetName=="Ровно" && Matches(window.Snapshot(),new()),"reset selects the flat preset");
  window.presets.SelectedItem=bundledName;settings.EqualizerPresetName="Missing preset";window.Close();window=Open(settings);
  Check(window.presets.SelectedItem is null && settings.EqualizerPresetName=="" && Matches(window.Snapshot(),value),"missing preset name preserves settings without a false selection");
  window.Close();
  File.WriteAllText(Path.Combine(directory,"preset-selection-verification.json"),JsonSerializer.Serialize(new{passed=true,checks},new JsonSerializerOptions{WriteIndented=true}));
 }
}
