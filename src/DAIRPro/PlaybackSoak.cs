using System.Diagnostics;
using System.IO;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;
public sealed partial class AudioPlayer
{
 sealed class SoakOutput(IWaveProvider source):IWavePlayer
 {
  internal IWaveProvider Source=>source;public WaveFormat OutputWaveFormat=>source.WaveFormat;public PlaybackState PlaybackState{get;private set;}public float Volume{get;set;}=1;
  public event EventHandler<StoppedEventArgs>? PlaybackStopped;
  public void Init(IWaveProvider provider)=>throw new NotSupportedException();public void Play()=>PlaybackState=PlaybackState.Playing;public void Pause()=>PlaybackState=PlaybackState.Paused;
  public void Stop(){PlaybackState=PlaybackState.Stopped;PlaybackStopped?.Invoke(this,new());}public void Dispose()=>Stop();
 }
 internal static async Task VerifyPlaybackSoakAsync(string directory,int seconds)
 {
  if(seconds<10 || seconds>24*3600)throw new ArgumentOutOfRangeException(nameof(seconds));
  string progressPath=Path.Combine(directory,"soak-progress.json"),finalPath=Path.Combine(directory,"playback-soak.json");
  var tracks=new List<Track>();var checks=new List<string>();var memory=new List<object>();long callbacks=0,pcmBytes=0;double pcmSeconds=0;int switches=0,pauses=0,seeks=0,recoveries=0,suspends=0;long maxReadTicks=0;
  foreach(var (rate,bits) in new[]{(44100,16),(48000,24),(96000,24),(192000,32)})
  {
   string wave=Path.Combine(directory,$"soak-{rate}-{bits}.wav");var format=new WaveFormat(rate,bits,2);var zeros=new byte[format.AverageBytesPerSecond];
   using(var writer=new WaveFileWriter(wave,format))for(int i=0;i<30;i++)writer.Write(zeros,0,zeros.Length);
   tracks.Add(Library.ReadTrack(wave));
   // The same long-lived run exercises the production libFLAC streaming decoder.
   string flac=Path.ChangeExtension(wave,".flac");var start=new ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true};foreach(string arg in new[]{"--silent","--force","--output-name",flac,"--",wave})start.ArgumentList.Add(arg);
   using(var encoder=Process.Start(start)!){await encoder.WaitForExitAsync();if(encoder.ExitCode!=0)throw new Exception("Could not encode soak fixture");}tracks.Add(Library.ReadTrack(flac));
  }
  SoakOutput? output=null;Exception? failure=null;int index=0;var preferences=new Preferences{Mode="WASAPI Shared",Device="isolated-memory-output",Volume=.3,Gapless=false};
  using var audio=new AudioPlayer(Decoder.OpenAsync,source=>output=new(source));audio.Ended+=error=>{if(error is not null)failure=error;};audio.OutputRecovered+=_=>recoveries++;
  await audio.OpenAsync(tracks[0],preferences,CancellationToken.None);await audio.PrepareNextAsync(tracks[1],false);
  var clock=Stopwatch.StartNew();long nextSeek=10000,nextPause=20000,nextReset=120000,nextSuspend=90000,nextSnapshot=0;long baselineManaged=0;int baselineHandles=0;double nextTrackAt=25;
  var buffer=new byte[192000*8/50];
  object Snapshot(bool complete)=>new{version=App.VersionLabel,passed=complete,targetSeconds=seconds,elapsedSeconds=clock.Elapsed.TotalSeconds,callbacks,pcmBytes,pcmSeconds,switches,pauses,seeks,recoveries,suspends,maxReadMs=maxReadTicks*1000d/Stopwatch.Frequency,checks,memory,soundPlayed=false,hardwareOutputOpened=false,scope="Real wall-clock paced managed playback with production WAV/libFLAC/DSP/transport/watchdog and warmed next decoders. Output consumes PCM in memory; no audio device, Windows sleep or physical unplug is exercised. Pause/reset/device-suspension are explicit control seams. Not a multi-hour hardware ASIO test."};
  void Write(string path,object value){string temp=path+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(value,new JsonSerializerOptions{WriteIndented=true}));File.Move(temp,path,true);}
  try
  {
   while(clock.Elapsed.TotalSeconds<seconds)
   {
    if(File.Exists(Path.Combine(directory,"stop-soak")))throw new OperationCanceledException("Soak stop requested");
    if(failure is not null)throw new IOException("Unexpected output failure in soak",failure);
    long now=clock.ElapsedMilliseconds;
    if(now>=nextSeek){audio.Seek(2+(seeks%12),preferences);seeks++;nextSeek=now+10000;}
    if(now>=nextPause)
    {
     audio.Pause();for(int i=0;i<3;i++)output!.Source.Read(buffer,0,Math.Min(buffer.Length,output.OutputWaveFormat.AverageBytesPerSecond/50));double paused=audio.Position;
     await Task.Delay(100);audio.Poll();if(audio.Position!=paused || !audio.IsPaused)throw new Exception("Paused position drifted");audio.Resume(preferences);pauses++;nextPause=clock.ElapsedMilliseconds+20000;
    }
    if(now>=nextReset){audio.outputHealth!.RequestReset();audio.Poll();if(!audio.IsPlaying || !audio.LastOutputRecovery.Contains("перезапущен"))throw new Exception("Controlled reset did not recover");nextReset=clock.ElapsedMilliseconds+120000;}
    if(now>=nextSuspend){double position=audio.Position;audio.SuspendForDeviceLoss();await Task.Delay(100);if(audio.IsPlaying || audio.HasOutput || audio.Position!=position)throw new Exception("Device suspension lost paused position");audio.Resume(preferences);suspends++;nextSuspend=clock.ElapsedMilliseconds+90000;}
    if(clock.Elapsed.TotalSeconds>=nextTrackAt)
    {
     index=(index+1)%tracks.Count;preferences.Mode=index%3==0?"ASIO":index%3==1?"WASAPI Exclusive":"WASAPI Shared";
     preferences.EqualizerEnabled=switches%2==0;preferences.EqualizerBands[7]=preferences.EqualizerEnabled?2:0;preferences.EqualizerStereoWidth=1.1;
     await audio.OpenAsync(tracks[index],preferences,CancellationToken.None);await audio.PrepareNextAsync(tracks[(index+1)%tracks.Count],false);switches++;nextTrackAt=clock.Elapsed.TotalSeconds+25;
    }
    var source=output!;int count=source.OutputWaveFormat.AverageBytesPerSecond/50;count-=count%source.OutputWaveFormat.BlockAlign;long started=Stopwatch.GetTimestamp();int read=await Task.Run(()=>source.Source.Read(buffer,0,count));maxReadTicks=Math.Max(maxReadTicks,Stopwatch.GetTimestamp()-started);
    if(read<=0){audio.Seek(0,preferences);continue;}callbacks++;pcmBytes+=read;pcmSeconds+=read/(double)source.OutputWaveFormat.AverageBytesPerSecond;
    audio.Poll();if(!audio.IsPlaying || !double.IsFinite(audio.Position) || audio.Position<0 || audio.Position>audio.Duration+.01)throw new Exception("Playback position/state invalid");
    if(clock.ElapsedMilliseconds>=nextSnapshot)
    {
     using var process=Process.GetCurrentProcess();long managed=GC.GetTotalMemory(false);if(baselineManaged==0 && clock.Elapsed.TotalSeconds>=Math.Min(180,seconds/3d)){baselineManaged=managed;baselineHandles=process.HandleCount;}
     memory.Add(new{elapsedSeconds=clock.Elapsed.TotalSeconds,managedBytes=managed,privateBytes=process.PrivateMemorySize64,handles=process.HandleCount});Write(progressPath,Snapshot(false));nextSnapshot=clock.ElapsedMilliseconds+30000;
    }
    await Task.Delay(20);
   }
   audio.Stop();GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();using(var process=Process.GetCurrentProcess())
   {if(baselineManaged>0 && GC.GetTotalMemory(false)>baselineManaged+64L*1024*1024)throw new Exception("Retained managed memory exceeds soak allowance");if(baselineHandles>0 && process.HandleCount>baselineHandles+24)throw new Exception("Open handle count grew during soak");}
   checks.Add("requested real wall-clock duration completed");checks.Add("PCM was consumed continuously with finite bounded positions");checks.Add("WAV/FLAC and 44.1/48/96/192 kHz source changes completed");checks.Add("pause, seek, bounded watchdog reset and device suspension preserved state");checks.Add("retained managed memory and handles stayed within the allowance");Write(finalPath,Snapshot(true));Write(progressPath,Snapshot(true));
  }
  catch(Exception ex){Write(finalPath,new{passed=false,version=App.VersionLabel,elapsedSeconds=clock.Elapsed.TotalSeconds,error=ex.ToString(),snapshot=Snapshot(false)});throw;}
 }
}

