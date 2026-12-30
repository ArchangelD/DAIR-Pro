using NAudio.Wave;
namespace DAIRPro;

internal readonly record struct ReplayGainSettings(string Mode,bool PreventClipping,bool AnalyzeMissing=false)
{
 internal static ReplayGainSettings From(Preferences p)=>new(ReplayGain.NormalizeMode(p.ReplayGainMode),p.ReplayGainPreventClipping,p.ReplayGainAnalyzeMissing);
}
internal readonly record struct ReplayGainAdjustment(double Gain,string Status);
internal readonly record struct ReplayGainSpan(int EndFrame,Track? Track,double Gain);
internal interface IReplayGainSource
{
 IReadOnlyList<ReplayGainSpan> GainSpans {get;}
 ReplayGainSpan CurrentGain {get;}
}
internal static class ReplayGain
{
 internal static string NormalizeMode(string? mode)=>mode is "track" or "album"?mode:"off";
 internal static double? ValidGain(double value)=>double.IsFinite(value) && value is >=-60 and <=30?value:null;
 internal static double? ValidPeak(double value)=>double.IsFinite(value) && value is >0 and <=64?value:null;
 internal static ReplayGainAdjustment Resolve(Track? track,ReplayGainSettings settings)
 {
  if(settings.Mode=="off")return new(1,"ReplayGain выключен");
  bool album=settings.Mode=="album";string name=album?"альбом":"трек";
  double? db=album?track?.ReplayGainAlbumGain:track?.ReplayGainTrackGain;
  double? peak=album?track?.ReplayGainAlbumPeak:track?.ReplayGainTrackPeak;
  bool analyzed=false;
  if((db is null || ValidGain(db.Value) is null) && settings.AnalyzeMissing){db=album?track?.AnalyzedAlbumGain:track?.AnalyzedGain;peak=album?track?.AnalyzedAlbumPeak:track?.AnalyzedPeak;analyzed=db is not null;}
  if(db is not double gainDb || ValidGain(gainDb) is null)return new(1,$"ReplayGain · {name}: нет тегов");
  double gain=Math.Pow(10,gainDb/20);bool limited=false;
  if(settings.PreventClipping && peak is double pk && ValidPeak(pk) is not null && gain*pk>1){gain=1/pk;limited=true;}
  string note=limited?" · по пику":settings.PreventClipping && (peak is null || ValidPeak(peak.Value) is null)?" · пик не указан":"";
  return new(gain,$"ReplayGain · {name} {20*Math.Log10(gain):+0.0;-0.0;0.0} дБ"+note+(analyzed?" · анализ":""));
 }
}

internal static class OutputMemory
{
 static string Route(string mode,string device)=>"route:"+mode+"|"+device;
 internal static void Save(Preferences p)
 {
  p.OutputMemories??=[];if(!p.RememberOutputSettings)return;
  var snapshot=new DeviceProfile();snapshot.Capture(p);
  p.OutputMemories[Route(p.Mode,p.Device)]=snapshot;
  if(!string.IsNullOrEmpty(p.ActiveProfileId)){snapshot.Revision=p.ActiveProfileRevision;p.OutputMemories["profile:"+p.ActiveProfileId]=snapshot;}
 }
 internal static bool Restore(Preferences p,string mode,string device,string? profileId=null)
 {
  if(!p.RememberOutputSettings || p.OutputMemories is null)return false;
  string key=profileId is null?Route(mode,device):"profile:"+profileId;
  if(!p.OutputMemories.TryGetValue(key,out var memory))return false;
  if(profileId is not null && (memory.Mode!=mode || memory.Device!=device || memory.Revision!=(p.DeviceProfiles.FirstOrDefault(profile=>profile.Id==profileId)?.Revision??0)))return false;
  memory.Apply(p);p.Mode=mode;p.Device=device;p.ActiveProfileId=profileId;return true;
 }
}

internal static class AudioTract
{
 static string Format(WaveFormat f)=>$"{f.BitsPerSample}/{f.SampleRate/1000d:0.###}";
 internal static string Describe(WaveFormat? source,WaveFormat? output,string mode,bool paused,string processing)
 {
  if(Localizer.Language=="en")
  {
   if(source is null)return "Format will appear during playback";
   string englishRoute=$"File {Format(source)} → output "+(output is null?"—":Format(output));
   if(source.Channels>2 || output is not null && output.Channels!=source.Channels)englishRoute+=$" · {source.Channels} → "+(output is null?"—":output.Channels)+" ch.";
   string englishRate=output is null?"Output waiting to start":output.SampleRate==source.SampleRate?"Original sample rate preserved":$"Sample rate {source.SampleRate/1000d:0.###} → {output.SampleRate/1000d:0.###} kHz";
   if(output is not null && output.BitsPerSample>source.BitsPerSample)englishRate+=$" · {output.BitsPerSample}-bit container";
   return englishRoute+Environment.NewLine+(paused?"Paused · ":"")+mode+" · "+englishRate+Environment.NewLine+Localizer.AudioStatus(processing)+(mode=="WASAPI Shared"?Environment.NewLine+"Windows processing may apply":"");
  }
  if(source is null)return "Формат появится при воспроизведении";
  string route=$"Файл {Format(source)} → выход "+(output is null?"—":Format(output));
  if(source.Channels>2 || output is not null && output.Channels!=source.Channels)route+=$" · {source.Channels} → "+(output is null?"—":output.Channels)+" кан.";
  string rate=output is null?"Выход ожидает запуска":output.SampleRate==source.SampleRate?"Исходная частота сохранена":$"Частота {source.SampleRate/1000d:0.###} → {output.SampleRate/1000d:0.###} кГц";
  if(output is not null && output.BitsPerSample>source.BitsPerSample)rate+=$" · контейнер {output.BitsPerSample} бит";
  return route+Environment.NewLine+(paused?"Пауза · ":"")+mode+" · "+rate+Environment.NewLine+processing+(mode=="WASAPI Shared"?Environment.NewLine+"Обработка Windows возможна":"");
 }
}
