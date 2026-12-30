using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyPlaybackOptionsAsync(string directory)
 {
  var checks=new List<string>();void Check(bool value,string label){if(!value)throw new Exception(label);checks.Add(label);}
  byte[] Pcm(WaveFormat format,int frames,double value){var data=new byte[frames*format.BlockAlign];int bytes=format.BitsPerSample/8;for(int i=0;i<data.Length;i+=bytes)DspProvider.Encode(data.AsSpan(i,bytes),format,value);return data;}
  bool Samples(byte[] data,WaveFormat format,int from,int length,double value){int size=format.BitsPerSample/8;return Enumerable.Range(from*format.Channels,length*format.Channels).All(i=>Math.Abs(DspProvider.Decode(data.AsSpan(i*size,size),format)-value)<=2/Math.Pow(2,format.BitsPerSample-1));}
  foreach(int bits in new[]{16,24,32})foreach(string mode in new[]{"off","track","album"})
  {
   var format=new WaveFormat(192000,bits,2);int warmup=(int)Math.Round(format.SampleRate*.008);var bytes=Pcm(format,warmup+73,.25);var second=Pcm(format,89,.125);CollectionOutput? output=null;
   var a=new Track{Path="a",ReplayGainTrackGain=20*Math.Log10(.5),ReplayGainAlbumGain=20*Math.Log10(.7)};
   var b=new Track{Path="b",ReplayGainTrackGain=20*Math.Log10(.25),ReplayGainAlbumGain=20*Math.Log10(.7)};
   var pref=new Preferences{Mode="WASAPI Shared",Volume=1,ReplayGainMode=mode,EqualizerEnabled=true,EqualizerEngine="fir"};
   using var player=new AudioPlayer((path,_)=>Task.FromResult(MemoryTrack(path=="a"?bytes:second,format)),source=>output=new(source));
   await player.OpenAsync(a,pref,CancellationToken.None);
   // The transport test checks the initial envelope; this checks stable RG at a gapless boundary.
   output!.Source.Read(new byte[warmup*format.BlockAlign],0,warmup*format.BlockAlign);await player.PrepareNextAsync(b);
   var actual=new byte[73*format.BlockAlign+second.Length];Check(output.Source.Read(actual,0,actual.Length)==actual.Length,"gapless RG sample count · "+bits+" · "+mode);
   double firstGain=mode=="off"?1:mode=="track"?.5:.7,lastGain=mode=="off"?1:mode=="track"?.25:.7;
   Check(Samples(actual,format,0,73,.25*firstGain) && Samples(actual,format,73,89,.125*lastGain),"gain changes at the exact gapless boundary · "+bits+" · "+mode);
   if(mode=="off")Check(actual.SequenceEqual(bytes.Skip(warmup*format.BlockAlign).Concat(second)),"disabled RG is byte exact after initial transport envelope · "+bits);
   player.Poll();Check(player.ActiveTrack==b && output.Starts==1 && output.Stops==0,"RG keeps one continuous output · "+bits+" · "+mode);
  }
  var basic=new WaveFormat(8000,16,2);int block=basic.BlockAlign;
  using(var a=MemoryTrack(Pcm(basic,1000,.4),basic)){
   var b=MemoryTrack(Pcm(basic,1000,.1),basic);
   int switched=0;Check(a.Stream.Queue(b,()=>switched++,200),"crossfade queues compatible stereo");
   var mixed=new byte[1800*block];
   using var flatFir=new DspProvider(a.Stream,new Preferences{EqualizerEnabled=true,EqualizerEngine="fir"});
   Check(flatFir.Read(mixed,0,mixed.Length)==mixed.Length && switched==1,"flat FIR overlap shortens output by 200 frames and advances once");
   Check(Samples(mixed,basic,799,2,.4) && Samples(mixed,basic,999,2,.1),"crossfade begins and ends at the original amplitudes");
   Check(Math.Abs(DspProvider.Decode(mixed.AsSpan(900*block,2),basic)-.25)<.005,"overlap smoothly blends both tracks");
  }
  var beatsA=new double[325];var beatsB=new double[325];foreach(int beat in new[]{18,61,103,145,192}){beatsB[beat]=.2;beatsA[beat+22]=.2;}
  Check(MixChoice.AlignedFrames(beatsA,beatsB,160,300*160,25)==303*160,"AutoMix aligns rhythmic accents rather than always using the fixed duration");
  Check(MixChoice.AlignedFrames(new double[325],beatsB,160,300*160,25)==300*160,"AutoMix falls back on silence");
  Check(MixChoice.From(new Preferences{Mode="ASIO",TrackTransition="automix"})==default && MixChoice.From(new Preferences{Mode="WASAPI Shared"})==default,"opt-in mixing never changes direct output or default settings");
  var high=new WaveFormat(192000,24,2);var source=Pcm(high,19200,.25);
  using(var original=MemoryTrack(source,high))
  {
   original.Stream.ReplayGainTrack=new Track();original.Stream.ConfigureReplayGain(new Preferences{ReplayGainMode="album"});var dsp=new DspProvider(original.Stream,new());var data=new byte[source.Length];dsp.Read(data,0,data.Length);Check(data.SequenceEqual(source),"missing album tags preserve all Hi-Res bytes");
  }
  var limited=ReplayGain.Resolve(new Track{ReplayGainTrackGain=6.020599913,ReplayGainTrackPeak=.8},new("track",true));
  Check(Math.Abs(limited.Gain-1.25)<1e-12 && limited.Status.Contains("по пику"),"peak metadata limits positive gain without a compressor");
  Check(ReplayGain.Resolve(new Track{ReplayGainTrackGain=double.NaN},new("track",true)).Gain==1 && ReplayGain.ValidPeak(double.PositiveInfinity) is null,"malformed gain and peak metadata are ignored");
  Check(ReplayGain.Resolve(new Track{ReplayGainTrackGain=-9},new("album",true)).Gain==1,"album mode never falls back to unrelated track gain");
  using(var original=MemoryTrack(Pcm(high,100,.75),high))
  {
   var p=new Preferences{Volume=.5,EqualizerEnabled=true,EqualizerPreamp=20*Math.Log10(.5),ReplayGainMode="track",ReplayGainPreventClipping=false};original.Stream.ReplayGainTrack=new Track{ReplayGainTrackGain=20*Math.Log10(2)};original.Stream.ConfigureReplayGain(p);
   var dsp=new DspProvider(original.Stream,p);var data=new byte[100*high.BlockAlign];dsp.Read(data,0,data.Length);
   Check(Samples(data,high,0,100,.375) && dsp.ClippedSamples==0,"ReplayGain, volume and EQ combine before integer quantization");
  }
  using(var original=MemoryTrack(source,high))
  {
   var p=new Preferences{ReplayGainMode="track"};original.Stream.ReplayGainTrack=new Track{ReplayGainTrackGain=20*Math.Log10(.5)};original.Stream.ConfigureReplayGain(p);var dsp=new DspProvider(original.Stream,p);
   var data=new byte[high.BlockAlign*5000];dsp.Read(data,0,high.BlockAlign*10);p.ReplayGainMode="off";original.Stream.ConfigureReplayGain(p);dsp.Configure(p);dsp.Read(data,0,data.Length);
   Check(DspProvider.Decode(data.AsSpan(0,3),high)>.125 && Samples(data,high,4999,1,.25),"manual RG change uses a short gain ramp and reaches unity");
  }
  using(var original=MemoryTrack(Pcm(high,17,.25),high))
  {
   var p=new Preferences{ReplayGainMode="track"};original.Stream.ReplayGainTrack=new Track{ReplayGainTrackGain=20*Math.Log10(.5)};original.Stream.ConfigureReplayGain(p);
   var next=MemoryTrack(Pcm(high,13,.25),high);next.Stream.ReplayGainTrack=new Track{ReplayGainTrackGain=20*Math.Log10(.25)};original.Stream.Queue(next,()=>{});
   var promoted=new AudioPlayer.PausableProvider(original.Stream);var dsp=new DspProvider(promoted,p);var data=new byte[30*8];dsp.Read(data,0,data.Length);
   Check(Samples(data,promoted.WaveFormat,0,17,.125) && Samples(data,promoted.WaveFormat,17,13,.0625),"ASIO 24-to-32-bit packing retains ReplayGain frame boundaries");
  }
  string wav=Path.Combine(directory,"hires.wav"),flac=Path.Combine(directory,"hires.flac");using(var writer=new WaveFileWriter(wav,high))writer.Write(source,0,source.Length);
  Check(Library.ReadTrack(wav).ReplayGainTrackGain is null && new Preferences().ReplayGainMode=="off","absent file tags stay absent and ReplayGain defaults to off");
  var start=new ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
  foreach(string arg in new[]{"--silent","--force","--output-name",flac,"-T","REPLAYGAIN_TRACK_GAIN=-6.020599913 dB","-T","REPLAYGAIN_TRACK_PEAK=0.25","-T","REPLAYGAIN_ALBUM_GAIN=-3.010299957 dB","-T","REPLAYGAIN_ALBUM_PEAK=0.5","--",wav})start.ArgumentList.Add(arg);
  using(var encoder=Process.Start(start)!){var error=encoder.StandardError.ReadToEndAsync();await encoder.WaitForExitAsync();if(encoder.ExitCode!=0)throw new Exception(await error);}
  var fileHash=SHA256.HashData(File.ReadAllBytes(flac));var metadata=Library.ReadTrack(flac);
  Check(metadata.Bits==24 && metadata.SampleRate==192000 && Math.Abs(metadata.ReplayGainTrackGain!.Value+6.020599913)<1e-8 && metadata.ReplayGainAlbumPeak==.5,"real 24/192 FLAC tags are read as gain dB and linear peaks");
  CollectionOutput? flacOutput=null;using(var player=new AudioPlayer(Decoder.OpenAsync,s=>flacOutput=new(s)))
  {await player.OpenAsync(metadata,new Preferences{ReplayGainMode="track"},CancellationToken.None);var data=new byte[source.Length];flacOutput!.Source.Read(data,0,data.Length);Check(Samples(data,high,0,19200,.125),"tagged Hi-Res FLAC renders the expected gain");}
  Check(fileHash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(flac))),"playback and tag reading never rewrite audio files");
  string cue=Path.Combine(directory,"hires.cue");File.WriteAllText(cue,"REM REPLAYGAIN_ALBUM_GAIN -4.0 dB\nREM REPLAYGAIN_ALBUM_PEAK 0.5\nFILE \"hires.wav\" WAVE\nTRACK 01 AUDIO\nREM REPLAYGAIN_TRACK_GAIN -6.0 dB\nREM REPLAYGAIN_TRACK_PEAK 0.25\nINDEX 01 00:00:00\nTRACK 02 AUDIO\nREM REPLAYGAIN_TRACK_GAIN -8.0 dB\nINDEX 01 00:00:03\n");
  var cueTracks=Library.ReadTracks(cue);Check(cueTracks[0].ReplayGainTrackGain==-6 && cueTracks[1].ReplayGainTrackGain==-8 && cueTracks.All(t=>t.ReplayGainAlbumGain==-4),"CUE supports separate track gains and a common album gain");
  var memory=new Preferences{Mode="ASIO",Device="Juli@",Volume=.12,EqualizerEnabled=true,EqualizerPreamp=-3,EqualizerStereoWidth=1.13,EqualizerPresetName="KEF custom",ReplayGainMode="album",ActiveProfileId="kef"};memory.EqualizerBands[4]=-2;OutputMemory.Save(memory);
  memory.Mode="WASAPI Shared";memory.Device="Bathys";memory.Volume=.4;memory.EqualizerEnabled=false;memory.ReplayGainMode="track";memory.ActiveProfileId="bathys";OutputMemory.Save(memory);
  Check(OutputMemory.Restore(memory,"ASIO","Juli@","kef") && memory.Volume==.12 && memory.EqualizerPreamp==-3 && memory.EqualizerBands[4]==-2 && memory.EqualizerPresetName=="KEF custom" && memory.ReplayGainMode=="album","Juli@ restores volume, complete EQ and ReplayGain");
  Check(OutputMemory.Restore(memory,"WASAPI Shared","Bathys","bathys") && memory.Volume==.4 && !memory.EqualizerEnabled && memory.ReplayGainMode=="track","Bathys restores its independent settings");
  memory.Mode="ASIO";memory.Device="Juli@";memory.ActiveProfileId="ft1";memory.Volume=.07;OutputMemory.Save(memory);
  Check(OutputMemory.Restore(memory,"ASIO","Juli@","kef") && memory.Volume==.12,"two profiles on one output keep separate settings");
  memory.RememberOutputSettings=false;Check(!OutputMemory.Restore(memory,"ASIO","Juli@") && memory.Volume==.12,"memory can be disabled without changing current settings");memory.RememberOutputSettings=true;Library.Save(memory);
  var saved=Library.Load();Check(OutputMemory.Restore(saved,"WASAPI Shared","Bathys","bathys") && saved.Volume==.4 && saved.ReplayGainMode=="track","device settings survive JSON roundtrip");
  string shared=AudioTract.Describe(high,new WaveFormat(48000,32,2),"WASAPI Shared",false,"EQ включён");
  Check(shared.Contains("24/192 → выход 32/48") && shared.Contains("192 → 48") && shared.Contains("Обработка Windows возможна"),"status reports the actual Shared rate conversion without claiming bit-perfect output");
  string asio=AudioTract.Describe(high,new WaveFormat(192000,32,2),"ASIO",false,"Без DSP плеера");Check(asio.Contains("Исходная частота сохранена") && asio.Contains("контейнер 32 бит"),"status distinguishes original sample rate from the ASIO container");
  Library.Save(new Preferences{Mode="WASAPI Shared",Volume=1,Gapless=false});int starts=0;CollectionOutput? uiOutput=null;
  var ui=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(source,high)),s=>{starts++;return uiOutput=new(s);})){Opacity=0,ShowInTaskbar=false,ShowActivated=false};ui.timer.Stop();
  try
  {
   ui.Show();await ui.InitializeLibraryAsync([flac]);await ui.StartTrackAsync(ui.tracks[0],true);int stops=uiOutput!.Stops;
   ui.ApplyPlaybackSettings(ui.preferences.Mode,ui.preferences.Device,ui.preferences.ChannelOffset,"album",true,true);
   Check(starts==1 && uiOutput.Stops==stops && ui.audio.IsPlaying && ui.StatusText.Text.Contains("ReplayGain · альбом"),"ReplayGain changes in settings keep the current track playing");
   ui.RenderPreview(Path.Combine(directory,"audio-tract.png"),1140,790);
   ui.RenderPreview(Path.Combine(directory,"audio-tract-compact.png"),700,540);
   var statusOrigin=ui.StatusText.TranslatePoint(new Point(),ui.RootSurface);var transportOrigin=ui.TransportPanel.TranslatePoint(new Point(),ui.RootSurface);
   Check(statusOrigin.Y+ui.StatusText.ActualHeight<=transportOrigin.Y && statusOrigin.X+ui.StatusText.ActualWidth<=ui.RootSurface.ActualWidth,"Hi-Res audio status fits above transport in a compact window");
   var settings=new OutputSettings(ui.preferences);settings.RenderPreview(Path.Combine(directory,"playback-settings.png"));settings.Close();
   var available=AudioPlayer.Devices("WASAPI Shared").FirstOrDefault();
   if(available is not null)
   {
    string previousDevice=ui.preferences.Device;var remembered=new Preferences{Mode="WASAPI Shared",Device=available.Id,Volume=.2,ReplayGainMode="track",OutputMemories=ui.preferences.OutputMemories};OutputMemory.Save(remembered);
    ui.ApplyPlaybackSettings("WASAPI Shared",available.Id,0,"track",true,true);
    Check(ui.audio.IsPaused && ui.preferences.Volume==.2 && ui.VolumeSlider.Value==20,"selecting another output restores its volume and pauses playback");
    Check(await ui.ResumeSelectedOutput("WASAPI Shared",available.Id) && ui.audio.IsPlaying && ui.preferences.Volume==.2 && ui.preferences.ReplayGainMode=="track","explicit resume after disconnect restores output settings before playing");
    ui.ApplyPlaybackSettings("WASAPI Shared",previousDevice,0,"album",true,true);
    Check(ui.preferences.Volume==1 && ui.preferences.ReplayGainMode=="album","returning to the first output restores its independent settings");
   }
  }
  finally{ui.Close();}
  File.WriteAllText(Path.Combine(directory,"playback-options.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real FLAC metadata and decoding; 16/24/32-bit 192k PCM, gain, gapless boundary and ASIO packing assertions; WPF settings/status and persistent output snapshots. No hardware sound or audible quality claim."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
