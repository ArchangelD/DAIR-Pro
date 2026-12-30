using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.ObjectModel;
namespace DAIRPro;

public sealed class DeviceProfile
{
 internal const string SonyProfileId="sony-wh1000xm6";
 public string Id {get;set;}=Guid.NewGuid().ToString("N");
 public string Name {get;set;}="";
 public string Mode {get;set;}="WASAPI Shared";
 public string Device {get;set;}="";
 public string DeviceLabel {get;set;}="";
 public int Revision {get;set;}
 public int ChannelOffset {get;set;}
 public double Volume {get;set;}=.25;
 public double ChannelBalance {get;set;}
 public bool EqualizerEnabled {get;set;}
 public string? PresetName {get;set;}
 public EqualizerPreset Equalizer {get;set;}=new();
 public string ReplayGainMode {get;set;}="off";
 public bool ReplayGainPreventClipping {get;set;}=true; public bool ReplayGainAnalyzeMissing {get;set;}
 public override string ToString()=>Name;
 internal OutputDevice? ResolveOutput(IReadOnlyList<OutputDevice> available)
 {
  var exact=available.FirstOrDefault(d=>d.Id==Device);if(exact is not null)return exact;
  var matches=available.Where(d=>DeviceLabel.Length>0 && d.Label.Equals(DeviceLabel,StringComparison.OrdinalIgnoreCase)).ToArray();
  if(matches.Length==1)return matches[0];
  if(Device.Length==0 && (Name.Equals("Focal Bathys",StringComparison.OrdinalIgnoreCase) || Name.Equals("Bathys",StringComparison.OrdinalIgnoreCase)))
  {
   matches=available.Where(d=>d.Label.Contains("Bathys",StringComparison.OrdinalIgnoreCase) && IsMusicEndpoint(d.Label)).ToArray();
   if(matches.Length==1)return matches[0];
  }
  if(Device.Length==0 && (Id==SonyProfileId || IsSonyName(Name)))
  {
   matches=available.Where(d=>CompactName(d.Label).Contains("WH1000XM6",StringComparison.OrdinalIgnoreCase)
    && IsMusicEndpoint(d.Label)
    && !d.Label.Contains("HFP",StringComparison.OrdinalIgnoreCase) && !d.Label.Contains("HSP",StringComparison.OrdinalIgnoreCase)).ToArray();
   if(matches.Length==1)return matches[0];
  }
  return null;
 }
 internal static bool IsMusicEndpoint(string label)=>!new[]{"Hands","Гарнитура","HFP","HSP"}.Any(s=>label.Contains(s,StringComparison.OrdinalIgnoreCase));
 static string CompactName(string value)=>new(value.Where(char.IsLetterOrDigit).ToArray());
 static bool IsSonyName(string value)=>CompactName(value).ToUpperInvariant() is "SONYWH1000XM6" or "SONY1000XM6" or "WH1000XM6";
 public static EqualizerPreset Snapshot(Preferences p)=>new(){Mode=p.EqualizerMode,ParametricBands=ParametricBand.Normalize(p.ParametricBands),Bands=DAIRPro.Equalizer.Normalize(p.EqualizerBands),Preamp=p.EqualizerPreamp,AutoHeadroom=p.AutoHeadroom,StereoWidth=p.EqualizerStereoWidth};
 public void Capture(Preferences p){Mode=p.Mode;Device=p.Device;ChannelOffset=p.ChannelOffset;Volume=p.Volume;ChannelBalance=p.ChannelBalance;EqualizerEnabled=p.EqualizerEnabled;PresetName=p.EqualizerPresetName;Equalizer=Snapshot(p).Copy();ReplayGainMode=p.ReplayGainMode;ReplayGainPreventClipping=p.ReplayGainPreventClipping;ReplayGainAnalyzeMissing=p.ReplayGainAnalyzeMissing;}
 public void Apply(Preferences p)
 {
  var eq=Equalizer.Copy();p.Mode=Mode;p.Device=Device;p.ChannelOffset=ChannelOffset;p.Volume=Math.Clamp(double.IsFinite(Volume)?Volume:.25,0,1);p.ChannelBalance=ChannelBalanceControl.Normalize(ChannelBalance);p.EqualizerEnabled=EqualizerEnabled;p.EqualizerPresetName=PresetName;p.EqualizerMode=eq.Mode;p.ParametricBands=eq.ParametricBands;p.EqualizerBands=eq.Bands;p.EqualizerPreamp=eq.Preamp;p.EqualizerStereoWidth=eq.StereoWidth;p.AutoHeadroom=eq.AutoHeadroom;p.ActiveProfileId=Id;p.ActiveProfileRevision=Revision;p.CompareGain=1;p.Comparison.Active="";p.ReplayGainMode=DAIRPro.ReplayGain.NormalizeMode(ReplayGainMode);p.ReplayGainPreventClipping=ReplayGainPreventClipping;p.ReplayGainAnalyzeMissing=ReplayGainAnalyzeMissing;
 }
 public static void Initialize(Preferences p){p.DeviceProfiles??=[];p.Comparison??=new();}
 internal static void SeedDefaults(Preferences p)
 {
  Initialize(p);if(p.DeviceProfiles.Count!=0)return;
  bool en=Localizer.Normalize(p.Language)=="en";
  p.DeviceProfiles.Add(new(){Name=en?"Speakers":"Колонки",Mode="WASAPI Shared",Volume=.25});
  p.DeviceProfiles.Add(new(){Name=en?"Headphones":"Наушники",Mode="WASAPI Shared",Volume=.25});
 }
}
public sealed partial class DeviceProfilesWindow : StudioDialog
{
 readonly Preferences preferences;readonly Action changed,selected;readonly ListBox list=new(){MinWidth=150,Background=Brushes.Transparent,BorderThickness=new Thickness(0)};
 readonly ObservableCollection<DeviceProfile> displayedProfiles;
 DeviceProfile? draft;
 readonly Button newProfileButton=new(){Padding=new Thickness(9,7,9,7),Margin=new Thickness(0,0,0,12),HorizontalContentAlignment=HorizontalAlignment.Left};
 Button? saveAndSelectButton;
 readonly ComboBox modes=new(),devices=new(),presets=new(),channels=new();readonly TextBox name=new();readonly Slider volume=new(){Minimum=0,Maximum=100,IsMoveToPointEnabled=true};readonly CheckBox eq=new(){Content=Localizer.T("Включить EQ профиля")};readonly TextBlock hint=new(){TextWrapping=TextWrapping.Wrap,FontSize=11};bool loading;
 public DeviceProfile? SelectedProfile=>list.SelectedItem as DeviceProfile;
 readonly Func<string,List<OutputDevice>> enumerate;
 internal void SelectProfile(DeviceProfile profile)=>list.SelectedItem=profile;
 public DeviceProfilesWindow(Preferences p,Action changed,Action selected,Func<string,List<OutputDevice>>? enumerate=null)
 {
  preferences=p;this.changed=changed;this.selected=selected;this.enumerate=enumerate??AudioPlayer.Devices;displayedProfiles=new(p.DeviceProfiles);Title=Localizer.T("Профили устройств — D’AIR Pro");Width=880;Height=680;MinWidth=600;MinHeight=560;CompactSettings.Apply(this);
  var surface=new Border{Padding=new Thickness(22),Background=(Brush)FindResource("Bg")};var root=new Grid();surface.Child=root;Content=surface;
  root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});root.RowDefinitions.Add(new(){Height=GridLength.Auto});
  root.Children.Add(new TextBlock{Text=Localizer.T("Профили устройств"),FontSize=25,Margin=new Thickness(0,0,0,14)});
  var body=new Grid();Grid.SetRow(body,1);root.Children.Add(body);body.ColumnDefinitions.Add(new(){Width=new GridLength(180)});body.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  var profileColumn=new DockPanel();body.Children.Add(profileColumn);newProfileButton.Content=Localizer.Phrase("+ Новый профиль","+ New profile");newProfileButton.ToolTip=Localizer.Phrase("Создать профиль вручную","Create a profile manually");DockPanel.SetDock(newProfileButton,Dock.Top);profileColumn.Children.Add(newProfileButton);profileColumn.Children.Add(list);var divider=new Border{Width=1,Background=(Brush)FindResource("Line"),HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,0,-10,0),IsHitTestVisible=false};body.Children.Add(divider);newProfileButton.Click+=(_,_)=>BeginNewProfile();
  var form=new StackPanel{Margin=new Thickness(20,0,0,0)};var scroll=new ScrollViewer{Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};Grid.SetColumn(scroll,1);body.Children.Add(scroll);
  form.Children.Add(new TextBlock{Text=Localizer.T("Выбор слева открывает редактирование. Для переключения звука нажми «Сохранить и выбрать»."),TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=(Brush)FindResource("Muted"),Margin=new Thickness(0,0,0,12)});
  void Field(string label,UIElement element){form.Children.Add(new TextBlock{Text=Localizer.T(label),FontSize=11,Margin=new Thickness(0,6,0,0)});form.Children.Add(element);}
  Field("Название",name);Field("Режим",modes);Field("Выход",devices);Field("Каналы ASIO",channels);Field("Громкость",volume);CompactSettings.Slider(volume,Localizer.T("Громкость"),true);Field("Пресет EQ",presets);form.Children.Add(eq);form.Children.Add(hint);
  modes.ItemsSource=new[]{"ASIO","WASAPI Shared","WASAPI Exclusive"};channels.ItemsSource=new[]{"1–2","3–4"};presets.ItemsSource=Equalizer.Bundled().Keys.Concat(p.EqualizerPresets.Keys).Distinct().ToList();
  modes.SelectionChanged+=(_,_)=>{if(!loading)LoadDevices((list.SelectedItem as DeviceProfile)?.Device??"");};
  devices.SelectionChanged+=(_,_)=>{if(!loading)hint.Text=devices.SelectedItem is null?Localizer.Phrase("Выбери доступный выход.","Select an available output."):Localizer.Phrase("Выход выбран для профиля. Нажми «Сохранить и выбрать» для переключения.","Output selected for this profile. Press “Save and select” to switch.");};
  list.ItemsSource=displayedProfiles;list.SelectionChanged+=(_,_)=>LoadProfile();list.SelectedItem=p.DeviceProfiles.FirstOrDefault(v=>v.Id==p.ActiveProfileId)??p.DeviceProfiles.FirstOrDefault();
  SettingsNavigation.Cardify(form);SettingsNavigation.ApplyList(list);
   var buttons=new WrapPanel{Margin=new Thickness(0,20,0,0)};Grid.SetRow(buttons,2);root.Children.Add(buttons);
  AddButton(buttons,"Сохранить",Save);saveAndSelectButton=AddButton(buttons,"Сохранить и выбрать",()=>{if(Save())this.selected();});AddButton(buttons,"Из текущих настроек",()=>{if(list.SelectedItem is DeviceProfile profile){profile.Capture(p);profile.Revision++;LoadProfile();if(!ReferenceEquals(profile,draft))changed();}});
 }
 void BeginNewProfile()
 {
  if(draft is null){draft=new DeviceProfile{Name=Localizer.Phrase("Новый профиль","New profile"),Mode="WASAPI Shared",Device="",Volume=0};displayedProfiles.Add(draft);}
  bool alreadySelected=ReferenceEquals(list.SelectedItem,draft);list.SelectedItem=draft;
  if(!alreadySelected){hint.Text=Localizer.Phrase("Укажи название и выбери выход, затем сохрани профиль.","Enter a name and choose an output, then save the profile.");name.Focus();name.SelectAll();}
 }
 static Button AddButton(Panel panel,string text,Func<bool> action){var b=new Button{Content=Localizer.T(text),Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,0,8,0),Background=new SolidColorBrush(Color.FromRgb(40,40,40))};b.Click+=(_,_)=>action();panel.Children.Add(b);return b;}
 static Button AddButton(Panel panel,string text,Action action)=>AddButton(panel,text,()=>{action();return true;});
 void LoadDevices(string previous)
 {
  try{var items=enumerate((string)modes.SelectedItem);devices.ItemsSource=items;devices.SelectedItem=items.FirstOrDefault(d=>d.Id==previous)??(list.SelectedItem is DeviceProfile profile && profile.Mode==(string)modes.SelectedItem?profile.ResolveOutput(items):null);channels.IsEnabled=(string)modes.SelectedItem=="ASIO";hint.Text=devices.SelectedItem is null?Localizer.Phrase("Выбери выход. Устройство может быть отключено.","Select an output. The device may be disconnected."):Localizer.Phrase("Профиль переключается с паузой. Воспроизведение продолжится по нажатию Play.","Switching profiles pauses playback. Press Play to continue.");}
  catch(Exception ex){hint.Text=ex.Message;}
 }
 void LoadProfile()
 {
  if(list.SelectedItem is not DeviceProfile p)return;loading=true;name.Text=p.Name;modes.SelectedItem=p.Mode;LoadDevices(p.Device);channels.SelectedIndex=p.ChannelOffset==2?1:0;volume.Value=p.Volume*100;presets.SelectedItem=p.PresetName;eq.IsChecked=p.EqualizerEnabled;loading=false;
 }
 bool Save()
 {
  if(list.SelectedItem is not DeviceProfile p || devices.SelectedItem is not OutputDevice d || string.IsNullOrWhiteSpace(name.Text)){hint.Text=Localizer.T("Укажи название и доступный выход.");return false;}
  p.Name=name.Text.Trim();p.Mode=(string)modes.SelectedItem;p.Device=d.Id;p.DeviceLabel=d.Label;p.Revision++;p.ChannelOffset=channels.SelectedIndex==1?2:0;p.Volume=volume.Value/100;p.EqualizerEnabled=eq.IsChecked==true;
  var choices=Equalizer.Bundled();foreach(var pair in preferences.EqualizerPresets)choices[pair.Key]=pair.Value;
  if(presets.SelectedItem is string preset && choices.TryGetValue(preset,out var value)){p.PresetName=preset;p.Equalizer=value.Copy();}
  if(ReferenceEquals(p,draft)){preferences.DeviceProfiles.Add(p);draft=null;}
  list.Items.Refresh();changed();hint.Text=Localizer.T("Профиль сохранён: ")+p.Name;return true;
 }
}
