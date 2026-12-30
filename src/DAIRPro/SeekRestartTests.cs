using System.IO;
using System.Text.Json;
using NAudio.Wave;
using NAudio.CoreAudioApi;
namespace DAIRPro;
internal static class SeekRestartTests
{
 sealed class ProbeOutput(IWaveProvider source):IWavePlayer
 {
  public WaveFormat OutputWaveFormat=>source.WaveFormat;
  public PlaybackState PlaybackState {get;private set;}
  public float Volume {get;set;}=1;
  public event EventHandler<StoppedEventArgs>? PlaybackStopped;
  public List<EventHandler<StoppedEventArgs>> Pending {get;}=[];
  public int Starts,Stops,Disposals;
  public int Render(int frames){var buffer=new byte[frames*source.WaveFormat.BlockAlign];return source.Read(buffer,0,buffer.Length);}
  public void Init(IWaveProvider provider)=>throw new NotSupportedException();
  public void Play(){Starts++;PlaybackState=PlaybackState.Playing;}
  public void Pause()=>PlaybackState=PlaybackState.Paused;
  public void Stop(){Stops++;PlaybackState=PlaybackState.Stopped;if(PlaybackStopped is {} callback)Pending.Add(callback);}
  public void QueueEnd(){if(PlaybackStopped is {} callback)Pending.Add(callback);}
  public void DeliverPending(){foreach(var callback in Pending.ToArray())callback(this,new StoppedEventArgs());Pending.Clear();}
  public void End(){PlaybackState=PlaybackState.Stopped;PlaybackStopped?.Invoke(this,new StoppedEventArgs());}
  public void Dispose(){Disposals++;Stop();}
 }
 static void Assert(bool condition,string message){if(!condition)throw new Exception(message);}
 public static async Task RunAsync(string directory)
 {
  var formats=new List<object>();
  foreach(int rate in new[]{44100,48000,96000,192000})
  foreach(int channels in new[]{1,2})
  foreach(int bits in new[]{8,16,24,32})VerifyFade(new WaveFormat(rate,bits,channels),formats);
  VerifyFade(WaveFormat.CreateIeeeFloatWaveFormat(48000,2),formats);
  var continuousFormats=new List<object>();
  foreach(int rate in new[]{44100,48000,96000,192000})
  foreach(int channels in new[]{1,2})
  foreach(int bits in new[]{8,16,24,32})VerifyContinuous(new WaveFormat(rate,bits,channels),continuousFormats);
  VerifyContinuous(WaveFormat.CreateIeeeFloatWaveFormat(48000,2),continuousFormats);
  var path=Path.Combine(directory,"seek-source.wav");var format=new WaveFormat(44100,16,2);
  using(var writer=new WaveFileWriter(path,format))writer.Write(new byte[format.AverageBytesPerSecond*30],0,format.AverageBytesPerSecond*30);
  var outputs=new List<ProbeOutput>();int ended=0;
  using(var player=new AudioPlayer(Decoder.OpenAsync,source=>{var probe=new ProbeOutput(source);outputs.Add(probe);return probe;}))
  {
   player.Ended+=_=>ended++;var preferences=new Preferences{Mode="WASAPI Exclusive"};
   await player.OpenAsync(Library.ReadTrack(path),preferences,CancellationToken.None);
   var first=outputs.Single();first.QueueEnd();
   player.Seek(15,preferences);first.DeliverPending();
   Assert(outputs.Count==1 && first.Disposals==0 && first.Stops==0 && first.Starts==1,"Seek stopped or restarted continuous output");
   Assert(player.IsPlaying && Math.Abs(player.Position-15)<.001 && ended==0,"Stale stopped notification changed playback");
   first.Render(2000);Assert(player.Position>15 && player.Position<15.1,"Queued seek not applied during rendering");
   for(int i=0;i<10;i++)player.Seek(i+1,preferences);
   Assert(outputs.Count==1 && first.Starts==1 && first.Stops==0 && player.Position==10,"Repeated seeking restarted output");
   player.Seek(double.NaN,preferences);Assert(player.Position==10 && first.Starts==1,"Nonfinite seek was not ignored");
   player.Seek(-10,preferences);Assert(player.Position==0,"Negative seek not clamped");
   player.Seek(12,preferences);player.Pause();Assert(first.Disposals==1 && player.IsPaused && player.Position==12,"Pause did not commit pending seek and release endpoint");
   player.Seek(7,preferences);Assert(player.IsPaused && player.Position==7 && outputs.Count==1,"Paused seek resumed sound");
   player.Resume(preferences);Assert(outputs.Count==2 && player.IsPlaying && player.Position==7,"Resume did not rebuild released output");
   first.DeliverPending();Assert(ended==0,"Old output end affected resumed output");
   var second=outputs.Last();second.Render(format.SampleRate*24);second.Render(2);
   player.Seek(3,preferences);Assert(player.IsPlaying && Math.Abs(player.Position-3)<.001 && second.Starts==2,"Seek after input drained did not restart rendering");
   outputs.Last().End();Assert(ended==1,"Natural end notification lost");
  }
  await File.WriteAllTextAsync(Path.Combine(directory,"seek-restart.json"),JsonSerializer.Serialize(new{passed=true,outputReused=true,noStopOrStartOnPlayingSeek=true,staleEventsIgnored=true,repeatedSeek=true,pausedSeek=true,seekFromDrained=true,naturalEnd=true,fadeMillisecondsEachSide=8,formats,continuousFormats,soundPlayed=false,scope="Continuous PCM seeking and lifecycle with a simulated renderer; hardware is checked separately."},new JsonSerializerOptions{WriteIndented=true}));
 }
 static void VerifyContinuous(WaveFormat format,List<object> rows)
 {
  int half=format.SampleRate/2,fade=Math.Max(2,(int)Math.Round(format.SampleRate*.008)),bytes=format.BitsPerSample/8;
  byte[] raw=new byte[format.SampleRate*format.BlockAlign];
  for(int i=0;i<format.SampleRate;i++)for(int c=0;c<format.Channels;c++)
   DspProvider.Encode(raw.AsSpan(i*format.BlockAlign+c*bytes,bytes),format,(i<half?.5:-.25)*(c==0?1:-.5));
  using var stream=new ExactWaveStream(new RawSourceWaveStream(new MemoryStream(raw),format));
  var dsp=new DspProvider(stream,new Preferences());var provider=new ContinuousSeekProvider(stream,dsp);
  var untouched=new byte[100*format.BlockAlign];provider.Read(untouched,0,untouched.Length);
  Assert(untouched.SequenceEqual(raw.Take(untouched.Length)),"Continuous provider changed ordinary unity playback");
  Assert(provider.TrySeek(.5) && provider.Position==.5,"Continuous seek destination not visible immediately");
  int frames=fade*2+111,total=0;var actual=new byte[frames*format.BlockAlign];
  while(total<actual.Length)
  {
   int size=Math.Min(37*format.BlockAlign,actual.Length-total);var guarded=new byte[size+14];Array.Fill(guarded,(byte)197);
   int read=provider.Read(guarded,7,size);Assert(read==size,"Continuous seek inserted a short read or end-of-stream");
   Assert(guarded.Take(7).All(b=>b==197) && guarded.Skip(7+size).All(b=>b==197),"Continuous seek wrote outside buffer");
   Array.Copy(guarded,7,actual,total,read);total+=read;
  }
  double tolerance=Math.Max(Math.Pow(2,1-format.BitsPerSample),1e-7),previous=.5;
  for(int i=0;i<fade;i++)
  {
   double value=DspProvider.Decode(actual.AsSpan(i*format.BlockAlign,bytes),format);
   Assert(value<=previous+tolerance && value>=0,"Fade-out not monotonic");previous=value;
  }
  Assert(previous==0 && DspProvider.Decode(actual.AsSpan(fade*format.BlockAlign,bytes),format)==0,"Seek cut did not meet at silence");
  previous=0;
  for(int i=fade;i<fade*2;i++)
  {
   double value=DspProvider.Decode(actual.AsSpan(i*format.BlockAlign,bytes),format);
   Assert(value<=previous+2*tolerance && value>=-.25-tolerance,"Fade-in departs from monotonic envelope beyond dither");previous=value;
   if(format.Channels==2){double other=DspProvider.Decode(actual.AsSpan(i*format.BlockAlign+bytes,bytes),format);Assert(Math.Abs(other+value*.5)<=2*tolerance,"Continuous seek changed stereo balance");}
  }
  Assert(actual.Skip(fade*2*format.BlockAlign).SequenceEqual(raw.Skip((half+fade)*format.BlockAlign).Take(111*format.BlockAlign)),"Seek did not restore exact PCM after transition");
  provider.TrySeek(.6);provider.Read(new byte[37*format.BlockAlign],0,37*format.BlockAlign);provider.TrySeek(.7);
  Assert(provider.Position==.7,"Latest click not coalesced");provider.CommitPending();
  long expected=(long)(TimeSpan.FromSeconds(.7).TotalSeconds*format.AverageBytesPerSecond);expected-=expected%format.BlockAlign;
  Assert(stream.Position==expected,"Pending destination lost on pause");
  stream.Position=stream.Length-format.BlockAlign;dsp.Reset();Assert(provider.TrySeek(.5),"Seek near old EOF rejected");
  int crossing=(fade*2+50)*format.BlockAlign;Assert(provider.Read(new byte[crossing],0,crossing)==crossing,"Old EOF interrupted pending seek");
  stream.CurrentTime=stream.TotalTime;dsp.Reset();provider.Read(new byte[format.BlockAlign],0,format.BlockAlign);
  Assert(!provider.TrySeek(.1),"Drained render must use explicit restart path");
  rows.Add(new{rate=format.SampleRate,bits=format.BitsPerSample,channels=format.Channels,encoding=format.Encoding.ToString(),fadeOutAndIn=true,noZeroRead=true,latestDestination=true,exactPcmAfterTransition=true});
 }
 static void VerifyFade(WaveFormat format,List<object> rows)
 {
  int fadeFrames=Math.Max(2,(int)Math.Round(format.SampleRate*.008)),frames=fadeFrames+111,bytes=format.BitsPerSample/8;
  byte[] raw=new byte[frames*format.BlockAlign];
  for(int i=0;i<frames;i++)for(int c=0;c<format.Channels;c++)DspProvider.Encode(raw.AsSpan(i*format.BlockAlign+c*bytes,bytes),format,c==0?.5:-.25);
  using var stream=new RawSourceWaveStream(new MemoryStream(raw),format);
  var processor=new DspProvider(stream,new Preferences());processor.FadeInAfterSeek();
  var actual=new byte[raw.Length];int total=0;
  while(total<actual.Length){int count=Math.Min(format.BlockAlign*37,actual.Length-total);var buffer=new byte[count+14];Array.Fill(buffer,(byte)197);int read=processor.Read(buffer,7,count);Assert(buffer.Take(7).All(b=>b==197) && buffer.Skip(7+count).All(b=>b==197),"Fade wrote outside read region");Array.Copy(buffer,7,actual,total,read);total+=read;}
  double previous=-1,tolerance=Math.Pow(2,1-format.BitsPerSample);
  for(int i=0;i<fadeFrames;i++)
  {
   double sample=DspProvider.Decode(actual.AsSpan(i*format.BlockAlign,bytes),format);
   Assert(sample>=previous-2*tolerance && sample>=-tolerance && sample<=.5+tolerance,"Seek fade departs from monotonic envelope beyond dither");previous=sample;
   if(format.Channels==2){double other=DspProvider.Decode(actual.AsSpan(i*format.BlockAlign+bytes,bytes),format);Assert(Math.Abs(other+sample*.5)<=Math.Max(2*tolerance,1e-7),"Seek fade changed stereo balance");}
  }
  Assert(DspProvider.Decode(actual.AsSpan(0,bytes),format)==0,"Seek fade did not begin at silence");
  Assert(actual.Skip(fadeFrames*format.BlockAlign).SequenceEqual(raw.Skip(fadeFrames*format.BlockAlign)),"PCM after seek fade was not exact");
  stream.Position=0;processor.Reset();var bypass=new byte[raw.Length];processor.Read(bypass,0,bypass.Length);Assert(raw.SequenceEqual(bypass),"Reset did not restore byte bypass");
  rows.Add(new{rate=format.SampleRate,bits=format.BitsPerSample,channels=format.Channels,encoding=format.Encoding.ToString(),fadeMonotonicWithinDither=true,balancePreserved=true,bypassRestored=true});
 }
 public static async Task SmokeWasapiAsync(string directory)
 {
  var devices=AudioPlayer.Devices("WASAPI Shared");var device=devices.FirstOrDefault(d=>d.Label.Contains("Bathys",StringComparison.OrdinalIgnoreCase) && !d.Label.Contains("Hands-Free",StringComparison.OrdinalIgnoreCase));
  var rows=new List<object>();
  if(device is not null)
  {
   using var enumerator=new MMDeviceEnumerator();using var endpoint=enumerator.GetDevice(device.Id);using var client=endpoint.AudioClient;
   foreach(string mode in new[]{"WASAPI Shared","WASAPI Exclusive"})
   foreach(int rate in new[]{44100,48000})
   {
    var format=new WaveFormat(rate,16,2);
    if(mode=="WASAPI Exclusive" && !client.IsFormatSupported(AudioClientShareMode.Exclusive,format)){rows.Add(new{mode,rate,supported=false});continue;}
    var file=Path.Combine(directory,$"silence-{rate}.wav");
    using(var writer=new WaveFileWriter(file,format))writer.Write(new byte[format.AverageBytesPerSecond*20],0,format.AverageBytesPerSecond*20);
    var settings=new Preferences{Mode=mode,Device=device.Id};using var player=new AudioPlayer();int ended=0;player.Ended+=_=>ended++;
    await player.OpenAsync(Library.ReadTrack(file),settings,CancellationToken.None);await Task.Delay(350);
    Assert(player.IsPlaying && player.Position>.05,"WASAPI rendering stalled");
    var clocks=new List<object>();
    foreach(int target in new[]{10,3,15,1})
    {
     long before=player.RenderedBytes;
     player.Seek(target,settings);await Task.Delay(350);
     Assert(player.IsPlaying && player.Position>target && player.Position<target+2 && ended==0,"WASAPI seek failed or stale buffers/end events remained");
     long after=player.RenderedBytes;Assert(after>before,"WASAPI hardware clock reset or stalled during seek");
     clocks.Add(new{target,before,after});
    }
    player.Pause();player.Seek(6,settings);Assert(player.IsPaused && Math.Abs(player.Position-6)<.01,"WASAPI paused seek failed");
    player.Resume(settings);await Task.Delay(350);Assert(player.IsPlaying && player.Position>6,"WASAPI resume failed");
    rows.Add(new{mode,rate,supported=true,output=AudioPlayer.Describe(player.OutputFormat),repeatedSeek=true,continuousHardwareClock=true,clocks,pausedSeek=true,resume=true});
   }
  }
  await File.WriteAllTextAsync(Path.Combine(directory,"wasapi-seek-smoke.json"),JsonSerializer.Serialize(new{passed=true,device=device?.Label,available=device is not null,silentDataOnly=true,checks=rows,scope="Silent rendering and transport on the connected Bathys endpoint; no listening test or loopback comparison."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
