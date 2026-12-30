#if DAIRPRO_UPDATE_DIAGNOSTICS
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace DAIRPro;
internal sealed class UpdateLifecycleFixtureV2 : ISignedUpdateLifecycleV2
{
 internal readonly List<string> Calls=[];
 internal bool StopAllowed=true,FailedStopAllowed=true,NewHealthy=true;
 internal readonly Version NewVersion=new(9,0,1);
 public Task<bool> StopCanonicalGracefullyAsync(CancellationToken cancel){Calls.Add("stop");return Task.FromResult(StopAllowed);}
 public Task<bool> StartAndCheckCanonicalAsync(Version expected,CancellationToken cancel){Calls.Add("start "+expected);return Task.FromResult(expected!=NewVersion||NewHealthy);}
 public Task<bool> StopFailedCanonicalGracefullyAsync(CancellationToken cancel){Calls.Add("stop-failed");return Task.FromResult(FailedStopAllowed);}
}
internal sealed class UpdateHttpFixtureV2:HttpMessageHandler
{
 readonly Queue<Func<HttpRequestMessage,HttpResponseMessage>> responses=new();
 internal readonly List<Uri> Uris=[];
 internal bool NoCredentials=true;
 internal void Add(HttpStatusCode code,byte[]? body=null,Uri? redirect=null)
 {
  responses.Enqueue(_=>{var response=new HttpResponseMessage(code){Content=new ByteArrayContent(body??[])};if(redirect!=null)response.Headers.Location=redirect;return response;});
 }
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
 {
  cancel.ThrowIfCancellationRequested();Uris.Add(request.RequestUri!);
  NoCredentials&=request.Method==HttpMethod.Get&&request.Headers.Authorization==null&&!request.Headers.Contains("Cookie")&&request.Headers.UserAgent.Count>0;
  if(responses.Count==0)throw new HttpRequestException("Fixture offline.");return Task.FromResult(responses.Dequeue()(request));
 }
}
internal static class SignedUpdateV2Tests
{
 static byte[] Bytes(string value)=>Encoding.UTF8.GetBytes(value);
 static string Sha(byte[] value)=>Convert.ToHexString(SHA256.HashData(value));
 static string ShaFile(string path){using var read=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(read));}
 static RuntimeInventoryV2 Inventory(string edition,Version version,Dictionary<string,byte[]> files)=>RuntimeInventoryV2.Create(edition,version,files.Select(x=>new RuntimeFileV2(x.Key,x.Value.LongLength,Sha(x.Value))));
 static byte[] Envelope(RSA signer,string edition,Version version,string filename,long length,string digest,string header=SignedReleaseV2.Header)
 {
  var payload=Encoding.ASCII.GetBytes(string.Join('\n',header,edition,version.ToString(3),filename,length.ToString(System.Globalization.CultureInfo.InvariantCulture),digest));
  return Encoding.ASCII.GetBytes(Convert.ToBase64String(payload)+"\n"+Convert.ToBase64String(signer.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pss)));
 }
 static byte[] Zip(RuntimeInventoryV2 inventory,Dictionary<string,byte[]> files,Action<ZipArchive>? extra=null)
 {
  using var bytes=new MemoryStream();using(var archive=new ZipArchive(bytes,ZipArchiveMode.Create,true))
  {
   Add(archive,RuntimeInventoryV2.Name,inventory.Encode());foreach(var f in files)Add(archive,f.Key,f.Value);extra?.Invoke(archive);
  }
  return bytes.ToArray();
 }
 static void Add(ZipArchive zip,string name,byte[] data,int attrs=0){var e=zip.CreateEntry(name,CompressionLevel.NoCompression);e.ExternalAttributes=attrs;using var stream=e.Open();stream.Write(data);}
 internal static async Task Run(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  void Reject(Action action,string name){try{action();}catch(Exception e)when(e is InvalidDataException or IOException or CryptographicException or FormatException or ArgumentException or InvalidOperationException){checks.Add(name);return;}throw new Exception("Invalid update accepted: "+name);}
  async Task RejectAsync(Func<Task> action,string name){try{await action();}catch(Exception e)when(e is InvalidDataException or IOException or CryptographicException or FormatException or ArgumentException or InvalidOperationException or HttpRequestException){checks.Add(name);return;}throw new Exception("Invalid update accepted: "+name);}
  using var signer=RSA.Create(3072);using var trusted=RSA.Create();trusted.ImportSubjectPublicKeyInfo(signer.ExportSubjectPublicKeyInfo(),out _);
  using var other=RSA.Create(3072);var old=new Version(9,0,0);var next=new Version(9,0,1);const string flavor="public";const string repo="qa-owner/demo-repo";const string tag="v9.0.1";
  var oldContent=new Dictionary<string,byte[]>{{"DAIRPro.exe",Bytes("INERT old test stub; not executable")},{"DAIRPro.dll",Bytes("INERT old library")},{"BUILD-FLAVOR.json",Bytes("{\"Version\":\"9.0.0\",\"Flavor\":\"Public\"}")},{"Assets/a.txt",Bytes("old asset")},{"obsolete.dll",Bytes("old obsolete library")}};
  var newContent=new Dictionary<string,byte[]>{{"DAIRPro.exe",Bytes("INERT new test stub; not executable")},{"DAIRPro.dll",Bytes("INERT new library")},{"BUILD-FLAVOR.json",Bytes("{\"Version\":\"9.0.1\",\"Flavor\":\"Public\"}")},{"Assets/a.txt",Bytes("new asset")},{"new.dll",Bytes("new inert library")}};
  var baseline=Inventory(flavor,old,oldContent);var target=Inventory(flavor,next,newContent);var zip=Zip(target,newContent);var name=SignedReleaseV2.ArchiveName(flavor,next);var envelope=Envelope(signer,flavor,next,name,zip.LongLength,Sha(zip));
  SignedReleaseV2 Verify(byte[] e,Version? current=null,Version? listed=null,string edition="public",RSA? key=null)=>SignedReleaseV2.Verify(e,key??trusted,edition,current??old,listed??next);
  var offer=Verify(envelope);Check(offer.Edition==flavor&&offer.Version==next&&offer.Filename==name&&offer.Sha256==Sha(zip),"RSA-PSS binds edition/platform/version/filename/length/SHA256");
  Check(ProductionUpdateTrust.Open(repo,flavor)==null&&!ReleaseUpdates.SupportsAutomaticInstallation&&!LocalUpdates.LegacyChannelAllowed,"Production trust absent, old and automatic installation locked");
  Reject(()=>Verify(Envelope(other,flavor,next,name,zip.Length,Sha(zip))),"Wrong signing key refused");
  var tampered=envelope.ToArray();tampered[^3]=(byte)(tampered[^3]=='A'?'B':'A');Reject(()=>Verify(tampered),"Tampered signature refused");
  Reject(()=>Verify(Envelope(signer,"private",next,SignedReleaseV2.ArchiveName("private",next),zip.Length,Sha(zip))),"Other edition refused");
  Reject(()=>Verify(Envelope(signer,flavor,next,name,zip.Length,Sha(zip),"DAIRPro/LINUX-X64/2")),"Other platform refused");
  Reject(()=>Verify(envelope,next),"Equal version refused");Reject(()=>Verify(envelope,new Version(10,0,0)),"Downgrade refused");
  Reject(()=>Verify(envelope,old,new Version(9,0,2)),"Tag/version mismatch refused");
  Reject(()=>Verify(Envelope(signer,flavor,next,"../evil.zip",zip.Length,Sha(zip))),"Signed traversal filename refused");
  Reject(()=>Verify(Envelope(signer,flavor,next,name,0,Sha(zip))),"Empty asset refused");
  Reject(()=>Verify(Envelope(signer,flavor,next,name,SignedReleaseV2.MaximumArchive+1,Sha(zip))),"Oversized asset refused");
  Reject(()=>Verify(Envelope(signer,flavor,next,name,zip.Length,new string('X',64))),"Invalid digest refused");
  Reject(()=>Verify(Bytes(Convert.ToBase64String(Bytes("DAIRPro/WINDOWS-X64/1"))+"\n"+Convert.ToBase64String(new byte[384]))),"Legacy envelope refused");
  foreach(string path in new[]{"../outside","a/../../outside","/root","C:/root","\\\\server\\share","a\\b","a:stream","a/CON.txt","PRN","COM1.dll","LPT².txt","foo.","foo ","Data/library.json","Data.Private/secret","UpdateChannel.json",".installed","unins000.exe","foo/WaveIndex/data","library.json"})
   Reject(()=>RuntimeInventoryV2.SafePath(path),"Unsafe inventory path refused: "+path);
  Reject(()=>RuntimeInventoryV2.Create(flavor,next,target.Files.Append(new RuntimeFileV2("dairpro.EXE",0,Sha([])))),"Case-folded file duplicate refused");
  Reject(()=>RuntimeInventoryV2.Create(flavor,next,target.Files.Append(new RuntimeFileV2("Assets/a.txt/nested",0,Sha([])))),"File/directory collision refused");
  int serial=0;string Fresh(string prefix)=>Path.Combine(directory,prefix+"-"+(++serial));
  async Task<VerifiedUpdatePackageV2> Stage(byte[] data,SignedReleaseV2? signed=null)=>await VerifiedUpdatePackageV2.StageAsync(new MemoryStream(data),signed??Verify(Envelope(signer,flavor,next,name,data.Length,Sha(data))),Fresh("stage"),CancellationToken.None);
  var package=await Stage(zip,offer);package.Inventory.VerifyTree(package.Directory);Check(package.Inventory.Files.Count==target.Files.Count,"Signed exact ZIP staged and all file SHAs verified");
  var zipTampered=zip.ToArray();zipTampered[zipTampered.Length/2]^=1;await RejectAsync(async()=>{await Stage(zipTampered,offer);},"Archive tamper fails before extraction");
  await RejectAsync(async()=>{await Stage(zip[..^1],offer);},"Short asset refused");
  await RejectAsync(async()=>{await Stage(zip.Concat(new byte[]{1}).ToArray(),offer);},"Oversize stream refused");
  async Task Extra(string path,int attr,string label)=>await RejectAsync(async()=>{await Stage(Zip(target,newContent,z=>Add(z,path,Bytes("inert"),attr)));},label);
  await Extra("../outside.txt",0,"Signed ZIP traversal refused");await Extra("Data/library.json",0,"Signed ZIP profile entry refused");
  await Extra("dairpro.EXE",0,"Signed ZIP case duplicate refused");await Extra("unexpected.txt",0,"Unlisted archive entry refused");
  await Extra("link",unchecked((int)0xa0000000),"ZIP symlink refused");await Extra("reparse", (int)FileAttributes.ReparsePoint,"ZIP reparse refused");
  await Extra("folder/",(int)FileAttributes.Directory,"ZIP directory entry refused");
  var changed=new Dictionary<string,byte[]>(newContent){["DAIRPro.dll"]=Bytes("tampered inert!")};await RejectAsync(async()=>{await Stage(Zip(target,changed));},"Signed inventory/file digest mismatch refused");
  var wrongBuild=new Dictionary<string,byte[]>(newContent){["BUILD-FLAVOR.json"]=Bytes("{\"Version\":\"9.0.1\",\"Flavor\":\"Private\"}")};await RejectAsync(async()=>{await Stage(Zip(Inventory(flavor,next,wrongBuild),wrongBuild));},"Signed archive inner flavor mismatch refused");
  Check(!File.Exists(Path.Combine(directory,"outside.txt")),"Traversal created nothing outside staging");
  string MakeRuntime()
  {
   string root=Fresh("runtime");Directory.CreateDirectory(root);
   foreach(var f in oldContent){string p=RuntimeInventoryV2.Within(root,f.Key);Directory.CreateDirectory(Path.GetDirectoryName(p)!);File.WriteAllBytes(p,f.Value);}
   foreach(string p in new[]{"Data/library.json","Data/WaveIndex/track.bin","Data.Unofficial/settings.json","UpdateChannel.json",".installed","notes.txt"})
   {string f=Path.Combine(root,p.Replace('/',Path.DirectorySeparatorChar));Directory.CreateDirectory(Path.GetDirectoryName(f)!);File.WriteAllText(f,"Preserve fixture "+p);}
   return root;
  }
  string[] Protected=["Data/library.json","Data/WaveIndex/track.bin","Data.Unofficial/settings.json","UpdateChannel.json",".installed","notes.txt"];
  string Snapshot(string root)=>string.Join('|',Protected.Select(p=>ShaFile(Path.Combine(root,p.Replace('/',Path.DirectorySeparatorChar)))));
  void AssertOld(string root,string snapshot,string label){baseline.VerifyTree(root);Check(!File.Exists(Path.Combine(root,"new.dll"))&&Snapshot(root)==snapshot,label);}
  UpdateTransactionV2 Tx(string root,string work)=>new(root,work,baseline,package);
  var runtime=MakeRuntime();var snap=Snapshot(runtime);var work=Fresh("recovery");var life=new UpdateLifecycleFixtureV2();
  Check(await Tx(runtime,work).ApplyAsync(life,CancellationToken.None)==UpdateTransactionResultV2.Applied,"Verified transaction commits after restart health");target.VerifyTree(runtime);
  Check(!File.Exists(Path.Combine(runtime,"obsolete.dll"))&&Snapshot(runtime)==snap,"Only signed runtime files updated; all profile/unknown bytes preserved");
  baseline.VerifyTree(Path.Combine(work,"backup"));Check(life.Calls.SequenceEqual(new[]{"stop","start 9.0.1"}),"Graceful stop precedes update and healthy restart");
  runtime=MakeRuntime();snap=Snapshot(runtime);work=Fresh("recovery");life=new(){StopAllowed=false};
  Check(await Tx(runtime,work).ApplyAsync(life,CancellationToken.None)==UpdateTransactionResultV2.Blocked&&!Directory.Exists(work),"Refused graceful stop causes no mutation or backup");AssertOld(runtime,snap,"Blocked runtime/profile remains exact");
  runtime=MakeRuntime();snap=Snapshot(runtime);work=Fresh("recovery");life=new(){NewHealthy=false};
  Check(await Tx(runtime,work).ApplyAsync(life,CancellationToken.None)==UpdateTransactionResultV2.RolledBack,"Failed health causes verified rollback");AssertOld(runtime,snap,"Health rollback restores old runtime and preserves all profiles");
  Check(life.Calls.SequenceEqual(new[]{"stop","start 9.0.1","stop-failed","start 9.0.0"}),"Failed new process stopped gracefully before old restart");
  runtime=MakeRuntime();snap=Snapshot(runtime);work=Fresh("recovery");life=new();
  Check(await Tx(runtime,work).ApplyAsync(life,CancellationToken.None,_=>throw new IOException("Synthetic mid-apply fault"))==UpdateTransactionResultV2.RolledBack,"Mid-copy fault rolls back");AssertOld(runtime,snap,"Mid-copy rollback exact");
  runtime=MakeRuntime();snap=Snapshot(runtime);work=Fresh("recovery");life=new(){NewHealthy=false,FailedStopAllowed=false};
  var pending=Tx(runtime,work);Check(await pending.ApplyAsync(life,CancellationToken.None)==UpdateTransactionResultV2.RecoveryRequired,"Unstoppable new process causes no blind rollback");target.VerifyTree(runtime);Check(Snapshot(runtime)==snap,"Blocked rollback preserves profile bytes");
  Check(await pending.RecoverAsync(new UpdateLifecycleFixtureV2(),CancellationToken.None)==UpdateTransactionResultV2.RolledBack,"Recovery resumes only after graceful stop");AssertOld(runtime,snap,"Pending journal recovery exact");
  runtime=MakeRuntime();snap=Snapshot(runtime);work=Fresh("recovery");var crash=Tx(runtime,work);crash.Prepare();
  File.WriteAllBytes(Path.Combine(runtime,"DAIRPro.dll"),newContent["DAIRPro.dll"]);File.WriteAllBytes(Path.Combine(runtime,"new.dll"),newContent["new.dll"]);
  Check(await crash.RecoverAsync(new UpdateLifecycleFixtureV2(),CancellationToken.None)==UpdateTransactionResultV2.RolledBack,"Prepared journal recovers simulated crash midway");AssertOld(runtime,snap,"Crash recovery exact");
  runtime=MakeRuntime();snap=Snapshot(runtime);File.WriteAllText(Path.Combine(runtime,"new.dll"),"User extra file");string unknown=ShaFile(Path.Combine(runtime,"new.dll"));
  Reject(()=>Tx(runtime,Fresh("recovery")).Preflight(),"Unknown conflicting local file refused");Check(ShaFile(Path.Combine(runtime,"new.dll"))==unknown&&Snapshot(runtime)==snap,"Unknown conflict untouched");
  runtime=MakeRuntime();snap=Snapshot(runtime);work=Fresh("recovery");var changedCrash=Tx(runtime,work);changedCrash.Prepare();File.WriteAllText(Path.Combine(runtime,"new.dll"),"Unrecognized local edit");
  unknown=ShaFile(Path.Combine(runtime,"new.dll"));Check(await changedCrash.RecoverAsync(new UpdateLifecycleFixtureV2(),CancellationToken.None)==UpdateTransactionResultV2.RecoveryRequired&&ShaFile(Path.Combine(runtime,"new.dll"))==unknown&&Snapshot(runtime)==snap,"Recovery refuses deleting unrecognized local edit");
  Reject(()=>new UpdateTransactionV2(runtime,Path.Combine(runtime,"Data","work"),baseline,package),"Overlapping profile/backup directory refused");
  Reject(()=>new UpdateTransactionV2(runtime,Fresh("rollback"),target,package),"Transaction downgrade/equal version refused");
  // GitHub request path/redirect examples are deterministic mocked HTTP only.
  string manifestName=SignedReleaseV2.ManifestName(flavor,next),setup=$"DAIRPro-Public-{next}-Setup.exe";
  byte[] Metadata(bool signed=true)=>JsonSerializer.SerializeToUtf8Bytes(new{tag_name=tag,draft=false,prerelease=false,body="QA notes <script> inert",assets=(signed?new[]{setup,name,manifestName}:new[]{setup}).Select(x=>new{name=x,state="uploaded"})});
  var http=new UpdateHttpFixtureV2();http.Add(HttpStatusCode.OK,Metadata());http.Add(HttpStatusCode.Found,redirect:new Uri("https://release-assets.githubusercontent.com/qa-manifest"));http.Add(HttpStatusCode.OK,envelope);
  using(var client=new HttpClient(http))
  {
   var result=await ReleaseUpdates.CheckAsync(client,repo,flavor,old,CancellationToken.None,trusted);
   Check(result.State==ReleaseCheckState.Available&&result.SignedOffer?.Sha256==offer.Sha256&&http.Uris.Count==3&&http.NoCredentials,"Actual manual release-check backend verifies signed manifest through safe redirect");
   Check(http.Uris[1].AbsoluteUri==$"https://github.com/{repo}/releases/download/{tag}/{manifestName}","Canonical GitHub manifest URL, no arbitrary release URL");
  }
  http=new();http.Add(HttpStatusCode.OK,Metadata());http.Add(HttpStatusCode.OK,tampered);
  using(var client=new HttpClient(http))Check((await ReleaseUpdates.CheckAsync(client,repo,flavor,old,CancellationToken.None,trusted)).State==ReleaseCheckState.Unverified,"Tampered signed offer not presented as available");
  http=new();http.Add(HttpStatusCode.OK,Metadata(false));
  using(var client=new HttpClient(http))Check((await ReleaseUpdates.CheckAsync(client,repo,flavor,old,CancellationToken.None,trusted)).State==ReleaseCheckState.Unverified&&http.Uris.Count==1,"Missing signed assets do not fetch or offer install");
  http=new();http.Add(HttpStatusCode.Found,redirect:new Uri("https://attacker.invalid/manifest"));
  using(var client=new HttpClient(http))await RejectAsync(async()=>{await SignedGitHubUpdateV2.VerifyOfferAsync(client,repo,tag,flavor,old,next,trusted,CancellationToken.None);},"Untrusted redirect refused");
  Check(http.Uris.Count==1,"Untrusted redirect never requested");
  http=new();http.Add(HttpStatusCode.Found,redirect:new Uri("http://release-assets.githubusercontent.com/manifest"));
  using(var client=new HttpClient(http))await RejectAsync(async()=>{await SignedGitHubUpdateV2.VerifyOfferAsync(client,repo,tag,flavor,old,next,trusted,CancellationToken.None);},"HTTPS downgrade redirect refused");
  http=new();http.Add(HttpStatusCode.OK,zip);
  using(var client=new HttpClient(http)){var fetched=await SignedGitHubUpdateV2.DownloadStageAsync(client,repo,tag,offer,Fresh("download"),CancellationToken.None);fetched.Inventory.VerifyTree(fetched.Directory);Check(http.NoCredentials&&http.Uris.Count==1&&fetched.Release.Sha256==offer.Sha256,"Mock GitHub ZIP downloaded, signed length/SHA and extraction verified; never executed");}
  File.WriteAllLines(Path.Combine(directory,"signed-update-v2-tests.txt"),checks);
 }
 internal static async Task VerifyRealArchive(string directory,string archivePath)
 {
  using var signer=RSA.Create(3072);using var trust=RSA.Create();trust.ImportSubjectPublicKeyInfo(signer.ExportSubjectPublicKeyInfo(),out _);
  var current=new Version(0,7,250);var next=new Version(0,7,251);string edition="public";string expected=SignedReleaseV2.ArchiveName(edition,next);
  using var input=new FileStream(archivePath,FileMode.Open,FileAccess.Read,FileShare.Read);string sha=Convert.ToHexString(SHA256.HashData(input));input.Position=0;
  var signed=SignedReleaseV2.Verify(Envelope(signer,edition,next,expected,input.Length,sha),trust,edition,current,next);
  var package=await VerifiedUpdatePackageV2.StageAsync(input,signed,Path.Combine(directory,"verified-full-runtime"),CancellationToken.None);
  string product=FileVersionInfo.GetVersionInfo(Path.Combine(package.Directory,"DAIRPro.exe")).ProductVersion??"";
  if(product!="0.7.251"||package.Inventory.Files.Count!=1003||Directory.Exists(Path.Combine(package.Directory,"Data")))throw new Exception("Real release runtime identity mismatch");
  File.WriteAllText(Path.Combine(directory,"signed-real-package.json"),JsonSerializer.Serialize(new{passed=true,version=product,files=package.Inventory.Files.Count,archiveBytes=signed.Length,archiveSha256=sha,privateKeyPersisted=false,execution=false,profileData=false},new JsonSerializerOptions{WriteIndented=true}));
 }
}
#endif
