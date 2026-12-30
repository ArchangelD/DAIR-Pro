using System.IO;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;
internal static class LoudnessReferenceTests
{
 internal static void Run(string directory)
 {
  var rows=new List<object>();
  foreach(int rate in new[]{44100,48000,96000,192000})foreach(int scenario in new[]{0,1}){
   var format=WaveFormat.CreateIeeeFloatWaveFormat(rate,2);byte[] data=new byte[format.AverageBytesPerSecond*4];
   for(int i=0;i<rate*4;i++) { double amp=Math.Pow(10,-23d/20);if(scenario==1 && i<rate*2)amp*=.01;float value=(float)(amp*Math.Sin(2*Math.PI*1000*i/rate));for(int ch=0;ch<2;ch++)BitConverter.TryWriteBytes(data.AsSpan(i*8+ch*4,4),value); }
   using var wave=new RawSourceWaveStream(new MemoryStream(data),format);var result=LoudnessAnalyzer.Scan(wave,new Track(),CancellationToken.None);
   rows.Add(new{rate,scenario,lufs=result.Gain is double gain?LoudnessAnalyzer.Target-gain:(double?)null,truePeak=result.Peak});
  }
  File.WriteAllText(Path.Combine(directory,"dairpro-loudness-reference.json"),JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
 }
}
