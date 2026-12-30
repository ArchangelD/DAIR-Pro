using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
namespace DAIRPro;

// Implemented and exercised offline; the production lifecycle helper is not
// provisioned. No downloaded executable or installer is launched by this code.
internal interface ISignedUpdateLifecycleV2
{
 Task<bool> StopCanonicalGracefullyAsync(CancellationToken cancel);
 Task<bool> StartAndCheckCanonicalAsync(Version expected,CancellationToken cancel);
 Task<bool> StopFailedCanonicalGracefullyAsync(CancellationToken cancel);
}
internal enum UpdateTransactionResultV2 { Applied, Blocked, RolledBack, RecoveryRequired }
internal sealed record UpdateJournalV2(string Edition,string OldVersion,string NewVersion,string OldInventorySha,string NewInventorySha,string State);
internal sealed class UpdateTransactionV2
{
 readonly string runtime,working,backup,journal;
 readonly RuntimeInventoryV2 oldInventory,newInventory;
 readonly VerifiedUpdatePackageV2 package;
 readonly Dictionary<string,RuntimeFileV2> oldFiles,newFiles;
 internal UpdateTransactionV2(string runtimeDirectory,string workDirectory,RuntimeInventoryV2 authenticatedBaseline,VerifiedUpdatePackageV2 verified)
 {
  runtime=RuntimeInventoryV2.Root(runtimeDirectory);working=RuntimeInventoryV2.Root(workDirectory);package=verified;oldInventory=authenticatedBaseline;newInventory=verified.Inventory;
  if(Overlaps(runtime,working)||Overlaps(runtime,RuntimeInventoryV2.Root(package.Directory))||Overlaps(working,RuntimeInventoryV2.Root(package.Directory))||!Directory.Exists(runtime))throw new IOException("Runtime, backup and staging must be separate directories.");
  if(oldInventory.Edition!=newInventory.Edition||newInventory.Version<=oldInventory.Version||package.Release.Version!=newInventory.Version||package.Release.Edition!=oldInventory.Edition)throw new InvalidDataException("Update edition or version mismatch.");
  backup=Path.Combine(working,"backup");journal=Path.Combine(working,"transaction.json");
  oldFiles=oldInventory.Files.ToDictionary(f=>f.Path,StringComparer.OrdinalIgnoreCase);newFiles=newInventory.Files.ToDictionary(f=>f.Path,StringComparer.OrdinalIgnoreCase);
 }
 static bool Overlaps(string a,string b)=>a.Equals(b,StringComparison.OrdinalIgnoreCase)||a.StartsWith(b+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||b.StartsWith(a+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
 static string InventorySha(RuntimeInventoryV2 value)=>Convert.ToHexString(SHA256.HashData(value.Encode()));
 UpdateJournalV2 Journal(string state)=>new(oldInventory.Edition,oldInventory.Version.ToString(3),newInventory.Version.ToString(3),InventorySha(oldInventory),InventorySha(newInventory),state);
 void WriteJournal(string state)
 {
  string temp=Path.Combine(working,"journal-"+Guid.NewGuid().ToString("N")+".tmp");
  try{using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(f,Journal(state));f.Flush(true);}File.Move(temp,journal,true);}
  finally{if(File.Exists(temp))File.Delete(temp);}
 }
 static void CopyAtomic(string from,string destination,RuntimeFileV2 expected)
 {
  Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
  string temp=Path.Combine(Path.GetDirectoryName(destination)!,".dair-update-"+Guid.NewGuid().ToString("N")+".tmp"),prior=temp+".previous";
  try{
   using(var input=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.Read))
   using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
   {if(input.Length!=expected.Length)throw new InvalidDataException("Update copy length.");input.CopyTo(output);output.Flush(true);}
   if(!RuntimeInventoryV2.Matches(temp,expected))throw new CryptographicException("Update copy digest.");
   if(File.Exists(destination))File.Replace(temp,destination,prior);else File.Move(temp,destination);
   if(!RuntimeInventoryV2.Matches(destination,expected))throw new CryptographicException("Installed digest mismatch.");
  }
  finally{if(File.Exists(temp))File.Delete(temp);if(File.Exists(prior))File.Delete(prior);}
 }
 internal void Preflight()
 {
  oldInventory.VerifyTree(runtime);oldInventory.VerifyBuildFlavor(runtime);
  newInventory.VerifyTree(package.Directory);newInventory.VerifyBuildFlavor(package.Directory);
  foreach(var next in newInventory.Files)
  {
   var destination=RuntimeInventoryV2.Within(runtime,next.Path);
   if(!oldFiles.ContainsKey(next.Path)&&File.Exists(destination))throw new IOException("Refuse to overwrite non-inventory local file.");
  }
 }
 internal void Prepare()
 {
  Preflight();if(Directory.Exists(working)||File.Exists(working))throw new IOException("A fresh recovery directory is required.");
  Directory.CreateDirectory(backup);string safe=RuntimeInventoryV2.Root(backup);
  foreach(var f in oldInventory.Files)CopyAtomic(RuntimeInventoryV2.Within(runtime,f.Path),RuntimeInventoryV2.Within(safe,f.Path),f);
  oldInventory.VerifyTree(safe);WriteJournal("prepared");
 }
 void InstallFiles(Action<string>? afterFile)
 {
  WriteJournal("applying");
  foreach(var next in newInventory.Files)
  {
   var destination=RuntimeInventoryV2.Within(runtime,next.Path);
   if(oldFiles.TryGetValue(next.Path,out var previous)){if(!RuntimeInventoryV2.Matches(destination,previous))throw new IOException("Runtime changed after backup.");}
   else if(File.Exists(destination))throw new IOException("Unexpected new runtime file.");
   CopyAtomic(RuntimeInventoryV2.Within(RuntimeInventoryV2.Root(package.Directory),next.Path),destination,next);afterFile?.Invoke(next.Path);
  }
  foreach(var previous in oldInventory.Files)
   if(!newFiles.ContainsKey(previous.Path)){var file=RuntimeInventoryV2.Within(runtime,previous.Path);if(!RuntimeInventoryV2.Matches(file,previous))throw new IOException("Obsolete runtime file changed.");File.Delete(file);afterFile?.Invoke(previous.Path);}
  newInventory.VerifyTree(runtime);newInventory.VerifyBuildFlavor(runtime);WriteJournal("await-health");
 }
 void RollbackFiles()
 {
  oldInventory.VerifyTree(backup);WriteJournal("rollback");
  // Never remove or overwrite unknown edits/extra files, even during recovery.
  // Validate all affected destinations first, then restore from verified backup.
  foreach(var previous in oldInventory.Files)
  {
   var dest=RuntimeInventoryV2.Within(runtime,previous.Path);
   if(File.Exists(dest)&&!RuntimeInventoryV2.Matches(dest,previous)&&(!newFiles.TryGetValue(previous.Path,out var replacement)||!RuntimeInventoryV2.Matches(dest,replacement)))throw new IOException("Unrecognized runtime data; manual recovery required.");
  }
  foreach(var next in newInventory.Files)
   if(!oldFiles.ContainsKey(next.Path)){var file=RuntimeInventoryV2.Within(runtime,next.Path);if(File.Exists(file)&&!RuntimeInventoryV2.Matches(file,next))throw new IOException("New runtime file changed; preserve it for manual recovery.");}
  foreach(var previous in oldInventory.Files)
  {
   var dest=RuntimeInventoryV2.Within(runtime,previous.Path);if(!RuntimeInventoryV2.Matches(dest,previous))CopyAtomic(RuntimeInventoryV2.Within(RuntimeInventoryV2.Root(backup),previous.Path),dest,previous);
  }
  foreach(var next in newInventory.Files)
   if(!oldFiles.ContainsKey(next.Path)){var file=RuntimeInventoryV2.Within(runtime,next.Path);if(File.Exists(file)){if(!RuntimeInventoryV2.Matches(file,next))throw new IOException("Changed file during recovery.");File.Delete(file);}}
  oldInventory.VerifyTree(runtime);oldInventory.VerifyBuildFlavor(runtime);WriteJournal("restored");
 }
 internal async Task<UpdateTransactionResultV2> ApplyAsync(ISignedUpdateLifecycleV2 lifecycle,CancellationToken cancel,Action<string>? afterFile=null)
 {
  // A verified, inactive runtime and authorized external helper are required.
  // No destructive operation before a successful graceful stop.
  Preflight();if(!await lifecycle.StopCanonicalGracefullyAsync(cancel).ConfigureAwait(false))return UpdateTransactionResultV2.Blocked;
  bool prepared=false;
  try
  {
   Prepare();prepared=true;cancel.ThrowIfCancellationRequested();InstallFiles(afterFile);
   if(!await lifecycle.StartAndCheckCanonicalAsync(newInventory.Version,cancel).ConfigureAwait(false))throw new IOException("New runtime did not pass startup health.");
   WriteJournal("committed");return UpdateTransactionResultV2.Applied;
  }
  catch
  {
   try
   {
    // When cancellation/failure occurs after modification, recovery cannot
    // itself be cancelled; a running failed process must stop gracefully.
    if(prepared)
    {
     if(!await lifecycle.StopFailedCanonicalGracefullyAsync(CancellationToken.None).ConfigureAwait(false))return UpdateTransactionResultV2.RecoveryRequired;
     RollbackFiles();
    }
    if(!await lifecycle.StartAndCheckCanonicalAsync(oldInventory.Version,CancellationToken.None).ConfigureAwait(false))return UpdateTransactionResultV2.RecoveryRequired;
    if(prepared)WriteJournal("rolled-back");
    return prepared?UpdateTransactionResultV2.RolledBack:UpdateTransactionResultV2.Blocked;
   }
   catch{return UpdateTransactionResultV2.RecoveryRequired;}
  }
 }
 internal async Task<UpdateTransactionResultV2> RecoverAsync(ISignedUpdateLifecycleV2 lifecycle,CancellationToken cancel)
 {
  // The trusted original and new inventories are supplied by the external
  // helper, not reconstructed from an attacker-controlled recovery journal.
  var state=JsonSerializer.Deserialize<UpdateJournalV2>(UpdateSecurityIo.Small(journal,8192))??throw new InvalidDataException("Missing recovery journal.");
  if(state.Edition!=oldInventory.Edition||state.OldVersion!=oldInventory.Version.ToString(3)||state.NewVersion!=newInventory.Version.ToString(3)||state.OldInventorySha!=InventorySha(oldInventory)||state.NewInventorySha!=InventorySha(newInventory)||state.State is not ("prepared" or "applying" or "await-health" or "rollback" or "restored"))throw new InvalidDataException("Recovery journal identity/state mismatch.");
  if(!await lifecycle.StopCanonicalGracefullyAsync(cancel).ConfigureAwait(false))return UpdateTransactionResultV2.RecoveryRequired;
  try{RollbackFiles();if(!await lifecycle.StartAndCheckCanonicalAsync(oldInventory.Version,CancellationToken.None).ConfigureAwait(false))return UpdateTransactionResultV2.RecoveryRequired;WriteJournal("rolled-back");return UpdateTransactionResultV2.RolledBack;}
  catch{return UpdateTransactionResultV2.RecoveryRequired;}
 }
}