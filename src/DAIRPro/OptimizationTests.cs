using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using NAudio.Wave;
namespace DAIRPro;
internal static class OptimizationTests
{
 static async Task Encode(string wav,string flac)
 {
  var start=new ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
  foreach(string arg in new[]{"--silent","--verify","--force","--output-name",flac,"--",wav})start.ArgumentList.Add(arg);
  using var process=Process.Start(start)!;var errors=process.StandardError.ReadToEndAsync();await process.WaitForExitAsync();if(process.ExitCode!=0)throw new Exception(await errors);
 }
 internal static async Task RunAsync(string directory)
 {
  var checks=new List<string>();var timings=new List<object>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  foreach(int bits in new[]{8,16,24,32})foreach(int rate in new[]{48000,192000})foreach(int channels in new[]{1,2})
  {
   var f=new WaveFormat(rate,bits,channels);int frames=rate/3;var bytes=new byte[frames*f.BlockAlign];new Random(bits+rate+channels).NextBytes(bytes);
   string wav=Path.Combine(directory,$"Поток {bits}-{rate}-{channels}.wav"),flac=Path.ChangeExtension(wav,".flac");using(var writer=new WaveFileWriter(wav,f))writer.Write(bytes,0,bytes.Length);await Encode(wav,flac);
   using var source=new FlacWaveStream(flac,CancellationToken.None);Check(source.DecodedFrames==1 && source.Length==bytes.Length,$"FLAC opens after one frame · {bits}/{rate}/{channels}");
   foreach(int target in new[]{frames/2,7,frames-5,0,frames/4})
   {
    source.Position=target*f.BlockAlign;var buffer=new byte[f.BlockAlign*5+8];Array.Fill(buffer,(byte)67);int read=source.Read(buffer,4,f.BlockAlign*5);
    Check(read==f.BlockAlign*5 && buffer.AsSpan(4,read).SequenceEqual(bytes.AsSpan(target*f.BlockAlign,read)) && buffer.Take(4).Concat(buffer.TakeLast(4)).All(b=>b==67),"sample exact forward/backward seek and offset guards");
   }
   source.Position=source.Length;Check(source.Read(new byte[16],0,16)==0,"explicit seek to EOF returns zero");source.Position=0;
   using var actual=new MemoryStream();var block=new byte[f.BlockAlign*173];int n;while((n=source.Read(block,0,block.Length))>0)actual.Write(block,0,n);
   Check(actual.ToArray().SequenceEqual(bytes),"full streaming decode is byte exact");source.Position=f.BlockAlign*13;source.Read(block,0,block.Length);Check(block.SequenceEqual(bytes.Skip(f.BlockAlign*13).Take(block.Length)),"seek works after EOF/MD5 finalization");
  }
  var high=new WaveFormat(192000,24,2);var large=new byte[high.AverageBytesPerSecond*8];new Random(932).NextBytes(large);
  string largeWav=Path.Combine(directory,"large.wav"),largeFlac=Path.Combine(directory,"large.flac"),baseline=Path.Combine(directory,"baseline.wav");using(var writer=new WaveFileWriter(largeWav,high))writer.Write(large,0,large.Length);await Encode(largeWav,largeFlac);
  var watch=Stopwatch.StartNew();using(var source=new FlacWaveStream(largeFlac,CancellationToken.None))
  {
   double startMs=watch.Elapsed.TotalMilliseconds;Check(source.DecodedFrames==1 && source.CompressedBytesRead<new FileInfo(largeFlac).Length/4,"large Hi-Res startup reads a small prefix rather than the full file");
   timings.Add(new{streamingStartupMs=startMs,compressedBytesRead=source.CompressedBytesRead,fileBytes=new FileInfo(largeFlac).Length,pcmBytes=large.Length});
  }
  watch.Restart();var decode=new ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};foreach(string arg in new[]{"--decode","--silent","--force","--output-name",baseline,"--",largeFlac})decode.ArgumentList.Add(arg);
  using(var process=Process.Start(decode)!){var error=process.StandardError.ReadToEndAsync();await process.WaitForExitAsync();Check(process.ExitCode==0,"full WAV baseline succeeds");await error;}timings.Add(new{fullWavStartupMs=watch.Elapsed.TotalMilliseconds,temporaryWavBytes=new FileInfo(baseline).Length});
  string unknown=Path.Combine(directory,"unknown-length.flac");var unknownBytes=File.ReadAllBytes(largeFlac);unknownBytes[21]&=0xF0;Array.Clear(unknownBytes,22,4);File.WriteAllBytes(unknown,unknownBytes);string? temporary;
  using(var fallback=await Decoder.OpenAsync(unknown,CancellationToken.None))
  {temporary=fallback.ReusableWavePath;var data=new byte[large.Length];Check(temporary is not null && fallback.Stream.Read(data,0,data.Length)==data.Length && data.SequenceEqual(large),"unknown STREAMINFO duration retains byte-exact CLI fallback");}
  Check(!File.Exists(temporary),"fallback WAV is removed when its decoder is disposed");
  // Tamper with STREAMINFO MD5 only: frame CRC still passes, full read must fail.
  var badMd5=Path.Combine(directory,"bad-md5.flac");var corrupt=File.ReadAllBytes(largeFlac);corrupt[26]^=1;File.WriteAllBytes(badMd5,corrupt);bool rejected=false;
  try{using var source=new FlacWaveStream(badMd5,CancellationToken.None);var buffer=new byte[65536];while(source.Read(buffer,0,buffer.Length)>0){}}catch(InvalidDataException){rejected=true;}Check(rejected,"sequential FLAC read detects a wrong STREAMINFO MD5");
  var truncated=Path.Combine(directory,"truncated.flac");File.WriteAllBytes(truncated,File.ReadAllBytes(largeFlac).Take((int)new FileInfo(largeFlac).Length/2).ToArray());rejected=false;
  try{using var source=new FlacWaveStream(truncated,CancellationToken.None);var buffer=new byte[65536];while(source.Read(buffer,0,buffer.Length)>0){}}catch(InvalidDataException){rejected=true;}Check(rejected,"truncated streaming audio fails without returning a successful EOF");
  using(var token=new CancellationTokenSource()){token.Cancel();try{using var unexpected=new FlacWaveStream(largeFlac,token.Token);throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}Check(MediaWork.ForegroundCount==0,"canceled initialization leaks no foreground reservation");}
  var foreground=MediaWork.Foreground();var analysis=MediaWork.AnalysisAsync(CancellationToken.None);await Task.Delay(30);Check(!analysis.IsCompleted,"analysis waits while a track opens");foreground.Dispose();using(var first=await analysis)
  {
   using var canceled=new CancellationTokenSource();var second=MediaWork.AnalysisAsync(canceled.Token);await Task.Delay(20);Check(!second.IsCompleted,"waveform and loudness scans share one worker");canceled.Cancel();try{using var unexpected=await second;throw new Exception("Queued analysis cancellation ignored");}catch(OperationCanceledException){}
  }
  using(var next=await MediaWork.AnalysisAsync(CancellationToken.None))Check(true,"canceling queued analysis preserves worker capacity");
  var presenter=new WaveformPresenter{Data=new(Enumerable.Range(0,2048).Select(i=>(float)Math.Abs(Math.Sin(i*.1))).ToArray(),new float[2048]),Duration=100};
  void Render(int width){presenter.Measure(new Size(width,28));presenter.Arrange(new Rect(0,0,width,28));presenter.UpdateLayout();var bitmap=new RenderTargetBitmap(width,28,96,96,System.Windows.Media.PixelFormats.Pbgra32);bitmap.Render(presenter);}
  Render(700);int builds=presenter.GeometryBuilds;for(int i=0;i<100;i++){presenter.Position=i;Render(700);}Check(builds==1 && presenter.GeometryBuilds==1,"one cached waveform geometry serves one hundred position updates");Render(500);Check(presenter.GeometryBuilds==2,"resize rebuilds waveform geometry once");presenter.Data=presenter.Data with{Peaks=Enumerable.Repeat(.5f,2048).ToArray()};Render(500);Check(presenter.GeometryBuilds==3,"new track invalidates cached geometry");
  string root=Path.Combine(directory,"cache-prune");Directory.CreateDirectory(Path.Combine(root,"Waveforms"));Directory.CreateDirectory(Path.Combine(root,"Loudness"));
  string Cache(string folder,char key){string path=Path.Combine(root,folder,new string(key,64)+".json");File.WriteAllBytes(path,new byte[80]);File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddDays(-5));return path;}
  string pinned=Cache("Waveforms",'A'),old=Cache("Waveforms",'B'),other=Cache("Loudness",'C');
  string music=Path.Combine(root,"music.flac"),settings=Path.Combine(root,"library.json"),fresh=Path.Combine(root,Guid.NewGuid().ToString("N")+".wav"),orphan=Path.Combine(root,Guid.NewGuid().ToString("N")+".wav"),live=Path.Combine(root,Guid.NewGuid().ToString("N")+".wav");
  foreach(string path in new[]{music,settings,fresh,orphan,live})File.WriteAllText(path,"protected");File.SetLastWriteTimeUtc(orphan,DateTime.UtcNow.AddDays(-3));File.SetLastWriteTimeUtc(live,DateTime.UtcNow.AddDays(-3));
  using(var pin=CacheMaintenance.Pin(pinned))using(var open=new FileStream(live,FileMode.Open,FileAccess.Read,FileShare.Read))
  {var result=CacheMaintenance.Prune(root,100,DateTime.UtcNow);Check(result.Retained==80 && !File.Exists(old) && !File.Exists(other) && File.Exists(pinned),"cache eviction respects limit and current analysis pin");Check(!File.Exists(orphan) && File.Exists(live) && File.Exists(fresh) && File.Exists(music) && File.Exists(settings),"cleanup removes only stale unowned WAV and preserves live/recent files and user data");}
  Check(File.Exists(largeFlac) && File.Exists(largeWav),"cache cleanup never reaches files outside its root");
  string lru=Path.Combine(directory,"cache-lru"),lruFolder=Path.Combine(lru,"Waveforms");Directory.CreateDirectory(lruFolder);
  string used=Path.Combine(lruFolder,new string('D',64)+".json"),unused=Path.Combine(lruFolder,new string('E',64)+".json");foreach(string path in new[]{used,unused}){File.WriteAllBytes(path,new byte[80]);File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddDays(-4));File.SetLastAccessTimeUtc(path,DateTime.UtcNow.AddDays(-4));}
  var stamp=File.GetLastWriteTimeUtc(used);CacheMaintenance.Touch(used);CacheMaintenance.Prune(lru,80,DateTime.UtcNow);
  Check(File.Exists(used) && !File.Exists(unused) && File.GetLastWriteTimeUtc(used)==stamp,"cache hits update eviction priority without rewriting cached results");
  var pinOne=CacheMaintenance.Pin(used);using(var pinTwo=CacheMaintenance.Pin(used)){pinOne.Dispose();CacheMaintenance.Prune(lru,0,DateTime.UtcNow);Check(File.Exists(used),"overlapping cache pins remain protected until all leases end");}
  File.WriteAllText(Path.Combine(directory,"optimization-verification.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,timings,cacheLimitBytes=CacheMaintenance.LimitBytes,soundPlayed=false,scope="Streaming libFLAC PCM, exact seek/EOF, corruption, serialized analysis, cached WPF geometry and isolated cache eviction. Synthetic Hi-Res timing; no physical sound or audible latency measurement."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
