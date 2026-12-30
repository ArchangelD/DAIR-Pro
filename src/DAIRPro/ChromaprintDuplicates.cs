using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Text.Json;

namespace DAIRPro;

// Chromaprint is a similarity hint, never a proof of identical files or a delete command.
internal static class ChromaprintDuplicates
{
 internal sealed record Fingerprint(double Duration,uint[] Values);
 const int MinWords=100, MaxShift=30; const double MaxBitError=.08, MaxDurationDifference=3;
 internal static bool Similar(Fingerprint a,Fingerprint b)
 {
  if(a.Values.Length<MinWords || b.Values.Length<MinWords || Math.Abs(a.Duration-b.Duration)>MaxDurationDifference)return false;
  int minimum=(int)Math.Ceiling(Math.Min(a.Values.Length,b.Values.Length)*.85);
  for(int shift=-MaxShift;shift<=MaxShift;shift++)
  {
   int ai=Math.Max(0,shift),bi=Math.Max(0,-shift),length=Math.Min(a.Values.Length-ai,b.Values.Length-bi);
   if(length<minimum || length<MinWords)continue;
   long errors=0,limit=(long)(length*32*MaxBitError);
   for(int i=0;i<length && errors<=limit;i++)errors+=BitOperations.PopCount(a.Values[ai+i]^b.Values[bi+i]);
   if(errors<=limit)return true;
  }
  return false;
 }
 internal static string? FindTool(string? sourcePath=null)
 {
  var configured=Environment.GetEnvironmentVariable("DAIRPRO_FPCALC");
  if(string.IsNullOrWhiteSpace(configured))configured=BuildFlavor.Personal?Path.Combine(AppContext.BaseDirectory,"Native","fpcalc.exe"):null;
  if(string.IsNullOrWhiteSpace(configured))return null;
  try{
   var tool=configured.Trim().Trim('"');
   if(!Path.IsPathFullyQualified(tool)||!Path.GetFileName(tool).Equals("fpcalc.exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(tool))return null;
   tool=Path.GetFullPath(tool);
   if(sourcePath is not null){
    var media=Path.GetDirectoryName(Path.GetFullPath(sourcePath))!;var bin=Path.GetDirectoryName(tool)!;
    if(media.Equals(bin,StringComparison.OrdinalIgnoreCase)||bin.StartsWith(Path.TrimEndingDirectorySeparator(media)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||media.StartsWith(Path.TrimEndingDirectorySeparator(bin)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return null;
   }
   return tool;
  }catch(ArgumentException){return null;}catch(NotSupportedException){return null;}
 }
 internal static async Task<Fingerprint> ReadAsync(Track track,CancellationToken token)
 {
  token.ThrowIfCancellationRequested();
  if(track.CuePath is not null)throw new NotSupportedException("CUE-фрагменты пока не поддерживаются в акустическом сравнении.");
  string key=AudioDuplicates.Key(track),folder=Path.Combine(App.DataDirectory,"Cache","Chromaprint"),cache=Path.Combine(folder,"v1-"+key+".json");
  using var pin=CacheMaintenance.Pin(cache);
  try { if(new FileInfo(cache) is {Exists:true,Length:<65536}){var cached=JsonSerializer.Deserialize<Fingerprint>(await File.ReadAllTextAsync(cache,token));if(cached is {Duration:>=20,Values.Length:>=MinWords and <10000} && double.IsFinite(cached.Duration) && AudioDuplicates.Key(track)==key)return cached;} } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){}
  string tool=FindTool(track.Path)??throw new FileNotFoundException(Localizer.Phrase("Акустическое сравнение требует отдельно установленный Chromaprint fpcalc.exe. Укажите абсолютный путь в DAIRPRO_FPCALC.","Acoustic comparison requires separately installed Chromaprint fpcalc.exe. Set DAIRPRO_FPCALC to its absolute path."));
  using var lease=await MediaWork.AnalysisAsync(token);
  var start=new ProcessStartInfo(tool){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  foreach(string arg in new[]{"-raw","-json","-length","120",track.Path})start.ArgumentList.Add(arg);
  using var process=Process.Start(start)??throw new IOException("Не удалось запустить Chromaprint.");try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
  using var registration=token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}});
  var output=process.StandardOutput.ReadToEndAsync(token);var error=process.StandardError.ReadToEndAsync(token);
  await process.WaitForExitAsync(token);string json=await output,diagnostic=await error;token.ThrowIfCancellationRequested();
  if(process.ExitCode!=0)throw new InvalidDataException("Chromaprint: "+diagnostic.Trim());
  using var document=JsonDocument.Parse(json);var root=document.RootElement;
  double duration=track.DurationSeconds>0?track.DurationSeconds:root.GetProperty("duration").GetDouble();
  var fp=new Fingerprint(duration,root.GetProperty("fingerprint").EnumerateArray().Select(x=>x.GetUInt32()).ToArray());
  if(fp.Duration<20 || fp.Values.Length<MinWords)throw new InvalidDataException("Для сравнения нужно не менее 20 секунд звука.");
  if(AudioDuplicates.Key(track)!=key)throw new IOException("Файл изменился во время проверки.");
  try{Directory.CreateDirectory(folder);string tmp=cache+"."+Guid.NewGuid().ToString("N")+".tmp";try{await File.WriteAllTextAsync(tmp,JsonSerializer.Serialize(fp),token);File.Move(tmp,cache,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
  return fp;
 }
 internal static async Task<(List<DuplicateGroup> Groups,List<string> Issues)> ScanAsync(IReadOnlyList<Track> tracks,IProgress<string>? progress,CancellationToken token)
 {
  var found=new List<(DuplicateEntry Entry,Fingerprint Fingerprint)>();var issues=new List<string>();var reused=new Dictionary<string,Fingerprint>(StringComparer.OrdinalIgnoreCase);
  for(int i=0;i<tracks.Count;i++){
   token.ThrowIfCancellationRequested();var track=tracks[i];progress?.Report(Localizer.Phrase("Акустическое сравнение","Comparing audio")+$" · {i+1}/{tracks.Count} · {track.Title}");
   try{var key=AudioDuplicates.Key(track);if(!reused.TryGetValue(key,out var fp)){fp=await ReadAsync(track,token);reused[key]=fp;}found.Add((new(i,track),fp));}
   catch(Exception ex) when(ex is not OperationCanceledException){issues.Add(track.Path+": "+ex.Message);}
  }
  var groups=await Task.Run(()=>{var matched=new List<DuplicateGroup>();var used=new HashSet<int>();
   for(int i=0;i<found.Count;i++){
    token.ThrowIfCancellationRequested();if(used.Contains(i))continue;var members=new List<int>{i};
    for(int j=i+1;j<found.Count;j++){if((j&127)==0)token.ThrowIfCancellationRequested();if(!used.Contains(j) && members.All(k=>Similar(found[k].Fingerprint,found[j].Fingerprint)))members.Add(j);}
    if(members.Count<2)continue;foreach(int k in members)used.Add(k);
    matched.Add(new(Localizer.Phrase("Возможно та же запись · Chromaprint · проверь версии вручную","Possible same recording · Chromaprint · review versions"),members.Select(k=>found[k].Entry).ToList()));
   }return matched;
  },token);
  return(groups,issues);
 }
}
