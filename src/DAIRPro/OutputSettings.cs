using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;
public sealed class OutputSettings : StudioDialog
{
 readonly ComboBox modes=new(),devices=new(),channels=new(),replay=new(),language=new();
 public string InterfaceLanguage=>language.SelectedIndex==1?"en":"ru";
 internal readonly ComboBox MultichannelChoice=new();
 public string MultichannelMode=>MultichannelChoice.SelectedIndex switch{1=>"stereo",2=>"native",_=>"auto"};
 readonly CheckBox peak=new(){Content=Localizer.T("Предотвращать перегрузку по пику")},remember=new(){Content=Localizer.T("Запоминать настройки каждого выхода")};
 readonly TextBlock hint=new(){TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,4,0,12)};
 readonly CheckBox analyzeMissing=new(){Content=Localizer.T("Анализировать записи без тегов")};readonly ComboBox sleepChoice=new();
 readonly Preferences current;bool loading;
 internal Button EmbedButton {get;private set;}=null!;
 internal Button BulkButton {get;private set;}=null!;internal Button LrcExportButton {get;private set;}=null!;
 readonly CheckBox autoFindLyrics=new(); public bool AutoFindLyrics=>autoFindLyrics.IsChecked==true;
 readonly ComboBox transition=new(),crossfadeLength=new(),lyricsStorage=new();
 public string LyricsStorage=>lyricsStorage.SelectedIndex switch{1=>"cache",2=>"tag",_=>"sidecar"};
 public string TrackTransition=>transition.SelectedIndex switch{1=>"crossfade",2=>"automix",_=>"off"};
 public int CrossfadeSeconds=>crossfadeLength.SelectedItem is int n?n:6;
 public string Mode=>(string)modes.SelectedItem;
 public string Device=>(devices.SelectedItem as OutputDevice)?.Id??"";
 public int ChannelOffset=>channels.SelectedIndex==1?2:0;
 public string ReplayGainMode=>replay.SelectedIndex switch{1=>"track",2=>"album",_=>"off"};
 public bool PreventClipping=>peak.IsChecked==true;
 public bool RememberSettings=>remember.IsChecked==true;
 public bool AnalyzeMissing=>analyzeMissing.IsChecked==true;
 public string SleepMode=>sleepChoice.SelectedIndex switch{1=>"30",2=>"60",3=>"end",_=>"off"};
 public bool RestartSleep {get;private set;}
 public OutputSettings(Preferences current,string sleepMode="off",Func<Action<string>,Task>? analyze=null,string sleepStatus="",Action<Window>? diagnostics=null,Action<Window>? bulkLyrics=null,Action<Window>? embedLyrics=null,Action<Window>? checkUpdates=null,Func<FrameworkElement>? networkPanel=null,Action<Window>? exportLrc=null,Action? automaticUpdatesChanged=null)
 {
  this.current=current;Title=Localizer.Phrase("Воспроизведение — D’AIR Pro","Playback — D’AIR Pro");Width=940;Height=730;MinWidth=450;MinHeight=520;CompactSettings.Apply(this);
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  MaxHeight=Math.Max(MinHeight,SystemParameters.WorkArea.Height*.94);Height=Math.Min(730,MaxHeight);
  var surface=new Border{Background=(System.Windows.Media.Brush)FindResource("Bg"),Padding=new Thickness(0,0,18,0)};var shell=new DockPanel();surface.Child=shell;Content=surface;
  
  var footer=new DockPanel{Margin=new(16,12,0,12)};DockPanel.SetDock(footer,Dock.Bottom);shell.Children.Add(footer);
  var apply=new Button{Content=Localizer.T("Применить"),HorizontalAlignment=HorizontalAlignment.Right,Padding=new Thickness(20,10,20,10),Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(95,99,140,188))};DockPanel.SetDock(apply,Dock.Right);footer.Children.Add(apply);
  if(diagnostics is not null){var button=new Button{Content=Localizer.T("Диагностика звука…"),Padding=new(12,10,12,10),HorizontalAlignment=HorizontalAlignment.Left};button.Click+=(_,_)=>diagnostics(this);footer.Children.Add(button);}
  var tabs=new TabControl{Background=System.Windows.Media.Brushes.Transparent,BorderThickness=new Thickness(0)};SettingsNavigation.ApplyTabs(tabs);shell.Children.Add(tabs);
  if(networkPanel!=null)Loaded+=(_,_)=>{if(!tabs.Items.OfType<TabItem>().Any(t=>Equals(t.Tag,"lan"))){var tab=new TabItem{Tag="lan",Header=Localizer.Phrase("Домашняя сеть","Home network")};tabs.SelectionChanged+=(_,_)=>{if(tab.IsSelected && tab.Content==null)tab.Content=networkPanel();};tabs.Items.Add(tab);}};var updatePanel=ReleaseUpdateUi.Settings(current,automaticUpdatesChanged,checkUpdates==null?null:()=>checkUpdates(this));var updatesTab=new TabItem{Tag="about",Header=Localizer.Phrase("О программе","About"),Content=updatePanel};Loaded+=(_,_)=>{if(!tabs.Items.Contains(updatesTab))tabs.Items.Add(updatesTab);};
  var layout=new StackPanel{Margin=new Thickness(0,15,0,0)};tabs.Items.Add(new TabItem{Header=Localizer.T("Выход"),Content=new ScrollViewer{Content=layout,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
  var routing=CompactSettings.Columns(layout,540);CompactSettings.Heading(routing.Left,Localizer.Phrase("Выход звука","Audio output"));
  routing.Left.Children.Add(new TextBlock{Text=Localizer.T("Режим")});routing.Left.Children.Add(modes);
  modes.ItemsSource=new[]{"ASIO","WASAPI Exclusive","WASAPI Shared"};
  routing.Left.Children.Add(new TextBlock{Text=Localizer.T("Устройство")});routing.Left.Children.Add(devices);
  routing.Left.Children.Add(new TextBlock{Text=Localizer.T("Первый канал ASIO")});routing.Left.Children.Add(channels);
  channels.ItemsSource=new[]{Localizer.T("С канала 1 · у Juli@ аналоговые выходы"),Localizer.T("С канала 3 · у Juli@ цифровые выходы")};channels.SelectedIndex=current.ChannelOffset==2?1:0;
  routing.Left.Children.Add(hint);remember.IsChecked=current.RememberOutputSettings;routing.Left.Children.Add(remember);
  CompactSettings.Heading(routing.Right,Localizer.Phrase("Каналы","Channels"));
  routing.Right.Children.Add(new TextBlock{Text=Localizer.T("Многоканальные записи · 5.1 / 7.1"),TextWrapping=TextWrapping.Wrap,Margin=new(0,2,0,0)});
  MultichannelChoice.ItemsSource=new[]{Localizer.T("Авто · по числу каналов выхода"),Localizer.T("Стерео · сведение"),Localizer.T("Многоканальный · без сведения")};MultichannelChoice.SelectedIndex=ChannelLayout.Mode(current.MultichannelMode) switch{"stereo"=>1,"native"=>2,_=>0};routing.Right.Children.Add(MultichannelChoice);
  routing.Right.Children.Add(new TextBlock{Text=Localizer.T("Для 5.1 нужны шесть каналов устройства и соответствующая акустика. В Авто двухканальный выход получает стерео со сведением центра, тылов и LFE. Для ASIO порядок выходов: L, R, C, LFE, тыл L, тыл R; каналы должны быть настроены в драйвере. Частота записи сохраняется."),FontSize=11,TextWrapping=TextWrapping.Wrap,Foreground=(System.Windows.Media.Brush)FindResource("Muted"),Margin=new(0,7,0,0)});
  var gainLayout=new StackPanel{Margin=new Thickness(0,15,0,0)};tabs.Items.Add(new TabItem{Header="ReplayGain",Content=new ScrollViewer{Content=gainLayout,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
  gainLayout.Children.Add(new TextBlock{Text=Localizer.T("Выравнивание громкости"),FontSize=16,Margin=new Thickness(0,0,0,7)});
  replay.ItemsSource=new[]{Localizer.T("Выключен"),Localizer.T("По треку"),Localizer.T("По альбому")};SetReplay(current.ReplayGainMode,current.ReplayGainPreventClipping,current.ReplayGainAnalyzeMissing);gainLayout.Children.Add(replay);gainLayout.Children.Add(peak);gainLayout.Children.Add(analyzeMissing);
  replay.SelectionChanged+=(_,_)=>peak.IsEnabled=replay.SelectedIndex>0;peak.IsEnabled=replay.SelectedIndex>0;
  gainLayout.Children.Add(new TextBlock{Text=Localizer.T("Теги имеют приоритет. Если тегов нет, можно использовать анализ из кэша. Целевой уровень анализа −18 LUFS; для тишины усиление не применяется. Альбомный анализ учитывает доступные треки альбома в текущем списке. Пик анализа учитывает пики между отсчётами (true peak). Защита применяется к уровню ReplayGain до EQ. Музыкальные файлы не меняются."),FontSize=11,Foreground=(System.Windows.Media.Brush)FindResource("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,12)});
  var scan=new Button{Content=Localizer.T("Анализировать текущий список"),Padding=new Thickness(12,9,12,9),HorizontalAlignment=HorizontalAlignment.Left,IsEnabled=analyze is not null};gainLayout.Children.Add(scan);var progress=new TextBlock{FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)};gainLayout.Children.Add(progress);
  scan.Click+=async(_,_)=>{scan.IsEnabled=false;try{if(analyze is not null)await analyze(text=>progress.Text=text);}finally{scan.IsEnabled=true;}};
  var mixLayout=new StackPanel{Margin=new(0,15,0,0)};
  tabs.Items.Add(new TabItem{Header=Localizer.Phrase("Переходы","Transitions"),Content=new ScrollViewer{Content=mixLayout,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
  mixLayout.Children.Add(new TextBlock{Text=Localizer.Phrase("Переход между треками","Track transition"),FontSize=16});
  transition.ItemsSource=new[]{Localizer.Phrase("Выключен","Off"),Localizer.Phrase("Кроссфейд","Crossfade"),"AutoMix"};
  transition.SelectedIndex=current.TrackTransition switch{"crossfade"=>1,"automix"=>2,_=>0};mixLayout.Children.Add(transition);
  mixLayout.Children.Add(new TextBlock{Text=Localizer.Phrase("Длительность кроссфейда (секунды)","Crossfade duration (seconds)"),Margin=new(0,8,0,0)});
  crossfadeLength.ItemsSource=Enumerable.Range(1,12).ToArray();crossfadeLength.SelectedItem=Math.Clamp(current.CrossfadeSeconds,1,12);
  void RefreshMix(){crossfadeLength.IsEnabled=transition.SelectedIndex>0;}
  transition.SelectionChanged+=(_,_)=>RefreshMix();RefreshMix();mixLayout.Children.Add(crossfadeLength);
  mixLayout.Children.Add(new TextBlock{Text=Localizer.Phrase("AutoMix старается совместить ритм в конце и начале двух треков. Если ритм не определяется, будет обычный кроссфейд. Работает при автоматической смене совместимых стереотреков в WASAPI Shared. ASIO, Exclusive и CUE не меняются.","AutoMix tries to align rhythmic accents near the transition. When it cannot find a rhythm, it uses a regular crossfade. Applies to automatic transitions between compatible stereo tracks in WASAPI Shared only. ASIO, Exclusive and CUE playback are unchanged."),TextWrapping=TextWrapping.Wrap,Margin=new(0,10,0,0)});
  var lyricLayout=new StackPanel{Margin=new(0,15,0,0)};
  tabs.Items.Add(new TabItem{Header=Localizer.Phrase("Тексты песен","Lyrics"),Content=new ScrollViewer{Content=lyricLayout,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
  lyricLayout.Children.Add(new TextBlock{Text=Localizer.Phrase("Куда сохранять текст","Save lyrics to"),FontSize=16,Margin=new(0,0,0,8)});
  lyricsStorage.ItemsSource=new[]{Localizer.Phrase("Рядом с треком (.lrc / .txt)","Beside the track (.lrc / .txt)"),Localizer.Phrase("Только в базе D’AIR Pro","D’AIR Pro only"),Localizer.Phrase("Встроенный тег (с подтверждением)","Embedded tag (with confirmation)")};
  lyricsStorage.SelectedIndex=current.LyricsStorage switch{"cache"=>1,"tag"=>2,_=>0};lyricLayout.Children.Add(lyricsStorage);autoFindLyrics.Content=Localizer.Phrase("Автопоиск текста текущего трека в LRCLIB","Look up lyrics for the playing track in LRCLIB");autoFindLyrics.IsChecked=current.AutoFindLyrics;lyricLayout.Children.Add(autoFindLyrics);
  var bulk=BulkButton=new Button{Content=Localizer.Phrase("Скачать синхронные тексты для офлайна…","Download synced lyrics for offline use…"),Margin=new(0,12,0,0),IsEnabled=bulkLyrics!=null};bulk.Click+=(_,_)=>bulkLyrics?.Invoke(this);lyricLayout.Children.Add(bulk);var export=LrcExportButton=new Button{Content=Localizer.Phrase("Экспорт локальных текстов в .lrc…","Export local lyrics to LRC…"),Margin=new(0,8,0,0),IsEnabled=exportLrc!=null};export.Click+=(_,_)=>exportLrc?.Invoke(this);lyricLayout.Children.Add(export);var embed=EmbedButton=new Button{Content="Встроить тексты во всю библиотеку…",IsEnabled=embedLyrics!=null,Margin=new(0,8,0,0)};embed.Click+=(_,_)=>embedLyrics?.Invoke(this);lyricLayout.Children.Add(embed);
  var timerLayout=new StackPanel{Margin=new Thickness(0,15,0,0)};tabs.Items.Add(new TabItem{Header=Localizer.T("Таймер"),Content=timerLayout});timerLayout.Children.Add(new TextBlock{Text=Localizer.T("Остановить воспроизведение"),FontSize=16});sleepChoice.ItemsSource=new[]{Localizer.T("Выключен"),Localizer.T("Через 30 минут"),Localizer.T("Через 60 минут"),Localizer.T("После окончания текущего трека")};sleepChoice.SelectedIndex=sleepMode switch{"30"=>1,"60"=>2,"end"=>3,_=>0};timerLayout.Children.Add(sleepChoice);
  timerLayout.Children.Add(new TextBlock{Text=sleepStatus.Length==0?Localizer.T("Таймер выключен"):sleepStatus,FontSize=11,Margin=new Thickness(0,8,0,12)});
  timerLayout.Children.Add(new TextBlock{Text=Localizer.T("Перед остановкой звук плавно затихает за 3 секунды. Плеер остаётся на паузе, обычная громкость сохраняется. Таймер действует только в этой сессии и запускается после «Применить»."),FontSize=11,TextWrapping=TextWrapping.Wrap,Foreground=(System.Windows.Media.Brush)FindResource("Muted")});
  var restart=new Button{Content=Localizer.T("Начать отсчёт заново"),HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,15,0,0)};timerLayout.Children.Add(restart);restart.Click+=(_,_)=>{RestartSleep=true;restart.Content=Localizer.T("Перезапуск после «Применить»");};
  var general=new StackPanel{Margin=new(0,15,0,0)};tabs.Items.Add(new TabItem{Header=Localizer.T("Язык интерфейса"),Content=general});
  general.Children.Add(new TextBlock{Text=Localizer.T("Язык интерфейса"),FontSize=16,Margin=new(0,0,0,7)});
  language.ItemsSource=new[]{"Русский","English"};language.SelectedIndex=Localizer.Normalize(current.Language)=="en"?1:0;general.Children.Add(language);
  general.Children.Add(new TextBlock{Text=Localizer.T("Изменения языка применятся после перезапуска."),TextWrapping=TextWrapping.Wrap,Margin=new(0,10,0,0)});
  SettingsNavigation.CardifyTabs(tabs);
  apply.Click+=(_,_)=>{if(devices.SelectedItem is null){hint.Text=Localizer.T("Выбери доступное устройство.");return;}DialogResult=true;};
  devices.SelectionChanged+=(_,_)=>LoadRemembered();modes.SelectionChanged+=(_,_)=>LoadDevices();modes.SelectedItem=current.Mode;
 }
 void SetReplay(string mode,bool prevent,bool analyze=false){replay.SelectedIndex=mode switch{"track"=>1,"album"=>2,_=>0};peak.IsChecked=prevent;analyzeMissing.IsChecked=analyze;}
 void LoadRemembered()
 {
  hint.Text=hint.Text.Split('\n')[0];
  if(loading || devices.SelectedItem is null || !RememberSettings)return;
  var preview=new Preferences{RememberOutputSettings=true,OutputMemories=current.OutputMemories};
  if(Mode==current.Mode && Device==current.Device){channels.SelectedIndex=current.ChannelOffset==2?1:0;SetReplay(current.ReplayGainMode,current.ReplayGainPreventClipping,current.ReplayGainAnalyzeMissing);}
  else if(OutputMemory.Restore(preview,Mode,Device)){channels.SelectedIndex=preview.ChannelOffset==2?1:0;SetReplay(preview.ReplayGainMode,preview.ReplayGainPreventClipping,preview.ReplayGainAnalyzeMissing);hint.Text+=Localizer.Phrase("\nБудут восстановлены громкость, EQ и ReplayGain этого выхода.","\nThis output's volume, EQ and ReplayGain will be restored.");}
 }
 void LoadDevices()
 {
  try
  {
   loading=true;var list=AudioPlayer.Devices(Mode);devices.ItemsSource=list;devices.SelectedItem=list.FirstOrDefault(d=>d.Id==current.Device)??list.FirstOrDefault(d=>d.IsSystemDefault)??(Mode=="ASIO"?list.FirstOrDefault():null);
   channels.IsEnabled=Mode=="ASIO";
   hint.Text=Mode switch
   {
    "ASIO"=>Localizer.Phrase("Исходная частота. Для Juli@ → ZA3 выбирай каналы 1–2.","Original sample rate. For Juli@ → ZA3 select channels 1–2."),
    "WASAPI Exclusive"=>Localizer.Phrase("Исходная частота, если устройство принимает формат. Пауза освобождает устройство.","Original sample rate if the device accepts the format. Pausing releases the device."),
    _=>Localizer.Phrase("Совместный вывод: Windows может менять частоту и обрабатывать звук.","Shared output: Windows may change the sample rate and process audio.")
   };
   if(list.Count==0)hint.Text=Localizer.T("Для этого режима нет устройств. Выбери другой режим.");
  }
  catch(Exception ex){App.Log(ex);hint.Text=Localizer.T("Не удалось прочитать устройства: ")+ex.Message;}
  finally{loading=false;}LoadRemembered();
 }
}
