namespace DAIRPro;
// One analysis worker; opening a track and interactive seeking take precedence.
internal static class MediaWork
{
 static readonly SemaphoreSlim analysis=new(1);static int foreground;static long interactiveUntil;
 sealed class Lease(Action release):IDisposable{Action? action=release;public void Dispose()=>Interlocked.Exchange(ref action,null)?.Invoke();}
 internal static IDisposable Foreground(){Interlocked.Increment(ref foreground);return new Lease(()=>Interlocked.Decrement(ref foreground));}
 internal static void Interactive()=>Interlocked.Exchange(ref interactiveUntil,Environment.TickCount64+200);
 internal static void Checkpoint(CancellationToken token)
 {
  token.ThrowIfCancellationRequested();
  while(Volatile.Read(ref foreground)>0 || Environment.TickCount64<Interlocked.Read(ref interactiveUntil))
  {if(token.WaitHandle.WaitOne(10))token.ThrowIfCancellationRequested();}
 }
 internal static async Task<IDisposable> AnalysisAsync(CancellationToken token)
 {
  await analysis.WaitAsync(token).ConfigureAwait(false);
  try{await Task.Run(()=>Checkpoint(token),token).ConfigureAwait(false);return new Lease(()=>analysis.Release());}
  catch{analysis.Release();throw;}
 }
 internal static int ForegroundCount=>Volatile.Read(ref foreground);
}
