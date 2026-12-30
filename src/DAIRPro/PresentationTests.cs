using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.Wave;

namespace DAIRPro;
public partial class MainWindow
{
 [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
 internal static async Task VerifyMiniComet224Async(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);}
  string path=Path.Combine(directory,"mini-comet-silent.wav");var format=new WaveFormat(44100,16,2);
  using(var writer=new WaveFileWriter(path,format)){var second=new byte[format.AverageBytesPerSecond];for(int i=0;i<8;i++)writer.Write(second,0,second.Length);}
  Library.Save(new Preferences{Mode="WASAPI Shared",Theme="graphite",Gapless=false,Volume=.25,RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  CollectionOutput? output=null;int decodes=0;var player=new AudioPlayer((_,_)=>{decodes++;return Task.FromResult(new DecodedTrack(new WaveFileReader(path)));},source=>output=new(source));
  var w=new MainWindow(player){Opacity=0,ShowInTaskbar=false,ShowActivated=false};w.timer.Stop();
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(50);w.miniPlayer?.UpdateLayout();}
  byte[] Capture(WaveformPresenter visual,string name){var b=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth),(int)Math.Ceiling(visual.ActualHeight),96,96,PixelFormats.Pbgra32);var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen())dc.DrawRectangle(new VisualBrush(visual),null,new Rect(0,0,visual.ActualWidth,visual.ActualHeight));b.Render(drawing);var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));using(var fs=File.Create(Path.Combine(directory,name+".png")))enc.Save(fs);var values=new byte[b.PixelWidth*b.PixelHeight*4];b.CopyPixels(values,b.PixelWidth*4,0);return values;}
  try{
   w.Show();await Idle();await w.InitializeLibraryAsync([path]);await w.StartTrackAsync(w.tracks[0],true);await Idle();var t=w.current!;w.SafeSeek(3);w.RefreshPlaybackPosition();
   w.SeekBar.ApplyTemplate();var main=(WaveformPresenter)w.SeekBar.Template.FindName("WaveVisual",w.SeekBar);var style=w.SeekBar.Style;var starts=output!.Starts;var stops=output.Stops;
   w.EnterMiniPlayer();await Idle();var mini=w.miniPlayer!;mini.Seek.ApplyTemplate();var comet=(WaveformPresenter)mini.Seek.Template.FindName("WaveVisual",mini.Seek);
   Check(ReferenceEquals(style,mini.Seek.Style)&&ReferenceEquals(main.GetType(),comet.GetType())&&main.HaloComet&&comet.HaloComet&&Math.Abs(comet.ActualHeight-main.ActualHeight)<.1,"mini and main share the exact same HaloMainSeek template and 36 DIP comet");
   Check(!w.IsVisible&&mini.IsVisible&&output.Starts==starts&&output.Stops==stops&&decodes==1,"entering mini does not reopen playback");
   Check(mini.Seek.Value==3&&mini.PositionText.Text=="0:03"&&mini.DurationText.Text=="0:08","mini shows actual position and duration");
   Check(!comet.SmoothMotion&&Math.Abs(comet.DisplayPosition-3)<.001&&(double)comet.GetValue(WaveformPresenter.LightProperty)==1,"disabled motion uses exact position and static lit head during playback");
   var quiet=new WaveformData(Enumerable.Repeat(.1f,512).ToArray(),[]);var loud=new WaveformData(Enumerable.Repeat(.9f,512).ToArray(),[]);
   mini.Refresh(t,null,null,quiet,3,8,true,true,.25);await Idle();var normal=Capture(comet,"mini-comet-playing");mini.Refresh(t,null,null,loud,3,8,true,true,.25);await Idle();Check(normal.SequenceEqual(Capture(comet,"mini-comet-different-wave-data"))&&comet.GeometryBuilds==0,"wave data cannot add old stripes or waveform geometry to comet");mini.RenderPreview(Path.Combine(directory,"mini-comet-playing-widget.png"));
   mini.PlayButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();w.SyncMiniPlayer();Check(player.IsPaused&&mini.Seek.Value==3&&!comet.SmoothMotion&&(double)comet.GetValue(WaveformPresenter.LightProperty)==0,"pause preserves position and immediately removes glow when motion disabled");
   Check(!normal.SequenceEqual(Capture(comet,"mini-comet-paused")),"paused rail has distinct non-glowing pixels");mini.RenderPreview(Path.Combine(directory,"mini-comet-paused-widget.png"));
   mini.PlayButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();w.SyncMiniPlayer();Check(player.IsPlaying&&decodes==1&&(double)comet.GetValue(WaveformPresenter.LightProperty)==1,"resuming lights the same comet without decoding a new track");
   w.preferences.InterfaceAnimations=true;w.preferences.AnimateControls=true;mini.Refresh(t,null,null,quiet,3,8,true,true,.25);await Idle();Check(comet.SmoothMotion==InterfaceMotion.Enabled(w.preferences),"smooth progress uses app and operating-system motion settings");
   if(InterfaceMotion.Enabled(w.preferences)){mini.PlayButton.Focus();mini.Refresh(t,null,null,quiet,3.2,8,true,true,.25);await Task.Delay(55);Check(comet.DisplayPosition>=3&&comet.DisplayPosition<3.2,"small forward updates interpolate rather than jump");}
   w.preferences.InterfaceAnimations=false;mini.Refresh(t,null,null,quiet,3.2,8,true,true,.25);Check(!comet.SmoothMotion&&Math.Abs(comet.DisplayPosition-3.2)<.001,"turning motion off snaps current progress precisely");
   mini.Seek.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){RoutedEvent=PreviewMouseLeftButtonDownEvent,Handled=true});mini.Seek.Value=5;w.RefreshPlaybackPosition();w.SyncMiniPlayer();
   Check(mini.Seeking&&w.seeking&&mini.Seek.Value==5&&mini.PositionText.Text=="0:05"&&!comet.SmoothMotion,"seek gesture tracks requested position immediately and cannot be overwritten by timer");
   mini.Seek.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){RoutedEvent=PreviewMouseLeftButtonUpEvent,Handled=true});w.RefreshPlaybackPosition();w.SyncMiniPlayer();Check(!mini.Seeking&&!w.seeking&&Math.Abs(player.Position-5)<.001&&mini.PositionText.Text=="0:05","seek commits on live player and releases gesture");
   foreach(string theme in new[]{"graphite","glass","aurora"}){w.preferences.Theme=theme;w.ApplyTheme();await Idle();w.SyncMiniPlayer();Check(ReferenceEquals(mini.Seek.Style,style)&&comet.Accent is SolidColorBrush cb&&main.Accent is SolidColorBrush mb&&cb.Color==mb.Color,"comet and accent stay shared under theme "+theme);}
   mini.Refresh(null,null,null,null,0,0,false,false,.25);await Idle();Check(mini.PositionText.Text=="0:00"&&mini.DurationText.Text=="0:00"&&comet.DisplayPosition==0&&(double)comet.GetValue(WaveformPresenter.LightProperty)==0,"empty mini clears position and lighting");mini.RenderPreview(Path.Combine(directory,"mini-comet-empty-widget.png"));w.SyncMiniPlayer();
   mini.Seek.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){RoutedEvent=PreviewMouseLeftButtonDownEvent,Handled=true});
   mini.ReturnButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(w.miniPlayer is null&&w.IsVisible&&!w.seeking&&!mini.Seeking&&!comet.IsVisible&&!comet.SmoothMotion&&player.IsPlaying&&decodes==1,"return during seek ends gesture and restores main without restarting playback");
   File.WriteAllLines(Path.Combine(directory,"mini-comet-224.txt"),checks);
  }finally{if(w.miniPlayer is not null)w.ReturnFromMini();w.Close();w.DisposePlayer();}
 }
 internal static async Task VerifyPresentationAsync(string directory,IEnumerable<string> fixtures)
 {
  if(Environment.GetEnvironmentVariable("DAIR_QA_MINI_COMET")=="1"){await VerifyMiniComet224Async(directory);return;}
  if(Environment.GetEnvironmentVariable("DAIR_QA_MINI_SWITCH_ICON")=="1"){await VerifyMiniSwitchIcon228Async(directory);return;}
  var checks=new List<string>();void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);}
  string path=Path.Combine(directory,"wave-test.wav");var format=new WaveFormat(44100,16,2);var bytes=new byte[format.AverageBytesPerSecond*8];
  for(int frame=0;frame<44100*8;frame++)
  {
   double level=frame<44100*2?0:frame<44100*4?.25:frame<44100*6?.8:.1;
   short value=(short)Math.Round(Math.Sin(frame*2*Math.PI*1000/44100)*level*32767);
   BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(frame*4,2),value);BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(frame*4+2,2),(short)-value);
  }
  using(var writer=new WaveFileWriter(path,format))writer.Write(bytes,0,bytes.Length);
  var track=Library.ReadTrack(path);var hash=System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path));
  var wave=await WaveformAnalyzer.GetAsync(track,path,CancellationToken.None);
  Check(wave.Peaks.Take(512).Max()<.001 && wave.Peaks.Skip(1024).Take(512).Min()>.79 && wave.Peaks.Skip(1536).Max()<.11,"wave identifies silence, loud and quiet sections including opposite stereo phase");
  Check(Math.Abs(wave.Rms.Skip(1100).Take(200).Average()-.8/Math.Sqrt(2))<.01,"RMS envelope matches the source amplitude");
  var cached=await WaveformAnalyzer.GetAsync(track,path,CancellationToken.None);Check(cached.Peaks.SequenceEqual(wave.Peaks),"waveform cache preserves samples");
  using(var reader=new WaveFileReader(path))
  {
   var segment=WaveformAnalyzer.Scan(reader,new Track{StartSeconds=4,EndSeconds=6},CancellationToken.None);Check(segment.Peaks.Min()>.79 && segment.Peaks.Length==2048,"CUE waveform uses only the selected segment");
  }
  string originalKey=WaveformAnalyzer.Key(track);File.SetLastWriteTimeUtc(path,File.GetLastWriteTimeUtc(path).AddSeconds(2));Check(WaveformAnalyzer.Key(track)!=originalKey,"file timestamp invalidates stale waveform cache");
  using(var cancelled=new CancellationTokenSource()){cancelled.Cancel();bool aborted=false;try{await WaveformAnalyzer.GetAsync(track,path,cancelled.Token);}catch(OperationCanceledException){aborted=true;}Check(aborted,"cancelled waveform request does not decode");}
  var p=new Preferences{Mode="WASAPI Shared",Theme="album",Gapless=false,Volume=.4};Library.Save(p);
  CollectionOutput? output=null;int decodes=0;
  var player=new AudioPlayer((_,_)=>{decodes++;return Task.FromResult(new DecodedTrack(new WaveFileReader(path)));},source=>output=new(source));
  var window=new MainWindow(player){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  try
  {
   window.Show();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   await window.InitializeLibraryAsync([path]);await window.StartTrackAsync(window.tracks[0],true);
   // Use real artwork for the visual previews while the in-memory output plays the test WAV.
   var artwork=fixtures.Select(Library.ReadTrack).FirstOrDefault(t=>Library.Cover(t) is not null);
   if(artwork is not null)window.UpdateInspector(artwork);
   window.waveform=wave;window.SeekBar.Tag=wave;window.RefreshPlaybackPosition();window.SeekBar.Value=3;
   int starts=output!.Starts,stops=output.Stops;double position=player.Position;
   foreach(string theme in new[]{"album","graphite","glass"})
   {
    window.preferences.Theme=theme;window.ApplyTheme();
    window.RenderPreview(Path.Combine(directory,"theme-"+theme+".png"),1140,790);
    Check(output.Starts==starts && output.Stops==stops && player.Position==position && decodes==1,"theme changes leave playback untouched · "+theme);
    Check(window.AlbumBackground.Visibility==(theme=="album"?Visibility.Visible:Visibility.Collapsed),"theme switches background visibility · "+theme);
   }
   bool acrylic=DwmGetWindowAttribute(new WindowInteropHelper(window).Handle,38,out int backdrop,sizeof(int))==0 && backdrop==3;
   Check(!window.AllowsTransparency && window.Opacity==0,"glass preserves the native playback window");
   window.preferences.Theme="album";window.ApplyTheme();window.VerifySliderHitAreas(directory);
   window.SeekBar.ApplyTemplate();var visual=(WaveformPresenter)FindVisual<WaveformPresenter>(window.SeekBar)!;
   Check(visual is not null && Math.Abs(visual.ActualHeight-16)<.1 && window.SeekBar.ActualHeight==48,"wave is 16 DIP inside a 48 DIP click target");
   window.EnterMiniPlayer();var mini=window.miniPlayer!;mini.Opacity=0;mini.ShowInTaskbar=false;
   await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(!window.IsVisible && mini.IsVisible && output.Starts==starts && output.Stops==stops && decodes==1,"mini replaces the main window without reopening audio");
   Check(mini.Width==420 && mini.Height==216 && !mini.OptionsPopup.IsOpen && mini.CoverFrame.Width==112,"compact widget uses the chosen cover-left layout and hides extra settings");
   var chrome=System.Windows.Shell.WindowChrome.GetWindowChrome(mini);
   Check(mini.ResizeMode==ResizeMode.NoResize && chrome.CaptionHeight==0 && chrome.ResizeBorderThickness==new Thickness(0),"widget uses manual movement without native snap or resize caption");
   Check(mini.WidgetContents.Clip is RectangleGeometry clip && clip.Rect.Size==mini.WidgetContents.RenderSize && clip.RadiusX==7 && mini.Surface.CornerRadius.TopLeft==8,"widget inner clip fits its border and has matching inset corners");
   Check(TextOptions.GetTextRenderingMode(mini)==TextRenderingMode.Grayscale && mini.UseLayoutRounding && mini.FindName("BrandLogo")==null && mini.MiniWordmark is not null && mini.Title=="D’AIR Pro · Виджет" && window.Title=="D’AIR Pro" && System.Windows.Automation.AutomationProperties.GetName(window.MainBrandName)=="D’AIR Pro" && System.Windows.Automation.AutomationProperties.GetName(mini.MiniWordmark)=="D’AIR Pro","mini uses only the accessible wordmark");
   Check(mini.Transport.Margin.Left==12 && mini.PlayButton.Margin.Left==16 && mini.Transport.VerticalAlignment==VerticalAlignment.Bottom,"transport moves down and right with wider equal button gaps");
   foreach(var work in new[]{new WidgetPlacement.Rect{Left=0,Top=0,Right=1920,Bottom=1040},new WidgetPlacement.Rect{Left=-2560,Top=-1440,Right=0,Bottom=0},new WidgetPlacement.Rect{Left=1920,Top=40,Right=4480,Bottom=1440}})
   foreach(double scale in new[]{1,1.25,1.5,2})
   foreach(var requested in new[]{new WidgetPlacement.Point{X=work.Left-500,Y=work.Top-500},new WidgetPlacement.Point{X=work.Right-10,Y=work.Bottom-10}})
   {
    int width=(int)(420*scale),height=(int)(216*scale);var safe=WidgetPlacement.Clamp(requested.X,requested.Y,width,height,work);
    Check(safe.X>=work.Left && safe.Y>=work.Top && safe.X+width<=work.Right && safe.Y+height<=work.Bottom,"whole widget remains in work area with negative origins and DPI · "+scale+" · "+work.Left+" · "+requested.X);
   }
   var miniHandle=new WindowInteropHelper(mini).Handle;WidgetPlacement.GetWindowRect(miniHandle,out var initialRect);
   var activeWork=WidgetPlacement.WorkArea(new(){X=(initialRect.Left+initialRect.Right)/2,Y=(initialRect.Top+initialRect.Bottom)/2});
   WidgetPlacement.SetWindowPos(miniHandle,IntPtr.Zero,activeWork.Right-10,activeWork.Bottom-10,0,0,0x0015);WidgetPlacement.GetWindowRect(miniHandle,out var clampedRect);
   Check(clampedRect.Right<=activeWork.Right && clampedRect.Bottom<=activeWork.Bottom && clampedRect.Right-clampedRect.Left==initialRect.Right-initialRect.Left,"native move hook keeps the whole widget visible without expanding it");
   WidgetPlacement.SetWindowPos(miniHandle,IntPtr.Zero,initialRect.Left,initialRect.Top,0,0,0x0015);
   mini.PinButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(mini.Topmost && window.preferences.MiniAlwaysOnTop,"pin button keeps mini above other windows and saves its state");
   mini.PlayButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(player.IsPaused,"mini play button pauses the current player");
   mini.PlayButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(player.IsPlaying && decodes==1,"mini resume uses the same decoder");
   mini.OptionsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(mini.OptionsPopup.IsOpen,"widget menu opens volume and appearance settings");
   mini.Volume.Value=23;Check(Math.Abs(window.preferences.Volume-.23)<1e-9 && window.VolumeSlider.Value==23 && mini.VolumeText.Text.Contains("23"),"widget menu volume synchronizes with the full player");
   mini.OptionsSurface.UpdateLayout();
   foreach(var control in new FrameworkElement[]{mini.Volume,mini.VolumeText,mini.MuteButton,mini.ThemeButton})
   {
    var bounds=control.TransformToAncestor(mini.OptionsSurface).TransformBounds(new Rect(control.RenderSize));
    Check(bounds.Left>=0 && bounds.Top>=0 && bounds.Right<=mini.OptionsSurface.ActualWidth+.1 && bounds.Bottom<=mini.OptionsSurface.ActualHeight+.1,"widget menu control fits · "+control.Name);
   }
   mini.MuteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(window.preferences.Volume==0,"widget menu mute controls the existing audio player");
   mini.MuteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(Math.Abs(window.preferences.Volume-.23)<1e-9,"widget unmute restores its previous volume");
   mini.OptionsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(!mini.OptionsPopup.IsOpen,"widget menu closes without changing playback");
   mini.Seek.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){RoutedEvent=PreviewMouseLeftButtonDownEvent,Handled=true});
   mini.Seek.Value=5;window.RefreshPlaybackPosition();window.SyncMiniPlayer();Check(mini.Seek.Value==5 && window.seeking,"position refresh does not overwrite a mini seek gesture");
   mini.Seek.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){RoutedEvent=PreviewMouseLeftButtonUpEvent,Handled=true});
   Check(!window.seeking && player.Position==5,"mini waveform commits the selected position");
   window.SyncMiniPlayer();mini.RenderPreview(Path.Combine(directory,"mini-player.png"));
   if(artwork is not null)
   {
    var artworkWave=await WaveformAnalyzer.GetAsync(artwork,null,CancellationToken.None);
    mini.Refresh(artwork,Library.Cover(artwork),window.AlbumBackground.Source,artworkWave,Math.Min(42,artwork.DurationSeconds),artwork.DurationSeconds,true,true,.23);
    mini.RenderPreview(Path.Combine(directory,"widget-artwork.png"));window.SyncMiniPlayer();
    foreach(double scale in new[]{1.25,1.5,2})mini.RenderPreview(Path.Combine(directory,$"widget-dpi-{scale}.png"),scale);
   }
   foreach(var size in new[]{new Size(380,216),new Size(420,216),new Size(560,260)})
   {
    mini.Width=size.Width;mini.Height=size.Height;mini.RenderPreview(Path.Combine(directory,$"mini-{size.Width}-{size.Height}.png"));
    mini.Refresh(new Track{Title="Очень длинное название композиции — Extended Studio Version",Artist="Исполнитель с очень длинным именем",Bits=24,SampleRate=192000},mini.Cover.Source,mini.AlbumBackground.Source,wave,5,8,true,true,.23);
    mini.RenderPreview(Path.Combine(directory,$"widget-long-{size.Width}-{size.Height}.png"));
    foreach(var control in new FrameworkElement[]{mini.CoverFrame,mini.TrackTitle,mini.Artist,mini.FormatText,mini.PlayButton,mini.Seek,mini.OptionsButton,mini.PinButton,mini.ReturnButton})
    {
     var bounds=control.TransformToAncestor(mini.Surface).TransformBounds(new Rect(control.RenderSize));
     Check(bounds.Left>=0 && bounds.Top>=0 && bounds.Right<=mini.Surface.ActualWidth && bounds.Bottom<=mini.Surface.ActualHeight,"mini controls fit the window · "+size+" · "+control.Name);
    }
   }
   mini.Width=420;mini.Height=216;window.SyncMiniPlayer();
   foreach(string theme in new[]{"album","graphite","glass"})
   {
    window.preferences.Theme=theme;mini.ApplyTheme(window.preferences);mini.RenderPreview(Path.Combine(directory,"widget-"+theme+".png"));
    Check(mini.AlbumBackground.Visibility==(theme=="album"?Visibility.Visible:Visibility.Collapsed),"widget supports the existing theme · "+theme);
   }
   window.preferences.Theme="album";mini.ApplyTheme(window.preferences);mini.Refresh(null,null,null,null,0,0,false,false,.23);mini.RenderPreview(Path.Combine(directory,"widget-empty.png"));
   Check(!mini.PlayButton.IsEnabled && mini.TrackTitle.Text=="Выбери музыку" && mini.DurationText.Text=="0:00","empty widget presents a disabled transport and no stale artwork");window.SyncMiniPlayer();
   Check(mini.Background is SolidColorBrush neutral && neutral.Color==Color.FromRgb(21,21,21) && mini.Surface.Background is SolidColorBrush surface && surface.Color==Color.FromRgb(23,23,23),"empty album theme widget uses the main player's neutral charcoal palette");
   var miniTrack=(System.Windows.Controls.Primitives.Track)mini.Seek.Template.FindName("PART_Track",mini.Seek);Check(miniTrack.ActualHeight>=48,"mini waveform has the full click target");
   mini.ReturnButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(window.miniPlayer is null && window.IsVisible && player.IsPlaying && decodes==1,"return button restores the full player and keeps playback");
   window.EnterMiniPlayer();Check(window.miniPlayer!.Topmost,"pin preference persists when reopening mini");window.ReturnFromMini();
   window.preferences.Theme="graphite";window.preferences.BackgroundBrightness=.7;window.preferences.GlassOpacity=.5;window.preferences.AccentColor="#D9AD70";window.ApplyTheme();window.SavePreferences();
   var saved=Library.Load();Check(saved.Theme=="graphite" && saved.BackgroundBrightness==.7 && saved.GlassOpacity==.5 && saved.AccentColor=="#D9AD70" && saved.MiniAlwaysOnTop,"appearance and pin preferences survive saving");
   Check(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)).SequenceEqual(hash),"waveform and player views never alter source audio bytes");
   File.WriteAllText(Path.Combine(directory,"presentation-verification.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,nativeAcrylicSupported=acrylic,waveHeightDip=16,clickHeightDip=48,miniSize="420x216",soundPlayed=false,scope="PCM waveform analysis, cache, CUE boundaries; real WPF widget controls, menu volume/mute, themes, bounds with long metadata, pin and return with an in-memory output, no hardware sound. Windows backdrop attribute checked without desktop capture."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{window.Close();}
 }
 static T? FindVisual<T>(DependencyObject parent) where T:DependencyObject
 {
  if(parent is T match)return match;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var result=FindVisual<T>(VisualTreeHelper.GetChild(parent,i));if(result is not null)return result;}
  return null;
 }
}
