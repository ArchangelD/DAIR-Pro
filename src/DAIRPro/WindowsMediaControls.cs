using System.IO;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media;
using Windows.Storage.Streams;

namespace DAIRPro;
internal sealed class WindowsMediaControls : IDisposable
{
 readonly Dispatcher dispatcher;readonly Action<string> command;readonly Action<double> seek;
 internal SystemMediaTransportControls Controls {get;}
 InMemoryRandomAccessStream? artwork;string? identity;int generation;bool disposed;long lastSecond=-1;
 internal WindowsMediaControls(IntPtr window,Dispatcher dispatcher,Action<string> command,Action<double> seek)
 {
  this.dispatcher=dispatcher;this.command=command;this.seek=seek;
  Controls=SystemMediaTransportControlsInterop.GetForWindow(window);
  Controls.IsEnabled=false;Controls.IsPlayEnabled=true;Controls.IsPauseEnabled=true;Controls.IsStopEnabled=true;Controls.IsNextEnabled=true;Controls.IsPreviousEnabled=true;
  Controls.ButtonPressed+=ButtonPressed;Controls.PlaybackPositionChangeRequested+=PositionRequested;
 }
 internal void InvalidateMetadata()=>identity="\0";
 void ButtonPressed(SystemMediaTransportControls sender,SystemMediaTransportControlsButtonPressedEventArgs args)=>dispatcher.BeginInvoke(()=>{if(!disposed)command(args.Button.ToString());});
 void PositionRequested(SystemMediaTransportControls sender,PlaybackPositionChangeRequestedEventArgs args)=>dispatcher.BeginInvoke(()=>{if(!disposed)seek(args.RequestedPlaybackPosition.TotalSeconds);});
 internal void Update(Track? track,BitmapSource? cover,bool playing,bool paused,double position,double duration,bool force=false)
 {
  if(disposed)return;
  Controls.IsEnabled=track is not null;
  Controls.PlaybackStatus=track is null?MediaPlaybackStatus.Closed:playing?MediaPlaybackStatus.Playing:paused?MediaPlaybackStatus.Paused:MediaPlaybackStatus.Stopped;
  string? key=track?.Identity;
  if(key!=identity){identity=key;lastSecond=-1;_ = SetMetadataAsync(track,cover,++generation);}
  long second=(long)Math.Max(0,position);
  if(track is not null && (force || second!=lastSecond)){
   lastSecond=second;duration=double.IsFinite(duration)?Math.Max(0,duration):0;position=double.IsFinite(position)?Math.Clamp(position,0,duration):0;
   Controls.UpdateTimelineProperties(new(){StartTime=TimeSpan.Zero,EndTime=TimeSpan.FromSeconds(duration),MinSeekTime=TimeSpan.Zero,MaxSeekTime=TimeSpan.FromSeconds(duration),Position=TimeSpan.FromSeconds(position)});
  }
 }
 async Task SetMetadataAsync(Track? track,BitmapSource? cover,int stamp)
 {
  InMemoryRandomAccessStream? fresh=null;
  try{
   if(cover is not null){
    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(cover));using var bytes=new MemoryStream();encoder.Save(bytes);
    fresh=new();using(var writer=new DataWriter(fresh)){writer.WriteBytes(bytes.ToArray());await writer.StoreAsync();writer.DetachStream();}fresh.Seek(0);
   }
   if(disposed || stamp!=generation){fresh?.Dispose();return;}
   var updater=Controls.DisplayUpdater;updater.ClearAll();
   if(track is not null){updater.Type=MediaPlaybackType.Music;updater.MusicProperties.Title=track.Title;updater.MusicProperties.Artist=track.Artist;updater.MusicProperties.AlbumTitle=track.Album;if(fresh is not null)updater.Thumbnail=RandomAccessStreamReference.CreateFromStream(fresh);}
   updater.Update();var old=artwork;artwork=fresh;fresh=null;old?.Dispose();
  }catch(Exception ex){fresh?.Dispose();if(!disposed)App.Log(ex);}
 }
 public void Dispose(){if(disposed)return;disposed=true;generation++;Controls.ButtonPressed-=ButtonPressed;Controls.PlaybackPositionChangeRequested-=PositionRequested;Controls.IsEnabled=false;Controls.PlaybackStatus=MediaPlaybackStatus.Closed;Controls.DisplayUpdater.ClearAll();Controls.DisplayUpdater.Update();artwork?.Dispose();artwork=null;}
}
public partial class MainWindow
{
 WindowsMediaControls? mediaControls;
 void InitializeWindowsMedia()
 {
  if(mediaControls is not null || closing)return;
  try{mediaControls=new(new WindowInteropHelper(this).Handle,Dispatcher,HandleMediaCommand,SafeSeek);SyncWindowsMedia(true);}catch(Exception ex){App.Log(ex);}
 }
 void SyncWindowsMedia(bool force=false)
 {
  try{mediaControls?.Update(current,CoverImage.Source as BitmapSource,audio.IsPlaying,audio.IsPaused,audio.Position,openingTrack?current?.DurationSeconds??0:audio.Duration,force);}catch(Exception ex){App.Log(ex);mediaControls?.Dispose();mediaControls=null;}
 }
 async void HandleMediaCommand(string command)
 {
  if(closing)return;
  try{
   if(openingTrack && command is "Play" or "Pause" or "Toggle")return;
   if(command=="Play" && !audio.HasTrack && current is not null)await StartTrackAsync(current,false);
   else if(command=="Play" && !audio.IsPlaying || command=="Pause" && audio.IsPlaying || command=="Toggle")Play_Click(this,new());
   else if(command=="Next")await AdvanceAsync(1);
   else if(command=="Previous"){if(audio.Position>3)SafeSeek(0);else await AdvanceAsync(-1);}
   else if(command=="Stop")StopPlayback();
  }catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.T("Команда воспроизведения: ")+ex.Message;}
 }
 IntPtr MediaCommandHook(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam,ref bool handled)
 {
  // Fallback for legacy keyboard messages; SMTC owns media routing when available.
  if(message==0x0319 && mediaControls is null){string? action=((lparam.ToInt64()>>16)&0xFFF) switch{11=>"Next",12=>"Previous",13=>"Stop",14=>"Toggle",46=>"Play",47=>"Pause",_=>null};if(action is not null){HandleMediaCommand(action);handled=true;return new IntPtr(1);}}
  return IntPtr.Zero;
 }
}
