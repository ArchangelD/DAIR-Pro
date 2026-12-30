using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
namespace DAIRPro;
public sealed partial class EqualizerWindow : StudioDialog
{
 readonly Preferences preferences;readonly Action changed;readonly Func<(double headroom,long clipped)> meter;
 readonly Action<EqualizerPreset?> preview;readonly Func<double?>? truePeak;
 readonly Slider[] bands=new Slider[18];readonly Slider preamp=new();readonly GainValueBox[] labels=new GainValueBox[19];
 internal readonly Slider balance=new(){Minimum=-100,Maximum=100,Width=190,SmallChange=1,LargeChange=10,IsMoveToPointEnabled=true,ToolTip=Localizer.T("Баланс каналов: ослабляет противоположный канал, без усиления. Работает независимо от EQ; только стерео.")};
 readonly TextBlock balanceLabel=new(){FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
 readonly Slider stereoWidth=new(){Minimum=100,Maximum=125,Width=190,SmallChange=1,LargeChange=5,IsMoveToPointEnabled=true,ToolTip=Localizer.T("100% — исходное стерео; расширение слабее на низких частотах")};
 readonly TextBlock widthLabel=new(){Width=45,FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
 readonly CheckBox enabled=new(){Content=Localizer.T("Включить эквалайзер")},automatic=new(){Content=Localizer.T("Автозапас уровня")};
 readonly PresetPicker presets=new(){Width=370,Margin=new Thickness(0),MaxDropDownHeight=440};
 readonly TextBlock presetHint=new(){Text=Localizer.T("Свои настройки"),Margin=new Thickness(10,7,30,7),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
 readonly TextBox presetName=new(){Width=210,Margin=new Thickness(0,0,8,0),ToolTip=Localizer.T("Название своего пресета")};
 readonly TextBlock status=new(){ToolTip=Localizer.T("True peak: максимальный оценённый уровень после обработки плеера, до Windows и устройства. Сбрасывается при открытии EQ, изменении EQ и перемотке; измеряется только пока открыто это окно. Измеритель не ограничивает сигнал."),FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0)};
 readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(250)};
 Dictionary<string,EqualizerPreset> choices=[];bool updating;string notice="";DateTime noticeUntil;
 public EqualizerWindow(Preferences preferences,Action changed,Func<(double,long)> meter,Action<EqualizerPreset?>? preview=null,Func<double?>? truePeak=null,Action<bool>? measurePeaks=null)
 {
  this.preferences=preferences;this.changed=changed;this.meter=meter;this.preview=preview??(_=>{});this.truePeak=truePeak;measurePeaks?.Invoke(true);
  InitializePresetManagement();
  presets.popup.Opened+=(_,_)=>{if(presets.popup.Child is FrameworkElement popup)MainWindow.AnimatePopup(popup,preferences);};
  Title=Localizer.T("Эквалайзер — D’AIR Pro");Width=975;Height=650;MinWidth=740;MinHeight=575;ResizeMode=ResizeMode.CanResize;
  var surface=new Border{Background=(Brush)FindResource("Bg"),Padding=new Thickness(25)};Content=surface;
  var root=new Grid();surface.Child=root;foreach(var height in new[]{GridLength.Auto,GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto,GridLength.Auto})root.RowDefinitions.Add(new(){Height=height});
  var header=new Grid{Margin=new Thickness(0,0,0,16)};header.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});root.Children.Add(header);
  header.Children.Add(new TextBlock{Text=Localizer.T("Эквалайзер"),FontSize=25});var togglePanel=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(togglePanel,1);header.Children.Add(togglePanel);togglePanel.Children.Add(enabled);automatic.Margin=new Thickness(22,0,0,0);togglePanel.Children.Add(automatic);
  var engine=new TextBlock{Text="FIR · SuperEQ",Margin=new Thickness(16,0,0,0),VerticalAlignment=VerticalAlignment.Center,Foreground=(Brush)FindResource("Muted"),ToolTip=Localizer.Phrase("Графический EQ работает на FIR SuperEQ; параметрический использует точные IIR-фильтры.","Graphic EQ uses SuperEQ FIR; parametric EQ uses precise IIR filters.")};togglePanel.Children.Add(engine);
  var bar=new WrapPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,16)};Grid.SetRow(bar,1);root.Children.Add(bar);
  bar.Children.Add(new TextBlock{Text=Localizer.T("Пресет"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)});var presetBox=new Grid();presetBox.Children.Add(presets);presetBox.Children.Add(presetHint);bar.Children.Add(presetBox);
  bar.Children.Add(Button("Сбросить",ResetPreset,new Thickness(12,0,0,0)));
  bar.Children.Add(Button("Каталог…",()=>OpenCatalog("Все"),new Thickness(8,0,0,0)));
  var favoritesButton=Button("★",()=>OpenCatalog("Избранные"),new Thickness(8,0,0,0));favoritesButton.ToolTip=Localizer.T("Избранные пресеты");bar.Children.Add(favoritesButton);
  var faders=new Grid();Grid.SetRow(faders,2);root.Children.Add(faders);
  for(int i=0;i<19;i++)faders.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  for(int i=0;i<19;i++)
  {
   var strip=new Grid{Margin=new Thickness(2,0,2,0)};Grid.SetColumn(strip,i);faders.Children.Add(strip);
   strip.RowDefinitions.Add(new(){Height=GridLength.Auto});strip.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});strip.RowDefinitions.Add(new(){Height=GridLength.Auto});
   var slider=i==0?preamp:new Slider();if(i>0)bands[i-1]=slider;
   slider.Minimum=-20;slider.Maximum=i==0?0:20;slider.Orientation=Orientation.Vertical;slider.Width=25;slider.IsMoveToPointEnabled=true;slider.Style=(Style)FindResource("EqSlider");slider.SmallChange=.1;slider.LargeChange=1;
   slider.ToolTip=i==0?"Предусиление (дБ)":Equalizer.Frequencies[i-1]+" Гц (дБ)";Grid.SetRow(slider,1);strip.Children.Add(slider);
   labels[i]=new GainValueBox(slider,i==0?"Предусиление":Equalizer.Frequencies[i-1]+" Гц");strip.Children.Add(labels[i]);
   slider.ValueChanged+=(_,_)=>{if(!updating){ForgetPreset();Push();}};
   slider.MouseDoubleClick+=(_,e)=>{slider.Value=0;e.Handled=true;};
   strip.Children.Add(new TextBlock{Text=i==0?"Preamp":FrequencyLabel(Equalizer.Frequencies[i-1]),FontSize=10,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,8,0,0)});Grid.SetRow(strip.Children[^1],2);
  }
  updating=true;InitializeParametricTab(root,faders);updating=false;
  var note=new StackPanel{Margin=new Thickness(0,12,0,15)};Grid.SetRow(note,3);root.Children.Add(note);
  var widthRow=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,5)};note.Children.Add(widthRow);
  widthRow.Children.Add(new TextBlock{Text=Localizer.T("Ширина стерео"),FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,15,0)});widthRow.Children.Add(stereoWidth);widthRow.Children.Add(widthLabel);
  widthRow.Children.Add(new TextBlock{Text=Localizer.T("100% — исходное · только стереозаписи"),FontSize=10,Foreground=(Brush)FindResource("Muted"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)});
  stereoWidth.ValueChanged+=(_,_)=>{widthLabel.Text=$"{stereoWidth.Value:0}%";if(!updating){ForgetPreset();Push();}};
  stereoWidth.MouseDoubleClick+=(_,e)=>{stereoWidth.Value=100;e.Handled=true;};
  var balanceRow=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,7)};note.Children.Add(balanceRow);balanceRow.Children.Add(new TextBlock{Text=Localizer.T("Баланс L / R"),Width=98,FontSize=11,VerticalAlignment=VerticalAlignment.Center});balanceRow.Children.Add(balance);balanceRow.Children.Add(balanceLabel);
  balance.Value=ChannelBalanceControl.Normalize(preferences.ChannelBalance)*100;balanceLabel.Text=ChannelBalanceControl.Label(balance.Value/100);balance.ValueChanged+=(_,_)=>{balanceLabel.Text=ChannelBalanceControl.Label(balance.Value/100);preferences.ChannelBalance=balance.Value/100;changed();};balance.MouseDoubleClick+=(_,e)=>{balance.Value=0;e.Handled=true;};
  var help=new TextBlock{Foreground=(Brush)FindResource("Muted"),FontSize=11,TextWrapping=TextWrapping.Wrap};
  void UpdateHelp()=>help.Text=eqTabs.SelectedIndex==1?Localizer.Phrase("До 12 полос · частота, усиление и Q · пресеты сохраняются в JSON","Up to 12 bands · frequency, gain and Q · presets are saved in JSON"):Localizer.Phrase("18 полос · −20…+20 дБ · нажми на число для ввода · Enter — применить · двойной щелчок по полосе — 0 дБ","18 bands · −20…+20 dB · click a number to edit · Enter to apply · double-click a band for 0 dB");
  UpdateHelp();eqTabs.SelectionChanged+=(_,e)=>{if(e.Source==eqTabs)UpdateHelp();};note.Children.Add(help);note.Children.Add(status);
  var footer=new WrapPanel{Orientation=Orientation.Horizontal};Grid.SetRow(footer,4);root.Children.Add(footer);footer.Children.Add(presetName);
  footer.Children.Add(Button("Сохранить свой",SaveOwn,new Thickness(0,0,8,0)));footer.Children.Add(Button("Удалить",DeleteOwn,new Thickness(0,0,8,0)));footer.Children.Add(Button("Загрузить…",Import,new Thickness(0,0,8,0)));footer.Children.Add(Button("Экспорт…",Export,new Thickness(0)));
  presets.SelectionChanged+=(_,_)=>{presetHint.Visibility=presets.SelectedItem is null?Visibility.Visible:Visibility.Collapsed;if(!updating && presets.SelectedItem is string name && choices.TryGetValue(name,out var preset)){preferences.EqualizerPresetName=name;presetName.Text=name;ApplyPreset(preset);}};
  enabled.Checked+=(_,_)=>Push();enabled.Unchecked+=(_,_)=>Push();automatic.Checked+=(_,_)=>Push();automatic.Unchecked+=(_,_)=>Push();
  updating=true;enabled.IsChecked=preferences.EqualizerEnabled;automatic.IsChecked=preferences.AutoHeadroom;preamp.Value=preferences.EqualizerPreamp;stereoWidth.Value=Equalizer.NormalizeWidth(preferences.EqualizerStereoWidth)*100;widthLabel.Text=$"{stereoWidth.Value:0}%";
  var values=Equalizer.Normalize(preferences.EqualizerBands);for(int i=0;i<18;i++)bands[i].Value=values[i];RefreshChoices();RestorePresetSelection();updating=false;
  timer.Tick+=(_,_)=>RefreshStatus();timer.Start();Closed+=(_,_)=>{timer.Stop();presets.ClosePopup(false);measurePeaks?.Invoke(false);};RefreshStatus();
 }
 static string FrequencyLabel(double hz)=>hz<1000?hz.ToString("0",CultureInfo.InvariantCulture):(hz/1000).ToString("0.##",CultureInfo.InvariantCulture)+"k";
 static Button Button(string text,Action action,Thickness margin){var button=new Button{Content=Localizer.T(text),Padding=new Thickness(12,8,12,8),Margin=margin,Background=new SolidColorBrush(Color.FromRgb(41,41,41))};button.Click+=(_,_)=>action();return button;}
 EqualizerPreset Snapshot()=>new(){Mode=eqTabs.SelectedIndex==1?"parametric":"graphic",ParametricBands=ParametricBand.Normalize(parametricValues),Bands=bands.Select(s=>s.Value).ToArray(),Preamp=preamp.Value,AutoHeadroom=automatic.IsChecked==true,StereoWidth=stereoWidth.Value/100};
 void Push(){if(updating)return;preferences.CompareEngines=false;preferences.CompareGain=1;preferences.Comparison.Active="";var snapshot=Snapshot();if(preferences.EqualizerPresetName is {Length:>0} name && (!choices.TryGetValue(name,out var selected) || !Matches(snapshot,selected)))ForgetPreset();preferences.EqualizerMode=snapshot.Mode;preferences.ParametricBands=snapshot.ParametricBands;preferences.EqualizerBands=snapshot.Bands;preferences.EqualizerPreamp=snapshot.Preamp;preferences.EqualizerStereoWidth=snapshot.StereoWidth;preferences.AutoHeadroom=snapshot.AutoHeadroom;preferences.EqualizerEnabled=enabled.IsChecked==true;changed();RefreshStatus();}
 static bool Matches(EqualizerPreset current,EqualizerPreset candidate)
 {
  var expected=candidate.Copy();return current.Mode==expected.Mode && (current.Mode!="parametric" || ParametricBand.Normalize(current.ParametricBands).SequenceEqual(expected.ParametricBands)) && current.AutoHeadroom==expected.AutoHeadroom && Math.Abs(current.Preamp-expected.Preamp)<1e-7 && Math.Abs(current.StereoWidth-expected.StereoWidth)<1e-7 && current.Bands.Zip(expected.Bands,(a,b)=>Math.Abs(a-b)<1e-7).All(equal=>equal);
 }
 void ForgetPreset(){preferences.EqualizerPresetName="";presets.SelectedIndex=-1;presetHint.Visibility=Visibility.Visible;}
 void RestorePresetSelection()
 {
  var snapshot=Snapshot();var name=preferences.EqualizerPresetName;
  // Older libraries have no stored name; recover it from all preset settings.
  if(name is null)name=choices.FirstOrDefault(pair=>Matches(snapshot,pair.Value)).Key;
  if(name is not null && choices.TryGetValue(name,out var selected) && Matches(snapshot,selected)){preferences.EqualizerPresetName=name;presets.SelectedItem=name;presetName.Text=name;}
  else ForgetPreset();
 }
 void ResetPreset(){updating=true;preferences.HiddenEqualizerPresets.RemoveAll(name=>name=="Ровно");RefreshChoices();preferences.EqualizerPresetName="Ровно";presets.SelectedItem="Ровно";presetName.Text=Localizer.T("Ровно");updating=false;ApplyPreset(new());}
 void ApplyPreset(EqualizerPreset preset)
 {
  var value=preset.Copy();updating=true;parametricValues=value.ParametricBands;BuildParametricRows();eqTabs.SelectedIndex=value.Mode=="parametric"?1:0;for(int i=0;i<18;i++)bands[i].Value=value.Bands[i];preamp.Value=value.Preamp;foreach(var label in labels)label.RefreshValue();stereoWidth.Value=value.StereoWidth*100;automatic.IsChecked=value.AutoHeadroom;enabled.IsChecked=true;updating=false;Push();
 }
 void RefreshChoices(){choices=PresetInventory.Available(preferences);presets.ItemsSource=choices.Keys.ToList();presets.CanRestore=preferences.HiddenEqualizerPresets.Count>0;presets.CanUndoDelete=lastPresetDeletion is not null;}
 void SaveOwn()
 {
  var name=presetName.Text.Trim();if(name.Length==0){Notice("Введи название своего пресета слева внизу.");return;}
  if(Equalizer.Bundled().ContainsKey(name)){Notice("Для своего пресета выбери другое имя.");return;}
  if(lastPresetDeletion?.Name==name)lastPresetDeletion=null;preferences.HiddenEqualizerPresets.RemoveAll(n=>n==name);
  preferences.EqualizerPresets[name]=Snapshot();preferences.EqualizerPresetName=name;updating=true;RefreshChoices();presets.SelectedItem=name;updating=false;changed();Notice("Пресет сохранён: "+name);
 }
 void DeleteOwn()
 {
  var name=presets.SelectedItem??presetName.Text.Trim();if(!DeletePresetNamed(name))Notice("Выбери пресет для удаления в списке.");
 }
 void Import()
 {
  OpenCatalog("Все");
 }
 PresetCatalogWindow? browsingCatalog;
 internal PresetCatalogWindow OpenCatalog(string category,bool hiddenForTest=false)
 {
  if(browsingCatalog is {} existing){existing.ChangeCategory(category);if(!hiddenForTest)existing.Activate();return existing;}
  var catalog=CreateCatalog(category);browsingCatalog=catalog;catalog.Owner=this;
  if(hiddenForTest){catalog.Opacity=0;catalog.ShowActivated=false;catalog.ShowInTaskbar=false;}
  catalog.Closed+=(_,_)=>{browsingCatalog=null;updating=true;RefreshChoices();RestorePresetSelection();updating=false;};
  catalog.Show();return catalog;
 }
 internal PresetCatalogWindow CreateCatalog(string category)=>new(preferences,(name,preset)=>{updating=true;RefreshChoices();preferences.EqualizerPresetName=name;presets.SelectedItem=name;presetName.Text=name;updating=false;ApplyPreset(preset);},changed,category,preview,name=>DeletePresetNamed(name),RefreshAfterCatalogUndo,Snapshot);
 void Export()
 {
  var dialog=new SaveFileDialog{Title=Localizer.T("Экспорт пресета"),Filter="D’AIR Pro — все настройки пресета|*.json|foobar2000 — только 18 полос|*.feq",FileName=string.IsNullOrWhiteSpace(presetName.Text)?"Мой пресет":presetName.Text,AddExtension=true};if(dialog.ShowDialog(this)!=true)return;
  try{Equalizer.Write(dialog.FileName,Snapshot());Notice(Path.GetExtension(dialog.FileName).Equals(".feq",StringComparison.OrdinalIgnoreCase)?"FEQ: только 18 полос. Ширина стерео, предусиление и автозапас сохраняются в JSON.":"Пресет экспортирован.");}catch(Exception ex){Notice("Не удалось сохранить: "+ex.Message);}
 }
 void Notice(string text){notice=text;noticeUntil=DateTime.UtcNow.AddSeconds(5);status.Text=text;}
 void RefreshStatus(){if(DateTime.UtcNow<noticeUntil){status.Text=notice;return;}var (headroom,clipped)=meter();status.Text=Localizer.Language=="en"?(preferences.EqualizerEnabled?$"EQ on · width {stereoWidth.Value:0}% · auto headroom {headroom:0.0} dB"+(clipped>0?$" · clipping: {clipped} samples — reduce preamp":""):"EQ and stereo widening off · settings saved"):(preferences.EqualizerEnabled?$"EQ включён · ширина {stereoWidth.Value:0}% · автозапас {headroom:0.0} дБ"+(clipped>0?$" · перегрузка: {clipped} отсчётов — уменьши предусиление":""):"EQ и расширение стерео выключены · настройки сохранены");if(truePeak is not null){var db=truePeak();status.Text+=Localizer.Phrase(" · True peak после DSP: "," · True peak after DSP: ")+(db is double v?$"{v:0.0} dBTP"+(v>0?Localizer.Phrase(" — возможна перегрузка между отсчётами"," — possible intersample clipping"):""):"—");}}
 internal void Verify(string directory)
 {
  ApplyPreset(Equalizer.BuiltIns()["Мягкий бас"]);presetName.Text=Localizer.T("Проверка");SaveOwn();
  if(!preferences.EqualizerEnabled || preferences.EqualizerBands[0]!=4 || !preferences.EqualizerPresets.ContainsKey("Проверка"))throw new Exception("Equalizer UI preset failed");
  var file=Path.Combine(directory,"ui-preset.feq");Equalizer.Write(file,Snapshot());if(!Equalizer.Read(file).Bands.SequenceEqual(preferences.EqualizerBands))throw new Exception("FEQ UI roundtrip failed");
  RenderPreview(Path.Combine(directory,"equalizer.png"));
  var bundled=Equalizer.Bundled();
  foreach(var pair in bundled.Where(p=>p.Key.StartsWith("foobar · ",StringComparison.Ordinal) || p.Key.StartsWith(Equalizer.PopPrefix,StringComparison.Ordinal) || p.Key.StartsWith(Equalizer.WidePrefix,StringComparison.Ordinal)))
  {
   presets.SelectedItem=pair.Key;
   if(!preferences.EqualizerEnabled || !preferences.EqualizerBands.SequenceEqual(pair.Value.Bands) || preferences.EqualizerPreamp!=pair.Value.Preamp || preferences.AutoHeadroom!=pair.Value.AutoHeadroom || Math.Abs(preferences.EqualizerStereoWidth-pair.Value.StereoWidth)>1e-10)throw new Exception("Bundled preset UI failed: "+pair.Key);
  }
  presets.SelectedItem=BuildFlavor.Personal?"foobar · KEF_Q350_Smooth_Room":"Ровно";
  if(presets.SelectedItem is null)throw new Exception("KEF preset missing");
  noticeUntil=DateTime.MinValue;RefreshStatus();RenderPreview(Path.Combine(directory,"equalizer-bundled.png"));
  presets.SelectedItem=Equalizer.PopPrefix+"драйв";
  noticeUntil=DateTime.MinValue;RefreshStatus();RenderPreview(Path.Combine(directory,"equalizer-pop.png"));
  presets.SelectedItem=Equalizer.WidePrefix+"драйв";
  noticeUntil=DateTime.MinValue;RefreshStatus();RenderPreview(Path.Combine(directory,"equalizer-stereo.png"));
  presetName.Text=Localizer.T("Проверка");SaveOwn();var json=Path.Combine(directory,"ui-stereo.json");Equalizer.Write(json,Snapshot());
  if(Math.Abs(Equalizer.Read(json).StereoWidth-1.1)>1e-10 || Math.Abs(preferences.EqualizerPresets["Проверка"].StereoWidth-1.1)>1e-10)throw new Exception("Stereo preset UI save/export failed");
 }
}
