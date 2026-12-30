using System.IO;
using System.Reflection;
using System.Text.Json;
using NAudio.Wave;
using NAudio.Wave.Asio;
namespace DAIRPro;

public sealed partial class AudioPlayer
{
 internal static async Task VerifyAsioRecoverySmokeAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  string name=AsioOut.GetDriverNames().First(n=>n.Contains("Juli",StringComparison.OrdinalIgnoreCase));double originalRate;
  using(var initial=new AsioOut(name))originalRate=((AsioDriverExt)typeof(AsioOut).GetField("driver",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(initial)!).Capabilities.SampleRate;
  var settings=new Preferences{Mode="ASIO",Device=name,ChannelOffset=0,Volume=1,EqualizerEnabled=false,Gapless=false};
  string Silence(int rate)
  {
   string file=Path.Combine(directory,"silence-"+rate+".wav");
   if(!File.Exists(file)){var format=new WaveFormat(rate,24,2);using var writer=new WaveFileWriter(file,format);writer.Write(new byte[format.AverageBytesPerSecond*5],0,format.AverageBytesPerSecond*5);}
   return file;
  }
  try
  {
   using var audio=new AudioPlayer();Exception? failure=null;audio.Ended+=ex=>failure=ex;
   foreach(int rate in new[]{48000,44100,96000,192000,48000})
   {
    await audio.OpenAsync(Library.ReadTrack(Silence(rate)),settings,CancellationToken.None);await Task.Delay(250);audio.Poll();
    Check(audio.IsPlaying && audio.Position>.08 && audio.OutputFormat?.SampleRate==rate && failure is null,"native ASIO renders digital silence at "+rate);
    double position=audio.Position;audio.outputHealth!.RequestReset();audio.Poll();await Task.Delay(200);audio.Poll();
    Check(audio.IsPlaying && audio.Position>position && audio.LastOutputRecovery.Contains("восстановлен") && failure is null,"native renderer rebuilt at original rate and resumes PCM position "+rate);
    audio.Pause();await Task.Delay(80);position=audio.Position;await Task.Delay(100);
    Check(audio.IsPaused && audio.Position==position,"native ASIO pause freezes PCM after recovery "+rate);
    audio.outputHealth!.RequestReset();audio.Poll();Check(audio.IsPaused && !audio.HasOutput,"reset during native pause never auto-plays "+rate);
    audio.Resume(settings);await Task.Delay(180);audio.Poll();Check(audio.IsPlaying && audio.Position>position && failure is null,"native explicit resume after paused reset "+rate);
    // Each independent manual Open is a new test scenario; exercise the retry
    // limit deterministically in output-recovery-test rather than sleeping 30 s.
    audio.Stop();audio.lastRecoveryAttempt=null;
   }
  }
  finally
  {
   // Restore the hardware sample rate that was present before this silent test.
   using var restore=new AsioOut(name);var native=(AsioDriverExt)typeof(AsioOut).GetField("driver",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(restore)!;
   if(native.Capabilities.SampleRate!=originalRate)native.SetSampleRate(originalRate);
  }
  File.WriteAllText(Path.Combine(directory,"output-recovery-hardware.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,device=name,originalRate,originalRateRestored=true,digitalSilenceOnly=true,musicPlayed=false,checks,scope="Real ESI Juli@ ASIO initialization, callbacks, rate transitions, output recreation, pause/resume. Reset notifications are injected through the same handler seam; spontaneous driver failure is not induced."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
