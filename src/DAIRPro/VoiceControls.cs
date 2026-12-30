using System.Threading.Channels;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace DAIRPro;

public partial class MainWindow
{
 static readonly SolidColorBrush VoiceGreen=new(Color.FromRgb(96,210,158));
 CancellationTokenSource? voiceCancellation;
 Task? voiceRun;
 DispatcherTimer? voiceTimeout,voiceResultTimeout;
 bool voiceActive,voiceHandsFree;
 string? voiceLanguageOverride;
 Func<IVoiceCapture> voiceCaptureFactory=()=>new WindowsVoiceCapture();

 string VoiceLanguage=>voiceLanguageOverride??(Localizer.Language=="en"?"en":"ru");
 string V(string ru,string en)=>Localizer.Phrase(ru,en);
 void InitializeVoice()
 {
  if(!VoiceGreen.IsFrozen)VoiceGreen.Freeze();
  VoiceButton.ToolTip=V("Голосовой поиск и команды · один запрос","Voice search and commands · one request");
  AutomationProperties.SetName(VoiceButton,V("Голосовой поиск","Voice search"));
  VoiceOptionsButton.ToolTip=V("Режим прослушивания и язык","Listening mode and language");
  AutomationProperties.SetName(VoiceOptionsButton,VoiceOptionsButton.ToolTip.ToString());
  VoiceStopButton.Content=V("Стоп","Stop");
  AutomationProperties.SetName(VoiceStopButton,V("Выключить микрофон","Turn microphone off"));
  voiceTimeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
  voiceTimeout.Tick+=(_,_)=>{voiceTimeout.Stop();if(!voiceHandsFree)StopVoice(V("Речь не обнаружена","No speech detected"));};
  voiceResultTimeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
  voiceResultTimeout.Tick+=(_,_)=>{voiceResultTimeout.Stop();if(voiceCancellation is null)VoicePanel.Visibility=Visibility.Collapsed;};
  StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized)StopVoice();};
  IsVisibleChanged+=(_,_)=>{if(!IsVisible)StopVoice();};
 }
 void VoiceButton_Click(object sender,RoutedEventArgs e)
 {
  if(voiceCancellation is not null){StopVoice();return;}
  StartVoice(false);
 }
 void VoiceStop_Click(object sender,RoutedEventArgs e)=>StopVoice();
 void VoiceOptions_Click(object sender,RoutedEventArgs e)=>BuildVoiceMenu().IsOpen=true;
 ContextMenu BuildVoiceMenu()
 {
  var menu=new ContextMenu{PlacementTarget=VoiceOptionsButton,Placement=PlacementMode.Bottom};
  var once=new MenuItem{Header=V("Один запрос","One request"),IsEnabled=voiceCancellation is null};
  once.Click+=(_,_)=>StartVoice(false);menu.Items.Add(once);
  var continuous=new MenuItem{Header=V("Непрерывное прослушивание","Hands-free listening"),IsEnabled=voiceCancellation is null,ToolTip=V("Команды только после завершения фразы. Лучше с наушниками.","Commands only after a finished phrase. Headphones recommended.")};
  continuous.Click+=(_,_)=>StartVoice(true);menu.Items.Add(continuous);
  var stop=new MenuItem{Header=V("Выключить микрофон","Turn microphone off"),IsEnabled=voiceCancellation is not null};
  stop.Click+=(_,_)=>StopVoice();menu.Items.Add(stop);menu.Items.Add(new Separator());
  var lang=new MenuItem{Header=V("Язык распознавания","Recognition language"),IsEnabled=voiceCancellation is null};
  foreach(var (code,title) in new[]{("ru","Русский"),("en","English"),("uk","Українська")})
  {
   var item=new MenuItem{Header=title,IsCheckable=true,IsChecked=VoiceLanguage==code};
   string selected=code;item.Click+=(_,_)=>voiceLanguageOverride=selected;lang.Items.Add(item);
  }
  menu.Items.Add(lang);return menu;
 }
 void StartVoice(bool handsFree)
 {
  if(closing||voiceCancellation is not null)return;
  voiceResultTimeout?.Stop();var cancellation=new CancellationTokenSource();voiceCancellation=cancellation;voiceHandsFree=handsFree;
  VoicePanel.Visibility=Visibility.Visible;VoiceStopButton.Visibility=Visibility.Visible;VoiceStopButton.IsEnabled=true;
  VoiceStatus.Text=V("Загрузка модели…","Loading voice model…");VoiceDetails.Text=handsFree?V("Непрерывно · офлайн","Hands-free · offline"):V("Один запрос · офлайн","One request · offline");
  var language=VoiceLanguage;voiceRun=RunVoiceAsync(cancellation,handsFree,language);
 }
 string? voiceStopReason;
 void StopVoice(string? reason=null)
 {
  var cancellation=voiceCancellation;if(cancellation is null)return;
  voiceTimeout?.Stop();voiceStopReason=reason;VoiceStopButton.IsEnabled=false;
  VoiceStatus.Text=V("Останавливаю…","Stopping…");cancellation.Cancel();
 }
 async Task RunVoiceAsync(CancellationTokenSource cancellation,bool handsFree,string language)
 {
  var token=cancellation.Token;string? result=null;voiceStopReason=null;
  try
  {
   var factory=voiceCaptureFactory;
   await Task.Run(async()=>
   {
    using var recognizer=new TinyAsrRecognizer(language);
    token.ThrowIfCancellationRequested();
    var channel=Channel.CreateBounded<float[]>(new BoundedChannelOptions(64){FullMode=BoundedChannelFullMode.Wait,SingleReader=true,SingleWriter=false});
    using var capture=factory();
    capture.Start(samples=>{if(!token.IsCancellationRequested&&!channel.Writer.TryWrite(samples))channel.Writer.TryComplete(new InvalidOperationException("Voice input buffer overrun"));},error=>channel.Writer.TryComplete(error));
    await Dispatcher.InvokeAsync(()=>
    {
     if(token.IsCancellationRequested||closing)return;
     voiceActive=true;VoiceButton.Foreground=VoiceGreen;VoiceStatus.Text=V("Слушаю…","Listening…");
     VoiceDetails.Text=handsFree?V("Непрерывно · офлайн","Hands-free · offline"):V("Скажи команду или название трека","Say a command or track name");
     if(!handsFree)voiceTimeout?.Start();
    });
    await foreach(var samples in channel.Reader.ReadAllAsync(token))
    {
     token.ThrowIfCancellationRequested();
     foreach(var phrase in recognizer.Push(samples))
     {
      token.ThrowIfCancellationRequested();var intent=VoiceIntent.Parse(phrase,handsFree);
      if(intent.Kind==VoiceIntentKind.None)continue;
      if(intent.Kind==VoiceIntentKind.Stop){result=V("Микрофон выключен","Microphone off");return;}
      var response=await Dispatcher.InvokeAsync(()=>ApplyVoiceIntentAsync(intent,token)).Task.Unwrap();
      token.ThrowIfCancellationRequested();
      result=response;
      if(!handsFree)return;
      await Dispatcher.InvokeAsync(()=>{if(!token.IsCancellationRequested&&!closing)VoiceDetails.Text=response;});
     }
    }
   },token);
  }
  catch(OperationCanceledException)when(token.IsCancellationRequested){}
  catch(Exception ex)
  {
   // No transcript or raw audio is written to application logs.
   result=V("Голосовой ввод недоступен. Проверь микрофон и модель.","Voice input unavailable. Check your microphone and model.");
   App.Log(new InvalidOperationException("Voice input unavailable: "+ex.GetType().Name));
  }
  finally
  {
   voiceTimeout?.Stop();voiceActive=false;
   VoiceButton.ClearValue(Control.ForegroundProperty);VoiceStopButton.Visibility=Visibility.Collapsed;
   if(ReferenceEquals(voiceCancellation,cancellation))voiceCancellation=null;
   cancellation.Dispose();
   if(!closing)
   {
    VoiceStatus.Text=voiceStopReason??result??V("Микрофон выключен","Microphone off");
    VoiceDetails.Text=V("Микрофон выключен · офлайн","Microphone off · offline");
    voiceResultTimeout?.Start();
   }
   voiceStopReason=null;
  }
 }
 async Task<string> ApplyVoiceIntentAsync(VoiceIntent intent,CancellationToken token=default)
 {
  if(closing||token.IsCancellationRequested)return V("Отменено","Cancelled");
  bool ok=true;
  switch(intent.Kind)
  {
   case VoiceIntentKind.Next:case VoiceIntentKind.Previous:
    if(queue.Count==0&&view?.Cast<Track>().Any()!=true){ok=false;break;}
    await AdvanceAsync(intent.Kind==VoiceIntentKind.Next?1:-1);ok=audio.IsPlaying&&current is not null;break;
   case VoiceIntentKind.Pause:
    if(audio.IsPlaying)await TogglePlaybackAsync();ok=!audio.IsPlaying;break;
   case VoiceIntentKind.Resume:
    if(!audio.IsPlaying)await TogglePlaybackAsync();ok=audio.IsPlaying;break;
   case VoiceIntentKind.VolumeUp:VolumeSlider.Value=Math.Clamp(VolumeSlider.Value+5,0,100);break;
   case VoiceIntentKind.VolumeDown:VolumeSlider.Value=Math.Clamp(VolumeSlider.Value-5,0,100);break;
   case VoiceIntentKind.Favorite:
    if(current is null){ok=false;break;}
    if(!current.IsFavorite)ToggleFavorite(current);break;
   case VoiceIntentKind.Search:
    // Only search existing collection; never launch external actions.
    SearchBox.Text=intent.Text.Length>SearchBox.MaxLength?intent.Text[..SearchBox.MaxLength]:intent.Text;ApplySearch();break;
   default:ok=false;break;
  }
  if(!ok)return V("Команда не выполнена","Command not completed");
  return intent.Kind switch
  {
   VoiceIntentKind.Next=>V("Следующий трек · выполнено","Next track · done"),
   VoiceIntentKind.Previous=>V("Предыдущий трек · выполнено","Previous track · done"),
   VoiceIntentKind.Pause=>V("Пауза · выполнено","Pause · done"),
   VoiceIntentKind.Resume=>V("Воспроизведение · выполнено","Resume · done"),
   VoiceIntentKind.VolumeUp or VoiceIntentKind.VolumeDown=>V("Громкость: ","Volume: ")+VolumeSlider.Value.ToString("0")+"%",
   VoiceIntentKind.Favorite=>V("В избранном","Added to favorites"),
   VoiceIntentKind.Search=>V("Поиск: ","Search: ")+SearchBox.Text,
   _=>V("Готово","Done")
  };
 }
}

