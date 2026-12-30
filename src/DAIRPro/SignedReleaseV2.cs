using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace DAIRPro;

internal static class UpdateSecurityIo
{
 internal static byte[] Small(string path,int maximum){using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);if(file.Length<1||file.Length>maximum)throw new InvalidDataException("Invalid update metadata size.");var bytes=new byte[(int)file.Length];file.ReadExactly(bytes);return bytes;}
 internal static bool ValidRepository(string? value)=>value is not null&&Regex.IsMatch(value,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9._-]{0,99}\z",RegexOptions.CultureInvariant)&&!value.EndsWith(".git",StringComparison.OrdinalIgnoreCase);
}
// Signed archive metadata is independent of the legacy, unflavored installer envelope.
internal sealed class SignedReleaseV2
{
 internal string Edition {get;}
 internal Version Version {get;}
 internal string Filename {get;}
 internal long Length {get;}
 internal string Sha256 {get;}
 private SignedReleaseV2(string edition,Version version,string filename,long length,string sha256){Edition=edition;Version=version;Filename=filename;Length=length;Sha256=sha256;}
 internal const string Header="DAIRPro/WINDOWS-X64/2";
 internal const int MaximumEnvelope=8192;
 internal const long MaximumArchive=1024L*1024*1024;
 internal static string EditionName(string edition)=>edition switch{"public"=>"Public","unofficial"=>"Unofficial","private"=>"Private",_=>throw new InvalidDataException("Unknown update edition.")};
 internal static string ArchiveName(string edition,Version version)=>$"DAIRPro-{EditionName(edition)}-{version.ToString(3)}-win-x64.zip";
 internal static string ManifestName(string edition,Version version)=>$"DAIRPro-{EditionName(edition)}-{version.ToString(3)}-win-x64.release";
 internal static Version ParseVersion(string value)
 {
  if(!Version.TryParse(value,out var v)||v.Build<0||v.Revision!=-1||v.ToString(3)!=value)throw new InvalidDataException("Non-canonical release version.");
  return v;
 }
 internal static Version Three(Version v)=>new(v.Major,v.Minor,Math.Max(0,v.Build));
 internal static bool Digest(string value)=>value.Length==64&&value.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
 internal static long ParseLength(string value,long max,bool emptyAllowed=false)
 {
  if(!long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out long n)||n<(emptyAllowed?0:1)||n>max||n.ToString(CultureInfo.InvariantCulture)!=value)throw new InvalidDataException("Invalid signed length.");
  return n;
 }
 internal byte[] Payload()=>Encoding.ASCII.GetBytes(string.Join('\n',Header,Edition,Version.ToString(3),Filename,Length.ToString(CultureInfo.InvariantCulture),Sha256));
 internal static SignedReleaseV2 Verify(byte[] envelope,RSA trusted,string expectedEdition,Version current,Version listed)
 {
  if(envelope.Length<1||envelope.Length>MaximumEnvelope||trusted.KeySize<3072||envelope.Any(b=>b>127))throw new InvalidDataException("Invalid signed release envelope.");
  var lines=Encoding.ASCII.GetString(envelope).Split('\n');if(lines.Length!=2)throw new InvalidDataException("Invalid signed release envelope.");
  byte[] payload=Convert.FromBase64String(lines[0]),signature=Convert.FromBase64String(lines[1]);
  if(Convert.ToBase64String(payload)!=lines[0]||Convert.ToBase64String(signature)!=lines[1]||payload.Any(b=>b>127)||!trusted.VerifyData(payload,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pss))throw new CryptographicException("Invalid release signature.");
  var rows=Encoding.ASCII.GetString(payload).Split('\n');
  if(rows.Length!=6||rows[0]!=Header||rows[1]!=expectedEdition)throw new InvalidDataException("Release platform or edition mismatch.");
  var version=ParseVersion(rows[2]);
  if(version<=Three(current)||version!=Three(listed)||rows[3]!=ArchiveName(expectedEdition,version)||!Digest(rows[5]))throw new InvalidDataException("Release version, filename or digest mismatch.");
  var release=new SignedReleaseV2(expectedEdition,version,rows[3],ParseLength(rows[4],MaximumArchive),rows[5]);
  if(!release.Payload().SequenceEqual(payload))throw new InvalidDataException("Non-canonical signed manifest.");
  return release;
 }
}

// Explicitly not provisioned: no website-supplied key, test key, or private key
// can become trusted by production. The official repository and SPKI must be
// compiled together after the owner has authorized the first release.
internal static class ProductionUpdateTrust
{
 const string Repository="";
 const string PublicSpkiBase64="";
 internal static RSA? Open(string? repository,string edition)
 {
  if(edition!="public"||!UpdateSecurityIo.ValidRepository(Repository)||!string.Equals(Repository,repository,StringComparison.OrdinalIgnoreCase)||string.IsNullOrEmpty(PublicSpkiBase64))return null;
  try{var bytes=Convert.FromBase64String(PublicSpkiBase64);var key=RSA.Create();key.ImportSubjectPublicKeyInfo(bytes,out int read);if(read!=bytes.Length||key.KeySize<3072){key.Dispose();return null;}return key;}
  catch(Exception e)when(e is CryptographicException or FormatException){return null;}
 }
}

internal sealed record RuntimeFileV2(string Path,long Length,string Sha256);
internal sealed class RuntimeInventoryV2
{
 internal const string Name="DAIRPro.runtime.manifest";
 internal const string Header="DAIRPro/RUNTIME/WINDOWS-X64/1";
 internal const long MaximumUnpacked=2L*1024*1024*1024;
 internal const int MaximumFiles=4096,MaximumManifest=4*1024*1024;
 internal string Edition {get;}
 internal Version Version {get;}
 internal IReadOnlyList<RuntimeFileV2> Files {get;}
 RuntimeInventoryV2(string edition,Version version,IReadOnlyList<RuntimeFileV2> files){Edition=edition;Version=version;Files=files;}
 internal static string SafePath(string path)
 {
  if(path.Length==0||path.Length>240||path.Contains('\\')||path.Contains(':')||path.StartsWith('/')||path.Normalize(NormalizationForm.FormC)!=path)throw new InvalidDataException("Unsafe runtime path.");
  var parts=path.Split('/');
  foreach(var part in parts)
  {
   if(part.Length==0||part.Length>120||part=="."||part==".."||part[0]==' '||part.EndsWith(' ')||part.EndsWith('.')||part.Any(c=>char.IsControl(c)||c is '<' or '>' or '"' or '|' or '?' or '*')||Regex.IsMatch(part,@"\A(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9¹²³]|LPT[1-9¹²³])(\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))throw new InvalidDataException("Unsafe runtime path.");
  }
  string root=parts[0];
  if(root.Equals("Data",StringComparison.OrdinalIgnoreCase)||root.StartsWith("Data.",StringComparison.OrdinalIgnoreCase)||root.Equals("Updates",StringComparison.OrdinalIgnoreCase)||root.Equals(Name,StringComparison.OrdinalIgnoreCase)||root.Equals(".installed",StringComparison.OrdinalIgnoreCase)||root.Equals(".dair-flavor",StringComparison.OrdinalIgnoreCase)||root.Equals("UpdateChannel.json",StringComparison.OrdinalIgnoreCase)||root.StartsWith("unins",StringComparison.OrdinalIgnoreCase)||parts.Any(p=>p.Equals("library.json",StringComparison.OrdinalIgnoreCase)||p.StartsWith("WaveIndex",StringComparison.OrdinalIgnoreCase)||p.Equals(".git",StringComparison.OrdinalIgnoreCase)||p.EndsWith(".dairpro-backup.json",StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Profile or local-only path forbidden in update.");
  return path;
 }
 internal static RuntimeInventoryV2 Create(string edition,Version version,IEnumerable<RuntimeFileV2> items)
 {
  _=SignedReleaseV2.EditionName(edition);var files=items.OrderBy(x=>x.Path,StringComparer.Ordinal).ToArray();
  if(files.Length<3||files.Length>MaximumFiles)throw new InvalidDataException("Invalid runtime inventory count.");
  var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
  foreach(var f in files)
  {
   SafePath(f.Path);if(!names.Add(f.Path)||f.Length<0||f.Length>SignedReleaseV2.MaximumArchive||!SignedReleaseV2.Digest(f.Sha256))throw new InvalidDataException("Duplicate or invalid runtime file.");
   total=checked(total+f.Length);if(total>MaximumUnpacked)throw new InvalidDataException("Runtime inventory too large.");
  }
  foreach(var f in files)for(int slash=f.Path.IndexOf('/');slash>=0;slash=f.Path.IndexOf('/',slash+1))if(names.Contains(f.Path[..slash]))throw new InvalidDataException("File and folder collision.");
  if(!names.Contains("DAIRPro.exe")||!names.Contains("DAIRPro.dll")||!names.Contains("BUILD-FLAVOR.json"))throw new InvalidDataException("Incomplete runtime inventory.");
  return new(edition,SignedReleaseV2.Three(version),files);
 }
 internal byte[] Encode()=>new UTF8Encoding(false,true).GetBytes(string.Join('\n',new[]{Header,Edition,Version.ToString(3)}.Concat(Files.Select(f=>$"{f.Path}\t{f.Length.ToString(CultureInfo.InvariantCulture)}\t{f.Sha256}"))));
 internal static RuntimeInventoryV2 Parse(byte[] bytes,string edition,Version version)
 {
  if(bytes.Length<1||bytes.Length>MaximumManifest)throw new InvalidDataException("Runtime inventory size.");
  var lines=new UTF8Encoding(false,true).GetString(bytes).Split('\n');
  if(lines.Length<6||lines[0]!=Header||lines[1]!=edition||SignedReleaseV2.ParseVersion(lines[2])!=SignedReleaseV2.Three(version))throw new InvalidDataException("Runtime inventory identity mismatch.");
  var files=lines.Skip(3).Select(line=>{var p=line.Split('\t');if(p.Length!=3)throw new InvalidDataException("Runtime inventory line.");return new RuntimeFileV2(SafePath(p[0]),SignedReleaseV2.ParseLength(p[1],SignedReleaseV2.MaximumArchive,true),p[2]);});
  var result=Create(edition,version,files);if(!result.Encode().SequenceEqual(bytes))throw new InvalidDataException("Non-canonical runtime inventory.");return result;
 }
 internal static string Root(string directory)
 {
  var full=Path.GetFullPath(directory);if(full.Equals(Path.GetPathRoot(full),StringComparison.OrdinalIgnoreCase))throw new IOException("Volume root is not a runtime/staging directory.");for(DirectoryInfo? d=new(full);d!=null;d=d.Parent)
   if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Reparse directory refused.");
  return full.TrimEnd(Path.DirectorySeparatorChar);
 }
 internal static string Within(string root,string relative)
 {
  SafePath(relative);var full=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));
  if(!full.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Runtime path escaped root.");
  for(string? p=Path.GetDirectoryName(full);p!=null&&p.StartsWith(root,StringComparison.OrdinalIgnoreCase);p=Path.GetDirectoryName(p))
  {
   if(File.Exists(p)&&!Directory.Exists(p))throw new IOException("Runtime parent is a file.");
   if(Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Reparse parent refused.");
   if(p.Equals(root,StringComparison.OrdinalIgnoreCase))break;
  }
  if(File.Exists(full)&&(File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)throw new IOException("Reparse file refused.");
  if(Directory.Exists(full))throw new IOException("Runtime file is a directory.");return full;
 }
 internal static bool Matches(string file,RuntimeFileV2 expected)
 {
  if(!File.Exists(file)||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return false;
  using var read=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
  return read.Length==expected.Length&&CryptographicOperations.FixedTimeEquals(SHA256.HashData(read),Convert.FromHexString(expected.Sha256));
 }
 internal void VerifyTree(string directory)
 {
  string root=Root(directory);foreach(var file in Files)if(!Matches(Within(root,file.Path),file))throw new InvalidDataException("Runtime file digest mismatch: "+file.Path);
 }
 internal void VerifyBuildFlavor(string directory)
 {
  using var json=JsonDocument.Parse(UpdateSecurityIo.Small(Within(Root(directory),"BUILD-FLAVOR.json"),4096));
  if(!json.RootElement.TryGetProperty("Version",out var version)||version.GetString()!=Version.ToString(3)||!json.RootElement.TryGetProperty("Flavor",out var edition)||edition.GetString()!=SignedReleaseV2.EditionName(Edition))throw new InvalidDataException("Runtime build flavor mismatch.");
 }
}

internal sealed class VerifiedUpdatePackageV2
{
 internal SignedReleaseV2 Release {get;}
 internal RuntimeInventoryV2 Inventory {get;}
 internal string Directory {get;}
 private VerifiedUpdatePackageV2(SignedReleaseV2 release,RuntimeInventoryV2 inventory,string directory){Release=release;Inventory=inventory;Directory=directory;}
 static async Task CopyBoundedAsync(Stream input,Stream output,long exact,CancellationToken cancel)
 {
  var buffer=new byte[128*1024];long read=0;while(true){int n=await input.ReadAsync(buffer.AsMemory(),cancel).ConfigureAwait(false);if(n==0)break;if((read+=n)>exact)throw new InvalidDataException("Asset too large.");await output.WriteAsync(buffer.AsMemory(0,n),cancel).ConfigureAwait(false);}
  if(read!=exact)throw new InvalidDataException("Asset truncated.");
 }
 internal static async Task<VerifiedUpdatePackageV2> StageAsync(Stream stream,SignedReleaseV2 release,string working,CancellationToken cancel)
 {
  string root=RuntimeInventoryV2.Root(working);
  if(System.IO.Directory.Exists(root)||File.Exists(root))throw new IOException("A fresh staging directory is required.");
  System.IO.Directory.CreateDirectory(root);
  var zip=Path.Combine(root,release.Filename);var unpack=Path.Combine(root,"payload");
  cancel.ThrowIfCancellationRequested();
  using(var output=new FileStream(zip,FileMode.CreateNew,FileAccess.Write,FileShare.None)){await CopyBoundedAsync(stream,output,release.Length,cancel).ConfigureAwait(false);output.Flush(true);}
  using var guard=new FileStream(zip,FileMode.Open,FileAccess.Read,FileShare.Read);
  if(guard.Length!=release.Length||!CryptographicOperations.FixedTimeEquals(SHA256.HashData(guard),Convert.FromHexString(release.Sha256)))throw new CryptographicException("Signed archive SHA-256 mismatch.");
  guard.Position=0;using var archive=new ZipArchive(guard,ZipArchiveMode.Read,false);
  if(archive.Entries.Count<4||archive.Entries.Count>RuntimeInventoryV2.MaximumFiles+1)throw new InvalidDataException("Archive entry count.");
  var entries=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
  foreach(var e in archive.Entries)
  {
   if(e.FullName!=RuntimeInventoryV2.Name)RuntimeInventoryV2.SafePath(e.FullName);
   int unixType=(e.ExternalAttributes>>16)&0xf000;
   if(e.FullName.EndsWith('/')||(e.ExternalAttributes&(int)(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0||unixType is not (0 or 0x8000)||!entries.TryAdd(e.FullName,e))throw new InvalidDataException("Archive duplicate, directory or link.");
  }
  if(!entries.TryGetValue(RuntimeInventoryV2.Name,out var table)||table.FullName!=RuntimeInventoryV2.Name||table.Length<1||table.Length>RuntimeInventoryV2.MaximumManifest)throw new InvalidDataException("Missing runtime inventory.");
  byte[] inventoryBytes;using(var input=table.Open()){using var bytes=new MemoryStream();await CopyBoundedAsync(input,bytes,table.Length,cancel).ConfigureAwait(false);inventoryBytes=bytes.ToArray();}
  var inventory=RuntimeInventoryV2.Parse(inventoryBytes,release.Edition,release.Version);
  if(entries.Count!=inventory.Files.Count+1)throw new InvalidDataException("Unlisted archive entry.");
  System.IO.Directory.CreateDirectory(unpack);
  foreach(var f in inventory.Files)
  {
   cancel.ThrowIfCancellationRequested();
   if(!entries.TryGetValue(f.Path,out var e)||e.FullName!=f.Path||e.Length!=f.Length)throw new InvalidDataException("Archive entry does not match signed inventory.");
   var dest=RuntimeInventoryV2.Within(RuntimeInventoryV2.Root(unpack),f.Path);System.IO.Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
   using(var input=e.Open())using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){await CopyBoundedAsync(input,output,f.Length,cancel).ConfigureAwait(false);output.Flush(true);}
   if(!RuntimeInventoryV2.Matches(dest,f))throw new CryptographicException("Archive entry digest mismatch.");
  }
  inventory.VerifyTree(unpack);inventory.VerifyBuildFlavor(unpack);return new(release,inventory,unpack);
 }
}