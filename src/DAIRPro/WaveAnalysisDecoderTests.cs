using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using NAudio.Wave;

namespace DAIRPro;
internal static class WaveAnalysisDecoderTests
{
 static readonly CancellationToken None=CancellationToken.None;
 internal static async Task Run(string directory,string[] args)
 {
  Directory.CreateDirectory(directory);
  var checks=new List<string>();
  void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);File.WriteAllLines(Path.Combine(directory,"wave-decoder-tests.txt"),checks);}
  string fixture=Path.Combine(directory,"six-channel.wav"),m4a=Path.Combine(directory,"synthetic-eac3.m4a"),flac=Path.Combine(directory,"synthetic.flac");
  var tools=FfmpegAnalysisStream.Find(fixture)??throw new Exception("Test requires optional external FFmpeg+ffprobe");
  using(var writer=new WaveFileWriter(fixture,new WaveFormat(48000,16,6))){
   var buffer=new byte[48000*12];for(int i=0;i<48000;i++)for(int c=0;c<6;c++){
    short val=(short)(1500*(c+1)*Math.Sin(2*Math.PI*37*i/48000));int at=(i*6+c)*2;buffer[at]=(byte)val;buffer[at+1]=(byte)(val>>8);
   }
   for(int sec=0;sec<5;sec++)writer.Write(buffer,0,buffer.Length);
  }
  async Task Encode(string dest,string codec)
  {
   var info=new ProcessStartInfo(tools.Ffmpeg){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
   foreach(var a in new[]{"-v","error","-nostdin","-y","-i",fixture,"-c:a",codec})info.ArgumentList.Add(a);
   if(codec=="eac3"){info.ArgumentList.Add("-b:a");info.ArgumentList.Add("768k");info.ArgumentList.Add("-channel_layout");info.ArgumentList.Add("5.1");info.ArgumentList.Add("-f");info.ArgumentList.Add("mp4");}
   info.ArgumentList.Add(dest);
   using var p=Process.Start(info)!;var error=p.StandardError.ReadToEndAsync();await p.WaitForExitAsync();if(p.ExitCode!=0)throw new Exception(await error);
  }
  await Encode(m4a,"eac3");await Encode(flac,"flac");
  var native=await WaveAnalysisDecoder.ReadAsync(flac,ReadAll,None);
  Check(!native.Fallback&&native.Channels==6&&native.Rate==48000&&native.Frames==240000,"normal FLAC remains native, exact 5s 6-channel PCM");
  int callbacks=0;
  try{await WaveAnalysisDecoder.ReadAsync<int>(flac,_=>{callbacks++;throw new InvalidDataException("model error");},None);throw new Exception("Model exception swallowed");}
  catch(InvalidDataException ex){Check(callbacks==1&&ex.Message=="model error","model exceptions are not mistaken for native decoder failures");}
  var a=await WaveAnalysisDecoder.ReadAsync(m4a,ReadAll,None);
  Check(a.Fallback&&a.Channels==6&&a.Rate==48000&&Math.Abs(a.Frames-240000)<=1536,"E-AC-3 M4A is decoded through fallback preserving 6 channels at 48 kHz");
  var independent=await ReferenceFrames(tools.Ffmpeg,m4a,6);
  Check(a.Frames==independent,"E-AC-3 raw frames equal independent successful full decode");
  using(var stream=await FfmpegAnalysisStream.OpenAsync(fixture,None)){
   var nativeWindow=new List<float[]>();
   using var reader=new WaveFileReader(fixture);
   WavePcmWindows.ReadWindows(reader,new Track{StartSeconds=1.125,EndSeconds=3.625},w=>nativeWindow.Add(w.ToArray()),None);
   var extWindow=new List<float[]>();WavePcmWindows.ReadWindows(stream,new Track{StartSeconds=1.125,EndSeconds=3.625},w=>extWindow.Add(w.ToArray()),None);
   Check(nativeWindow.Count==1&&extWindow.Count==1&&nativeWindow[0].Length==80000&&extWindow[0].Length==80000,"sample-exact noninteger CUE start/end correct");
   Check(nativeWindow[0].SequenceEqual(extWindow[0]),"all 6 channel mono downmix and resampled content exactly match native PCM");
  }
  int childPid;
  using(var token=new CancellationTokenSource())
  using(var stream=await FfmpegAnalysisStream.OpenAsync(m4a,token.Token)){
   var raw=new byte[4096*stream.WaveFormat.BlockAlign];Check(stream.Read(raw,0,raw.Length)==raw.Length,"external decoder streaming starts");
   childPid=stream.ActiveProcessId??throw new Exception("No child process started");token.Cancel();
   try{stream.Read(raw,0,raw.Length);throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}
  }
  bool gone;try{using var child=Process.GetProcessById(childPid);gone=child.HasExited;}catch(ArgumentException){gone=true;}
  Check(gone,"mid-stream cancellation returned OperationCanceledException and disposed its child process");
  string? prior=Environment.GetEnvironmentVariable("DAIRPRO_FFMPEG");
  try
  {
   string fakeExe=Path.Combine(directory,"ffmpeg.exe"),fakeProbe=Path.Combine(directory,"ffprobe.exe");
   File.WriteAllBytes(fakeExe,[]);File.WriteAllBytes(fakeProbe,[]);
   Environment.SetEnvironmentVariable("DAIRPRO_FFMPEG",fakeExe);
   Check(FfmpegAnalysisStream.Find(m4a)==null,"never launch a decoder located alongside the media source");
   Environment.SetEnvironmentVariable("DAIRPRO_FFMPEG",Path.Combine(directory,"does-not-exist","ffmpeg.exe"));
   Check(FfmpegAnalysisStream.Find(m4a)==null,"invalid explicit decoder path cannot fall back to another executable");
   try{await WaveAnalysisDecoder.ReadAsync(m4a,ReadAll,None);throw new Exception("Missing optional FFmpeg was not reported");}
   catch(FfmpegUnavailableException ex){Check(ex.Message.Contains("optional FFmpeg"),"missing FFmpeg reports optional decoder and does not download");}
   var normal=await WaveAnalysisDecoder.ReadAsync(flac,ReadAll,None);Check(!normal.Fallback&&normal.Frames==native.Frames,"missing FFmpeg leaves normal FLAC unchanged");
   using var engine=new WaveEngine();
   var track=Library.ReadTrack(m4a);
   try{await engine.AnalyzeAsync(track,WaveEngine.Key(track),None);throw new Exception("Missing decoder analysis succeeded");}
   catch(FfmpegUnavailableException){Check(WaveEngine.TryRead(WaveEngine.Key(track)) is null,"failed fallback writes no vector");}
   await MainWindow.VerifyFallbackWaveUi(track,Library.ReadTrack(flac),checks,missing:true);
   Check(true,"Wave UI displays optional FFmpeg requirement and continues indexing subsequent native file");
  }
  finally{Environment.SetEnvironmentVariable("DAIRPRO_FFMPEG",prior);}
  var eac=Library.ReadTrack(m4a);
  using(var engine=new WaveEngine()){
   var vec=await engine.AnalyzeAsync(eac,WaveEngine.Key(eac),None);
   Check(vec.Length==WaveEngine.Dimension&&vec.All(float.IsFinite)&&WaveEngine.Similarity(vec,vec)>.99999,"actual selected Wave entry point indexes EAC3 after fallback");
   Check(WaveEngine.TryRead(WaveEngine.Key(eac))!.SequenceEqual(vec),"fallback vector stored in isolated data directory");
  }
  // Existing real Wave UI path, not physical audio playback.
  var fresh=eac.MetadataCopy();fresh.StartSeconds=.125;await MainWindow.VerifyFallbackWaveUi(fresh,Library.ReadTrack(flac),checks);
  Check(true,"Wave UI ranks/indexes fallback EAC3 and native FLAC without playback");
  int arg=Array.IndexOf(args,"--problem-list");
  if(arg>=0)
  {
   var paths=JsonSerializer.Deserialize<string[]>(File.ReadAllText(args[arg+1]))??throw new Exception("empty problem list");
   if(paths.Length<1||paths.Length>14)throw new Exception("Expected 1–14 explicitly selected previously skipped files");
   var report=new List<object>();using var engine=new WaveEngine();
   for(int i=0;i<paths.Length;i++)
   {
    var path=paths[i];var fs=new FileInfo(path);long bytes=fs.Length,ticks=fs.LastWriteTimeUtc.Ticks;
    string sha;using(var input=File.OpenRead(path))sha=Convert.ToHexString(SHA256.HashData(input));
    var processed=await WaveAnalysisDecoder.ReadAsync(path,ReadAll,None);
    var reference=await ReferenceFrames(tools.Ffmpeg,path,processed.Channels);
    var t=Library.ReadTrack(path);var key=WaveEngine.Key(t);
    var timer=Stopwatch.StartNew();var vector=await engine.AnalyzeAsync(t,key,None);timer.Stop();
    string after;using(var input=File.OpenRead(path))after=Convert.ToHexString(SHA256.HashData(input));
    fs.Refresh();
    bool unchanged=fs.Length==bytes&&fs.LastWriteTimeUtc.Ticks==ticks&&after==sha;
    bool valid=processed.Fallback&&processed.Frames>0&&processed.Frames==reference&&vector.Length==WaveEngine.Dimension&&vector.All(float.IsFinite)&&WaveEngine.Similarity(vector,vector)>.99999&&WaveEngine.TryRead(key)!.SequenceEqual(vector);
    report.Add(new{Id=i+1,Extension=Path.GetExtension(path),processed.Channels,processed.Rate,processed.Frames,ReferenceFrames=reference,Seconds=processed.Frames/(double)processed.Rate,AnalysisSeconds=timer.Elapsed.TotalSeconds,processed.Fallback,Unchanged=unchanged,Passed=valid&&unchanged});
    File.WriteAllText(Path.Combine(directory,"problem-files-result.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
    Check(valid&&unchanged,$"previously skipped file #{i+1}: complete frames, normalized vector, original SHA-256 unchanged");
   }
  }
  File.WriteAllLines(Path.Combine(directory,"wave-decoder-tests.txt"),checks);
 }
 internal sealed record ReadResult(bool Fallback,int Channels,int Rate,long Frames);
 static ReadResult ReadAll(WaveStream stream)
 {
  var fmt=stream.WaveFormat;stream.Position=0;var buffer=new byte[4096*fmt.BlockAlign];long frames=0;int n;
  while((n=stream.Read(buffer,0,buffer.Length))>0){if(n%fmt.BlockAlign!=0)throw new Exception("partial sample frame");frames+=n/fmt.BlockAlign;}
  return new(stream is FfmpegAnalysisStream,fmt.Channels,fmt.SampleRate,frames);
 }
 static async Task<long> ReferenceFrames(string executable,string path,int channels)
 {
  var info=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
  foreach(var a in new[]{"-hide_banner","-v","error","-xerror","-nostdin","-i",path,"-map","0:a:0","-c:a","pcm_f32le","-f","f32le","pipe:1"})info.ArgumentList.Add(a);
  using var p=Process.Start(info)!;try{p.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}var errors=p.StandardError.ReadToEndAsync();
  var buffer=new byte[65536];long bytes=0;int n;while((n=await p.StandardOutput.BaseStream.ReadAsync(buffer))>0)bytes+=n;
  await p.WaitForExitAsync();if(p.ExitCode!=0)throw new Exception("Reference decode error: "+await errors);
  if(bytes%(channels*4)!=0)throw new Exception("Reference partial frame");
  return bytes/(channels*4);
 }
}
public partial class MainWindow
{
 internal static async Task VerifyFallbackWaveUi(Track eac,Track native,List<string> checks,bool missing=false)
 {
  Library.Save(new Preferences{Mode="WASAPI Shared",AutoFindLyrics=false,Gapless=false,InterfaceAnimations=false});
  var player=new AudioPlayer((_,_)=>throw new Exception("Wave browse must not start playback"),s=>new CollectionOutput(s));
  var ui=new MainWindow(player,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};ui.timer.Stop();
  try
  {
   ui.Show();ui.tracks.AddRange([eac,native]);ui.ShowWave(eac);
   if(ui.waveWorker!=null)await ui.waveWorker.WaitAsync(TimeSpan.FromSeconds(60));
   if(missing){
    if(ui.waveFailed!=1||ui.waveScanned!=1||ui.waveDecoderUnavailable!=1||!ui.WaveSummary.Text.Contains("FFmpeg")||ui.audio.HasTrack)throw new Exception("Missing optional FFmpeg UI failure");
    checks.Add("Wave UI missing decoder surfaced; native successor indexed; no playback");
   }else{
    if(ui.waveFailed!=0||ui.waveScanned!=2||ui.waveCandidates.Count!=1||!ui.WavePlayButton.IsEnabled||ui.audio.HasTrack)throw new Exception("Fallback Wave UI failure");
    checks.Add("Wave UI real scan completed 2/2; play enabled; no playback");
   }
  }
  finally{ui.HideWave();ui.Close();}
 }
}
