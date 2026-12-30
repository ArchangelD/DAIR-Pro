using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace DAIRPro;
public partial class MainWindow
{
 MiniPlayerWindow? miniPlayer;
 CancellationTokenSource? miniCoverMotion;
 CancellationTokenSource? waveformCancellation;
 WaveformData? waveform;
 int waveformGeneration;
 void Mini_Click(object sender,RoutedEventArgs e)=>EnterMiniPlayer();
 void EnterMiniPlayer()
 {
  if(closing)return;
  if(miniPlayer is not null){miniPlayer.Activate();return;}
  miniCoverMotion?.Cancel();var from=ScreenBounds(CoverImage);var artwork=CoverImage.Source as BitmapSource;
  ExitFullscreenImmediately();
  audioPathWindow?.Close();appearanceWindow?.Close();equalizer?.Close();profilesWindow?.Close();comparisonWindow?.Close();QueuePopup.IsOpen=false;
  miniPlayer=new(preferences,()=>Play_Click(this,new()),()=>Previous_Click(this,new()),()=>Next_Click(this,new()),()=>Mute_Click(this,new()),v=>VolumeSlider.Value=v,s=>{SeekBar.Value=s;SafeSeek(s);},value=>seeking=value,pin=>{preferences.MiniAlwaysOnTop=pin;SavePreferences();},ReturnFromMini,Close,OpenCoverAsync,Themes_OpenPicker,OpenAudioPath,StopPlayback);
  miniPlayer.Left=Left+Math.Max(0,(ActualWidth-miniPlayer.Width)/2);miniPlayer.Top=Top+Math.Max(0,(ActualHeight-miniPlayer.Height)/2);
  miniPlayer.Opacity=Opacity;miniPlayer.ShowInTaskbar=ShowInTaskbar;miniPlayer.ShowActivated=ShowActivated;
  AttachBookmarkMenu(miniPlayer.Seek);UpdateSegmentMarkers();
  SyncMiniPlayer();miniPlayer.Show();Hide();
  if(artwork is not null && from is {} origin)AnimateMiniCover(miniPlayer,miniPlayer.Cover,artwork,origin);
 }
 void ReturnFromMini()
 {
  if(miniPlayer is null)return;
  miniCoverMotion?.Cancel();audioPathWindow?.Close();seeking=false;var mini=miniPlayer;var from=ScreenBounds(mini.Cover);var artwork=mini.Cover.Source as BitmapSource;miniPlayer=null;appearanceWindow?.Close();mini.SuppressExit=true;mini.Close();
  if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
  Show();Activate();RefreshPlaybackPosition();
  if(artwork is not null && from is {} origin)AnimateMiniCover(this,CoverImage,artwork,origin);
 }
 Rect? ScreenBounds(FrameworkElement element)
 {
  if(!InterfaceMotion.Enabled(preferences) || !element.IsVisible || element.ActualWidth<=0 || element.ActualHeight<=0 || Window.GetWindow(element)?.Opacity<.01)return null;
  try{var p=element.PointToScreen(new Point());var dpi=VisualTreeHelper.GetDpi(element);return new Rect(p.X,p.Y,element.ActualWidth*dpi.DpiScaleX,element.ActualHeight*dpi.DpiScaleY);}catch(InvalidOperationException){return null;}
 }
 async void AnimateMiniCover(Window targetWindow,Image target,BitmapSource artwork,Rect from)
 {
  miniCoverMotion?.Cancel();var cancellation=new CancellationTokenSource();miniCoverMotion=cancellation;FullscreenCoverMotionWindow? overlay=null;double opacity=target.Opacity;
  try
  {
   await target.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.Loaded);cancellation.Token.ThrowIfCancellationRequested();
   if(ScreenBounds(target) is not {} to)return;
   overlay=new FullscreenCoverMotionWindow(targetWindow,artwork,from,to,1);overlay.Show();target.Opacity=0;
   await overlay.PresentAsync(cancellation.Token);await overlay.AnimateAsync(cancellation.Token);
  }
  catch(OperationCanceledException){}catch(InvalidOperationException){}
  finally{target.Opacity=opacity;try{overlay?.Dispose();}catch(InvalidOperationException){}if(ReferenceEquals(miniCoverMotion,cancellation))miniCoverMotion=null;cancellation.Dispose();}
 }
 BitmapSource? miniBreathArt;Brush? miniBreathBrush;
 void SyncMiniPalette(){
  if(miniPlayer is null)return;
  var theme=preferences.Theme;Brush? brush=null;System.Windows.Media.Effects.Effect? effect=null;
  if(theme=="deep")brush=DeepSurface.Background;
  else if(Appearance.IsLivingPalette(theme))effect=LiveBase.Effect;
  else if(Appearance.IsAmbientPalette(theme))effect=AmbientField.Effect;
  else if(theme=="breath"&&CoverImage.Source is BitmapSource cover){
   if(!ReferenceEquals(cover,miniBreathArt)){miniBreathArt=cover;miniBreathBrush=CreateBreathingGlow(cover);}
   brush=miniBreathBrush;
  }
  miniPlayer.ApplyPalette(theme,brush,effect);
 }
 void SyncMiniPlayer(){if(miniPlayer is null)return;SyncMiniPalette();miniPlayer.SyncWordmark(glassWaterMotion?.TargetTint??new System.Windows.Media.Media3D.Point4D());miniPlayer.Refresh(current??inspectorTrack,CoverImage.Source,AlbumBackground.Source,waveform,seeking && miniPlayer.Seeking?miniPlayer.Seek.Value:SeekBar.Value,current is null?0:SeekBar.Maximum,audio.IsPlaying,PlayButton.IsEnabled,preferences.Volume,audio.IsPlaying&&!openingTrack);}
 void ResetWaveform()
 {
  waveformGeneration++;waveformCancellation?.Cancel();waveformCancellation?.Dispose();waveformCancellation=null;waveform=null;SeekBar.Tag=null;SyncMiniPlayer();
 }
 async void BeginWaveform(Track track,string? decodedWave)
 {
  if(audio.UsesTestOutput)return;
  ResetWaveform();waveformCancellation=new();var source=waveformCancellation;var token=source.Token;int stamp=waveformGeneration;using var operation=BeginBackgroundOperation("Подготовка волны · "+track.Title,source.Cancel,notify:false);
  try
  {
   var data=await WaveformAnalyzer.GetAsync(track,decodedWave,token,preferences.Theme=="breath"||bassPreviewVisible);
   if(closing || token.IsCancellationRequested || stamp!=waveformGeneration || current!=track)return;
   waveform=data;SeekBar.Tag=data;SyncMiniPlayer();
  }
  catch(OperationCanceledException){}
  catch(Exception ex){if(!closing && !token.IsCancellationRequested)App.Log(ex);}
 }
 void DisposePresentation()
 {
  miniCoverMotion?.Cancel();
  foreach(var browser in fileBrowsers.ToArray())browser.Close();
  DisposeLibraryUtilities();
  waveformCancellation?.Cancel();waveformCancellation?.Dispose();waveformCancellation=null;
  appearanceWindow?.Close();if(miniPlayer is not null){miniPlayer.SuppressExit=true;miniPlayer.Close();miniPlayer=null;}
 }
}


