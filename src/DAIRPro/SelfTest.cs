using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;
public static class SelfTest
{
 public static async Task RunAsync(string directory,bool flacOnly=false,bool stereoOnly=false)
 {
  Directory.CreateDirectory(directory);var rows=new List<object>();
  if(stereoOnly){StereoTests.Run(directory);return;}
  if(!flacOnly)DspTests.Run(directory);
  foreach(var (bits,rate,channels) in new[]{(16,44100,2),(24,88200,2),(24,96000,2),(24,192000,2),(32,96000,2),(16,48000,1)})
  {
   var format=new WaveFormat(rate,bits,channels);int frames=rate/5;
   byte[] expected=new byte[frames*format.BlockAlign];new Random(bits+rate+channels).NextBytes(expected);
   var wav=Path.Combine(directory,$"Проверка {bits}bit {rate}Hz {channels}ch.wav");
   using(var writer=new WaveFileWriter(wav,format))writer.Write(expected,0,expected.Length);
   using(var direct=await Decoder.OpenAsync(wav,CancellationToken.None))
   {
    AssertFormat(direct.Stream.WaveFormat,format);var actual=ReadAll(direct.Stream);if(!actual.SequenceEqual(expected))throw new Exception("WAV sample mismatch");
    direct.Stream.Position=format.BlockAlign*7;byte[] partial=new byte[format.BlockAlign*3];direct.Stream.Read(partial,0,partial.Length);
    if(!partial.SequenceEqual(expected.Skip(format.BlockAlign*7).Take(partial.Length)))throw new Exception("Seek alignment mismatch");
    direct.Stream.Position=0;var asio=new AudioPlayer.PausableProvider(direct.Stream);byte[] packed=new byte[frames*channels*4];if(asio.Read(packed,0,packed.Length)!=packed.Length)throw new Exception("ASIO packing length mismatch");
    int sourceBytes=bits/8;for(int i=0;i<frames*channels;i++)for(int b=0;b<4;b++){byte sample=b<4-sourceBytes?(byte)0:expected[i*sourceBytes+b-(4-sourceBytes)];if(packed[i*4+b]!=sample)throw new Exception("ASIO precision mismatch");}
    long position=direct.Stream.Position;asio.Pause(true);Array.Fill(packed,(byte)255);asio.Read(packed,0,packed.Length);if(packed.Any(b=>b!=0)||direct.Stream.Position!=position)throw new Exception("ASIO pause changed samples or position");
   }
   var flac=Path.ChangeExtension(wav,".flac");
   var start=new ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
   foreach(var arg in new[]{"--silent","--verify","--force","--output-name",flac,"--",wav})start.ArgumentList.Add(arg);
   using(var encoder=Process.Start(start)!) {var error=encoder.StandardError.ReadToEndAsync();await encoder.WaitForExitAsync();if(encoder.ExitCode!=0)throw new Exception(await error);}
   using(var decoded=await Decoder.OpenAsync(flac,CancellationToken.None))
   {
    AssertFormat(decoded.Stream.WaveFormat,format);var actual=ReadAll(decoded.Stream);
    if(!actual.SequenceEqual(expected))throw new Exception($"FLAC sample mismatch: {bits}/{rate}");
    var metadata=Library.ReadTrack(flac);if(metadata.Bits!=bits || metadata.SampleRate!=rate || metadata.Channels!=channels)throw new Exception("Metadata mismatch");
    rows.Add(new{bits,rate,channels,samplesExact=true,metadataExact=true,asioContainerExact=true,sha256=Convert.ToHexString(SHA256.HashData(actual))});
   }
  }
  using(var canceled=new CancellationTokenSource())
  {canceled.Cancel();try{using var unexpected=await Decoder.OpenAsync(Path.Combine(directory,"none.flac"),canceled.Token);throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}}
  var corrupt=Path.Combine(directory,"corrupt.flac");await File.WriteAllBytesAsync(corrupt,"fLaCbroken"u8.ToArray());
  try{using var unexpected=await Decoder.OpenAsync(corrupt,CancellationToken.None);throw new Exception("Corrupt FLAC accepted");}catch(Exception ex) when(ex is InvalidDataException or TagLib.CorruptFileException){}
  var cache=Path.Combine(directory,"Cache");if(Directory.Exists(cache) && Directory.EnumerateFiles(cache).Any())throw new Exception("Decoder cache leaked");
  var report=new{passed=true,decoder="FLAC 1.5.0",cases=rows,cancellation=true,corruptFileRejected=true,cacheClean=true,scope="Decoded PCM and metadata. No sound played. Hardware ASIO output not verified."};
  await File.WriteAllTextAsync(Path.Combine(directory,"verification.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
 }
 static void AssertFormat(WaveFormat actual,WaveFormat expected)
 {if(actual.SampleRate!=expected.SampleRate || actual.BitsPerSample!=expected.BitsPerSample || actual.Channels!=expected.Channels || actual.Encoding!=expected.Encoding)throw new Exception($"Format mismatch: {actual} / {expected}");}
 static byte[] ReadAll(WaveStream source)
 {using var result=new MemoryStream();byte[] buffer=new byte[source.WaveFormat.BlockAlign*257];int read;while((read=source.Read(buffer,0,buffer.Length))>0)result.Write(buffer,0,read);return result.ToArray();}
}
