namespace DAIRPro;

// Shared by dialogs using the same HTTP client; test clients remain isolated.
internal sealed class ArtworkRequestCache
{
 readonly object gate=new();readonly SemaphoreSlim schedule=new(1);
 readonly Dictionary<string,(byte[]? Bytes,long Until,long Used)> entries=[];
 readonly Dictionary<string,long> pauses=[];readonly Dictionary<string,long> nextRequest=[];
 const int MaximumBytes=32*1024*1024;
 internal bool TryGet(Uri uri,out byte[]? bytes)
 {
  lock(gate)
  {
   string key=uri.AbsoluteUri;long now=Environment.TickCount64;
   if(entries.TryGetValue(key,out var entry) && entry.Until>now){entries[key]=(entry.Bytes,entry.Until,now);bytes=entry.Bytes;return true;}
   entries.Remove(key);bytes=null;return false;
  }
 }
 internal void Put(Uri uri,byte[]? bytes,TimeSpan lifetime)
 {
  lock(gate)
  {
   long now=Environment.TickCount64;foreach(string key in entries.Where(p=>p.Value.Until<=now).Select(p=>p.Key).ToArray())entries.Remove(key);
   if(bytes?.Length>MaximumBytes)return;
   entries[uri.AbsoluteUri]=(bytes,now+(long)lifetime.TotalMilliseconds,now);
   while(entries.Count>64 || entries.Values.Sum(e=>(long)(e.Bytes?.Length??0))>MaximumBytes)entries.Remove(entries.MinBy(e=>e.Value.Used).Key);
  }
 }
 internal void Pause(Uri uri,TimeSpan delay){lock(gate)pauses[uri.Host]=Math.Max(pauses.GetValueOrDefault(uri.Host),Environment.TickCount64+(long)Math.Min(delay.TotalMilliseconds,TimeSpan.FromDays(1).TotalMilliseconds));}
 internal async Task WaitAsync(Uri uri,CancellationToken token)
 {
  while(true){long remaining;await schedule.WaitAsync(token).ConfigureAwait(false);try{lock(gate){long now=Environment.TickCount64;remaining=Math.Max(pauses.GetValueOrDefault(uri.Host),nextRequest.GetValueOrDefault(uri.Host))-now;if(remaining<=0){int interval=uri.Host=="musicbrainz.org"?1100:uri.Host=="www.theaudiodb.com"?2100:0;nextRequest[uri.Host]=now+interval;return;}}}finally{schedule.Release();}
    // Long server cooldowns should not leave a new dialog apparently hung.
    if(remaining>10000)throw new System.Net.Http.HttpRequestException($"{uri.Host} просит подождать ещё {Math.Ceiling(remaining/1000d):0} с. Можно выбрать локальное изображение.");
    await Task.Delay((int)remaining,token).ConfigureAwait(false);
  }
 }
}
