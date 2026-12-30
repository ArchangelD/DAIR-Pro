using System.IO;
using System.Security.Cryptography;
using System.Text;
namespace DAIRPro;
internal static class LocalUpdateTests{
 internal static void Verify(string root){
  string dir=Path.Combine(root,"test-update-channel"),stage=Path.Combine(root,"test-stage");Directory.CreateDirectory(dir);
  using var signer=RSA.Create(3072);var old=new Version(1,0,0);var next=new Version(1,0,1);string name="\u0044\u0041\u004c\u0049-1.0.1-Setup.exe";var bytes=Encoding.ASCII.GetBytes("Synthetic inert fixture; never executable");File.WriteAllBytes(Path.Combine(dir,name),bytes);
  void Manifest(string file,string hash,bool bad=false){var p=Encoding.ASCII.GetBytes($"\u0044\u0041\u004c\u0049/WINDOWS-X64/1\n{next}\n{file}\n{hash}\n{bytes.Length}");var sig=signer.SignData(p,HashAlgorithmName.SHA256,RSASignaturePadding.Pss);if(bad)sig[0]^=1;File.WriteAllText(Path.Combine(dir,"\u0044\u0041\u004c\u0049.release"),Convert.ToBase64String(p)+"\n"+Convert.ToBase64String(sig));}
  void MustReject(Action f){try{f();}catch(Exception e)when(e is IOException or InvalidDataException or CryptographicException){return;}throw new Exception("Invalid update accepted");}
  string hash=Convert.ToHexString(SHA256.HashData(bytes));Manifest(name,hash);var s=LocalUpdates.Read(dir,signer);if(!LocalUpdates.Newer(s,old)||LocalUpdates.Newer(s,next)||LocalUpdates.Newer(s,new Version(2,0,0)))throw new Exception("Version comparison");
  using(var hold=LocalUpdates.Stage(dir,stage,s,old)){MustReject(()=>File.WriteAllText(hold.Name,"changed"));MustReject(()=>File.Delete(hold.Name));}
  MustReject(()=>LocalUpdates.Stage(dir,stage,s,next));Manifest("../different.exe",hash);MustReject(()=>LocalUpdates.Read(dir,signer));Manifest(name,hash,true);MustReject(()=>LocalUpdates.Read(dir,signer));Manifest(name,new string('0',64));MustReject(()=>LocalUpdates.Stage(dir,stage+"2",LocalUpdates.Read(dir,signer),old));MustReject(()=>LocalUpdates.Read(dir+"-absent",signer));
  string legacy=Path.Combine(dir,"legacy");Directory.CreateDirectory(legacy);
  string previousName="\u0041\u0055\u0052\u0041-LD-1.0.1-Setup.exe";File.WriteAllBytes(Path.Combine(legacy,previousName),bytes);
  var payload=Encoding.ASCII.GetBytes($"\u0041\u0055\u0052\u0041-LD/WINDOWS-X64/1\n{next}\n{previousName}\n{hash}\n{bytes.Length}");
  var signature=signer.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
  File.WriteAllText(Path.Combine(legacy,"\u0041\u0055\u0052\u0041-LD.release"),Convert.ToBase64String(payload)+"\n"+Convert.ToBase64String(signature));
  if(LocalUpdates.Read(legacy,signer).Name!=previousName)throw new Exception("Legacy signed channel compatibility");
  string canonical=Path.Combine(dir,"canonical");Directory.CreateDirectory(canonical);
  string canonicalName="DAIRPro-1.0.1-Setup.exe";File.WriteAllBytes(Path.Combine(canonical,canonicalName),bytes);
  var canonicalPayload=Encoding.ASCII.GetBytes($"DAIRPro/WINDOWS-X64/1\n{next}\n{canonicalName}\n{hash}\n{bytes.Length}");
  var canonicalSignature=signer.SignData(canonicalPayload,HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
  File.WriteAllText(Path.Combine(canonical,"DAIRPro.release"),Convert.ToBase64String(canonicalPayload)+"\n"+Convert.ToBase64String(canonicalSignature));
  if(LocalUpdates.Read(canonical,signer).Name!=canonicalName)throw new Exception("Canonical signed channel compatibility");

 }
}