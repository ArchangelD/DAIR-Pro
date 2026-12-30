using System.IO;
using System.Text.Json;
using System.Windows.Input;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 sealed class SilentSeekStream(double duration):WaveStream
 {
  readonly WaveFormat format=new(44100,16,2);long position;
  public bool Disposed {get;private set;}
  public override WaveFormat WaveFormat=>format;
  public override long Length=>(long)(duration*format.AverageBytesPerSecond);
  public override long Position{get=>position;set=>position=Math.Clamp(value,0,Length);}
  public override int Read(byte[] buffer,int offset,int count){int read=(int)Math.Min(count,Length-position);Array.Clear(buffer,offset,read);position+=read;return read;}
  protected override void Dispose(bool disposing){Disposed=true;base.Dispose(disposing);}
 }
 sealed class SeekProbeOutput(IWaveProvider source,Func<double> position,List<double> starts):IWavePlayer
 {
  public WaveFormat OutputWaveFormat=>source.WaveFormat;
  public PlaybackState PlaybackState {get;private set;}
  public float Volume {get;set;}=1;
  public event EventHandler<StoppedEventArgs>? PlaybackStopped;
  public void Init(IWaveProvider provider)=>throw new NotSupportedException();
  public void Play(){starts.Add(position());PlaybackState=PlaybackState.Playing;var buffer=new byte[source.WaveFormat.BlockAlign*256];source.Read(buffer,0,buffer.Length);}
  public void Pause()=>PlaybackState=PlaybackState.Paused;
  public void Stop(){PlaybackState=PlaybackState.Stopped;PlaybackStopped?.Invoke(this,new StoppedEventArgs());}
  public void Dispose()=>Stop();
 }
 internal static async Task VerifyEarlySeekAsync(string directory)
 {
  var gates=new Dictionary<string,TaskCompletionSource<DecodedTrack>>();var starts=new List<double>();AudioPlayer? player=null;
  player=new AudioPlayer((path,_)=>gates[path].Task,provider=>new SeekProbeOutput(provider,()=>player!.Position,starts));
  var window=new MainWindow(player);window.timer.Stop();
  Track Prepare(string path,double metadataDuration)
  {gates[path]=new(TaskCreationOptions.RunContinuationsAsynchronously);return new(){Path=path,Title=path,Format="FLAC",DurationSeconds=metadataDuration};}
  void Click(double seconds){window.Seek_Start(window,null!);window.SeekBar.Value=seconds;window.Seek_End(window,null!);}
  void Assert(bool condition,string message){if(!condition)throw new Exception(message);}
  try
  {
   var first=Prepare("delayed.flac",120);var opening=window.StartTrackAsync(first,true);
   Click(30);Click(60);
   for(int i=0;i<20;i++)window.RefreshPlaybackPosition();
   Assert(window.SeekBar.Maximum==120 && window.SeekBar.Value==60 && window.PositionText.Text=="1:00","Early seek reverted during preparation");
   gates[first.Path].SetResult(new(new SilentSeekStream(120)));await opening;
   Assert(starts.Single()==60 && player.IsPlaying && player.Position is >=60 and <60.05 && window.SeekBar.Value>=60,"Prepared track did not start at requested position");
   Click(90);window.RefreshPlaybackPosition();
   Assert(player.Position is >=90 and <90.05 && window.SeekBar.Value>=90,"Immediate seek after opening failed");
   // Slider move-to-point marks its press handled before application handlers.
   window.SeekBar.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=PreviewMouseLeftButtonDownEvent,Handled=true});
   Assert(window.seeking,"Handled slider press did not suspend timer");
   window.SeekBar.Value=80;window.RefreshPlaybackPosition();Assert(window.SeekBar.Value==80,"Timer reverted handled slider click");
   window.SeekBar.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=PreviewMouseLeftButtonUpEvent,Handled=true});
   Assert(!window.seeking && player.Position is >=80 and <80.05,"Handled slider release did not commit seek");
   window.Seek_Start(window,null!);window.SeekBar.Value=45;window.RefreshPlaybackPosition();
   Assert(window.SeekBar.Value==45,"Timer changed a dragged position");window.Seek_End(window,null!);
   Assert(player.Position is >=45 and <45.05,"Drag commit failed");
   player.Pause();Click(20);Assert(player.IsPaused && player.Position==20,"Paused seek failed");
   var old=Prepare("superseded.flac",120);var oldOpening=window.StartTrackAsync(old,true);Click(75);
   var next=Prepare("next.flac",60);var nextOpening=window.StartTrackAsync(next,true);
   Assert(window.SeekBar.Value==0 && window.SeekBar.Maximum==60,"Pending seek carried over to the next track");
   gates[next.Path].SetResult(new(new SilentSeekStream(60)));await nextOpening;
   var abandoned=new SilentSeekStream(120);gates[old.Path].SetResult(new(abandoned));await oldOpening;
   Assert(abandoned.Disposed && window.current==next && starts.Last()==0 && player.Position<.05,"Canceled preparation replaced the new track or inherited its seek");
   var shortTrack=Prepare("duration-mismatch.flac",120);var shortOpening=window.StartTrackAsync(shortTrack,true);Click(100);
   gates[shortTrack.Path].SetResult(new(new SilentSeekStream(60)));await shortOpening;
   Assert(starts.Last()>59.9 && starts.Last()<60,"Metadata seek was not clamped to actual decoded duration");
   File.WriteAllText(Path.Combine(directory,"early-seek.json"),JsonSerializer.Serialize(new{passed=true,earlyPositionPreserved=true,lastRequestWins=true,positionAppliedBeforeFirstRead=true,immediateReadySeek=true,handledSliderEvents=true,dragNotOverwritten=true,pausedSeek=true,canceledTrackIsolated=true,actualDurationClamp=true,outputStarts=starts,soundPlayed=false,scope="Actual UI seek handlers, handled routed events and AudioPlayer lifecycle with a gated decoder and silent in-memory output; hardware not used."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{window.DisposePlayer();}
 }
}
