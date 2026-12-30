using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using NAudio.Wave;

namespace DAIRPro;

// Own inference implementation, based only on the public Vibe-Embed v1.2
// config.json and ONNX input/output contract. No vendor plugin code is used.
internal sealed class VibeWave : IDisposable
{
 internal const string Revision="vibe-embed-v1.2-mn20-as-int8-frontend-v1";
 internal const string Name="Vibe-Embed 1.2";
 internal const string RelativeModelFolder="Models/VibeEmbed";
 internal const int Dimension=512;
 internal const int Rate=32000, Window=Rate*10, Minimum=Rate*2;
 const string WeightFile="audio_encoder_int8.onnx";
 const string WeightHash="8AB03373CED4E37538E43F7A757EE030E62EAA21801BEF793E8256FE1496F697";
 static string ModelPath=>Path.Combine(AppContext.BaseDirectory,RelativeModelFolder,WeightFile);
 internal static bool Available=>File.Exists(ModelPath);
 internal static bool OnBattery()=>WavePower.OnBattery();
 InferenceSession? session;
 internal void EnsureSessions()
 {
  if(session is not null)return;
  using var file=File.OpenRead(ModelPath);
  if(!Convert.ToHexString(SHA256.HashData(file)).Equals(WeightHash,StringComparison.OrdinalIgnoreCase))
   throw new InvalidDataException("Vibe-Embed weights checksum mismatch");
  OrtEnv.Instance().DisableTelemetryEvents();
  using var opt=new SessionOptions{IntraOpNumThreads=1,InterOpNumThreads=1,EnableCpuMemArena=false};
  var candidate=new InferenceSession(ModelPath,opt);
  if(!candidate.InputMetadata.ContainsKey("audio_32k")||!candidate.OutputMetadata.ContainsKey("vibe_vector"))
  {candidate.Dispose();throw new InvalidDataException("Unexpected Vibe-Embed ONNX signature");}
  session=candidate;
 }
 internal static string Key(Track t)
 {
  var file=new FileInfo(t.Path);
  return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(System.FormattableString.Invariant(
   $"{Revision}|{file.FullName.ToUpperInvariant()}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{t.StartSeconds:R}|{t.EndSeconds:R}"))));
 }
 static string CacheFile(string key)=>Path.Combine(App.DataDirectory,"WaveIndex-VibeEmbed-v1.2",key+".bin");
 internal static float[]? TryRead(string key)
 {
  try{
   var bytes=File.ReadAllBytes(CacheFile(key));if(bytes.Length!=Dimension*sizeof(float))return null;
   var vector=new float[Dimension];Buffer.BlockCopy(bytes,0,vector,0,bytes.Length);
   double norm=vector.Sum(x=>(double)x*x);
   return double.IsFinite(norm)&&Math.Abs(norm-1)<.01?vector:null;
  }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
 }
 internal static double Similarity(float[] a,float[] b)
 {
  if(a.Length!=Dimension||b.Length!=Dimension)return double.NegativeInfinity;
  double dot=0;for(int i=0;i<Dimension;i++)dot+=(double)a[i]*b[i];
  return double.IsFinite(dot)?Math.Clamp(dot,-1,1):double.NegativeInfinity;
 }
 static void Save(string key,float[] v,CancellationToken ct)
 {
  var path=CacheFile(key);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
  var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  var bytes=new byte[v.Length*sizeof(float)];Buffer.BlockCopy(v,0,bytes,0,bytes.Length);
  try{File.WriteAllBytes(temp,bytes);ct.ThrowIfCancellationRequested();File.Move(temp,path,true);}
  finally{if(File.Exists(temp))File.Delete(temp);}
 }
 internal float[] EmbedWindow(float[] samples)
 {
  if(samples.Length<Minimum||samples.Length>Window)throw new ArgumentOutOfRangeException(nameof(samples));
  EnsureSessions();
  using var output=session!.Run([NamedOnnxValue.CreateFromTensor("audio_32k",new DenseTensor<float>(samples,[1,samples.Length]))],["vibe_vector"]);
  var result=output.First().AsTensor<float>().ToArray();
  if(result.Length!=Dimension||!result.All(float.IsFinite))throw new InvalidDataException("Invalid Vibe-Embed vector");
  return result;
 }
 internal async Task<float[]> AnalyzeAsync(Track track,string key,CancellationToken ct)
 {
  if(TryRead(key) is float[] cached)return cached;
  using var lease=await MediaWork.AnalysisAsync(ct).ConfigureAwait(false);
  var vector=await WaveAnalysisDecoder.ReadAsync(track.Path,stream=>{
    EnsureSessions();
    var sum=new double[Dimension];int windows=0;
    ReadWindows(stream,track,samples=>{
     MediaWork.Checkpoint(ct);
     var result=EmbedWindow(samples);
     for(int i=0;i<Dimension;i++)sum[i]+=result[i];
     windows++;
    },ct);
    if(windows==0)throw new InvalidDataException("Audio segment shorter than 2 seconds");
    // Mean of unit window vectors, then L2-normalize. The mean's scalar
    // divisor cancels under normalization.
    var norm=Math.Sqrt(sum.Sum(x=>x*x));if(!double.IsFinite(norm)||norm<1e-12)throw new InvalidDataException("Empty Vibe-Embed vector");
    return Array.ConvertAll(sum,x=>(float)(x/norm));
  },ct).ConfigureAwait(false);
  Save(key,vector,ct);return vector;
 }

 internal static void ReadWindows(WaveStream stream,Track track,Action<float[]> consume,CancellationToken ct)=>WavePcmWindows.ReadWindows(stream,track,consume,ct);
 public void Dispose()=>session?.Dispose();
}
