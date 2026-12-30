using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;
internal static class ChromaprintTests
{
 internal static async Task Run(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string message){if(!ok)throw new Exception(message);checks.Add(message);}
  string fixture=Path.Combine(directory,"fingerprint-fixtures");Directory.CreateDirectory(fixture);var format=new WaveFormat(44100,16,2);
  string Make(string name,int seed){string path=Path.Combine(fixture,name);var random=new Random(seed);double[] notes=Enumerable.Range(0,128).Select(_=>160d+random.Next(800)).ToArray();using var w=new WaveFileWriter(path,format);byte[] block=new byte[format.BlockAlign*4410];for(int part=0;part<320;part++){for(int i=0;i<4410;i++){int frame=part*4410+i;double hz=notes[frame/(format.SampleRate/4)%notes.Length];double v=.04*Math.Sin(2*Math.PI*hz*frame/format.SampleRate)+.02*Math.Sin(2*Math.PI*(hz*.51)*frame/format.SampleRate);DspProvider.Encode(block.AsSpan(i*4,2),format,v);DspProvider.Encode(block.AsSpan(i*4+2,2),format,v);}w.Write(block,0,block.Length);}return path;}
  string wav=Make("original.wav",9),other=Make("different.wav",45),flac=Path.Combine(fixture,"copy.flac");
  string tool=Path.Combine(AppContext.BaseDirectory,"Native","flac.exe");var psi=new ProcessStartInfo(tool){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};foreach(string arg in new[]{"-f","-s","-o",flac,wav})psi.ArgumentList.Add(arg);using(var p=Process.Start(psi)??throw new Exception("FLAC encoder unavailable")){var err=p.StandardError.ReadToEndAsync();await p.WaitForExitAsync();if(p.ExitCode!=0)throw new Exception(await err);}
  var before=SHA256.HashData(await File.ReadAllBytesAsync(wav));var a=Library.ReadTrack(wav);var b=Library.ReadTrack(flac);var c=Library.ReadTrack(other);
  if(ChromaprintDuplicates.FindTool(a.Path) is null)
  {
   Check(!BuildFlavor.Personal,"only non-private editions may omit fpcalc");
   var missing=await ChromaprintDuplicates.ScanAsync([a,b,c],null,CancellationToken.None);
   Check(missing.Groups.Count==0&&missing.Issues.Count==3,"missing optional helper is safely reported; no false duplicates");
   var words=Enumerable.Repeat(0xABCDu,120).ToArray();var different=Enumerable.Repeat(~0xABCDu,120).ToArray();
   Check(ChromaprintDuplicates.Similar(new(32,words),new(32,words))&&!ChromaprintDuplicates.Similar(new(32,words),new(32,different)),"local fingerprint comparison remains valid");
   Check(before.SequenceEqual(SHA256.HashData(await File.ReadAllBytesAsync(wav))),"source audio is unchanged");
   File.WriteAllText(Path.Combine(directory,"chromaprint-verification.json"),JsonSerializer.Serialize(new{passed=true,checks,optionalExternalToolMissing=true},new JsonSerializerOptions{WriteIndented=true}));return;
  }
  var af=await ChromaprintDuplicates.ReadAsync(a,CancellationToken.None);var bf=await ChromaprintDuplicates.ReadAsync(b,CancellationToken.None);var cf=await ChromaprintDuplicates.ReadAsync(c,CancellationToken.None);
  Check(ChromaprintDuplicates.Similar(af,bf),"same recording WAV and FLAC is detected");Check(!ChromaprintDuplicates.Similar(af,cf),"different recording is not grouped");
  string m4a=Path.Combine(fixture,"copy.m4a");using(var reader=new AudioFileReader(wav))MediaFoundationEncoder.EncodeToAac(reader,m4a,128000);var lossy=await ChromaprintDuplicates.ReadAsync(Library.ReadTrack(m4a),CancellationToken.None);Check(ChromaprintDuplicates.Similar(af,lossy),"same recording in lossy AAC is detected");
  var result=await ChromaprintDuplicates.ScanAsync([a,b,c],null,CancellationToken.None);Check(result.Groups.Count==1 && result.Groups[0].Entries.Count==2 && result.Issues.Count==0,"only matching recordings form a candidate group");
  var cue=new Track{Path=wav,CuePath="part.cue"};bool skipped=false;try{await ChromaprintDuplicates.ReadAsync(cue,CancellationToken.None);}catch(NotSupportedException){skipped=true;}Check(skipped,"CUE fragments are explicitly excluded");
  using(var cancellation=new CancellationTokenSource()){cancellation.Cancel();bool cancelled=false;try{await ChromaprintDuplicates.ReadAsync(a,cancellation.Token);}catch(OperationCanceledException){cancelled=true;}Check(cancelled,"cached fingerprint scan accepts cancellation");}
  Check(before.SequenceEqual(SHA256.HashData(await File.ReadAllBytesAsync(wav))),"original audio file is unchanged");
  var preset=Equalizer.Bundled().FirstOrDefault(p=>p.Key.Contains("FiiO FT1 oratory1990"));Check(BuildFlavor.Personal? preset.Value is not null && preset.Value.Source=="AutoEq" && preset.Value.ParametricBands.Count==10 && Math.Abs(preset.Value.Preamp+4.3)<.001 : preset.Value is null,"AutoEq data remains private; public import feature is independent");
  File.WriteAllText(Path.Combine(directory,"chromaprint-verification.json"),JsonSerializer.Serialize(new{passed=true,checks},new JsonSerializerOptions{WriteIndented=true}));
 }
}
