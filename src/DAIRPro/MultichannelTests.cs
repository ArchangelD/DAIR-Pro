using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using NAudio.Wave;
namespace DAIRPro;

internal static class MultichannelTests
{
 sealed class Output(IWaveProvider source):IWavePlayer
 {
  internal IWaveProvider Source=>source;internal int Starts,Stops;
  public WaveFormat OutputWaveFormat=>source.WaveFormat;public PlaybackState PlaybackState{get;private set;}public float Volume{get;set;}=1;
  public event EventHandler<StoppedEventArgs>? PlaybackStopped{add{}remove{}}
  public void Init(IWaveProvider provider)=>throw new NotSupportedException();public void Play(){Starts++;PlaybackState=PlaybackState.Playing;}public void Pause()=>PlaybackState=PlaybackState.Paused;public void Stop(){Stops++;PlaybackState=PlaybackState.Stopped;}public void Dispose()=>Stop();
 }
 static byte[] Pcm(WaveFormat format,int frames,Func<int,int,double> value)
 {
  var bytes=new byte[frames*format.BlockAlign];int size=format.BitsPerSample/8;for(int i=0;i<frames;i++)for(int ch=0;ch<format.Channels;ch++)DspProvider.Encode(bytes.AsSpan(i*format.BlockAlign+ch*size,size),format,value(i,ch));return bytes;
 }
 static double Sample(byte[] bytes,WaveFormat format,int frame,int ch)=>DspProvider.Decode(bytes.AsSpan(frame*format.BlockAlign+ch*format.BitsPerSample/8,format.BitsPerSample/8),format);
 static RawSourceWaveStream Raw(byte[] bytes,WaveFormat format)=>new(new MemoryStream(bytes,false),format);
 internal static async Task RunAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string text){if(!ok)throw new Exception(text);checks.Add(text);}
  foreach(int channels in new[]{3,4,5,6,7,8})
  {
   var format=new WaveFormat(48000,24,channels);int mask=ChannelLayout.DefaultMask(channels);var wire=ChannelLayout.Extensible(format,mask);
   Check(ChannelLayout.Mask(wire)==mask && ExactWaveStream.SameFormat(ChannelLayout.Standard(wire),format),$"{channels}-channel speaker mask and PCM subtype survive native format marshalling");
   var bytes=Pcm(format,channels,(frame,ch)=>frame==ch?.5:0);using var input=new ExactWaveStream(Raw(bytes,format));var mix=new StereoDownmix(input,mask);var output=new byte[channels*8+10];
   int n=mix.Read(output,5,channels*8);Check(n==channels*8 && output.Take(5).All(b=>b==0) && output.Skip(5+n).All(b=>b==0),$"{channels}-channel downmix honors buffer offset and output frame count");
   var actual=output.AsSpan(5,n).ToArray();Check(Sample(actual,mix.WaveFormat,0,0)>0 && Math.Abs(Sample(actual,mix.WaveFormat,0,1))<1e-9 && Sample(actual,mix.WaveFormat,1,1)>0 && Math.Abs(Sample(actual,mix.WaveFormat,1,0))<1e-9,$"{channels}-channel front L/R remain on their correct side");
   for(int ch=0;ch<channels;ch++)Check(Math.Abs(Sample(actual,mix.WaveFormat,ch,0))+Math.Abs(Sample(actual,mix.WaveFormat,ch,1))>.001,$"{channels}-channel source channel {ch} is represented in the stereo sum");
   using var full=Raw(Pcm(format,30,(_,_)=>1),format);var safety=new StereoDownmix(full,mask);var peak=new byte[30*8];safety.Read(peak,0,peak.Length);Check(Enumerable.Range(0,60).All(i=>Math.Abs(DspProvider.Decode(peak.AsSpan(i*4,4),safety.WaveFormat))<=1) && safety.AttenuationDb<0,$"{channels}-channel correlated full-scale input has conservative fixed headroom");
  }
  var mono192=new WaveFormat(192000,24,1);
  bool Driver(WaveFormat offered)=>offered.SampleRate==192000&&offered.Channels==2&&offered.BitsPerSample==32&&offered.Encoding==WaveFormatEncoding.Pcm;
  var monoPlan=ExclusiveFormatChoice.SelectWithMonoFallback(mono192,4,2,"stereo",Driver);
  Check(monoPlan.DuplicateMono&&monoPlan.Widened&&Driver(monoPlan.Format),"Exclusive puts unsupported 24/192 mono into confirmed ordinary PCM32 stereo at the original rate");
  var originalMono=Pcm(mono192,4,(frame,_)=>new[]{-1d,-.25,0,.75}[frame]);
  using(var monoSource=Raw(originalMono,mono192)){
   var duplicate=new MonoStereoProvider(monoSource);var widened=new PcmIn32Provider(duplicate,3,monoPlan.Format);
   var sample=new byte[36];var count=widened.Read(sample,2,32);
   Check(count==32&&sample.Take(2).All(x=>x==0)&&sample.Skip(34).All(x=>x==0)&&Enumerable.Range(0,4).All(i=>Enumerable.Range(0,2).All(ch=>sample[2+8*i+4*ch]==0&&sample.AsSpan(3+8*i+4*ch,3).SequenceEqual(originalMono.AsSpan(i*3,3)))),"mono duplication and padding are bit exact for signed PCM samples");
  }
  bool refusedMono=false;try{ExclusiveFormatChoice.SelectWithMonoFallback(mono192,4,2,"native",Driver);}catch(NotSupportedException){refusedMono=true;}
  Check(refusedMono&&!ExclusiveFormatChoice.SelectWithMonoFallback(mono192,4,2,"auto",f=>f.Channels==1).DuplicateMono,"strict Native refuses fallback and Auto preserves supported native mono");
  var six=new WaveFormat(48000,24,6);var raw=Pcm(six,48000*2,(frame,ch)=>(ch+1)*.04+Math.Sin(frame*.01)*.01);string wave=Path.Combine(directory,"surround.wav");
  using(var writer=new WaveFileWriter(wave,ChannelLayout.Extensible(six,0x60f)))writer.Write(raw,0,raw.Length);
  using(var decoded=await Decoder.OpenAsync(wave,CancellationToken.None))
  {
   var buffer=new byte[raw.Length];int count=decoded.Stream.Read(buffer,0,buffer.Length);Check(count==raw.Length && buffer.SequenceEqual(raw) && decoded.Stream.ChannelMask==0x60f && decoded.Stream.WaveFormat.Encoding==WaveFormatEncoding.Pcm,"real extensible WAV retains every 5.1 PCM sample and side-speaker mask");
   decoded.Stream.Position=0;decoded.WarmPrefix(CancellationToken.None);Check(decoded.Stream.ChannelMask==0x60f,"prepared prefix preserves the original layout mask");
  }
  foreach(var encoding in new[]{WaveFormatEncoding.Pcm,WaveFormatEncoding.IeeeFloat})
  {
   var format=encoding==WaveFormatEncoding.Pcm?new WaveFormat(96000,32,6):WaveFormat.CreateIeeeFloatWaveFormat(96000,6);string file=Path.Combine(directory,encoding+".wav");var bytes=Pcm(format,60,(_,ch)=>.02*(ch+1));
   using(var writer=new WaveFileWriter(file,ChannelLayout.Extensible(format,0x3f)))writer.Write(bytes,0,bytes.Length);
   using var decoded=await Decoder.OpenAsync(file,CancellationToken.None);var actual=new byte[bytes.Length];decoded.Stream.Read(actual,0,actual.Length);Check(decoded.Stream.WaveFormat.Encoding==encoding && actual.SequenceEqual(bytes),$"32-bit {encoding} extensible subtype is not confused with the other representation");
  }
  string flac=Path.ChangeExtension(wave,".flac");var start=new ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};foreach(var argument in new[]{"--silent","--force","--verify","--output-name",flac,"--",wave})start.ArgumentList.Add(argument);
  using(var process=Process.Start(start)!){string error=await process.StandardError.ReadToEndAsync();await process.WaitForExitAsync();if(process.ExitCode!=0)throw new Exception(error);}
  using(var decoded=await Decoder.OpenAsync(flac,CancellationToken.None)){var actual=new byte[raw.Length];decoded.Stream.Read(actual,0,actual.Length);Check(actual.SequenceEqual(raw) && decoded.Stream.WaveFormat.Channels==6 && decoded.Stream.ChannelMask==0x60f,"real 5.1 FLAC uses native streaming decode and preserves the FLAC channel-mask comment");}
  using(var a=new ExactWaveStream(Raw(raw,six)))using(var b=new DecodedTrack(new WaveFileReader(wave)))Check(!a.Queue(b,()=>{}),"gapless queue refuses a different speaker layout even when channel count and resolution match");
  using(var mono=new ExactWaveStream(Raw(new byte[100],new WaveFormat(48000,16,1))))Check(mono.ChannelMask==4,"legacy mono layout remains unchanged");
  Check(ChannelLayout.Mix("auto",6,2) && ChannelLayout.Mix("auto",6,4) && !ChannelLayout.Mix("auto",6,6) && ChannelLayout.Mix("stereo",6,8),"automatic routing distinguishes stereo/four-channel exits from true six-channel exits");
  bool rejected=false;try{ChannelLayout.Mix("native",6,4);}catch(NotSupportedException ex){rejected=ex.Message.Contains("6") && ex.Message.Contains("Стерео");}Check(rejected,"strict native routing explains that a four-channel exit cannot reproduce six independent channels");
  rejected=false;try{_ =ChannelLayout.ValidateMask(3,6);}catch(NotSupportedException){rejected=true;}Check(rejected,"invalid speaker masks are rejected before audio output");
  Check(ChannelLayout.EndpointMask(0x3f,0x60f,6)==0x60f,"equivalent 5.1 back/side endpoint layouts preserve PCM order while matching the Windows speaker declaration");
  var track=Library.ReadTrack(wave);Output? renderer=null;
  using(var native=new AudioPlayer(Decoder.OpenAsync,source=>renderer=new(source),channelCapacity:_=>6))
  {
   var preferences=new Preferences{Mode="ASIO",Device="test",MultichannelMode="native",Volume=1};await native.OpenAsync(track,preferences,CancellationToken.None);var output=new byte[600*six.BlockAlign];renderer!.Source.Read(output,0,output.Length);
   Check(native.SourceFormat?.Channels==6 && native.OutputFormat?.Channels==6 && !native.DownmixActive && output.SequenceEqual(raw.Take(output.Length)),"native 5.1 playback delivers all six channels byte-for-byte with DSP off");
   var snapshot=AudioPathDetails.Capture(native,track,preferences,"test",false,false,"");Check(snapshot.Steps.Any(s=>s.Name=="Многоканальный сигнал") && !snapshot.Steps.Any(s=>s.Name=="Сведение в стерео"),"audio path distinguishes native 5.1 from a stereo mix");
   preferences.Volume=.5;native.UpdateDsp(preferences);var gain=new byte[2000*six.BlockAlign];renderer.Source.Read(gain,0,gain.Length);Check(Enumerable.Range(0,6).All(ch=>Math.Abs(Sample(gain,six,1999,ch)-Sample(raw,six,2599,ch)*.5)<2e-6),"volume processing applies independently to every native channel, including center and LFE");
   var dialog=new AudioPathWindow(()=>AudioPathDetails.Capture(native,track,preferences,"test",false,false,"")){Opacity=0,ShowInTaskbar=false,ShowActivated=false};try{dialog.Show();dialog.RenderPreview(Path.Combine(directory,"native-5.1.png"));}finally{dialog.Close();}
  }
  using(var stereo=new AudioPlayer(Decoder.OpenAsync,source=>renderer=new(source),channelCapacity:_=>4))
  {
   var preferences=new Preferences{Mode="ASIO",Device="test",MultichannelMode="auto",Volume=1};await stereo.OpenAsync(track,preferences,CancellationToken.None);var output=new byte[4800*8];renderer!.Source.Read(output,0,output.Length);
   Check(stereo.SourceFormat?.Channels==6 && stereo.OutputFormat?.Channels==2 && stereo.OutputFormat.SampleRate==48000 && stereo.DownmixActive && stereo.ProcessingActive,"automatic 5.1 adaptation retains original source metadata and sample rate while producing stereo");
   var snapshot=AudioPathDetails.Capture(stereo,track,preferences,"test",false,false,"");Check(snapshot.Steps.Any(s=>s.Name=="Сведение в стерео" && s.Detail.Contains("LFE")) && snapshot.Steps.Single(s=>s.Name=="Аудиовыход").Detail.Contains("1–2"),"audio path explicitly reports LFE downmix and the actual two ASIO output channels");
   var identity=stereo.OutputIdentity;int starts=renderer.Starts;stereo.Seek(1,preferences);renderer.Source.Read(output,0,output.Length);Check(ReferenceEquals(identity,stereo.OutputIdentity) && renderer.Starts==starts && stereo.Position>=1 && stereo.Position<1.2,"stereo downmix seek keeps frame/time mapping and the same active renderer");
   stereo.Pause();stereo.Resume(preferences);Check(stereo.IsPlaying && stereo.DownmixActive,"stereo adaptation survives pause and resume");
   var dialog=new AudioPathWindow(()=>AudioPathDetails.Capture(stereo,track,preferences,"test",false,false,"")){Opacity=0,ShowInTaskbar=false,ShowActivated=false};try{dialog.Show();dialog.RenderPreview(Path.Combine(directory,"stereo-downmix.png"));}finally{dialog.Close();}
  }
  using(var decoded=await Decoder.OpenAsync(wave,CancellationToken.None))
  {
   var asio=AudioPlayer.CreateAsioSource(decoded.Stream,new Preferences{Volume=1},out var provider,out var dsp,true,decoded.Stream.ChannelMask);var output=new byte[600*8];asio.Read(output,0,output.Length);
   Check(asio.WaveFormat.Channels==2 && asio.WaveFormat.BitsPerSample==32 && asio.WaveFormat.Encoding==WaveFormatEncoding.Pcm && output.Any(b=>b!=0),"production ASIO source adapts 24-bit six-channel PCM into 32-bit stereo PCM accepted by integer ASIO drivers");
   double before=decoded.Stream.CurrentTime.TotalSeconds;provider.Pause(true);var silence=new byte[80];asio.Read(silence,0,silence.Length);Check(silence.All(b=>b==0) && decoded.Stream.CurrentTime.TotalSeconds==before,"ASIO downmix pause emits silence without consuming source frames");
  }
  using(var decoded=await Decoder.OpenAsync(wave,CancellationToken.None))
  {
   var asio=AudioPlayer.CreateAsioSource(decoded.Stream,new Preferences{Volume=1},out _,out _);var output=new byte[100*6*4];asio.Read(output,0,output.Length);Check(asio.WaveFormat.Channels==6 && Enumerable.Range(0,600).All(i=>Math.Abs(DspProvider.Decode(output.AsSpan(i*4,4),asio.WaveFormat)-DspProvider.Decode(raw.AsSpan(i*3,3),six))<1e-12),"production ASIO packing retains all six channels and exact 24-bit sample values inside 32-bit containers");
  }
  string nextWave=Path.Combine(directory,"next-surround.wav");File.Copy(wave,nextWave);var nextTrack=Library.ReadTrack(nextWave);
  foreach(int capacity in new[]{2,6})using(var player=new AudioPlayer(Decoder.OpenAsync,source=>renderer=new(source),channelCapacity:_=>capacity))
  {
   var preferences=new Preferences{Mode="ASIO",Device="test",Volume=1};await player.OpenAsync(track,preferences,CancellationToken.None);await player.PrepareNextAsync(nextTrack,true);var original=player.OutputIdentity;int align=renderer!.Source.WaveFormat.BlockAlign;var data=new byte[(raw.Length/six.BlockAlign+100)*align];int count=renderer.Source.Read(data,0,data.Length);player.Poll();
   Check(count==data.Length && ReferenceEquals(player.OutputIdentity,original) && player.ActiveTrack?.Path==nextWave && player.Position>0 && player.Position<.01,$"gapless {capacity}-channel exit crosses a prepared 5.1 boundary without recreating output or losing time mapping");
   if(capacity==6)Check(data.SequenceEqual(raw.Concat(raw.Take(100*six.BlockAlign))),"native gapless 5.1 retains all PCM bytes at the exact boundary");
  }
  string stereoWave=Path.Combine(directory,"normal-stereo.wav");var stereoFormat=new WaveFormat(48000,32,2);using(var writer=new WaveFileWriter(stereoWave,stereoFormat)){var data=Pcm(stereoFormat,96000,(_,_)=>.25);writer.Write(data,0,data.Length);}var stereoTrack=Library.ReadTrack(stereoWave);
  using(var shared=new AudioPlayer(Decoder.OpenAsync,source=>renderer=new(source),channelCapacity:_=>2))
  {
   var preferences=new Preferences{Mode="WASAPI Shared",Device="test",Volume=1};await shared.OpenAsync(track,preferences,CancellationToken.None);var initial=shared.OutputIdentity;var buffer=new byte[4096];renderer!.Source.Read(buffer,0,buffer.Length);
   async Task Replace(Track next)
   {
    var task=shared.OpenAsync(next,preferences,CancellationToken.None);for(int i=0;i<500 && !task.IsCompleted;i++){renderer!.Source.Read(buffer,0,buffer.Length);await Task.Delay(1);}await task;
   }
   await Replace(nextTrack);Check(shared.DownmixActive && shared.SourceFormat?.Channels==6 && ReferenceEquals(initial,shared.OutputIdentity),"Shared reuses its renderer when replacing one downmixed 5.1 source with another");
   await Replace(stereoTrack);Check(!shared.DownmixActive && shared.SourceFormat?.Channels==2 && ReferenceEquals(initial,shared.OutputIdentity),"Shared changes from downmixed 5.1 to compatible ordinary stereo without recreating the renderer");
   await Replace(track);Check(shared.DownmixActive && shared.SourceFormat?.Channels==6 && ReferenceEquals(initial,shared.OutputIdentity),"Shared changes back from ordinary stereo to a 5.1 mix while preserving its output");
  }
  var settings=new OutputSettings(new Preferences{MultichannelMode="native"}){Opacity=0,ShowInTaskbar=false,ShowActivated=false};try{settings.Show();Check(settings.MultichannelMode=="native","output settings show the saved multichannel mode");settings.MultichannelChoice.SelectedIndex=1;Check(settings.MultichannelMode=="stereo","output settings select an explicit stereo downmix");settings.RenderPreview(Path.Combine(directory,"multichannel-settings.png"));}finally{settings.Close();}
  File.WriteAllText(Path.Combine(directory,"multichannel.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real multichannel WAV/FLAC streaming PCM and layout masks, per-channel routing and downmix, normalization, int/float subtype, native six-channel byte bypass, every-channel DSP gain, ASIO packing/pause, seek/resume, UI routing details and mode controls. In-memory output; physical surround speakers/ASIO hardware not exercised."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
