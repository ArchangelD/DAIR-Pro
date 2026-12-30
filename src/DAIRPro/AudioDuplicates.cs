using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace DAIRPro;

internal sealed record PcmFingerprint(string Hash,long Bytes,int Rate,int Bits,int Channels,int Encoding)
{
 internal string Signature=>$"{Rate}/{Bits}/{Channels}/{Encoding}/{Bytes}/{Hash}";
}
internal static class AudioDuplicates
{
 static string Stamp(string path){var f=new FileInfo(path);return $"{f.FullName.ToUpperInvariant()}|{f.Length}|{f.LastWriteTimeUtc.Ticks}";}
 internal static string Key(Track track)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"pcm-v1|{Stamp(track.Path)}|{(track.CuePath is null?"":Stamp(track.CuePath))}|{track.StartSeconds:R}|{track.EndSeconds:R}")));
 internal static async Task<PcmFingerprint> FingerprintAsync(Track track,CancellationToken token,Func<string,CancellationToken,Task<DecodedTrack>>? decoder=null)
 {
  token.ThrowIfCancellationRequested();string key=Key(track),path=Path.Combine(App.DataDirectory,"Cache","AudioHashes",key+".json");using var pin=CacheMaintenance.Pin(path);
  try{if(new FileInfo(path) is {Exists:true,Length:<16384}){var cached=JsonSerializer.Deserialize<PcmFingerprint>(await File.ReadAllTextAsync(path,token));if(cached is not null && cached.Hash is {Length:64} && cached.Hash.All(Uri.IsHexDigit) && cached.Bytes>0 && cached.Rate>0 && cached.Bits>0 && cached.Channels>0){if(Key(track)!=key)throw new IOException("Файл изменился во время чтения кэша.");CacheMaintenance.Touch(path);return cached;}}}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){}
  using var lease=await MediaWork.AnalysisAsync(token);using var decoded=await (decoder??Decoder.OpenAsync)(track.Path,token);
  var result=await Task.Run(()=>{
   var stream=decoded.Stream;var format=stream.WaveFormat;using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
   hash.AppendData(Encoding.UTF8.GetBytes($"PCM-v1|{format.SampleRate}|{format.BitsPerSample}|{format.Channels}|{(int)format.Encoding}|"));
   long remaining=long.MaxValue,total=0;
   if(track.CuePath is not null){long start=(long)Math.Round(track.StartSeconds*format.SampleRate)*format.BlockAlign,end=track.EndSeconds is double seconds?(long)Math.Round(seconds*format.SampleRate)*format.BlockAlign:stream.Length;if(start<0 || end<=start || end>stream.Length+format.BlockAlign)throw new InvalidDataException("Некорректные границы CUE.");stream.Position=start;remaining=Math.Min(end,stream.Length)-start;}
   var buffer=new byte[Math.Max(format.BlockAlign,128*1024/format.BlockAlign*format.BlockAlign)];
   while(remaining>0){MediaWork.Checkpoint(token);int n=stream.Read(buffer,0,(int)Math.Min(buffer.Length,remaining));if(n==0){if(remaining!=long.MaxValue && track.CuePath is not null)throw new InvalidDataException("CUE-фрагмент оборвался.");break;}if(n%format.BlockAlign!=0)throw new InvalidDataException("Неполный PCM-кадр.");hash.AppendData(buffer,0,n);total+=n;if(track.CuePath is not null)remaining-=n;}
   if(total==0)throw new InvalidDataException("В записи нет декодированных аудиоданных.");return new PcmFingerprint(Convert.ToHexString(hash.GetHashAndReset()),total,format.SampleRate,format.BitsPerSample,format.Channels,(int)format.Encoding);
  },token);
  if(Key(track)!=key)throw new IOException("Файл изменился во время сравнения. Повтори проверку.");
  string temporary=path[..^5]+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{Directory.CreateDirectory(Path.GetDirectoryName(path)!);await File.WriteAllTextAsync(temporary,JsonSerializer.Serialize(result),token);File.Move(temporary,path,true);CacheMaintenance.Schedule();}
  catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
  finally{try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}}
  return result;
 }
 internal static async Task<(List<DuplicateGroup> Groups,List<string> Issues)> ScanAsync(IReadOnlyList<Track> tracks,IProgress<string>? progress,CancellationToken token)
 {
  var results=new List<(DuplicateEntry Entry,PcmFingerprint Fingerprint)>();var issues=new List<string>();var repeated=new Dictionary<string,PcmFingerprint>(StringComparer.OrdinalIgnoreCase);
  for(int i=0;i<tracks.Count;i++){
   token.ThrowIfCancellationRequested();var track=tracks[i];progress?.Report($"Сравниваю декодированный звук · {i+1}/{tracks.Count} · {track.Title}");
   try{string key=Key(track);if(!repeated.TryGetValue(key,out var value)){value=await FingerprintAsync(track,token);repeated[key]=value;}results.Add((new(i,track),value));}
   catch(Exception ex) when(ex is not OperationCanceledException){issues.Add(track.Path+": "+ex.Message);}
  }
  return(results.GroupBy(r=>r.Fingerprint.Signature).Where(g=>g.Count()>1).Select(g=>new DuplicateGroup($"Одинаковый PCM · {g.First().Fingerprint.Bits} бит / {g.First().Fingerprint.Rate/1000d:0.###} кГц · {g.First().Fingerprint.Channels} кан.",g.Select(r=>r.Entry).ToList())).ToList(),issues);
 }
}
