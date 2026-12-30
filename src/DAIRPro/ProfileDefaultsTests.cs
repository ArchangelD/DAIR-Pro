using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
namespace DAIRPro;
public sealed partial class DeviceProfilesWindow
{
 internal void VerifyNeutralEditor(DeviceProfile template,string directory,Action<bool,string> check)
 {
  SelectProfile(template);
  check(devices.SelectedItem is null,"Unbound template requires an explicit output");
  name.Text="My speakers";
  check(!Save(),"Unbound template cannot be saved as an arbitrary output");
  devices.SelectedItem=devices.Items.Cast<OutputDevice>().Single(d=>d.Id=="speakers");
  volume.Value=19;
  check(Save()&&template.Device=="speakers"&&template.Name=="My speakers"&&template.Volume==.19,"Rename and bind existing template explicitly");
  RenderPreview(Path.Combine(directory,"neutral-profile-editor.png"));
  newProfileButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
  var created=SelectedProfile!;
  check(created.Volume==0&&devices.SelectedItem is null,"New profile starts as silent unbound draft");
  name.Text="My headphones";devices.SelectedItem=devices.Items.Cast<OutputDevice>().Single(d=>d.Id=="headphones");
  volume.Value=17;
  check(Save()&&preferences.DeviceProfiles.Count==3&&created.Volume==.17,"Saving creates independent neutral settings");
 }
}
public partial class MainWindow
{
 internal static void VerifyExistingProfileUnchanged(string directory)
 {
  string file=Path.Combine(directory,"library.json");if(!File.Exists(file))throw new Exception("Existing-profile fixture missing");
  var bytes=File.ReadAllBytes(file);var raw=JsonNode.Parse(bytes)!.AsObject();
  var p=Library.Load();string snapshot=JsonSerializer.Serialize(new{p.DeviceProfiles,p.ActiveProfileId,p.ActiveProfileRevision,p.Mode,p.Device,p.Volume,p.EqualizerEnabled,p.EqualizerBands,p.EqualizerPreamp,p.EqualizerStereoWidth,p.ChannelBalance,p.EqualizerPresetName,p.OutputMemories,p.ReplayGainMode});
  DeviceProfile.Initialize(p);
  string after=JsonSerializer.Serialize(new{p.DeviceProfiles,p.ActiveProfileId,p.ActiveProfileRevision,p.Mode,p.Device,p.Volume,p.EqualizerEnabled,p.EqualizerBands,p.EqualizerPreamp,p.EqualizerStereoWidth,p.ChannelBalance,p.EqualizerPresetName,p.OutputMemories,p.ReplayGainMode});
  if(snapshot!=after||!bytes.SequenceEqual(File.ReadAllBytes(file)))throw new Exception("Existing data mutated by profile initialization");
  if(raw["DeviceProfiles"] is JsonArray saved&&!JsonNode.DeepEquals(saved,JsonSerializer.SerializeToNode(p.DeviceProfiles)))throw new Exception("Existing stored device profiles differ");
  File.WriteAllText(Path.Combine(directory,"profile-existing-verification.json"),JsonSerializer.Serialize(new{passed=true,profiles=p.DeviceProfiles.Count,originalSHA256=Convert.ToHexString(SHA256.HashData(bytes)),sameSettings=true,fileUnchanged=true,noPhysicalOutput=true},new JsonSerializerOptions{WriteIndented=true}));
 }
 internal static async Task VerifyNeutralProfilesAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  var file=Path.Combine(directory,"library.json");Check(!File.Exists(file),"Fresh profile starts without settings file");
  var fresh=Library.Load();
  Check(fresh.Mode=="WASAPI Shared"&&fresh.Device==""&&fresh.Volume==.25&&!fresh.EqualizerEnabled&&fresh.EqualizerStereoWidth==1&&fresh.EqualizerBands.All(v=>v==0),"Clean defaults: safe volume, unbound Windows default Shared, flat stereo");
  Check(fresh.Language=="en"&&fresh.DeviceProfiles.Select(x=>x.Name).SequenceEqual(new[]{"Speakers","Headphones"})&&fresh.ActiveProfileId==null,"Two generic English templates, no active profile");
  Check(fresh.DeviceProfiles.All(x=>x.Mode=="WASAPI Shared"&&x.Device==""&&x.DeviceLabel==""&&x.Volume==.25&&!x.EqualizerEnabled&&x.Equalizer.Bands.All(v=>v==0)&&x.Equalizer.StereoWidth==1&&x.PresetName==null&&x.ReplayGainMode=="off"),"Templates have no hardware or personal EQ identity");
  var en=new Preferences{Language="en"};DeviceProfile.SeedDefaults(en);Check(en.DeviceProfiles.Select(x=>x.Name).SequenceEqual(new[]{"Speakers","Headphones"}),"Localized clean labels");
  Check(new Preferences().Volume==1&&new Preferences().Mode=="ASIO"&&new Preferences().Device=="","Internal DSP unit settings unchanged; no personal device");
  var hardware=new[]{new OutputDevice("speakers","QA speakers"),new OutputDevice("default","Windows system default"){IsSystemDefault=true},new OutputDevice("headphones","QA headphones")};
  Check(fresh.DeviceProfiles.All(x=>x.ResolveOutput(hardware)==null),"Unbound templates never choose the wrong physical output");
  var custom=new DeviceProfile{Name="My existing",Device="existing-route",Mode="ASIO",Volume=.13,EqualizerEnabled=true};custom.Equalizer.Bands[0]=2;
  var partial=new Preferences{DeviceProfiles=[custom],ActiveProfileId=custom.Id,Device=custom.Device,Mode=custom.Mode,Volume=custom.Volume};string original=JsonSerializer.Serialize(partial);
  DeviceProfile.Initialize(partial);Check(JsonSerializer.Serialize(partial)==original&&partial.DeviceProfiles.Count==1,"Existing non-Sony profile remains exact, no injected device");
  var empty=new Preferences{DeviceProfiles=[]};DeviceProfile.Initialize(empty);Check(empty.DeviceProfiles.Count==0,"Explicit empty profile list is preserved");
  File.WriteAllText(file,"{\"DeviceProfiles\":[]}");var sparse=Library.Load();Check(sparse.DeviceProfiles.Count==0&&sparse.Mode=="WASAPI Shared"&&sparse.Device==""&&sparse.Volume==.25,"Sparse saved settings preserve empty list and use safe missing-field defaults");var rawPartial=new Preferences{DeviceProfiles=[],Mode="ASIO",Device="legacy-route",Volume=.09};Library.Save(rawPartial);Check(Library.Load().DeviceProfiles.Count==0&&Library.Load().Device=="legacy-route","Saved empty list and legacy route remain");
  // Return to genuine fresh state in this synthetic profile only.
  File.Delete(file);
  var w=new MainWindow(new AudioPlayer((_,_)=>throw new Exception("Unexpected decoder"),_=>throw new Exception("Unexpected physical output")),_=>hardware.ToList()){Opacity=0,ShowInTaskbar=false,ShowActivated=false,Left=-28000,Top=-28000};
  w.timer.Stop();
  try
  {
   w.Show();await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await w.InitializeLibraryAsync([]);
   Check(w.preferences.Device=="default"&&w.preferences.Mode=="WASAPI Shared"&&w.preferences.Volume==.25,"Actual main constructor selects system default, not the first listed hardware or ASIO");
   Check(w.tracks.Count==0&&w.current is null&&!w.audio.IsPlaying,"No startup playback or track decode");
   var menu=w.CreateProfilesMenu();var items=menu.Items.OfType<MenuItem>().ToArray();
   Check(items.Take(2).Select(i=>i.Header).SequenceEqual(new object[]{"Speakers","Headphones"})&&items.Take(2).All(i=>!i.IsChecked),"Actual main-header menu displays neutral names only");
   items.Last().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(w.profilesWindow is {IsVisible:true},"Actual profile menu opens editor");
   var profile=w.preferences.DeviceProfiles[0];
   w.profilesWindow!.VerifyNeutralEditor(profile,directory,Check);
   Check(w.preferences.Device=="default"&&w.preferences.ActiveProfileId==null&&w.preferences.Volume==.25,"Editing and creating profiles does not switch the selected desktop endpoint");
   w.profilesWindow.Close();w.UseProfile(profile);await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(w.preferences.ActiveProfileId==profile.Id&&w.preferences.Device=="speakers"&&w.preferences.Volume==.19&&!w.audio.IsPlaying,"Explicit menu selection sets chosen route without opening output");
   w.SavePreferences();var saved=Library.Load();var ids=saved.DeviceProfiles.Select(x=>x.Id).ToArray();
   Check(saved.DeviceProfiles.Count==3&&saved.DeviceProfiles[0].Name=="My speakers"&&saved.ActiveProfileId==profile.Id,"Custom names, IDs, volume and binding persist");
   DeviceProfile.Initialize(saved);Check(saved.DeviceProfiles.Select(x=>x.Id).SequenceEqual(ids),"Reload does not reseed or duplicate renamed templates");
   var backup=Path.Combine(directory,"profile-backup.json");SettingsBackup.Write(backup,saved);
   var emptied=SettingsBackup.Clone(saved);emptied.DeviceProfiles.Clear();emptied.ActiveProfileId=null;emptied.ActiveProfileRevision=0;
   await w.RestoreSettingsAsync(emptied);Check(w.preferences.DeviceProfiles.Count==0&&Library.Load().DeviceProfiles.Count==0,"Safe restore keeps an intentional empty list, no Sony or templates reapplied");
   await w.RestoreSettingsAsync(SettingsBackup.Read(backup));Check(w.preferences.DeviceProfiles.Select(x=>x.Id).SequenceEqual(ids)&&w.preferences.ActiveProfileId==profile.Id&&w.preferences.Device=="speakers","Restoring backup recovers exact profile IDs, active route and settings");
   var after=Library.Load();Check(!after.AutomaticReleaseCheck&&after.LastNotifiedRelease==""&&after.DeviceProfiles.Count==3,"Updater remains opt-in and unchanged");
  }finally{w.profilesWindow?.Close();w.Close();w.DisposePlayer();}
  File.WriteAllLines(Path.Combine(directory,"neutral-profiles-tests.txt"),checks);
 }
}