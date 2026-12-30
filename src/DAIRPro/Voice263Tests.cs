using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;

namespace DAIRPro;
public partial class MainWindow
{
 // The same routed button click and recognition loop used in production,
 // with a deterministic RAM-only input instead of the real microphone.
 sealed class FixtureVoiceCapture:IVoiceCapture
 {
  readonly float[][] chunks;
  readonly CancellationTokenSource ending=new();
  readonly TaskCompletionSource release=new(TaskCreationOptions.RunContinuationsAsynchronously);
  internal bool Started,Disposed;
  internal FixtureVoiceCapture(IEnumerable<float[]> chunks,bool hold=false){this.chunks=chunks.ToArray();if(!hold)release.SetResult();}
  internal void Feed()=>release.TrySetResult();
  public void Start(Action<float[]> onSamples,Action<Exception?> onStopped)
  {
   Started=true;var token=ending.Token;
   _=Task.Run(async()=>
   {
    try{await release.Task.WaitAsync(token);foreach(var chunk in chunks){token.ThrowIfCancellationRequested();onSamples(chunk);await Task.Delay(20,token);}onStopped(null);}
    catch(OperationCanceledException){}catch(Exception ex){onStopped(ex);}
   });
  }
  public void Dispose(){Disposed=true;ending.Cancel();ending.Dispose();}
 }
 static IEnumerable<float[]> VoiceWavChunks(string path,int trailing=25)
 {
  for(int n=0;n<3;n++)yield return new float[1600];
  using var wav=new WaveFileReader(path);
  if(wav.WaveFormat.SampleRate!=16000||wav.WaveFormat.Channels!=1||wav.WaveFormat.BitsPerSample!=16)throw new InvalidDataException("QA WAV must be PCM16 mono 16 kHz");
  byte[] bytes=new byte[3200];int read;
  while((read=wav.Read(bytes,0,bytes.Length))>0)yield return WindowsVoiceCapture.Decode(bytes,read);
  for(int n=0;n<trailing;n++)yield return new float[1600];
 }
 internal static async Task VerifyVoice263Async(string directory,string fixtures)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();
  void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);File.WriteAllLines(Path.Combine(directory,"voice-checks.txt"),checks);}
  string Fixture(string name)=>Path.Combine(fixtures,name+".wav");
  Check(VoiceIntent.Parse("  Следующий трек! ",true).Kind==VoiceIntentKind.Next,"Russian exact command");
  Check(VoiceIntent.Parse("Попередній трек.",true).Kind==VoiceIntentKind.Previous,"Ukrainian exact command");
  Check(VoiceIntent.Parse("добавь в избранное",true).Kind==VoiceIntentKind.Favorite,"Russian favorite");
  Check(VoiceIntent.Parse("Поставь на паузу!",true).Kind==VoiceIntentKind.Pause,"Russian pause");
  Check(VoiceIntent.Parse("Громче",true).Kind==VoiceIntentKind.VolumeUp,"Russian volume");
  Check(VoiceIntent.Parse("найди Max Richter.",true)==new VoiceIntent(VoiceIntentKind.Search,"Max Richter"),"Explicit speech search");
  Check(VoiceIntent.Parse("Next track is a good song",true).Kind==VoiceIntentKind.None,"Incidental phrase is not a command");
  Check(VoiceIntent.Parse("Max Richter",false).Kind==VoiceIntentKind.Search,"One-shot free-text search");
  Check(VoiceIntent.Parse("Max Richter",true).Kind==VoiceIntentKind.None,"Hands-free explicit search only");
  Check(TinyAsrRecognizer.Committed("[{\"type\":\"partial\",\"open\":[{\"text\":\"next track\"}]},{\"type\":\"eou\",\"p\":1}]").Length==0,"Partial recognition never executes");
  Check(TinyAsrRecognizer.Committed("[{\"type\":\"commit\",\"words\":[{\"text\":\"next\"},{\"text\":\"track\"}]}]").SequenceEqual(new[]{"next track"}),"Committed text assembled");
  var nativeClock=Stopwatch.StartNew();
  var expected=new (string,VoiceIntentKind)[]{("next",VoiceIntentKind.Next),("previous",VoiceIntentKind.Previous),("pause",VoiceIntentKind.Pause),("resume",VoiceIntentKind.Resume),("up",VoiceIntentKind.VolumeUp),("down",VoiceIntentKind.VolumeDown),("favorite",VoiceIntentKind.Favorite),("search",VoiceIntentKind.Search),("ignore",VoiceIntentKind.None),("stop",VoiceIntentKind.Stop)};
  var decoded=new List<string>();
  foreach(var (name,kind) in expected)
  {
   if(!File.Exists(Fixture(name)))throw new FileNotFoundException(name);
   using var recognizer=new TinyAsrRecognizer("en");
   var spoken=VoiceWavChunks(Fixture(name)).SelectMany(recognizer.Push).ToArray();
   decoded.Add(name+" => "+string.Join(" | ",spoken));File.WriteAllLines(Path.Combine(directory,"voice-native.txt"),decoded);
   Check(spoken.Length>0&&spoken.Any(s=>VoiceIntent.Parse(s,true).Kind==kind),"Native English "+name+" => "+string.Join(" | ",spoken));
  }
  if(File.Exists(Fixture("ru-next")))
  {
   foreach(var (name,kind) in expected.Select(row=>("ru-"+row.Item1,row.Item2)))
   {
    using var recognizer=new TinyAsrRecognizer("ru");
    var spoken=VoiceWavChunks(Fixture(name)).SelectMany(recognizer.Push).ToArray();
    decoded.Add(name+" => "+string.Join(" | ",spoken));File.WriteAllLines(Path.Combine(directory,"voice-native.txt"),decoded);
    Check(spoken.Length>0&&spoken.Any(s=>VoiceIntent.Parse(s,true).Kind==kind),"Native Russian "+name+" => "+string.Join(" | ",spoken));
   }
  }
  using(var recognizer=new TinyAsrRecognizer("ru"))Check(Enumerable.Range(0,40).SelectMany(_=>recognizer.Push(new float[1600])).Count()==0,"VAD does not commit silence");
  File.AppendAllText(Path.Combine(directory,"voice-native.txt"),$"\nNative WAV benchmark total seconds: {nativeClock.Elapsed.TotalSeconds:F2}\n");
  bool russian=File.Exists(Fixture("ru-next"));string SpeechFixture(string name)=>Fixture((russian?"ru-":"")+name);
  var silent1=Path.Combine(directory,"QA Ambient One.wav");var silent2=Path.Combine(directory,"QA Ambient Two.wav");var silent3=Path.Combine(directory,"QA имбиент три.wav");
  foreach(var file in new[]{silent1,silent2,silent3})using(var wave=new WaveFileWriter(file,new WaveFormat(44100,16,2)))wave.Write(new byte[44100*4*10],0,44100*4*10);
  Library.Save(new Preferences{Theme="graphite",Mode="WASAPI Shared",Device="fixture",Volume=.5,Gapless=false,RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),source=>new CollectionOutput(source));
  var w=new MainWindow(player,_=>[new("fixture","Fixture")]){Width=1140,Height=790,Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();w.voiceLanguageOverride=russian?"ru":"en";
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();}
  async Task Until(Func<bool> condition,string label)
  {
   var sw=Stopwatch.StartNew();while(!condition()&&sw.Elapsed<TimeSpan.FromSeconds(15)){await Task.Delay(35);await Idle();}
   Check(condition(),label);
  }
  void Shot(string name)
  {
   w.RootSurface.UpdateLayout();var drawing=new DrawingVisual();
   using(var dc=drawing.RenderOpen())dc.DrawRectangle(new VisualBrush(w.RootSurface),null,new Rect(w.RootSurface.RenderSize));
   var bmp=new RenderTargetBitmap((int)w.RootSurface.ActualWidth,(int)w.RootSurface.ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(drawing);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
   using var fs=File.Create(Path.Combine(directory,name+".png"));png.Save(fs);
  }
  try
  {
   w.Show();await Idle();await w.InitializeLibraryAsync(new[]{silent1,silent2,silent3},false);await Idle();
   Check(w.voiceCancellation is null&&!w.voiceActive&&w.VoicePanel.Visibility==Visibility.Collapsed,"No microphone or model at normal startup");
   Check(w.VoiceButton.IsVisible&&w.VoiceButton.ActualWidth>=26&&w.SearchBox.TranslatePoint(new Point(),w).X<w.VoiceButton.TranslatePoint(new Point(),w).X,"Mic button right of search");
   Shot("voice-inactive");
   w.queue=w.tracks.ToList();w.QueueList.ItemsSource=w.queue;
   await w.StartTrackAsync(w.tracks[0],false);Check(w.current==w.tracks[0]&&player.IsPlaying,"Synthetic output and two-track queue available");
   var once=new FixtureVoiceCapture(VoiceWavChunks(SpeechFixture("next")),true);w.voiceCaptureFactory=()=>once;
   w.VoiceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   await Until(()=>w.voiceActive&&once.Started,"Routed microphone button starts isolated capture");
   Check(w.VoicePanel.IsVisible&&w.VoiceStopButton.IsVisible,"Visible listening indicator and stop button");Shot("voice-active");once.Feed();
   await w.voiceRun!.WaitAsync(TimeSpan.FromSeconds(30));await Idle();
   Check(w.current==w.tracks[1]&&!w.voiceActive&&w.voiceCancellation is null&&once.Disposed,"Native voice next track; single-shot mic stops and unloads");
   var continuous=new FixtureVoiceCapture(new[]{"pause","resume","up","favorite","ignore","search","previous","stop"}.SelectMany(n=>VoiceWavChunks(SpeechFixture(n))),true);
   w.voiceCaptureFactory=()=>continuous;
   var menu=w.BuildVoiceMenu();((MenuItem)menu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Until(()=>w.voiceActive&&continuous.Started,"Hands-free explicitly activated");continuous.Feed();
   await w.voiceRun!.WaitAsync(TimeSpan.FromSeconds(60));await Idle();
   Check(w.current==w.tracks[0],"Continuous previous track");
   Check(player.IsPlaying,"Pause/resume restored playback");
   Check(w.tracks[1].IsFavorite,"Favorite applies to actual current track");
   Check(w.VolumeSlider.Value==55,"Volume +5 points");
   Check(w.SearchBox.Text.Contains(russian?"имбиент":"ambient",StringComparison.OrdinalIgnoreCase)&&w.view!.Cast<Track>().Count()==(russian?1:2),"Native speech search filters existing collection");
   Check(!w.voiceActive&&continuous.Disposed&&w.voiceCancellation is null,"Spoken stop ends continuous mode");
   var stop=new FixtureVoiceCapture(VoiceWavChunks(SpeechFixture("up")),true);w.voiceCaptureFactory=()=>stop;
   w.VoiceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>w.voiceActive&&stop.Started,"Second session opens fresh isolated input");
   w.VoiceStopButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await w.voiceRun!.WaitAsync(TimeSpan.FromSeconds(15));await Idle();
   Check(stop.Disposed&&!w.voiceActive&&w.VolumeSlider.Value==55,"Explicit Stop cancels before command");
   Check(w.voiceCancellation is null,"Worker and model session released");
   await w.ApplyVoiceIntentAsync(VoiceIntent.Parse("добавь в избранное",true));await w.ApplyVoiceIntentAsync(VoiceIntent.Parse("добавь в избранное",true));
   Check(w.current!.IsFavorite,"Favorite is idempotent");
   await w.ApplyVoiceIntentAsync(VoiceIntent.Parse("тише",true));Check(w.VolumeSlider.Value==50,"Russian volume down");
   await w.ApplyVoiceIntentAsync(VoiceIntent.Parse("пауза",true));await w.ApplyVoiceIntentAsync(VoiceIntent.Parse("пауза",true));Check(player.IsPaused,"Pause is idempotent");
   await w.ApplyVoiceIntentAsync(VoiceIntent.Parse("продолжи",true));Check(player.IsPlaying,"Russian resume");
   foreach(int width in new[]{850,1140,1760}){w.Width=width;w.ApplyResponsiveLayout(width);await Idle();Check(w.VoiceButton.ActualWidth>=26&&w.SearchBox.ActualWidth>40,"Responsive layout width "+width);}
  }finally{w.Close();w.DisposePlayer();}
 }
}

