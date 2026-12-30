using NAudio.Wave;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
namespace DAIRPro;

internal sealed record AudioPathStep(string Name,string Detail);
internal sealed record AudioPathSnapshot(string Title,string State,IReadOnlyList<AudioPathStep> Steps);
internal static class AudioPathDetails
{
 internal static string Format(WaveFormat? format)=>format is null?"—":$"{format.BitsPerSample} бит{(format.Encoding==WaveFormatEncoding.IeeeFloat?" float":" PCM")} / {format.SampleRate/1000d:0.###} кГц · {format.Channels} кан.";
 internal static string Compare(Track track,WaveFormat? output,bool en)
 {
  string Rate(int value)=>value>0?$"{value/1000d:0.###} "+(en?"kHz":"кГц"):"—";
  string Bits(int value)=>value>0?value+" "+(en?"bit":"бит"):"—";
  string Channels(int value)=>value>0?value+" "+(en?"ch.":"кан."):"—";
  string line(string ru,string english,int before,int after,Func<int,string> format)
  {
   string label=en?english:ru;
   return label+": "+format(before)+" → "+format(after)+(output is not null && before>0 && after>0 && before==after?(en?" (unchanged)":" (без изменений)"):"");
  }
  string note=output is null?(en?"No active output; dashes are unknown values.":"Активного выхода нет; прочерк означает неизвестное значение."):
   en?"The right column is the negotiated input format of the audio output, not a DAC measurement. Output bit depth is the container size.":"Справа согласованный формат на входе аудиовыхода, не измерение ЦАП. Разрядность выхода — размер контейнера.";
  return string.Join("\n",line("Частота","Sample rate",track.SampleRate,output?.SampleRate??0,Rate),line("Разрядность","Bit depth",track.Bits,output?.BitsPerSample??0,Bits),line("Каналы","Channels",track.Channels,output?.Channels??0,Channels),note);
 }
 internal static AudioPathSnapshot Capture(AudioPlayer audio,Track? selected,Preferences planned,string plannedRoute,bool opening,bool blocked,string sleep)
 {
  if(Localizer.Language=="en")return CaptureEnglish(audio,selected,planned,plannedRoute,opening,blocked,sleep);
  var track=audio.HasTrack?audio.ActiveTrack:selected;var steps=new List<AudioPathStep>();
  string state=blocked?"Устройство отключено · воспроизведение заблокировано":opening?"Подготовка трека":audio.IsPlaying?"Воспроизведение":audio.IsPaused?"Пауза":"Воспроизведение не запущено";
  if(track is null)return new("Аудиотракт",state,[new("Файл","Сначала выбери музыкальный файл.")]);
  if(opening && audio.HasTrack && selected!=audio.ActiveTrack)state+=" · показан ещё загруженный трек; параметры обновятся после подготовки";
  steps.Add(new("Файл",$"{track.Format} · {track.Resolution} · {track.Channels} кан."+(track.CuePath is not null?$"\nCUE · {Library.Time(track.StartSeconds)} — {Library.Time(track.EndSeconds??track.StartSeconds+track.DurationSeconds)}":"")));
  steps.Insert(0,new("Файл → выход",Compare(track,audio.HasOutput?audio.OutputFormat:null,false)));
  if(!audio.HasTrack)
  {
   steps.Add(new("Декодирование","Ещё не выполнено. Выше показаны метаданные выбранного файла."));
   steps.Add(new("Планируемый выход",planned.Mode+" · "+plannedRoute));
   return new(track.Title,state,steps);
  }
  if(!audio.HasOutput)state+=" · выход неактивен; ниже указаны настройки обработки для продолжения";
  steps.Add(new("Декодированный сигнал",Format(audio.SourceFormat)));
  if(audio.DownmixActive)steps.Add(new("Сведение в стерео",audio.ChannelRouting+"\nЦентр и тылы −3 дБ; LFE −6 дБ в оба канала. Общий запас уровня предотвращает перегрузку суммы. Частота не меняется."));
  else if(audio.MonoStereoActive)steps.Add(new("Моно в обоих каналах","Исходный моносигнал одинаков в левом и правом каналах, частота не изменена."));else if(audio.SourceFormat!.Channels>2)steps.Add(new("Многоканальный сигнал",audio.ChannelRouting+"\nКаналы сохраняются отдельно. Устройство и акустика должны поддерживать эту схему."));
  if(audio.DspFormat is {} dspFormat && audio.PlaybackFormat is {} source && dspFormat.BitsPerSample!=source.BitsPerSample)
   steps.Add(new("Контейнер обработки",Format(dspFormat)+"\nРасширение контейнера не добавляет детализации записи."));
  var p=audio.ActualProcessing;int rate=audio.SourceFormat!.SampleRate;bool stereo=audio.PlaybackFormat?.Channels==2;
  int count=p.EqualizerMode=="parametric"?ParametricBand.Normalize(p.ParametricBands).Count(b=>b.Enabled && b.Gain!=0 && b.Frequency<rate*.499):Equalizer.Normalize(p.EqualizerBands).Where((gain,i)=>gain!=0 && Equalizer.Frequencies[i]<rate*.499).Count();
  string headroom=audio.DspFormat is null?"будет рассчитан при запуске":$"{audio.HeadroomDb:0.0} дБ";
  steps.Add(new("Эквалайзер",p.EqualizerEnabled?$"{(p.EqualizerMode=="parametric"?"Параметрический":"Графический")} · {count} фильтров\nПресет: {(audio.IsEqualizerPreview?"Предпрослушивание EQ":p.EqualizerPresetName??"Свои настройки")}\nПредусиление {p.EqualizerPreamp:0.0} дБ · автозапас {headroom}":"Выключен"));
  steps.Add(new("Стерео",stereo && p.EqualizerEnabled?$"Ширина {Equalizer.NormalizeWidth(p.EqualizerStereoWidth):P0}":stereo?audio.DownmixActive?"Стерео после сведения":audio.MonoStereoActive?"Одинаковый моносигнал слева и справа":"Исходное стерео":audio.SourceFormat.Channels>2?"Многоканальный сигнал · расширение стерео не применяется":"Моно · расширение не применяется"));
  string gain=audio.ReplayGainAdjustment.Status+$"\nГромкость плеера {p.Volume:P0}";
  if(p.CompareGain!=1)gain+=$" · выравнивание A/B {20*Math.Log10(Math.Max(1e-12,p.CompareGain)):0.0} дБ";
  if(stereo)gain+="\nБаланс: "+ChannelBalanceControl.Label(p.ChannelBalance);
  if(sleep.Length>0)gain+="\n"+sleep;
  steps.Add(new("Уровень",gain));
  steps.Add(new("Округление PCM",audio.ProcessingActive && audio.DspFormat?.Encoding==WaveFormatEncoding.Pcm?"TPDF-dither при целочисленной квантизации после DSP. Точный ноль сохраняется.":"При отсутствии обработки плеер передаёт исходные PCM-данные. Dither применяется только при целочисленной обработке."));
  steps.Add(new("Переходы воспроизведения","Короткие огибающие при перемотке; в Shared также при старте, паузе и смене трека. Они изменяют только переходные участки."));
  bool output=audio.HasOutput;string mode=output?audio.ActiveOutputMode:planned.Mode;
  string route=output?audio.Route:plannedRoute;
  steps.Add(new("Аудиовыход",mode+" · "+route+"\n"+(output?Format(audio.OutputFormat):"Устройство освобождено или ожидает запуска. Активного формата выхода нет.")+(mode=="ASIO"?$"\nКаналы ASIO {p.ChannelOffset+1}–{p.ChannelOffset+(audio.PlaybackFormat?.Channels??audio.SourceFormat.Channels)}":"")));
  if(mode=="ASIO")steps.Add(new("Состояние ASIO",(output && audio.IsPlaying?"Проверяются запросы драйвера на чтение звука, частота и запрос переинициализации.":"Контроль активируется при запуске выхода.")+(audio.LastOutputRecovery.Length>0?"\nПоследнее событие: "+audio.LastOutputRecovery:"")));
  if(output && audio.OutputFormat is {} actual)
   steps.Add(new("Частота",actual.SampleRate==rate?"Исходная частота сохранена на входе аудиовыхода.":$"{rate/1000d:0.###} → {actual.SampleRate/1000d:0.###} кГц · согласованный формат выхода"));
  steps.Add(new("Windows и устройство",mode=="WASAPI Shared"?"Shared проходит через аудиодвижок Windows. Возможны преобразование частоты, системная громкость и эффекты.\nBluetooth-кодек и обработка наушников здесь не подтверждены.":"Выбран прямой режим вывода. Дальнейшая обработка в драйвере, ЦАП и устройстве этим плеером не измеряется."));
  return new(track.Title,state,steps);
 }
 static string EnglishFormat(WaveFormat? f)=>f is null?"—":$"{f.BitsPerSample} bit{(f.Encoding==WaveFormatEncoding.IeeeFloat?" float":" PCM")} / {f.SampleRate/1000d:0.###} kHz · {f.Channels} ch.";
 static AudioPathSnapshot CaptureEnglish(AudioPlayer audio,Track? selected,Preferences planned,string plannedRoute,bool opening,bool blocked,string sleep)
 {
  var track=audio.HasTrack?audio.ActiveTrack:selected;var steps=new List<AudioPathStep>();
  string state=blocked?"Device disconnected · playback blocked":opening?"Preparing track":audio.IsPlaying?"Playback":audio.IsPaused?"Paused":"Playback not started";
  if(track is null)return new("Signal path",state,[new("File","Select an audio file first.")]);
  if(opening && audio.HasTrack && selected!=audio.ActiveTrack)state+=" · showing the loaded track until preparation finishes";
  string resolution=track.SampleRate>0?$"{(track.Bits>0?track.Bits+" bit / ":"")}{track.SampleRate/1000d:0.###} kHz":"";
  steps.Add(new("File",$"{track.Format} · {resolution} · {track.Channels} ch."+(track.CuePath is not null?$"\nCUE · {Library.Time(track.StartSeconds)} — {Library.Time(track.EndSeconds??track.StartSeconds+track.DurationSeconds)}":"")));
  steps.Insert(0,new("File → output",Compare(track,audio.HasOutput?audio.OutputFormat:null,true)));
  if(!audio.HasTrack){steps.Add(new("Decoding","Not performed yet. The selected file metadata is shown above."));steps.Add(new("Planned output",planned.Mode+" · "+plannedRoute));return new(track.Title,state,steps);}
  if(!audio.HasOutput)state+=" · output inactive; processing settings for resuming are shown below";
  steps.Add(new("Decoded signal",EnglishFormat(audio.SourceFormat)));
  if(audio.DownmixActive)steps.Add(new("Stereo downmix",audio.ChannelRouting+"\nCenter and surrounds −3 dB; LFE −6 dB in both channels. Overall headroom prevents sum clipping. Sample rate is unchanged."));
  else if(audio.MonoStereoActive)steps.Add(new("Mono in both channels","The same mono source goes to left and right at the original sample rate."));else if(audio.SourceFormat!.Channels>2)steps.Add(new("Multichannel signal",audio.ChannelRouting+"\nChannels are preserved separately. The device and speakers must support this layout."));
  if(audio.DspFormat is {} dsp && audio.PlaybackFormat is {} source && dsp.BitsPerSample!=source.BitsPerSample)steps.Add(new("Processing container",EnglishFormat(dsp)+"\nIncreasing the container size does not add detail to the recording."));
  var p=audio.ActualProcessing;int rate=audio.SourceFormat!.SampleRate;bool stereo=audio.PlaybackFormat?.Channels==2;
  int count=p.EqualizerMode=="parametric"?ParametricBand.Normalize(p.ParametricBands).Count(b=>b.Enabled && b.Gain!=0 && b.Frequency<rate*.499):Equalizer.Normalize(p.EqualizerBands).Where((gain,i)=>gain!=0 && Equalizer.Frequencies[i]<rate*.499).Count();
  string headroom=audio.DspFormat is null?"calculated at playback":$"{audio.HeadroomDb:0.0} dB";
  steps.Add(new("Equalizer",p.EqualizerEnabled?$"{(p.EqualizerMode=="parametric"?"Parametric":"Graphic")} · {count} filters\nPreset: {(audio.IsEqualizerPreview?"EQ preview":p.EqualizerPresetName is {Length:>0} preset?PresetInventory.DisplayName(p,preset):"Custom settings")}\nPreamp {p.EqualizerPreamp:0.0} dB · auto headroom {headroom}":"Off"));
  steps.Add(new("Stereo",stereo && p.EqualizerEnabled?$"Width {Equalizer.NormalizeWidth(p.EqualizerStereoWidth):P0}":stereo?audio.DownmixActive?"Downmixed stereo":audio.MonoStereoActive?"Identical mono in left and right":"Original stereo":audio.SourceFormat.Channels>2?"Multichannel signal · stereo widening is not applied":"Mono · stereo widening is not applied"));
  string gain=audio.ReplayGainAdjustment.Status.Replace("выключен","off").Replace("альбом","album").Replace("трек","track").Replace("нет тегов","no tags").Replace("по пику","peak limited").Replace("пик не указан","peak not specified").Replace("анализ","analysis").Replace("дБ","dB")+$"\nPlayer volume {p.Volume:P0}";
  if(p.CompareGain!=1)gain+=$" · A/B level matching {20*Math.Log10(Math.Max(1e-12,p.CompareGain)):0.0} dB";
  if(stereo)gain+="\nBalance: "+(Math.Abs(p.ChannelBalance)<.0001?"Center":ChannelBalanceControl.Label(p.ChannelBalance));
  if(sleep.Length>0)gain+="\n"+sleep;steps.Add(new("Level",gain));
  steps.Add(new("PCM rounding",audio.ProcessingActive && audio.DspFormat?.Encoding==WaveFormatEncoding.Pcm?"TPDF dither on integer quantization after DSP. Exact zero is preserved.":"Without processing, the player passes the original PCM data. Dither is applied only during integer processing."));
  steps.Add(new("Playback transitions","Short envelopes are applied during seeking; in Shared mode also on start, pause and track changes. Only transition segments are changed."));
  bool output=audio.HasOutput;string mode=output?audio.ActiveOutputMode:planned.Mode;string route=output?audio.Route:plannedRoute;
  steps.Add(new("Audio output",mode+" · "+route+"\n"+(output?EnglishFormat(audio.OutputFormat):"Device released or waiting to start. There is no active output format.")+(mode=="ASIO"?$"\nASIO channels {p.ChannelOffset+1}–{p.ChannelOffset+(audio.PlaybackFormat?.Channels??audio.SourceFormat.Channels)}":"")));
  if(mode=="ASIO")steps.Add(new("ASIO status",(output && audio.IsPlaying?"Monitoring driver audio requests, sample rate and reset requests.":"Monitoring starts when the output starts.")+(audio.LastOutputRecovery.Length>0?"\nLast event: "+audio.LastOutputRecovery:"")));
  if(output && audio.OutputFormat is {} actual)steps.Add(new("Sample rate",actual.SampleRate==rate?"Original sample rate preserved at the audio output input.":$"{rate/1000d:0.###} → {actual.SampleRate/1000d:0.###} kHz · negotiated output format"));
  steps.Add(new("Windows and device",mode=="WASAPI Shared"?"Shared mode uses the Windows audio engine. Sample-rate conversion, system volume and effects may apply.\nBluetooth codec and headphone processing are not verified here.":"A direct output mode is selected. Further processing in the driver, DAC and device is not measured by this player."));
  return new(track.Title,state,steps);
 }
}

internal sealed partial class AudioPathWindow:StudioDialog
{
 readonly Func<AudioPathSnapshot> capture;
 internal readonly AudioPathPanel Chain=new(){VerticalAlignment=VerticalAlignment.Top};internal readonly ScrollViewer Scroller=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
 internal readonly DockPanel Surface=new();internal readonly Grid Caption=new(){Height=36,Background=Brushes.Transparent};
 internal readonly Border Rim=new(){BorderThickness=new(0),Padding=new(1),CornerRadius=new(10),Background=Brushes.Transparent,SnapsToDevicePixels=true};
 internal readonly TextBlock TrackTitle=new(){FontSize=22,TextWrapping=TextWrapping.Wrap,HorizontalAlignment=HorizontalAlignment.Left};
 readonly TextBlock state=new(){FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new(0,6,0,14),HorizontalAlignment=HorizontalAlignment.Left};
 internal readonly Button MinimizeControl=new(),MaximizeControl=new(),CloseControl=new();
 readonly List<(TextBlock Text,bool Secondary)> labels=[];readonly List<(TextBlock Text,bool Secondary)> stepLabels=[];
 BitmapSource? contrastImage;BackdropInk ink=new(Color.FromRgb(21,21,21));bool contrastQueued,closed;
 readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(300)};string signature="";
 internal AudioPathWindow(Func<AudioPathSnapshot> capture)
 {
  this.capture=capture;Title=Localizer.T("Аудиотракт — D’AIR Pro");MinWidth=360;MinHeight=360;
  MaxWidth=Math.Max(MinWidth,SystemParameters.WorkArea.Width*.94);MaxHeight=Math.Max(MinHeight,SystemParameters.WorkArea.Height*.94);
  Width=Math.Min(1000,MaxWidth);Height=Math.Min(740,MaxHeight);
  WindowStyle=WindowStyle.None;WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=36,ResizeBorderThickness=new(6),GlassFrameThickness=new(0),CornerRadius=new(0),UseAeroCaptionButtons=false});
  BuildCaption();DockPanel.SetDock(Caption,Dock.Top);Surface.Children.Add(Caption);
  var root=new DockPanel{Margin=new(20,12,20,18)};var header=new StackPanel();header.Children.Add(TrackTitle);header.Children.Add(state);DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);labels.Add((TrackTitle,false));labels.Add((state,true));
  Scroller.Content=Chain;root.Children.Add(Scroller);Surface.Children.Add(root);Rim.Child=Surface;Content=Rim;
  SourceInitialized+=(_,_)=>FitInitialHeight();
  Scroller.SizeChanged+=(_,_)=>Chain.SetViewportHeight(Scroller.ActualHeight);
  Scroller.ScrollChanged+=(_,_)=>QueueContrast();SizeChanged+=(_,_)=>QueueContrast();Loaded+=(_,_)=>QueueContrast();Chain.SizeChanged+=(_,_)=>QueueContrast();
  PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};timer.Tick+=(_,_)=>Refresh();Closed+=(_,_)=>{closed=true;timer.Stop();};Refresh();timer.Start();
 }
 void FitInitialHeight()
 {
  // Lay out at the current DPI before the first visible frame, retaining the chosen columns.
  var size=new Size(Width,Height);Rim.Measure(size);Rim.Arrange(new Rect(size));Rim.UpdateLayout();
  Chain.SetViewportHeight(Scroller.ActualHeight);Rim.UpdateLayout();
  double needed=Height-Scroller.ActualHeight+Chain.DesiredSize.Height+4;
  if(double.IsFinite(needed))Height=Math.Clamp(needed,MinHeight,MaxHeight);
 }
 internal void Refresh()
 {
  var snapshot=capture();string next=snapshot.Title+snapshot.State+string.Join("\n",snapshot.Steps.Select(s=>s.Name+s.Detail));if(next==signature)return;signature=next;TrackTitle.Text=snapshot.Title;state.Text=Localizer.T(snapshot.State);Chain.Children.Clear();stepLabels.Clear();
  int number=0;foreach(var step in snapshot.Steps)
  {
   var row=new StackPanel();var name=new TextBlock{Text=$"{++number:00} · {Localizer.T(step.Name)}",FontSize=13,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,HorizontalAlignment=HorizontalAlignment.Left};var detail=new TextBlock{Text=Localizer.T(step.Detail),FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new(0,4,0,0),HorizontalAlignment=HorizontalAlignment.Left};
   row.Children.Add(name);row.Children.Add(detail);stepLabels.Add((name,false));stepLabels.Add((detail,true));Chain.Children.Add(row);
  }
  QueueContrast();
 }
 void BuildCaption()
 {
  Caption.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});Caption.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  var captionText=new TextBlock{Text=Title,FontSize=12,Margin=new(14,0,8,0),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};Caption.Children.Add(captionText);labels.Add((captionText,false));
  var buttons=new StackPanel{Orientation=Orientation.Horizontal};Grid.SetColumn(buttons,1);Caption.Children.Add(buttons);
  foreach(var (button,glyph,name) in new[]{(MinimizeControl,"\uE921","Свернуть"),(MaximizeControl,"\uE922","Развернуть"),(CloseControl,"\uE8BB","Закрыть")})
  {
   var symbol=new TextBlock{Text=glyph,FontFamily=new("Segoe MDL2 Assets"),FontSize=10};symbol.SetBinding(TextBlock.ForegroundProperty,new System.Windows.Data.Binding(nameof(Foreground)){Source=button});button.Content=symbol;
   button.FontFamily=new("Segoe MDL2 Assets");button.FontSize=10;button.Width=40;button.Height=36;button.Padding=new(0);button.ToolTip=name;button.HorizontalContentAlignment=HorizontalAlignment.Center;
   System.Windows.Automation.AutomationProperties.SetName(button,name);WindowChrome.SetIsHitTestVisibleInChrome(button,true);
   var border=new FrameworkElementFactory(typeof(Border));border.Name="CaptionButtonSurface";border.SetValue(Border.BackgroundProperty,Brushes.Transparent);var content=new FrameworkElementFactory(typeof(ContentPresenter));content.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);content.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(content);
   var template=new ControlTemplate(typeof(Button)){VisualTree=border};foreach(var property in new[]{IsMouseOverProperty,IsKeyboardFocusedProperty}){var trigger=new Trigger{Property=property,Value=true};trigger.Setters.Add(new Setter(Border.BackgroundProperty,new SolidColorBrush(Color.FromArgb(28,128,128,128)),"CaptionButtonSurface"));template.Triggers.Add(trigger);}button.Template=template;buttons.Children.Add(button);
  }
  MinimizeControl.Click+=(_,_)=>SystemCommands.MinimizeWindow(this);MaximizeControl.Click+=(_,_)=>{WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;};CloseControl.Click+=(_,_)=>Close();
  StateChanged+=(_,_)=>{bool maximized=WindowState==WindowState.Maximized;((TextBlock)MaximizeControl.Content).Text=maximized?"\uE923":"\uE922";MaximizeControl.ToolTip=maximized?"Восстановить":"Развернуть";System.Windows.Automation.AutomationProperties.SetName(MaximizeControl,maximized?"Восстановить":"Развернуть");QueueContrast();};
 }
 protected override void OnBackdropAppearanceChanged(BitmapSource? image)
 {
  if(!ReferenceEquals(image,contrastImage)){contrastImage=image;ink=image is null?new(Color.FromRgb(21,21,21)):new(image);}
  
  UpdateContrast();QueueContrast();
 }
 void QueueContrast(){if(contrastQueued || closed || Dispatcher.HasShutdownStarted)return;contrastQueued=true;Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{contrastQueued=false;if(!closed)UpdateContrast();});}
 Rect? Region(FrameworkElement element)
 {
  if(!element.IsVisible || Surface.ActualWidth<=0 || Surface.ActualHeight<=0 || element.ActualWidth<=0 || element.ActualHeight<=0)return null;
  var area=new Rect(element.TranslatePoint(new Point(),Surface),element.RenderSize);area.Intersect(new Rect(Surface.RenderSize));
  if(element.IsDescendantOf(Chain))area.Intersect(new Rect(Scroller.TranslatePoint(new Point(),Surface),Scroller.RenderSize));
  return area.IsEmpty?null:new Rect(area.X/Surface.ActualWidth,area.Y/Surface.ActualHeight,area.Width/Surface.ActualWidth,area.Height/Surface.ActualHeight);
 }
 internal void UpdateContrast()
 {
  Rim.BorderBrush=Brushes.Transparent;
  foreach(var (text,secondary) in labels.Concat(stepLabels))if(Region(text) is {} area)text.Foreground=SystemParameters.HighContrast?SystemColors.WindowTextBrush:ink.Choose(area,secondary);
  foreach(var button in new[]{MinimizeControl,MaximizeControl,CloseControl})if(Region(button) is {} area)button.Foreground=SystemParameters.HighContrast?SystemColors.WindowTextBrush:ink.Choose(area);
  if(Scroller.Template?.FindName("PART_VerticalScrollBar",Scroller) is ScrollBar bar)
  {
   var thumb=(bar.Template?.FindName("PART_Track",bar) as System.Windows.Controls.Primitives.Track)?.Thumb;
   if(Region(thumb??(FrameworkElement)bar) is not {} thumbArea)return;
   var color=SystemParameters.HighContrast?SystemColors.WindowTextColor:ink.Choose(thumbArea).Color;
   foreach(var (key,alpha) in new[]{("ScrollThumb",(byte)175),("ScrollThumbHover",(byte)220),("ScrollThumbActive",(byte)255)})
   {
    var value=Color.FromArgb(alpha,color.R,color.G,color.B);if(Resources[key] is SolidColorBrush previous && previous.Color==value)continue;
    var brush=new SolidColorBrush(value);brush.Freeze();Resources[key]=brush;
   }
  }
 }
}

public partial class MainWindow
{
 AudioPathWindow? audioPathWindow;
 internal AudioPathSnapshot CaptureAudioPath()=>AudioPathDetails.Capture(audio,current??inspectorTrack,preferences,SelectedOutputLabel(),openingTrack,deviceBlocked,sleep.Status);
 void OpenAudioPath()
 {
  if(closing)return;if(audioPathWindow is not null){audioPathWindow.Activate();return;}
  audioPathWindow=new(CaptureAudioPath){Owner=UtilityOwner};audioPathWindow.Closed+=(_,_)=>audioPathWindow=null;audioPathWindow.Show();
 }
 void AudioPathButton_Click(object sender,RoutedEventArgs e)=>OpenAudioPath();
 void AudioPath_Click(object sender,MouseButtonEventArgs e){e.Handled=true;OpenAudioPath();}
 void AudioPath_KeyDown(object sender,KeyEventArgs e){if(e.Key is Key.Enter or Key.Space){e.Handled=true;OpenAudioPath();}}
}
