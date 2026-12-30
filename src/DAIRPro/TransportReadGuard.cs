namespace DAIRPro;
public sealed partial class AudioPlayer
{
 internal bool SourceReadDelayed=>outputHealth?.SourceStalled==true;
 internal async Task QuiesceSourceAsync()
 {
  var health=outputHealth;if(health is null)return;
  health.SuppressSource();
  // The current managed/native decoder call cannot safely be aborted. Prevent
  // another one and yield the UI until it leaves; driver disposal stays on the
  // original control thread and never races a blocked source callback.
  while(health.Reading)await Task.Delay(25);
 }
}
public partial class MainWindow
{
 bool transportSettling,closingAfterRead,closeSourceReady;
 async Task<bool> EnsureAudioControlAsync()
 {
  if(transportSettling)return false;if(!audio.SourceReadDelayed)return !closing;
  transportSettling=true;PlayButton.IsEnabled=false;StatusText.Text=Localizer.T("Ожидаю завершения чтения с диска · интерфейс остаётся доступным");
  try{await audio.QuiesceSourceAsync();return !closing;}
  finally{transportSettling=false;if(!closing)PlayButton.IsEnabled=true;}
 }
 async Task StopAfterReadAsync(){if(await EnsureAudioControlAsync())StopPlayback();}
}
