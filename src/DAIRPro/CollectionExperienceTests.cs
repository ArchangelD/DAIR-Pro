using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.Wave;
namespace DAIRPro;
internal static class CollectionExperienceTests
{
 internal static void ThumbnailProbe(string directory,string path)
 {
  var image=PersistentThumbnails.Get(new(){Path=path},_=>throw new Exception("Fresh process tried to extract a cached cover"));
  if(image is null || image.PixelWidth!=256)throw new Exception("Fresh thumbnail cache read failed");
  File.WriteAllText(Path.Combine(directory,"thumbnail-probe.json"),JsonSerializer.Serialize(new{passed=true,freshProcess=true,width=image.PixelWidth}));
 }
 internal static async Task RunAsync(string directory)
 {
  var checks=new List<string>();void Check(bool value,string name){if(!value)throw new Exception(name);checks.Add(name);}
  var high=new Track{Path=@"C:\Музыка\Каста.flac",Title="Вокруг шум",Artist="Каста",Album="Лучшие песни",AlbumArtist="Каста",Bits=24,SampleRate=192000,Year=2025,Format="FLAC"};
  foreach(string query in new[]{"bits:24 rate:192000","BITS:>=24 rate:>=96K","artist:Каста year:2025","album:\"Лучшие песни\" шум","format:flac bits:>16 rate:<=192k","title:\"Вокруг шум\"",@"C:\Музыка",""})Check(MusicSearch.Parse(query).Matches(high),"structured query: "+query);
  foreach(string query in new[]{"bits:16","rate:<96k","year:2024","artist:Другая","bits:NaN","rate:nope","album:\"Другая запись\""})Check(!MusicSearch.Parse(query).Matches(high),"filter rejection: "+query);
  Check(!MusicSearch.Parse("bits:24").Matches(new Track()),"unknown bit depth never passes a numeric filter");
  foreach(int rate in new[]{44100,48000,192000})foreach(int channels in new[]{1,2})foreach(int bits in new[]{8,16,24,32,0})
  {
   var f=bits==0?WaveFormat.CreateIeeeFloatWaveFormat(rate,channels):new WaveFormat(rate,bits,channels);int size=f.BitsPerSample/8,fade=(int)Math.Round(rate*.008);var pcm=new byte[rate*f.BlockAlign];
   for(int i=0;i<pcm.Length;i+=size)DspProvider.Encode(pcm.AsSpan(i,size),f,.5);
   using var raw=new RawSourceWaveStream(new MemoryStream(pcm,false),f);using var source=new ExactWaveStream(raw);source.CurrentTime=TimeSpan.FromSeconds(.1);
   var dsp=new DspProvider(source,new(){Volume=1,EqualizerEnabled=false});var seek=new ContinuousSeekProvider(source,dsp);seek.SetSegment((.1,.2));int cycle=(int)Math.Round(.1*rate);
   var rendered=new byte[(cycle*3+fade)*f.BlockAlign];Check(seek.Read(rendered,0,rendered.Length)==rendered.Length,"loop fills continuous renderer · "+bits+"/"+rate+"/"+channels);
   double Sample(int frame)=>DspProvider.Decode(rendered.AsSpan(frame*f.BlockAlign,size),f);
   for(int loop=1;loop<=3;loop++)Check(Sample(loop*cycle-1)==0 && Sample(loop*cycle)==0,"loop boundary meets at silence at the exact PCM frame");
   Check(Sample(cycle/2)==.5 && seek.Position>=.1 && seek.Position<.2,"loop interior remains exact and position stays within range");
   seek.TrySeek(.9);Check(seek.Position<.2,"manual seek stays inside enabled loop");seek.Read(new byte[fade*f.BlockAlign],0,fade*f.BlockAlign);seek.SetSegment(null);source.CurrentTime=TimeSpan.FromSeconds(.4);
   var stable=new byte[fade*2*f.BlockAlign];seek.Read(stable,0,stable.Length);Check(DspProvider.Decode(stable.AsSpan(stable.Length-size,size),f)==.5,"disabling loop restores stable PCM without changing its format");
   source.CurrentTime=TimeSpan.FromSeconds(.4);seek.SetSegment((.1,.2));seek.SetSegment(null);Check(seek.Position==.4,"canceling an unrendered activation does not keep its automatic seek");
  }
  var asioFormat=new WaveFormat(192000,24,2);using(var raw=new RawSourceWaveStream(new MemoryStream(new byte[asioFormat.AverageBytesPerSecond]),asioFormat))using(var source=new ExactWaveStream(raw))
  {
   source.CurrentTime=TimeSpan.FromSeconds(.1);var seek=AudioPlayer.CreateAsioSource(source,new(){Volume=1},out var pausable,out _);seek.SetSegment((.1,.2));long before=source.Position;pausable.Pause(true);seek.TransportPaused(true);
   var muted=new byte[8000];seek.Read(muted,0,muted.Length);Check(source.Position==before && muted.All(b=>b==0),"paused ASIO loop supplies silence without advancing or wrapping the source");
  }
  string folder=Path.Combine(directory,"thumb-fixture");Directory.CreateDirectory(folder);string wav=Path.Combine(folder,"Музыка.wav"),cover=Path.Combine(folder,"cover.png");using(var writer=new WaveFileWriter(wav,new WaveFormat(48000,16,2)))writer.Write(new byte[192000],0,192000);
  void Picture(byte red)
  {var data=Enumerable.Repeat(new[]{(byte)40,(byte)60,red,(byte)255},400*400).SelectMany(a=>a).ToArray();var bitmap=BitmapSource.Create(400,400,96,96,PixelFormats.Bgra32,null,data,400*4);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(cover);encoder.Save(file);}
  Picture(180);var track=new Track{Path=wav};int extracts=0;BitmapImage? Extract(Track t){extracts++;return Library.Cover(t,256);}
  var first=PersistentThumbnails.Get(track,Extract);var second=PersistentThumbnails.Get(new(){Path=wav},Extract);Check(first?.PixelWidth==256 && second?.PixelWidth==256 && extracts==1,"disk thumbnail is reused without rereading source tags");
  var elapsed=Stopwatch.StartNew();
  using(var audioBusy=MediaWork.Foreground())
  {
   var cold=Enumerable.Range(0,12).Select(i=>new Track{Path=Path.Combine(folder,$"missing-{i}.wav")}.EnsureThumbnailAsync()).ToArray();
   var cachedNow=await new Track{Path=wav}.EnsureThumbnailAsync().WaitAsync(TimeSpan.FromSeconds(1));
   Check(cachedNow is {IsFrozen:true}&&cold.All(x=>!x.IsCompleted),"cached covers appear while pending cold reads must wait for audio");
  }
  File.WriteAllText(Path.Combine(directory,"thumbnail-cache-fast-ms.txt"),elapsed.Elapsed.TotalMilliseconds.ToString("F1",System.Globalization.CultureInfo.InvariantCulture));
  var queue=new ThumbnailQueue(1);using(var release=new ManualResetEventSlim())
  {
   var a=queue.Run(new Track(),()=>{release.Wait(TimeSpan.FromSeconds(3));return 0;});
   var order=new List<int>();var stale=queue.Run(new Track(),()=>{order.Add(1);return 1;});
   var scrolledTo=new Track();var visible=queue.Run(scrolledTo,()=>{order.Add(2);return 2;});
   Volatile.Write(ref scrolledTo.ThumbnailPriority,2);release.Set();await Task.WhenAll(a,stale,visible);
   Check(order.SequenceEqual(new[]{2,1}),"the new viewport can promote covers already in the queue");
  }
  var child=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};foreach(string arg in new[]{"--thumbnail-probe","--data-dir",directory,wav})child.ArgumentList.Add(arg);
  using(var process=Process.Start(child)!){await process.WaitForExitAsync();Check(process.ExitCode==0 && File.Exists(Path.Combine(directory,"thumbnail-probe.json")),"thumbnail cache persists across an actual process restart");}
  string oldKey=PersistentThumbnails.Key(track);Picture(230);File.SetLastWriteTimeUtc(cover,DateTime.UtcNow.AddSeconds(2));var replaced=PersistentThumbnails.Get(track,Extract);Check(oldKey!=PersistentThumbnails.Key(track) && replaced is not null && extracts==2,"external cover change invalidates persistent thumbnail");
  string cache=Path.Combine(directory,"Cache","Thumbnails",PersistentThumbnails.Key(track)+".png");File.WriteAllText(cache,"broken image");var repaired=PersistentThumbnails.Get(track,Extract);Check(repaired is not null && extracts==3,"damaged cached PNG is regenerated");
  string currentKey=PersistentThumbnails.Key(track);File.SetLastWriteTimeUtc(wav,DateTime.UtcNow.AddSeconds(3));Check(currentKey!=PersistentThumbnails.Key(track),"music metadata change invalidates thumbnail key");
  var cached=CacheMaintenance.Prune(Path.Combine(directory,"Cache"),0,DateTime.UtcNow);Check(cached.Retained==0 && !File.Exists(cache) && File.Exists(wav) && File.Exists(cover),"thumbnail files share the managed cache budget while music and original art stay intact");
  checks.AddRange(await MainWindow.VerifyCollectionExperienceAsync());
  File.WriteAllText(Path.Combine(directory,"collection-experience.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,searchDelayMs=160,soundPlayed=false,scope="Query predicates and actual delayed WPF search; disk thumbnails across a fresh process; exact-frame repeat and PCM fades; main/widget menus and range markers. No physical sound played."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
public partial class MainWindow
{
 internal static async Task<List<string>> VerifyCollectionExperienceAsync()
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  Library.Save(new(){Mode="WASAPI Shared",Volume=1,EqualizerEnabled=false,Gapless=false});var f=new WaveFormat(48000,24,2);CollectionOutput? output=null;
  var window=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(new byte[f.AverageBytesPerSecond*3],f)),source=>output=new(source))){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  try
  {
   window.Show();var rows=Enumerable.Range(0,20000).Select(i=>new Track{Path="fixture"+i,Title="Song "+i,Bits=i%2==0?24:16,SampleRate=192000,Year=2025,DurationSeconds=3,Album="Album"+i/4}).ToArray();window.tracks.AddRange(rows);window.UpdateCounts();int before=window.SearchRefreshes;
   foreach(string value in new[]{"S","So","Song 1","Song 19999"})window.SearchBox.Text=value;
   Check(window.SearchRefreshes==before && window.view!.Cast<Track>().Count()==20000,"rapid typing does not refresh twenty thousand rows on every keystroke");await Task.Delay(240);
   Check(window.SearchRefreshes==before+1 && window.view!.Cast<Track>().Count()==1 && window.albums.Count==1,"debounce applies only the final query to tracks and albums");
   window.SearchBox.Text="bits:24 rate:192k";window.SearchBox.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window)!,Environment.TickCount,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent});
   Check(window.view!.Cast<Track>().Count()==10000 && !window.searchTimer.IsEnabled,"Enter applies numeric filters immediately and cancels pending refresh");window.SearchBox.Clear();Check(window.view!.Cast<Track>().Count()==20000,"clearing search restores collection immediately");
   await window.StartTrackAsync(rows[0],true);window.openingTrack=true;window.MarkSegment(.5,true);window.MarkSegment(1.5,false);window.SeekBar.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
   Check(window.audio.Segment is null && window.SeekBar.ContextMenu.Items.OfType<MenuItem>().Any(m=>m.Header.ToString()!.StartsWith("Начало фрагмента") && !m.IsEnabled),"pending track preparation cannot configure a loop on the previous decoder");window.openingTrack=false;
   window.MarkSegment(.5,true);window.MarkSegment(1.5,false);Check(window.audio.Segment==(.5,1.5) && window.SegmentStart==.5 && window.SegmentEnd==1.5,"marking both endpoints enables repeat and range markers");
   window.RefreshPlaybackPosition();window.RenderPreview(Path.Combine(App.DataDirectory,"fragment-repeat.png"),1140,790);
   window.SeekBar.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));Check(window.SeekBar.ContextMenu.Items.OfType<MenuItem>().Any(m=>m.Header.ToString()!.StartsWith("Повторять фрагмент") && m.IsChecked),"waveform menu reflects active fragment repeat");output!.Source.Read(new byte[f.AverageBytesPerSecond*3],0,f.AverageBytesPerSecond*3);Check(window.audio.Position>=.5 && window.audio.Position<1.5 && output.Starts==1 && output.Stops==0,"loop playback keeps the renderer running");
   window.EnterMiniPlayer();Check(window.miniPlayer!.SegmentStart==.5 && window.miniPlayer.SegmentEnd==1.5 && window.miniPlayer.Seek.ContextMenu is not null,"widget shares repeat markers and context menu");window.ReturnFromMini();
   window.audio.Pause();output.Source.Read(new byte[5000],0,5000);window.SafeSeek(.8);window.audio.Resume(window.preferences);output.Source.Read(new byte[5000],0,5000);Check(window.audio.Position>=.8 && window.audio.Position<1.5,"pause and resume preserve loop with a manual seek");
   await window.StartTrackAsync(rows[1],false);Check(window.audio.Segment is null && double.IsNaN(window.SegmentStart),"selecting another track clears fragment repeat");
   string wav=Path.Combine(App.DataDirectory,"streaming-loop.wav"),flac=Path.ChangeExtension(wav,".flac");using(var writer=new WaveFileWriter(wav,f))writer.Write(new byte[f.AverageBytesPerSecond],0,f.AverageBytesPerSecond);
   var start=new ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true};foreach(string arg in new[]{"--silent","--force","--output-name",flac,"--",wav})start.ArgumentList.Add(arg);using(var process=Process.Start(start)!){await process.WaitForExitAsync();if(process.ExitCode!=0)throw new Exception("Loop FLAC fixture failed");}
   CollectionOutput? native=null;using(var player=new AudioPlayer(Decoder.OpenAsync,source=>native=new(source)))
   {await player.OpenAsync(Library.ReadTrack(flac),new(){Mode="WASAPI Shared",Volume=1},CancellationToken.None);player.SetSegment((.1,.3));var buffer=new byte[f.AverageBytesPerSecond*2];Check(native!.Source.Read(buffer,0,buffer.Length)==buffer.Length && player.Position>=.1 && player.Position<.3 && native.Starts==1 && native.Stops==0,"real streaming FLAC loops through exact native seeks in one renderer");}
  }
  finally{window.Close();}
  return checks;
 }
}
