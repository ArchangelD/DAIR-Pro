using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifySeekLatencyAsync(string directory)
 {
  var checks=new List<string>();void Check(bool value,string label){if(!value)throw new Exception(label);checks.Add(label);}
  var format=new WaveFormat(192000,24,2);var bytes=new byte[format.AverageBytesPerSecond*30];CollectionOutput? output=null;
  Library.Save(new Preferences{Gapless=false,Volume=1});
  var window=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(bytes,format)),source=>output=new(source))){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  void Press(System.Windows.Controls.Slider slider)=>slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=PreviewMouseLeftButtonDownEvent,Handled=true});
  void Release(System.Windows.Controls.Slider slider)=>slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=PreviewMouseLeftButtonUpEvent,Handled=true});
  try
  {
   window.Show();await window.StartTrackAsync(new Track{Path="in-memory.wav",Title="Seek latency",DurationSeconds=30},true);
   int starts=output!.Starts;
   bool beforeTarget=false;
   EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Slider),Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((sender,e)=>
   {
    if(ReferenceEquals(sender,window.SeekBar)){window.SeekBar.Value=11;beforeTarget=window.audio.Position==11;}
   }),true);
   window.SeekBar.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=Mouse.PreviewMouseDownEvent,Handled=true});
   Check(beforeTarget,"preview tunnel starts the gesture before the Slider class handler changes its value");Release(window.SeekBar);
   Press(window.SeekBar);window.SeekBar.Value=13;
   Check(window.audio.Position==13 && window.seeking,"main window applies a handled point press before mouse-up");
   window.RefreshPlaybackPosition();Check(window.SeekBar.Value==13,"refresh cannot overwrite a held point press");
   window.SeekBar.Value=20;Check(window.audio.Position==20,"drag updates replace the destination while still holding the button");
   var buffer=new byte[format.AverageBytesPerSecond/10];output.Source.Read(buffer,0,buffer.Length);double progressed=window.audio.Position;
   Release(window.SeekBar);Check(!window.seeking && window.audio.Position==progressed && progressed>20,"release does not seek back or repeat a fade after audio has progressed");
   window.SeekBar.Value=9;Check(window.audio.Position==progressed,"a programmatic slider refresh cannot seek playback");
   window.EnterMiniPlayer();var mini=window.miniPlayer!;
   Press(mini.Seek);mini.Seek.Value=7;
   Check(window.audio.Position==7 && mini.Seeking && window.SeekBar.Value==7,"mini point press seeks immediately without main-slider feedback");
   output.Source.Read(buffer,0,buffer.Length);progressed=window.audio.Position;Release(mini.Seek);
   Check(!mini.Seeking && !window.seeking && window.audio.Position==progressed,"mini release does not repeat its seek");
   window.ReturnFromMini();Check(output.Starts==starts && output.Stops==0,"point presses and dragging preserve the running renderer");window.audio.Pause();Press(window.SeekBar);window.SeekBar.Value=5;
   Check(window.audio.IsPaused && window.audio.Position==5,"immediate seek on pause preserves pause");Release(window.SeekBar);
   Check(output.Starts==starts && output.Stops>0,"only explicit Pause stops and releases the renderer");
   var attempts=new List<int>();int result=WasapiBuffer.Initialize(ms=>{attempts.Add(ms);if(ms<160)throw new COMException("Driver buffer rejected",AudioClientErrorCode.BufferSizeError);return ms;});
   Check(result==160 && attempts.SequenceEqual(new[]{40,80,160}),"driver buffer rejection retries with conservative sizes");
   attempts.Clear();try{WasapiBuffer.Initialize<int>(ms=>{attempts.Add(ms);throw new COMException("Device unavailable",AudioClientErrorCode.DeviceInvalidated);});throw new Exception("Unavailable device accepted");}catch(COMException){}
   Check(attempts.Count==1,"disconnect errors never cause buffer fallback or a different output");
  }
  finally{window.Close();}
  File.WriteAllText(Path.Combine(directory,"seek-latency.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Actual handled WPF press/value-change/release handlers in main and mini windows, 24/192 PCM through an in-memory continuous output. No physical playback or end-to-end latency measurement."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
internal static class WasapiBufferTests
{
 internal static void VerifyZh3(string directory)
 {
  using var enumerator=new MMDeviceEnumerator();using var device=enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active).FirstOrDefault(d=>d.FriendlyName.Contains("Fosi Audio ZH3",StringComparison.OrdinalIgnoreCase))??throw new Exception("Fosi ZH3 not available");
  var checks=new List<object>();
  foreach(int rate in new[]{44100,48000,96000})
  foreach(int depth in new[]{16,24})
  {
   var pcm=new WaveFormat(rate,depth,2);(WaveFormat Format,bool Widened) choice;using(var client=device.AudioClient)choice=ExclusiveFormatChoice.Select(pcm,3,f=>client.IsFormatSupported(AudioClientShareMode.Exclusive,f));
   using var input=new RawSourceWaveStream(new MemoryStream(new byte[pcm.AverageBytesPerSecond]),pcm);IWaveProvider source=choice.Widened?new PcmIn32Provider(input,3,choice.Format):choice.Format.Encoding==WaveFormatEncoding.Extensible?new LayoutWaveProvider(input,3):input;
   WaveFormat actual;using(var output=WasapiBuffer.Create(device,AudioClientShareMode.Exclusive,source)){actual=output.OutputWaveFormat;if(actual.SampleRate!=rate || actual.Channels!=2 || actual.BitsPerSample!=(choice.Widened?32:depth))throw new Exception("Exclusive output format differs from negotiated format");}
   checks.Add(new{rate,choice.Widened,sourceBits=depth,containerBits=actual.BitsPerSample,validBits=choice.Widened?BitConverter.ToUInt16(ChannelLayout.Bytes(choice.Format),22):actual.BitsPerSample,initialized=true,played=false});
  }
  File.WriteAllText(Path.Combine(directory,"zh3-exclusive.json"),JsonSerializer.Serialize(new{passed=true,device=device.FriendlyName,checks,soundPlayed=false,scope="Actual ZH3 exclusive output initialized and disposed; silent buffer only, no Play. Input and conversion validated separately."},new JsonSerializerOptions{WriteIndented=true}));
 }
 internal static void Verify(string directory)
 {
  var rows=new List<object>();
  var pcm=new WaveFormat(96000,24,2);
  byte[] raw={0,0,0x80,255,255,0x7f,255,255,255,0,0,0};
  using(var samples=new RawSourceWaveStream(new MemoryStream(raw),pcm))
  {
   var wrapped=new PcmIn32Provider(samples,3);byte[] output=new byte[20];int got=wrapped.Read(output,2,16);
   byte[] expected={0,0,0,0x80,0,255,255,0x7f,0,255,255,255,0,0,0,0};
   if(got!=16 || !output.Skip(2).Take(16).SequenceEqual(expected) || output[0]!=0 || output[18]!=0 || wrapped.WaveFormat.SampleRate!=96000)throw new Exception("24-bit PCM widening changed sample bits, boundaries or sample rate");
   var bytes=ChannelLayout.Bytes(wrapped.WaveFormat);if(BitConverter.ToUInt16(bytes,22)!=24 || wrapped.WaveFormat.BitsPerSample!=32)throw new Exception("Widened PCM must advertise 24 valid bits in a 32-bit container");
  }
  var pcm16=new WaveFormat(44100,16,2);byte[] raw16={0,0x80,255,0x7f,255,255,0,0};
  using(var input16=new RawSourceWaveStream(new MemoryStream(raw16),pcm16))
  {
   var target=ChannelLayout.Extensible(new WaveFormat(44100,32,2),3,24);var wrapped=new PcmIn32Provider(input16,3,target);byte[] output=new byte[16];
   if(wrapped.Read(output,0,16)!=16 || !output.SequenceEqual(new byte[]{0,0,0,0x80,0,0,255,0x7f,0,0,255,255,0,0,0,0}) || BitConverter.ToUInt16(ChannelLayout.Bytes(wrapped.WaveFormat),22)!=24)throw new Exception("16-in-32 conversion changed PCM samples or format");
  }
  var fallback16=ExclusiveFormatChoice.Select(pcm16,3,f=>f.Encoding==WaveFormatEncoding.Extensible && f.BitsPerSample==32 && BitConverter.ToUInt16(ChannelLayout.Bytes(f),22)==24);
  if(!fallback16.Widened || BitConverter.ToUInt16(ChannelLayout.Bytes(fallback16.Format),22)!=24)throw new Exception("16-bit PCM fallback to 24 valid bits failed");
  var fallback32=ExclusiveFormatChoice.Select(pcm16,3,f=>f.Encoding==WaveFormatEncoding.Extensible && f.BitsPerSample==32 && BitConverter.ToUInt16(ChannelLayout.Bytes(f),22)==32);
  if(!fallback32.Widened)throw new Exception("16-bit PCM fallback to 32 valid bits failed");
  var exact=ExclusiveFormatChoice.Select(pcm,3,_=>true);if(exact.Widened || exact.Format.Encoding!=WaveFormatEncoding.Pcm)throw new Exception("Supported native PCM was changed");
  var ext=ExclusiveFormatChoice.Select(pcm,3,f=>f.Encoding==WaveFormatEncoding.Extensible && f.BitsPerSample==24);if(ext.Widened || ext.Format.BitsPerSample!=24)throw new Exception("Supported extensible PCM was unnecessarily widened");
  var wide=ExclusiveFormatChoice.Select(pcm,3,f=>f.Encoding==WaveFormatEncoding.Extensible && f.BitsPerSample==32);if(!wide.Widened || BitConverter.ToUInt16(ChannelLayout.Bytes(wide.Format),22)!=24)throw new Exception("Exclusive 24-in-32 fallback failed");
  bool refused=false;try{ExclusiveFormatChoice.Select(pcm,3,_=>false);}catch(NotSupportedException){refused=true;}if(!refused)throw new Exception("Unsupported device was not rejected");
  rows.Add(new{checks="packed PCM to 24-in-32, signed extremes, buffer offsets, exact rate, format negotiation and unsupported format"});
  using var enumerator=new MMDeviceEnumerator();
  foreach(var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
  using(device)
  {
   if(!device.FriendlyName.Contains("Bathys",StringComparison.OrdinalIgnoreCase) && !device.FriendlyName.Contains("Juli",StringComparison.OrdinalIgnoreCase))continue;
   foreach(int rate in new[]{44100,48000,192000})
   {
    var format=new WaveFormat(rate,24,2);using var source=new RawSourceWaveStream(new MemoryStream(new byte[format.BlockAlign*2]),format);
    double Measure(WasapiOut output)
    {
     var client=(AudioClient)typeof(WasapiOut).GetField("audioClient",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(output)!;
     return 1000d*client.BufferSize/output.OutputWaveFormat.SampleRate;
    }
    double before;using(var baseline=new WasapiOut(device,AudioClientShareMode.Shared,true,160)){baseline.Init(source);before=Measure(baseline);}
    using var current=WasapiBuffer.Create(device,AudioClientShareMode.Shared,source);double after=Measure(current);
    if(after>before+.1)throw new Exception("New device buffer exceeds previous buffer");
    rows.Add(new{device=device.FriendlyName,format=AudioPlayer.Describe(format),oldBufferMilliseconds=before,newBufferMilliseconds=after});
   }
  }
  File.WriteAllText(Path.Combine(directory,"wasapi-buffer.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks=rows,soundPlayed=false,scope="Physical WASAPI Shared initialization only, without Play: endpoint buffer frames divided by negotiated PCM sample rate. This does not measure Bluetooth or audible end-to-end latency."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
