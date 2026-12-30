using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;

var line=await Console.In.ReadLineAsync();
if(line==null)return;
var config=JsonSerializer.Deserialize<Config>(line)!;
var ip=IPAddress.Parse(config.Ip);
if(!Private(ip) || config.Port is <1024 or >65535)throw new InvalidOperationException("Выбери частный IPv4 и порт 1024–65535.");
var net=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up && (n.NetworkInterfaceType==NetworkInterfaceType.Ethernet || n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)).SelectMany(n=>n.GetIPProperties().UnicastAddresses).FirstOrDefault(u=>u.Address.Equals(ip));
if(net==null)throw new InvalidOperationException("Сетевой интерфейс недоступен.");
var mask=net.IPv4Mask.GetAddressBytes(); var host=ip.GetAddressBytes();
var types=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{".mp3","audio/mpeg"},{".flac","audio/flac"},{".wav","audio/wav"},{".m4a","audio/mp4"},{".aac","audio/aac"},{".ogg","audio/ogg"},{".opus","audio/ogg"},{".oga","audio/ogg"},{".aif","audio/aiff"},{".aiff","audio/aiff"}};
var entries=new List<Entry>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
foreach(var f in config.Files){if(!types.TryGetValue(Path.GetExtension(f.Path),out var mime)||!AllowedFile(f.Path)||!seen.Add(f.Path))continue; entries.Add(new(f,mime));}
var catalog=entries.Select((e,id)=>new {id,title=Label(e.File.Title,"Без названия"),artist=Label(e.File.Artist,""),album=Label(e.File.Album,"")}).ToArray();
string Label(string? s,string fallback)=>string.IsNullOrWhiteSpace(s)||s.Contains('\\')||s.Contains('/')&&Path.IsPathRooted(s)?fallback:s[..Math.Min(s.Length,512)];
var sync=config.Sync;
var syncEnabled=sync!=null&&ValidId(sync.ServerId,32)&&sync.Tracks.Length<=10000&&sync.Playlists.Length<=256&&sync.History.Length<=1000&&sync.Favorites.Length<=10000
 &&sync.Playlists.Sum(x=>(long)x.Tracks.Length)<=30000&&sync.Tracks.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()==sync.Tracks.Length;
var syncFiles=new Dictionary<string,(SyncTrack File,string Mime,long Bytes,string Revision)>(StringComparer.Ordinal);
if(syncEnabled)
 foreach(var t in sync!.Tracks)
 {
  if(!ValidId(t.Id,64)||t.Path is null||!types.TryGetValue(Path.GetExtension(t.Path),out var mime)||!AllowedFile(t.Path))continue;
  try{var f=new FileInfo(t.Path);if(f.Length is <=0 or >2147483648L)continue;syncFiles[t.Id]=(t,mime,f.Length,FileRevision(t.Path));}catch(IOException){}catch(UnauthorizedAccessException){}
 }
string FileRevision(string path){var f=new FileInfo(path);return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{f.Length}|{f.LastWriteTimeUtc.Ticks}")));}
static bool ValidId(string? id,int len)=>id!=null&&id.Length==len&&id.All(Uri.IsHexDigit);
byte[]? syncManifest=null;
if(syncEnabled)
{
 var records=sync!.Tracks.Where(t=>ValidId(t.Id,64)).Select(t=>new{
  id=t.Id,title=Label(t.Title,"Без названия"),artist=Label(t.Artist,""),album=Label(t.Album,""),durationMs=Math.Clamp(t.DurationMs,0,31536000000L),
  download=syncFiles.TryGetValue(t.Id,out var f)?new{bytes=f.Bytes,revision=f.Revision,extension=Path.GetExtension(f.File.Path!).ToLowerInvariant().TrimStart('.')}:null
 }).ToArray();
 var ids=records.Select(x=>x.id).ToHashSet(StringComparer.Ordinal);
 var manifest=new{version=1,serverId=sync.ServerId,tracks=records,favorites=sync.Favorites.Where(ids.Contains).Distinct().ToArray(),
  playlists=sync.Playlists.Where(p=>ValidId(p.Id,64)).DistinctBy(p=>p.Id).Select(p=>new{id=p.Id,name=Label(p.Name,"Плейлист"),tracks=p.Tracks.Where(ids.Contains).Distinct().ToArray()}).ToArray(),
  history=sync.History.Where(h=>ValidId(h.Id,64)&&ids.Contains(h.TrackId)&&h.PlayedAtMs>0).DistinctBy(h=>h.Id).Select(h=>new{id=h.Id,trackId=h.TrackId,playedAtMs=h.PlayedAtMs,positionMs=Math.Clamp(h.PositionMs,0,31536000000L),durationMs=Math.Clamp(h.DurationMs,0,31536000000L)}).ToArray()};
 var bytes=JsonSerializer.SerializeToUtf8Bytes(manifest);
 if(bytes.Length<=4*1024*1024)syncManifest=bytes;
}
var pass=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
var session=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
var pin=RandomNumberGenerator.GetInt32(10_000).ToString("D4");var expires=DateTime.UtcNow.AddMinutes(5);var gate=new object();var tries=0;var used=false;
// Only hashes of independent random device keys persist.
var trusted=new HashSet<string>(StringComparer.Ordinal);
if(config.TrustFile!=null && File.Exists(config.TrustFile)){
 try{foreach(var key in JsonSerializer.Deserialize<string[]>(File.ReadAllText(config.TrustFile))??[])if(key.Length==64 && key.All(Uri.IsHexDigit))trusted.Add(key);}catch(IOException){}catch(JsonException){}
}
string Digest(string key)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
bool SaveTrust(string key){
 if(config.TrustFile==null||trusted.Count>=32)return false;
 var hashed=Digest(key);var temp=config.TrustFile+".tmp";
 try{Directory.CreateDirectory(Path.GetDirectoryName(config.TrustFile)!);trusted.Add(hashed);File.WriteAllText(temp,JsonSerializer.Serialize(trusted));File.Move(temp,config.TrustFile,true);return true;}
 catch(IOException){trusted.Remove(hashed);return false;}catch(UnauthorizedAccessException){trusted.Remove(hashed);return false;}
}
void IssueSession(HttpContext ctx)=>ctx.Response.Cookies.Append("dali_lan",session,new CookieOptions{HttpOnly=true,SameSite=SameSiteMode.Strict,Path="/",IsEssential=true});
var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory});builder.Configuration.Sources.Clear();builder.Logging.ClearProviders();builder.WebHost.ConfigureKestrel(k=>{k.AddServerHeader=false;k.Limits.MaxConcurrentConnections=24;k.Limits.RequestHeadersTimeout=TimeSpan.FromSeconds(10);k.Limits.MaxRequestBodySize=256;k.Listen(ip,config.Port);});
var app=builder.Build();
app.Use(async(ctx,next)=>{
 var addr=ctx.Connection.RemoteIpAddress;var other=addr?.GetAddressBytes();
 if(other?.Length!=4||!Private(addr!)||!Enumerable.Range(0,4).All(i=>(other[i]&mask[i])==(host[i]&mask[i]))||!ctx.Request.Host.Value.Equals($"{ip}:{config.Port}",StringComparison.Ordinal)){ctx.Response.StatusCode=403;return;}
 ctx.Response.Headers.CacheControl="no-store";ctx.Response.Headers["X-Content-Type-Options"]="nosniff";ctx.Response.Headers["Referrer-Policy"]="no-referrer";ctx.Response.Headers["Content-Security-Policy"]="default-src 'none'; script-src 'self'; style-src 'self'; media-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
 if(ctx.Request.Path.StartsWithSegments("/api")&&!Equal(ctx.Request.Cookies["dali_lan"],session)){ctx.Response.StatusCode=401;return;}await next();
});
string ReadResource(string suffix){var a=typeof(Config).Assembly;using var stream=a.GetManifestResourceStream(a.GetManifestResourceNames().Single(n=>n.EndsWith(suffix)))!;using var sr=new StreamReader(stream);return sr.ReadToEnd();}
var page=ReadResource("mobile.html");var js=ReadResource("mobile.js");var css=ReadResource("mobile.css");
app.MapGet("/",()=>Results.Content(page,"text/html; charset=utf-8"));app.MapGet("/app.js",()=>Results.Content(js,"application/javascript; charset=utf-8"));app.MapGet("/app.css",()=>Results.Content(css,"text/css; charset=utf-8"));
app.MapPost("/pair",async(HttpContext ctx)=>{
 if(ctx.Request.ContentLength is null or <1 or >128 || !string.Equals(ctx.Request.ContentType,"text/plain",StringComparison.OrdinalIgnoreCase))return Results.BadRequest();
 var origin=ctx.Request.Headers.Origin.ToString();if(origin.Length!=0 && origin!=$"http://{ip}:{config.Port}")return Results.StatusCode(403);
 using var reader=new StreamReader(ctx.Request.Body);var provided=await reader.ReadToEndAsync();bool ok=Equal(provided,pass);
 if(!ok){lock(gate){if(used||DateTime.UtcNow>=expires||tries>=5)return Results.StatusCode(403);tries++;ok=Equal(provided,pin);if(ok)used=true;}}
 if(!ok)return Results.Unauthorized();
 if(!Equal(provided,pass)&&ctx.Request.Headers["X-\u0044\u0061\u006c\u0069-Remember"]=="1"){
   var key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
   lock(gate){if(SaveTrust(key))ctx.Response.Headers["X-\u0044\u0061\u006c\u0069-Device"]=key;}
 }
 IssueSession(ctx);return Results.NoContent();
});
app.MapPost("/resume",async(HttpContext ctx)=>{
 if(ctx.Request.ContentLength!=64 || !string.Equals(ctx.Request.ContentType,"text/plain",StringComparison.OrdinalIgnoreCase))return Results.BadRequest();
 var origin=ctx.Request.Headers.Origin.ToString();if(origin.Length!=0 && origin!=$"http://{ip}:{config.Port}")return Results.StatusCode(403);
 using var reader=new StreamReader(ctx.Request.Body);var key=await reader.ReadToEndAsync();
 lock(gate){if(key.Length!=64||!key.All(Uri.IsHexDigit)||!trusted.Contains(Digest(key)))return Results.Unauthorized();}
 IssueSession(ctx);return Results.NoContent();
});
app.MapGet("/api/tracks",()=>Results.Json(catalog));
app.MapMethods("/api/play/{id:int}",["GET","HEAD"],IResult(int id)=>{
 if(id<0||id>=entries.Count)return Results.NotFound();var e=entries[id];if(!AllowedFile(e.File.Path))return Results.NotFound();
 try{var stream=new FileStream(e.File.Path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);return Results.File(stream,e.Mime,enableRangeProcessing:true);}catch(IOException){return Results.NotFound();}catch(UnauthorizedAccessException){return Results.NotFound();}
});
bool SyncAuthorized(HttpContext ctx){var key=ctx.Request.Headers["X-\u0044\u0061\u006c\u0069-Device"].ToString();lock(gate)return ValidId(key,64)&&trusted.Contains(Digest(key));}
app.MapGet("/api/sync/v1/manifest",IResult(HttpContext ctx)=>{
 if(!SyncAuthorized(ctx))return Results.Unauthorized();
 return syncManifest is null?Results.NotFound():Results.Bytes(syncManifest,"application/json; charset=utf-8");
});
app.MapGet("/api/sync/v1/file/{id}",async Task<IResult>(HttpContext ctx,string id,string? revision)=>{
 if(!SyncAuthorized(ctx))return Results.Unauthorized();
 if(syncManifest is null||!ValidId(id,64)||!ValidId(revision,64)||!syncFiles.TryGetValue(id,out var entry)||revision!=entry.Revision)return Results.NotFound();
 var path=entry.File.Path!;
 if(!AllowedFile(path))return Results.NotFound();
 FileStream? stream=null;
 try{
  stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
  if(stream.Length!=entry.Bytes||FileRevision(path)!=revision){await stream.DisposeAsync();return Results.Conflict();}
  var sha=Convert.ToHexString(await SHA256.HashDataAsync(stream,ctx.RequestAborted));stream.Position=0;
  if(FileRevision(path)!=revision){await stream.DisposeAsync();return Results.Conflict();}
  ctx.Response.Headers["X-Dair-Content-SHA256"]=sha;ctx.Response.Headers["X-Dair-Revision"]=revision;
  return Results.File(stream,entry.Mime,enableRangeProcessing:false);
 }catch(OperationCanceledException){if(stream!=null)await stream.DisposeAsync();throw;}
 catch(IOException){if(stream!=null)await stream.DisposeAsync();return Results.NotFound();}
 catch(UnauthorizedAccessException){if(stream!=null)await stream.DisposeAsync();return Results.NotFound();}
});
await app.StartAsync();Console.WriteLine(JsonSerializer.Serialize(new{url=$"http://{ip}:{config.Port}",token=pass,code=pin,count=entries.Count}));Console.Out.Flush();
await Console.In.ReadLineAsync();using var stop=new CancellationTokenSource(1500);try{await app.StopAsync(stop.Token);}catch(OperationCanceledException){}await app.DisposeAsync();
static bool Private(IPAddress ip){var b=ip.GetAddressBytes();return b.Length==4&&(b[0]==10||b[0]==172&&b[1] is >=16 and <=31||b[0]==192&&b[1]==168);}
static bool Equal(string? a,string b)=>a!=null&&a.Length==b.Length&&CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a),Encoding.UTF8.GetBytes(b));
static bool AllowedFile(string path){try{
 if(!Path.IsPathFullyQualified(path)||path.Length<4||path[1]!=':'||path[2]!='\\'||path.IndexOf(':',2)>=0||Path.GetFullPath(path)!=path||new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable)||!File.Exists(path))return false;
 for(FileSystemInfo? item=new FileInfo(path);item!=null;item=item is FileInfo f?f.Directory:((DirectoryInfo)item).Parent){if((item.Attributes&FileAttributes.ReparsePoint)!=0)return false;}return true;
 }catch{return false;}}
record Config(string Ip,int Port,FileSpec[] Files,string? TrustFile=null,SyncSpec? Sync=null);record FileSpec(string Path,string Title,string Artist,string Album);record Entry(FileSpec File,string Mime);
record SyncSpec(string ServerId,SyncTrack[] Tracks,string[] Favorites,SyncPlaylist[] Playlists,SyncHistory[] History);
record SyncTrack(string Id,string Title,string Artist,string Album,long DurationMs,string? Path);
record SyncPlaylist(string Id,string Name,string[] Tracks);
record SyncHistory(string Id,string TrackId,long PlayedAtMs,long PositionMs,long DurationMs);