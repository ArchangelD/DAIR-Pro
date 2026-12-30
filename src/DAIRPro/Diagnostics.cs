using System.IO;
using System.Reflection;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;
namespace DAIRPro;
public static class Diagnostics
{
 public static async Task SmokeAsync(string directory)
 {
  App.Trace("Smoke: enumerate");var name=AsioOut.GetDriverNames().First(n=>n.Contains("Juli",StringComparison.OrdinalIgnoreCase));double rate;
  using(var asio=new AsioOut(name))
  {
   var driver=typeof(AsioOut).GetField("driver",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(asio)!;
   var caps=driver.GetType().GetProperty("Capabilities")!.GetValue(driver)!;
   rate=(double)(caps.GetType().GetProperty("SampleRate")?.GetValue(caps)??caps.GetType().GetField("SampleRate")!.GetValue(caps)!);
  }
  App.Trace("Smoke: probe disposed");var file=Path.Combine(directory,"silence.wav");var format=new WaveFormat((int)rate,24,2);
  using(var writer=new WaveFileWriter(file,format)){var zeros=new byte[format.AverageBytesPerSecond*10];writer.Write(zeros,0,zeros.Length);}
  var record=Library.ReadTrack(file);var rows=new List<object>();
  var settings=new Preferences{Mode="ASIO",Device=name,ChannelOffset=0};
  using(var player=new AudioPlayer())
  {
   App.Trace("Smoke: opening player");await player.OpenAsync(record,settings,CancellationToken.None);await Task.Delay(200);App.Trace("Smoke: checking position");
   if(player.Position<=0 || !player.IsPlaying)throw new Exception("ASIO did not render silence");
   App.Trace("Smoke: position before pause "+player.Position);if(player.Position<.08)throw new Exception("ASIO rendering stalled");var output=AudioPlayer.Describe(player.OutputFormat);player.Pause();if(!player.IsPaused || player.IsPlaying)throw new Exception("Pause failed");
   double pausedPosition=player.Position;await Task.Delay(100);if(player.Position!=pausedPosition)throw new Exception("Paused position advanced");
   player.Resume(settings);await Task.Delay(100);player.Seek(.1,settings);await Task.Delay(100);
   App.Trace("Smoke: seek position "+player.Position+" playing "+player.IsPlaying);if(!player.IsPlaying || player.Position<=.12)throw new Exception("ASIO seek/resume failed");
   rows.Add(new{mode="ASIO",device=name,input=AudioPlayer.Describe(format),output,rendered=true,pause=true,resume=true,seek=true});
   await player.OpenAsync(record,settings,CancellationToken.None);await Task.Delay(200);
   if(!player.IsPlaying || player.Position<=0)throw new Exception("ASIO track reopening failed");
   settings.Volume=.35;settings.EqualizerEnabled=true;settings.EqualizerBands=Equalizer.BuiltIns()["Мягкий бас"].Bands;player.UpdateDsp(settings);await Task.Delay(100);
   if(!player.ProcessingActive || player.HeadroomDb>=0 || !player.IsPlaying)throw new Exception("ASIO live DSP failed");
   settings.Volume=1;settings.EqualizerEnabled=false;player.UpdateDsp(settings);await Task.Delay(100);if(player.ProcessingActive)throw new Exception("ASIO DSP bypass failed");
   rows.Add(new{mode="ASIO",liveVolume=true,liveEqualizer=true,returnToBypass=true,silentDataOnly=true});
   player.Pause();player.Seek(.2,settings);player.Resume(settings);await Task.Delay(100);
  }
  try
  {
   foreach(var (bits,sampleRate) in new[]{(16,44100),(24,96000),(24,192000),(32,96000)})
   {
    var silent=Path.Combine(directory,$"silence-{bits}-{sampleRate}.wav");var exact=new WaveFormat(sampleRate,bits,2);
    using(var writer=new WaveFileWriter(silent,exact)){var zeros=new byte[exact.AverageBytesPerSecond];writer.Write(zeros,0,zeros.Length);}
    using var player=new AudioPlayer();await player.OpenAsync(Library.ReadTrack(silent),settings,CancellationToken.None);await Task.Delay(220);
    if(player.Position<.08 || player.OutputFormat?.SampleRate!=sampleRate)throw new Exception("ASIO sample rate transition failed");
    rows.Add(new{mode="ASIO",input=AudioPlayer.Describe(exact),output=AudioPlayer.Describe(player.OutputFormat),rendered=true,sampleRatePreserved=true});
   }
  }
  finally{using var restore=new AudioPlayer();await restore.OpenAsync(record,settings,CancellationToken.None);await Task.Delay(100);}
  var device=AudioPlayer.Devices("WASAPI Shared").First(d=>d.Label.Contains("Juli",StringComparison.OrdinalIgnoreCase) && !d.Label.Contains("DIGI",StringComparison.OrdinalIgnoreCase));
  settings=new Preferences{Mode="WASAPI Shared",Device=device.Id};
  using(var player=new AudioPlayer())
  {
   await player.OpenAsync(record,settings,CancellationToken.None);await Task.Delay(250);
   if(player.Position<=0 || !player.IsPlaying)throw new Exception("WASAPI did not render silence");
   settings.Volume=.5;settings.EqualizerEnabled=true;settings.EqualizerBands=Equalizer.BuiltIns()["Рок"].Bands;player.UpdateDsp(settings);await Task.Delay(100);if(!player.ProcessingActive || !player.IsPlaying)throw new Exception("WASAPI live DSP failed");settings.Volume=1;settings.EqualizerEnabled=false;player.UpdateDsp(settings);
   rows.Add(new{mode="WASAPI Shared",device=device.Label,input=AudioPlayer.Describe(format),output=AudioPlayer.Describe(player.OutputFormat),rendered=true});
  }
  await File.WriteAllTextAsync(Path.Combine(directory,"audio-smoke.json"),JsonSerializer.Serialize(new{passed=true,originalAsioRate=rate,silentDataOnly=true,checks=rows,scope="Initialization and silent rendering. No analog or digital loopback comparison."},new JsonSerializerOptions{WriteIndented=true}));
 }
 public static async Task ProbeAsync(string directory)
 {
  var devices=new List<object>();var asioDrivers=new List<object>();
  using var enumerator=new MMDeviceEnumerator();
  foreach(var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
  {
   using(device)
   using(var client=device.AudioClient)
   {
    var formats=new List<object>();
    foreach(int rate in new[]{44100,48000,88200,96000,176400,192000})
    foreach(int bits in new[]{16,24,32})
    {bool supported=client.IsFormatSupported(AudioClientShareMode.Exclusive,new WaveFormat(rate,bits,2));bool extensible=client.IsFormatSupported(AudioClientShareMode.Exclusive,new WaveFormatExtensible(rate,bits,2));formats.Add(new{rate,bits,supported,extensible});}
    devices.Add(new{name=device.FriendlyName,id=device.ID,mixFormat=AudioPlayer.Describe(client.MixFormat),exclusiveFormats=formats});
   }
  }
  foreach(var name in AsioOut.GetDriverNames().Where(n=>n.Contains("Juli",StringComparison.OrdinalIgnoreCase)))
  {
   try
   {
    using var asio=new AsioOut(name);
    var driver=typeof(AsioOut).GetField("driver",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(asio)!;
    var caps=driver.GetType().GetProperty("Capabilities")!.GetValue(driver)!;
    double? rate=caps.GetType().GetProperty("SampleRate")?.GetValue(caps) as double? ?? caps.GetType().GetField("SampleRate")?.GetValue(caps) as double?;
    var supported=new[]{44100,48000,88200,96000,176400,192000}.Select(r=>new{rate=r,supported=asio.IsSampleRateSupported(r)}).ToArray();
    asioDrivers.Add(new{name,currentRate=rate,supportedRates=supported,opened=true});
   }
   catch(Exception ex){asioDrivers.Add(new{name,opened=false,error=ex.Message});}
  }
  Directory.CreateDirectory(directory);
  await File.WriteAllTextAsync(Path.Combine(directory,"audio-devices.json"),JsonSerializer.Serialize(new{devices,asioDrivers,soundPlayed=false,driverSettingsChanged=false},new JsonSerializerOptions{WriteIndented=true}));
 }
}
