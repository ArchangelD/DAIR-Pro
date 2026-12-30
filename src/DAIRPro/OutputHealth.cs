using System.IO;
using NAudio.Wave;
namespace DAIRPro;

// Heartbeat of real render requests, independent of musical silence, seek targets
// and PlaybackState (ASIO may still report Playing after its callbacks stop).
internal sealed class RenderHealthProvider(IWaveProvider source,Func<long> clock):IWaveProvider
{
 long lastRead,lastCompleted,lastDuration,maxDuration,reads,completedReads,bytes,armedAt;int resetRequested,armed,reading;Exception? failure;
 readonly object readGate=new();int suppressSource;internal void SuppressSource(){lock(readGate)Volatile.Write(ref suppressSource,1);}
 internal long CompletedReads=>Interlocked.Read(ref completedReads);
 internal bool Reading=>Volatile.Read(ref reading)!=0;
 internal long? LastCompletedAge=>Interlocked.Read(ref reads)>0?Math.Max(0,clock()-Volatile.Read(ref lastCompleted)):null;
 internal bool SourceStalled=>Reading && clock()-Volatile.Read(ref lastRead)>=TimeoutMilliseconds;
 internal string Detail=>$"Запросов: {Interlocked.Read(ref reads)}; байт PCM: {Interlocked.Read(ref bytes)}; выполняется: {Reading}; последний запрос: {Math.Max(0,clock()-Volatile.Read(ref lastRead))} мс назад; завершение: {Math.Max(0,clock()-Volatile.Read(ref lastCompleted))} мс назад; последнее/максимальное чтение: {Volatile.Read(ref lastDuration)}/{Volatile.Read(ref maxDuration)} мс";
 internal Func<double>? DeviceSampleRate;
 internal string OutputLabel="ASIO";
 internal double TimeoutMilliseconds=2000;
 public WaveFormat WaveFormat=>source.WaveFormat;
 internal Exception? Failure=>System.Threading.Volatile.Read(ref failure);
 internal void RequestReset()=>System.Threading.Interlocked.Exchange(ref resetRequested,1);
 internal void Initialized()=>System.Threading.Interlocked.Exchange(ref resetRequested,0);
 internal void Arm(){Volatile.Write(ref suppressSource,0);System.Threading.Volatile.Write(ref armedAt,clock());System.Threading.Volatile.Write(ref armed,1);}
 internal string? Problem()
 {
  if(Failure is not null)return "Ошибка чтения аудиоданных";
  if(System.Threading.Volatile.Read(ref resetRequested)!=0)return "Драйвер ASIO запросил переинициализацию";
  double rate=DeviceSampleRate?.Invoke()??WaveFormat.SampleRate;
  if(double.IsFinite(rate) && Math.Abs(rate-WaveFormat.SampleRate)>.5)return $"Частота драйвера ASIO изменилась: {rate:0} вместо {WaveFormat.SampleRate} Гц";
  if(System.Threading.Volatile.Read(ref armed)==0)return null;
  if(SourceStalled)return "Чтение источника или декодирование не завершилось";
  if(Reading)return null;
  long latest=Math.Max(System.Threading.Volatile.Read(ref armedAt),Math.Max(Volatile.Read(ref lastCompleted),System.Threading.Volatile.Read(ref lastRead)));
  return clock()-latest>=TimeoutMilliseconds?$"Драйвер {OutputLabel} перестал запрашивать аудиоданные":null;
 }
 public int Read(byte[] buffer,int offset,int count)
 {
  lock(readGate)
  {
   if(Volatile.Read(ref suppressSource)!=0){Array.Clear(buffer,offset,count);return count;}
   System.Threading.Volatile.Write(ref lastRead,clock());Volatile.Write(ref reading,1);Interlocked.Increment(ref reads);
  }
  try
  {
   if(Failure is not null){Array.Clear(buffer,offset,count);return count;}
   int result=source.Read(buffer,offset,count);Interlocked.Add(ref bytes,result);return result;
  }
  catch(Exception ex)
  {
   // Do not unwind a managed decoder exception through the native ASIO ABI.
   // Poll releases the output and reports the original error on the UI thread.
   System.Threading.Interlocked.CompareExchange(ref failure,ex,null);
   Array.Clear(buffer,offset,count);return count;
  }
  finally{long now=clock(),elapsed=Math.Max(0,now-Volatile.Read(ref lastRead));Volatile.Write(ref lastCompleted,now);Interlocked.Increment(ref completedReads);Volatile.Write(ref lastDuration,elapsed);long previous;do{previous=Volatile.Read(ref maxDuration);if(elapsed<=previous)break;}while(Interlocked.CompareExchange(ref maxDuration,elapsed,previous)!=previous);lock(readGate)Volatile.Write(ref reading,0);}
 }
}

public sealed partial class AudioPlayer
{
 RenderHealthProvider? outputHealth;EventHandler? asioResetHandler;
 readonly Func<long> healthClock;
 long? lastRecoveryAttempt;
 internal string LastOutputRecovery {get;private set;}="";
 internal event Action<string>? OutputRecovered;
 internal event Action<string>? OutputWarning;internal event Action<string>? OutputInterrupted;internal event Action<string>? OutputRecoveryConfirmed;bool sourceWarning,pendingRecoveryConfirmation;
 internal string LastIncidentSnapshot {get;private set;}="";
 string lastHealthDiagnostics="";
 internal string HealthDiagnostics=>outputHealth is {} live?live.Detail+"\n"+(decoded?.Stream.InputDiagnostics??""):lastHealthDiagnostics.Length>0?lastHealthDiagnostics+"\nАудиовыход освобождён":"Аудиовыход освобождён\n"+(decoded?.Stream.InputDiagnostics??"");
 void CheckOutputHealth()
 {
  if(outputHealth is null || (!IsPlaying && !IsPaused))return;
  string? reason=outputHealth.Problem();if(reason is null){if(pendingRecoveryConfirmation && outputHealth.CompletedReads>0){pendingRecoveryConfirmation=false;LastOutputRecovery=LastOutputRecovery.Replace("перезапущен, ожидаются запросы","восстановлен, запросы возобновились");OutputRecoveryConfirmed?.Invoke("После перезапуска драйвер снова запросил и получил аудиоданные.\n"+HealthDiagnostics);}if(decoded?.Stream.InputStalled==true){if(!sourceWarning){sourceWarning=true;OutputWarning?.Invoke("Фоновое чтение аудио задерживается; готовый PCM-буфер исчерпан.\n"+HealthDiagnostics);}return;}sourceWarning=false;return;}
  // Never stop a driver while its callback is stuck inside source.Read.
  if(outputHealth.SourceStalled){if(!sourceWarning){sourceWarning=true;OutputWarning?.Invoke(reason+"\n"+HealthDiagnostics);}return;}
  sourceWarning=false;
  var detected=DateTimeOffset.Now;var age=outputHealth.LastCompletedAge;
  LastIncidentSnapshot=$"Обнаружено: {detected:dd.MM.yyyy HH:mm:ss zzz}\n"+(age is long ms?$"Последний завершённый запрос: примерно {detected.AddMilliseconds(-ms):dd.MM.yyyy HH:mm:ss.fff zzz} ({ms} мс назад; оценка по таймеру).":"Завершённый запрос ещё не зафиксирован.")+"\n"+HealthDiagnostics;
  if(outputHealth.Failure is {} fault){FailOutput(new IOException("Ошибка чтения аудио: "+fault.Message,fault));return;}
  // A reset during a user pause must never start the music on its own.
  if(IsPaused)
  {
   try{ReleaseOutput();LastOutputRecovery=reason+" · выход освобождён; продолжение по Play";OutputInterrupted?.Invoke(LastOutputRecovery);}
   catch(Exception ex){FailOutput(new IOException("Не удалось освободить аудиовыход: "+ex.Message,ex));}
   return;
  }
  long now=healthClock();
  if(lastRecoveryAttempt is long previous && now-previous<30000)
  {FailOutput(new IOException(reason+". Повторный сбой после восстановления; воспроизведение поставлено на паузу. Подробности доступны в диагностике звука."));return;}
  lastRecoveryAttempt=now;
  App.Log(new IOException("Output recovery: "+reason+"; version="+App.VersionLabel+"; device="+activeDevice+"; position="+Position.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+"; "+HealthDiagnostics));
  try
  {
   // Keep the decoded stream, gapless successor, segment and its actual position.
   // Recreate only the selected output; never switch devices or lower the rate.
   IsPaused=true;ReleaseOutput();BuildOutput(savedProcessing);dsp?.FadeInAfterSeek();StartOutput();
   LastOutputRecovery=reason+" · выход перезапущен, ожидаются запросы";pendingRecoveryConfirmation=true;OutputRecovered?.Invoke(LastOutputRecovery);
  }
  catch(Exception ex){FailOutput(new IOException("Не удалось восстановить аудиовыход: "+ex.Message,ex));}
 }
 void FailOutput(Exception error)
 {
  IsPaused=true;try{ReleaseOutput();}catch(Exception ex){App.Log(ex);}
  Ended?.Invoke(error);
 }
}
