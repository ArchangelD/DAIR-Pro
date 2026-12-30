using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json;
using NAudio.Wave;
using System.Windows;
namespace DAIRPro;

public partial class MainWindow
{
 sealed class CollectionOutput(IWaveProvider provider):IWavePlayer
 {
  public IWaveProvider Source=>provider;public int Starts,Stops;
  public WaveFormat OutputWaveFormat=>provider.WaveFormat;public PlaybackState PlaybackState{get;private set;}
  public float Volume{get;set;}=1;public event EventHandler<StoppedEventArgs>? PlaybackStopped;
  public void Init(IWaveProvider source)=>throw new NotSupportedException();
  public void Play(){Starts++;PlaybackState=PlaybackState.Playing;}
  public void Pause()=>PlaybackState=PlaybackState.Paused;
  public void Stop(){Stops++;PlaybackState=PlaybackState.Stopped;PlaybackStopped?.Invoke(this,new());}
  public void Dispose()=>Stop();
 }
 static DecodedTrack MemoryTrack(byte[] bytes,WaveFormat format)=>new(new RawSourceWaveStream(new MemoryStream(bytes,false),format));
 internal static async Task VerifyCollectionAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  // Boundaries in a single output.Read cross tracks without a single inserted sample.
  foreach(int bits in new[]{16,24,32})foreach(int rate in new[]{44100,48000,192000})
  {
   var f=new WaveFormat(rate,bits,2);var first=Enumerable.Range(0,f.BlockAlign*73).Select(i=>(byte)(i*13)).ToArray();var second=Enumerable.Range(0,f.BlockAlign*89).Select(i=>(byte)(i*29+7)).ToArray();CollectionOutput? output=null;
   using var player=new AudioPlayer((path,_)=>Task.FromResult(MemoryTrack(path=="a"?first:second,f)),p=>output=new(p));var pref=new Preferences{EqualizerEnabled=false,Volume=1};
   await player.OpenAsync(new(){Path="a"},pref,CancellationToken.None);await player.PrepareNextAsync(new(){Path="b"});Track? changed=null;player.TrackChanged+=t=>changed=t;
   var pcm=new byte[first.Length+second.Length];int count=output!.Source.Read(pcm,0,pcm.Length);player.Poll();
   Check(count==pcm.Length && pcm.SequenceEqual(first.Concat(second)),"byte exact gapless "+bits+"/"+rate);
   Check(output.Starts==1 && output.Stops==0 && changed?.Path=="b" && player.ActiveTrack?.Path=="b","one continuous output "+bits+"/"+rate);
   Check(Math.Abs(player.Duration-second.Length/(double)f.AverageBytesPerSecond)<1d/rate,"next duration "+bits+"/"+rate);
   player.Seek(0,pref);Check(player.Position==0,"seek within new track "+bits+"/"+rate);
  }
  var wave=Path.Combine(directory,"cue-source.wav");var format=new WaveFormat(44100,16,2);var original=new byte[format.AverageBytesPerSecond*3];for(int i=0;i<original.Length/2;i++)BinaryPrimitives.WriteInt16LittleEndian(original.AsSpan(i*2,2),(short)(i%12000));
  // A format change must not be smuggled into an unchanged output format.
  var f48=new WaveFormat(48000,16,2);var small=new byte[format.BlockAlign*16];using(var exact=MemoryTrack(small,format))using(var different=MemoryTrack(new byte[f48.BlockAlign*16],f48)){Check(!exact.Stream.Queue(different,()=>{}),"incompatible rate uses ordinary transition");}
  var pending=new TaskCompletionSource<DecodedTrack>(TaskCreationOptions.RunContinuationsAsynchronously);CollectionOutput? canceledOutput=null;
  using(var player=new AudioPlayer((path,_)=>path=="wait"?pending.Task:Task.FromResult(MemoryTrack(small,format)),p=>canceledOutput=new(p)))
  {
   await player.OpenAsync(new(){Path="first"},new(),CancellationToken.None);var prepare=player.PrepareNextAsync(new(){Path="wait"});player.CancelPreparedNext();pending.SetResult(MemoryTrack(small,format));await prepare;var bytes=new byte[small.Length*2];Check(canceledOutput!.Source.Read(bytes,0,bytes.Length)==small.Length,"canceled preload cannot replace queue");
  }
  using(var writer=new WaveFileWriter(wave,format))writer.Write(original,0,original.Length);
  var cue=Path.Combine(directory,"album.cue");File.WriteAllText(cue,"PERFORMER \"Исполнитель\"\nTITLE \"Альбом\"\nFILE \"cue-source.wav\" WAVE\n TRACK 01 AUDIO\n TITLE \"Первая\"\n INDEX 01 00:00:00\n TRACK 02 AUDIO\n TITLE \"Вторая\"\n INDEX 00 00:00:70\n INDEX 01 00:01:00\n TRACK 03 AUDIO\n TITLE \"Третья\"\n INDEX 01 00:02:00\n",new UTF8Encoding(false));
  var entries=CueSheet.Read(cue);Check(entries.Count==3 && entries[1].Title=="Вторая" && entries.All(t=>Math.Abs(t.DurationSeconds-1)<.001),"CUE metadata and INDEX 01 duration");
  Check(entries.Select(t=>t.Identity).Distinct().Count()==3,"CUE independent track identity");
  Check(ReadInputTracks([wave,cue]).Count==3,"CUE suppresses duplicate whole-file entry");
  CollectionOutput? cueOutput=null;using(var player=new AudioPlayer(Decoder.OpenAsync,p=>cueOutput=new(p)))
  {
   await player.OpenAsync(entries[0],new(),CancellationToken.None);await player.PrepareNextAsync(entries[1]);var bytes=new byte[format.AverageBytesPerSecond*2];Check(cueOutput!.Source.Read(bytes,0,bytes.Length)==bytes.Length && bytes.SequenceEqual(original.Take(bytes.Length)),"CUE gapless sample boundaries");
   player.Poll();Check(player.ActiveTrack==entries[1] && Math.Abs(player.Duration-1)<.001,"CUE transition updates metadata");player.Seek(.5,new());var seekBytes=new byte[format.BlockAlign*200];cueOutput.Source.Read(seekBytes,0,seekBytes.Length);Check(player.Position>=.5 && player.Position<.52,"CUE seek uses relative position");
  }
  File.WriteAllText(Path.Combine(directory,"bad.cue"),"FILE \"missing.wav\" WAVE\nTRACK 01 AUDIO\nINDEX 01 00:00:00");bool rejected=false;try{CueSheet.Read(Path.Combine(directory,"bad.cue"));}catch(InvalidDataException){rejected=true;}Check(rejected,"broken CUE fails without altering source");
  var flac=Path.ChangeExtension(wave,".flac");var encoder=new System.Diagnostics.ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true};foreach(var argument in new[]{"--silent","--force","--output-name",flac,"--",wave})encoder.ArgumentList.Add(argument);
  using(var process=System.Diagnostics.Process.Start(encoder)!){await process.WaitForExitAsync();Check(process.ExitCode==0,"CUE FLAC fixture encoded");}
  var flacCue=Path.Combine(directory,"flac-album.cue");File.WriteAllText(flacCue,File.ReadAllText(cue).Replace("cue-source.wav","cue-source.flac"));var flacEntries=CueSheet.Read(flacCue);int decodes=0;CollectionOutput? flacOutput=null;
  using(var player=new AudioPlayer(async(path,token)=>{decodes++;return await Decoder.OpenAsync(path,token);},p=>flacOutput=new(p)))
  {
   await player.OpenAsync(flacEntries[0],new(),CancellationToken.None);await player.PrepareNextAsync(flacEntries[1]);var bytes=new byte[format.AverageBytesPerSecond*2];Check(flacOutput!.Source.Read(bytes,0,bytes.Length)==bytes.Length && bytes.SequenceEqual(original.Take(bytes.Length)),"FLAC CUE exact first boundary");player.Poll();await player.PrepareNextAsync(flacEntries[2]);bytes=new byte[format.AverageBytesPerSecond];Check(flacOutput.Source.Read(bytes,0,bytes.Length)==bytes.Length && bytes.SequenceEqual(original.Skip(bytes.Length*2)),"FLAC CUE exact second boundary");player.Poll();Check(decodes==3,"CUE segments open independent streaming decoders without full WAV preparation");
  }
  var cueCache=Path.Combine(App.DataDirectory,"Cache");Check(!Directory.Exists(cueCache) || !Directory.EnumerateFiles(cueCache).Any(),"gapless CUE creates no full-file WAV cache");
  var prefProfiles=new Preferences{Mode="ASIO",Device="Fixture",Volume=.37,EqualizerBands=Enumerable.Repeat(1d,18).ToArray(),EqualizerStereoWidth=1.1,EqualizerPresetName="Current",EqualizerEnabled=true};DeviceProfile.SeedDefaults(prefProfiles);Check(prefProfiles.DeviceProfiles.Count==2,"two neutral default device profiles");
  prefProfiles.DeviceProfiles[0].Capture(prefProfiles);prefProfiles.Volume=.1;prefProfiles.EqualizerBands[0]=9;prefProfiles.DeviceProfiles[0].Apply(prefProfiles);Check(prefProfiles.Volume==.37 && prefProfiles.EqualizerBands[0]==1 && prefProfiles.EqualizerStereoWidth==1.1,"profile settings copied independently");
  var compare=new EqComparison{A=new(){Bands=Enumerable.Repeat(2d,18).ToArray()},B=new(),NameA="A preset",NameB="B preset",GainA=.5,GainB=1};prefProfiles.Comparison=compare;compare.Apply(prefProfiles,"A");Check(prefProfiles.CompareGain==.5 && prefProfiles.EqualizerBands[0]==2,"comparison A applies level and EQ");compare.Apply(prefProfiles,"B");Check(prefProfiles.CompareGain==1 && prefProfiles.EqualizerBands[0]==0,"comparison B applies independent EQ");
  var gains=ComparisonMeter.Gains(.2,.1);Check(gains.a==.5 && gains.b==1,"loudness match only attenuates");
  var tone=new byte[format.AverageBytesPerSecond];for(int frame=0;frame<format.SampleRate;frame++){short value=(short)(Math.Sin(frame*2*Math.PI*1000/format.SampleRate)*5000);BinaryPrimitives.WriteInt16LittleEndian(tone.AsSpan(frame*4,2),value);BinaryPrimitives.WriteInt16LittleEndian(tone.AsSpan(frame*4+2,2),value);}
  var meterA=ComparisonMeter.Measure(tone,format,new());var meterB=ComparisonMeter.Measure(tone,format,new(){Preamp=-6});gains=ComparisonMeter.Gains(meterA.rms,meterB.rms);Check(Math.Abs(meterA.rms*gains.a-meterB.rms*gains.b)<1e-10 && gains.a<.51,"actual PCM RMS comparison");
  Library.Save(prefProfiles);var saved=Library.Load();Check(saved.DeviceProfiles.Count==2 && saved.Comparison.NameA=="A preset" && saved.CompareGain==1,"profiles and A/B persisted, analysis gain transient");
  saved.Paths=[wave];Library.Save(saved);var beforeHash=System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(directory,"library.json")));
  CollectionOutput? uiOutput=null;var window=new MainWindow(new AudioPlayer(Decoder.OpenAsync,p=>uiOutput=new(p)));window.timer.Stop();window.ShowInTaskbar=false;window.Opacity=0;window.Show();window.Hide();
  Check(window.preferences.Paths.SequenceEqual(new[]{wave}) && beforeHash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(directory,"library.json")))),"constructor preserves saved library before import");
  try
  {
   window.tracks.AddRange(entries);window.Renumber();window.UpdateCounts();window.SetAlbumView(true,false);Check(window.albums.Count==1 && window.selectedAlbum?.Tracks.Count==3,"album grouping and CUE track drilldown");
   window.preferences.Mode="WASAPI Shared";window.queue=entries;await window.StartTrackAsync(entries[0],false);window.deviceWatcher!.OnDeviceStateChanged(window.preferences.Device,NAudio.CoreAudioApi.DeviceState.Unplugged);await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);Check(window.deviceBlocked && window.audio.IsPaused && !window.audio.IsPlaying,"disconnect pauses without alternate output");
   Check(uiOutput!.Starts==1,"disconnect does not open speakers");window.disconnectedWindow!.Close();Check(window.deviceBlocked,"dismissal keeps playback blocked");
   window.disconnectedWindow=null;window.deviceBlocked=false;
   var albumsPreview=Path.Combine(directory,"albums.png");window.RenderPreview(albumsPreview,1440,900);await Task.WhenAll(window.albums.Select(a=>a.Artwork.EnsureThumbnailAsync()));window.RenderPreview(albumsPreview,1440,900);
   window.RenderPreview(Path.Combine(directory,"albums-compact.png"),760,650);Check(window.AlbumList.ActualHeight>180 && window.AlbumDetail.Visibility==Visibility.Collapsed,"compact albums retain useful cover area");window.compactAlbumTracks=true;window.LayoutAlbums(window.albumWidth);window.RenderPreview(Path.Combine(directory,"album-tracks-compact.png"),760,650);Check(window.AlbumDetail.ActualWidth<window.LibraryPanel.ActualWidth+1 && window.AlbumBackButton.Visibility==Visibility.Visible,"compact album drilldown fits");
   var profiles=new DeviceProfilesWindow(prefProfiles,()=>{},()=>{});profiles.RenderPreview(Path.Combine(directory,"profiles.png"));profiles.Close();
   var ab=new EqComparisonWindow(prefProfiles,()=>{},()=> (entries[0],0));ab.RenderPreview(Path.Combine(directory,"comparison.png"));ab.Close();
   var disconnect=new DeviceDisconnectedWindow(prefProfiles,(_,_)=>Task.FromResult(false));disconnect.RenderPreview(Path.Combine(directory,"disconnect.png"));disconnect.Close();
  }
  finally{window.DisposePlayer();}
  File.WriteAllText(Path.Combine(directory,"collection-verification.json"),JsonSerializer.Serialize(new{passed=true,checks,soundPlayed=false,scope="Actual PCM renderer and WPF handlers with in-memory output, CUE fixture, profile JSON roundtrip, RMS analysis and rendered UI; physical headphone unplug not performed."},new JsonSerializerOptions{WriteIndented=true}));
 }
 internal static async Task VerifyGaplessHardwareAsync(string directory)
 {
  var devices=AudioPlayer.Devices("WASAPI Shared");var device=devices.FirstOrDefault(d=>d.Label.Contains("Bathys",StringComparison.OrdinalIgnoreCase))??devices.FirstOrDefault(d=>d.Label.Contains("Juli",StringComparison.OrdinalIgnoreCase))??throw new InvalidOperationException("No target audio endpoint available.");
  var rows=new List<object>();
  foreach(var mode in new[]{"WASAPI Shared","WASAPI Exclusive"})
  {
   var format=new WaveFormat(48000,16,2);using var enumerator=new NAudio.CoreAudioApi.MMDeviceEnumerator();using var endpoint=enumerator.GetDevice(device.Id);using var client=endpoint.AudioClient;
   if(mode=="WASAPI Exclusive" && !client.IsFormatSupported(NAudio.CoreAudioApi.AudioClientShareMode.Exclusive,format)){rows.Add(new{mode,supported=false});continue;}
   var first=Path.Combine(directory,"hardware-silence-a.wav");var next=Path.Combine(directory,"hardware-silence-b.wav");foreach(var path in new[]{first,next})using(var writer=new WaveFileWriter(path,format))writer.Write(new byte[format.AverageBytesPerSecond*2],0,format.AverageBytesPerSecond*2);
   var p=new Preferences{Mode=mode,Device=device.Id,Volume=1,EqualizerEnabled=false};using var player=new AudioPlayer();int ended=0;player.Ended+=_=>ended++;await player.OpenAsync(Library.ReadTrack(first),p,CancellationToken.None);await player.PrepareNextAsync(Library.ReadTrack(next));long before=player.RenderedBytes;
   await Task.Delay(2300);player.Poll();long after=player.RenderedBytes;
   if(!player.IsPlaying || player.ActiveTrack?.Path!=next || ended!=0 || after<=before || player.Position>1.5)throw new Exception("Hardware gapless failed: "+mode);
   rows.Add(new{mode,supported=true,continuousClock=true,nextTrack=true,device=device.Label,renderedBytesBefore=before,renderedBytesAfter=after,position=player.Position});
  }
  File.WriteAllText(Path.Combine(directory,"gapless-hardware.json"),JsonSerializer.Serialize(new{passed=true,soundPlayed=false,signal="digital silence",cases=rows,scope="Actual WASAPI renderer, continuous clock across two WAV tracks; no audible quality assessment or physical unplug."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
