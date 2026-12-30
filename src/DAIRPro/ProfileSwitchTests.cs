using System.IO;
using System.Text.Json;
using System.Windows;
using NAudio.Wave;
namespace DAIRPro;
public sealed partial class DeviceProfilesWindow
{
 internal static void VerifyProfileEditor(Preferences p,Func<string,List<OutputDevice>> enumerate,string directory,List<string> checks)
 {
  var bathys=p.DeviceProfiles.Single(v=>v.Name=="Focal Bathys");int callbacks=0;
  var window=new DeviceProfilesWindow(p,()=>{},()=>callbacks++,enumerate);
  window.SelectProfile(bathys);
  if(p.Device!="juli" || p.ActiveProfileId==bathys.Id || devicesOf(window)!="bathys")throw new Exception("Editor selection must not switch playback, and must resolve Bathys output");
  checks.Add("editor selection preserves playback and selects the discovered Bathys endpoint");
  window.RenderPreview(Path.Combine(directory,"profile-editor.png"));
  if(!window.Save() || bathys.Device!="bathys" || bathys.DeviceLabel!="Наушники (Focal Bathys)" || bathys.Revision!=1 || callbacks!=0)throw new Exception("Profile save does not persist the selected device independently");
  checks.Add("Save persists endpoint and revision without activating a different profile");window.Close();
  var existing=new DeviceProfile{Name="Existing",Mode="ASIO",Device="juli",Volume=.12};
  var manual=new Preferences{Mode="ASIO",Device="juli",Volume=.12,DeviceProfiles=[existing],ActiveProfileId=existing.Id};int saved=0,activated=0;
  var editor=new DeviceProfilesWindow(manual,()=>{saved++;Library.Save(manual);},()=>activated++,enumerate);
  editor.newProfileButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
  var created=editor.SelectedProfile!;
  if(manual.DeviceProfiles.Count!=1 || ReferenceEquals(existing,created) || editor.volume.Value!=0 || editor.devices.SelectedItem is not null || manual.Device!="juli" || activated!=0)throw new Exception("A new profile must be an unsaved silent draft, without changing playback or selecting an output");
  checks.Add("new profile opens as an unsaved, silent draft without switching output");
  editor.name.Text="";if(editor.Save() || manual.DeviceProfiles.Count!=1 || saved!=0)throw new Exception("A blank name and missing output must not save");
  editor.name.Text="Studio headphones";if(editor.Save() || manual.DeviceProfiles.Count!=1)throw new Exception("An output must be explicitly chosen");
  editor.devices.SelectedItem=editor.devices.Items.Cast<OutputDevice>().Single(d=>d.Id=="bathys");editor.volume.Value=7;editor.eq.IsChecked=true;
  if(!editor.Save() || manual.DeviceProfiles.Count!=2 || manual.Device!="juli" || manual.ActiveProfileId!=existing.Id || activated!=0 || saved!=1)throw new Exception("Saving a new profile must not select it or change playback");
  var stored=Library.Load().DeviceProfiles.Single(d=>d.Id==created.Id);if(stored.Name!="Studio headphones" || stored.Device!="bathys" || stored.Volume!=.07 || !stored.EqualizerEnabled || existing.Volume!=.12)throw new Exception("New profile settings did not persist independently");
  checks.Add("new profile validates input and persists settings without affecting existing profile or playback");
  editor.newProfileButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));editor.name.Text="Draft to discard";editor.Close();
  if(manual.DeviceProfiles.Count!=2 || Library.Load().DeviceProfiles.Any(d=>d.Name=="Draft to discard"))throw new Exception("Closing must discard the unsaved draft");
  checks.Add("closing the editor discards an unsaved new profile");
  var chooseEditor=new DeviceProfilesWindow(manual,()=>Library.Save(manual),()=>activated++,enumerate);chooseEditor.newProfileButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));chooseEditor.name.Text="Explicit choice";chooseEditor.devices.SelectedItem=chooseEditor.devices.Items.Cast<OutputDevice>().Single(d=>d.Id=="bathys");chooseEditor.saveAndSelectButton!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
  if(activated!=1 || manual.DeviceProfiles.Count!=3 || !manual.DeviceProfiles.Any(d=>d.Name=="Explicit choice"))throw new Exception("Save and select must create the profile before activation");chooseEditor.Close();
  checks.Add("Save and select activates only after the new profile is saved");
  static string? devicesOf(DeviceProfilesWindow w)=>(w.devices.SelectedItem as OutputDevice)?.Id;
 }
}
public partial class MainWindow
{
 internal static async Task VerifyProfileSwitchAsync(string directory)
 {
  var checks=new List<string>();void Check(bool b,string label){if(!b)throw new Exception(label);checks.Add(label);}
  OutputDevice juli=new("juli","ESI Juli@"),bathysOutput=new("bathys","Наушники (Focal Bathys)");
  var kef=new DeviceProfile{Name="KEF Q350",Mode="ASIO",Device="juli",Volume=.15};var bathys=new DeviceProfile{Name="Focal Bathys",Volume=.25};
  var sonyOutput=new OutputDevice("sony","Наушники (WH-1000XM6)");
  bool connected=true;List<OutputDevice> Enumerate(string mode)=>mode=="ASIO"?[juli]:connected?[juli,bathysOutput,sonyOutput]:[juli];
  var migration=new Preferences{Mode="ASIO",Device="juli",Volume=.15,DeviceProfiles=[kef,bathys],ActiveProfileId=kef.Id};
  DeviceProfile.Initialize(migration);var sony=new DeviceProfile{Id=DeviceProfile.SonyProfileId,Name="Sony WH-1000XM6",Volume=.2};
  Check(migration.DeviceProfiles.Count==2 && ReferenceEquals(migration.DeviceProfiles[0],kef) && migration.ActiveProfileId==kef.Id && migration.Device=="juli" && migration.Volume==.15,"existing profiles and route preserved without adding Sony");migration.DeviceProfiles.Add(sony);
  Check(sony.Mode=="WASAPI Shared" && sony.Volume==.2 && !sony.EqualizerEnabled && sony.Equalizer.StereoWidth==1,"Sony starts with Shared, independent 20% volume and neutral processing");
  sony.Name="My Sony headphones";sony.Volume=.13;DeviceProfile.Initialize(migration);
  Check(migration.DeviceProfiles.Count==3 && sony.Volume==.13 && sony.Name=="My Sony headphones","renaming and editing the Sony profile does not create duplicates on subsequent launches");
  Check(sony.ResolveOutput([juli,new("xm5","Наушники (WH-1000XM5)")]) is null,"Sony never falls back to speakers or another headphone model");
  Check(sony.ResolveOutput([sonyOutput,new("sony-hfp","Hands-Free WH-1000XM6")])==sonyOutput,"Sony discovers the music output and excludes hands-free");
  Check(sony.ResolveOutput([sonyOutput,new("sony-usb","USB WH-1000XM6")]) is null,"ambiguous Sony outputs require an explicit choice");
  var customSony=new DeviceProfile{Name="Sony 1000 XM6",Device="custom-output",Volume=.09,EqualizerEnabled=true};var customPrefs=new Preferences{DeviceProfiles=[customSony]};DeviceProfile.Initialize(customPrefs);
  Check(customPrefs.DeviceProfiles.Count==1 && ReferenceEquals(customPrefs.DeviceProfiles[0],customSony) && customSony.Volume==.09 && customSony.Device=="custom-output" && customSony.EqualizerEnabled,"existing user Sony settings are preserved instead of adding a duplicate");
  Check(bathys.ResolveOutput([juli]) is null,"unbound Bathys never falls back to speakers or the Windows default");
  Check(bathys.ResolveOutput([bathysOutput,new("bt2","USB Focal Bathys")]) is null,"ambiguous Bathys outputs require an explicit choice");
  Check(bathys.ResolveOutput([bathysOutput,new("hfp","Hands-Free Focal Bathys")])==bathysOutput,"legacy empty Bathys binding discovers the music output and excludes hands-free");
  Check(bathys.ResolveOutput([new("hfp","Focal Bathys HFP"),new("hsp","Focal Bathys HSP")]) is null,"Bathys discovery excludes headset protocols even without a Hands-Free label");
  Check(sony.ResolveOutput([new("hfp","WH-1000XM6 HFP"),new("hsp","WH-1000XM6 HSP")]) is null,"Sony discovery excludes headset protocols even without a Hands-Free label");
  var p=new Preferences{Mode="ASIO",Device="juli",Volume=.15,DeviceProfiles=[kef,bathys,sony],ActiveProfileId=kef.Id,Gapless=false};
  DeviceProfilesWindow.VerifyProfileEditor(p,Enumerate,directory,checks);bathys.Device="";bathys.DeviceLabel="";bathys.Revision=0;
  Library.Save(p);var format=new WaveFormat(48000,24,2);var bytes=new byte[format.AverageBytesPerSecond];string file=Path.Combine(directory,"track.wav");using(var writer=new WaveFileWriter(file,format))writer.Write(bytes,0,bytes.Length);
  CollectionOutput? output=null;string startedDevice="",startedMode="";MainWindow? ui=null;
  ui=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(bytes,format)),source=>{startedDevice=ui!.preferences.Device;startedMode=ui.preferences.Mode;return output=new(source);}),Enumerate){Opacity=0,ShowInTaskbar=false,ShowActivated=false};ui.timer.Stop();
  try
  {
   ui.Show();await ui.InitializeLibraryAsync([file]);await ui.StartTrackAsync(ui.tracks[0],true);var track=ui.current;var oldOutput=output!;
   bathys=ui.preferences.DeviceProfiles.Single(v=>v.Name=="Focal Bathys");kef=ui.preferences.DeviceProfiles.Single(v=>v.Name=="KEF Q350");
   bathys.EqualizerEnabled=true;bathys.PresetName="Bathys test";bathys.Equalizer.Bands[0]=-2.5;bathys.Equalizer.StereoWidth=1.1;bathys.ChannelBalance=.2;bathys.ReplayGainMode="album";bathys.Revision++;
   ui.audio.Seek(.4,ui.preferences);ui.UseProfile(bathys);
   Check(ui.preferences.Device=="bathys" && ui.preferences.Mode=="WASAPI Shared" && ui.preferences.ActiveProfileId==bathys.Id && bathys.Device=="bathys","selecting legacy Bathys binds and saves its actual output");
   Check(oldOutput.Stops>0 && ui.audio.IsPaused && ui.current==track && Math.Abs(ui.audio.Position-.4)<.001 && !track!.IsPlaying,"profile change releases speakers and preserves the current track and position on pause");
   Check(ui.FooterDevice.Text.Contains("Bathys") && ui.OutputNameText.Text.Contains("Bathys") && !ui.OutputNameText.Text.Contains("Juli"),"paused labels show the selected Bathys rather than the previous speaker route");
   ui.audio.Resume(ui.preferences);Check(startedDevice=="bathys" && startedMode=="WASAPI Shared" && ui.audio.IsPlaying,"Play builds the selected Bathys output instead of reusing the speaker output");
   Check(ui.preferences.EqualizerEnabled && ui.preferences.EqualizerBands[0]==-2.5 && ui.preferences.EqualizerStereoWidth==1.1 && ui.preferences.ChannelBalance==.2 && ui.preferences.ReplayGainMode=="album","Bathys restores independent EQ, stereo width, channel balance and album ReplayGain");
   ui.UseProfile(kef);Check(ui.preferences.Device=="juli" && ui.preferences.Mode=="ASIO" && ui.preferences.Volume==.15,"returning to KEF restores its output and independent volume");
   Check(!ui.preferences.EqualizerEnabled && ui.preferences.ChannelBalance==0 && ui.preferences.ReplayGainMode=="off","returning to KEF does not inherit headphone processing");
   ui.UpdateOutputLabels();Check(ui.StatusText.Text.Contains("выход —") && ui.FooterDevice.Text=="ESI Juli@","a released output does not report the previous device format as the new ASIO format");
   bathys.Revision++;bathys.Volume=.08;ui.UseProfile(bathys);Check(ui.preferences.Volume==.08,"edited profile settings override a snapshot from its previous revision");
   Check(Library.Load().DeviceProfiles.Single(v=>v.Name=="Focal Bathys").Device=="bathys","the resolved Bluetooth endpoint survives saving and reopening");
   ui.audio.Resume(ui.preferences);connected=false;var unavailableOutput=output!;
   ui.profilesWindow=new(ui.preferences,()=>{},()=>{},Enumerate){Owner=ui,Opacity=0,ShowInTaskbar=false};ui.UseProfile(bathys);
   Check(ui.audio.IsPaused && unavailableOutput.Stops>0 && ui.StatusText.Text.Contains("выход недоступен") && ui.profilesWindow.SelectedProfile?.Id==bathys.Id,"unavailable profile pauses playback and opens that profile for editing without a speaker fallback");
   ui.profilesWindow.Close();ui.RenderPreview(Path.Combine(directory,"profile-unavailable.png"),1140,790);
   var stale=new DeviceProfile{Name="Focal Bathys",Device="old-id",DeviceLabel=bathysOutput.Label};Check(stale.ResolveOutput([juli,bathysOutput])==bathysOutput,"a renewed endpoint ID resolves only by the saved exact device name");
   // Exercise the actual menu activation/resume handlers with a Sony music endpoint.
   sony=ui.preferences.DeviceProfiles.Single(v=>v.Id==DeviceProfile.SonyProfileId);
   connected=true;
   ui.UseProfile(sony);
   Check(ui.preferences.Device=="sony" && ui.preferences.Mode=="WASAPI Shared" && ui.preferences.ActiveProfileId==sony.Id && ui.audio.IsPaused && ui.FooterDevice.Text.Contains("WH-1000XM6"),"Sony activation binds its own endpoint and updates the paused output label");
   ui.audio.Resume(ui.preferences);Check(startedDevice=="sony" && startedMode=="WASAPI Shared" && ui.audio.IsPlaying,"Play uses the selected Sony output");
  }
  finally{ui.Close();}
  File.WriteAllText(Path.Combine(directory,"profile-switch.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,availableOutputs=AudioPlayer.Devices("WASAPI Shared"),scope="Actual WPF profile handlers, pause/release/resume and endpoint selection using an in-memory audio output. Available physical endpoints are enumerated only; no hardware playback."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
