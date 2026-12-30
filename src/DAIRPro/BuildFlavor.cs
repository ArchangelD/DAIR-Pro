using System.IO;
using System.Runtime.InteropServices;
namespace DAIRPro;
internal static class BuildFlavor
{
 #if DAIRPRO_PRIVATE
 internal const bool Personal=true;
 internal const string Id="private",DisplayName="Private";
 #elif DAIRPRO_UNOFFICIAL
 internal const bool Personal=false;
 internal const string Id="unofficial",DisplayName="Unofficial";
 #else
 internal const bool Personal=false;
 internal const string Id="public",DisplayName="Public";
 #endif
 const string Marker=".dair-flavor";
 internal static string ProfilePath(string baseDirectory,string localAppData,bool installed,string flavor)
 {
  var suffix=flavor switch{"public"=>"","unofficial"=>"Unofficial","private"=>"Private",_=>throw new ArgumentException("Unknown edition")};
    // Preserve existing pre-release profiles; clean installs use the current product directory.
  var canonical=Path.Combine(localAppData,suffix.Length==0?"DAIRPro":"DAIRPro-"+suffix,"Data");
  const string inheritedId="\u0053\u004f\u004e\u0041";
  var prior=Path.Combine(localAppData,suffix.Length==0?inheritedId:inheritedId+"-"+suffix,"Data");
  return installed?(!Directory.Exists(canonical)&&Directory.Exists(prior)?prior:canonical):
   Path.Combine(baseDirectory,suffix.Length==0?"Data":"Data."+suffix);
 }
 internal static string DefaultDataDirectory()=>ProfilePath(AppContext.BaseDirectory,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),File.Exists(Path.Combine(AppContext.BaseDirectory,".installed")),Id);
 internal static void ClaimProfile(string directory,string flavor)
 {
  if(flavor is not ("public" or "unofficial" or "private"))throw new ArgumentException("Unknown edition");
  var marker=Path.Combine(directory,Marker);Directory.CreateDirectory(directory);
  if(File.Exists(marker)){
   if(!File.ReadAllText(marker).Trim().Equals(flavor,StringComparison.Ordinal))throw new InvalidOperationException("This data directory belongs to another D’AIR Pro build flavor.");
   return;
  }
  if(flavor!="public"&&Directory.EnumerateFileSystemEntries(directory).Any())throw new InvalidOperationException("Non-public editions require a new or explicitly initialized empty data directory.");
  try{using var f=new FileStream(marker,FileMode.CreateNew,FileAccess.Write);using var w=new StreamWriter(f);w.Write(flavor);}
  catch(IOException)when(File.Exists(marker)){if(!File.ReadAllText(marker).Trim().Equals(flavor,StringComparison.Ordinal))throw;}
 }
}
internal static class WavePower
{
 [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus status);
 [StructLayout(LayoutKind.Sequential)] struct PowerStatus { public byte ACLineStatus,BatteryFlag,BatteryLifePercent,SystemStatusFlag;public uint BatteryLifeTime,BatteryFullLifeTime; }
 internal static bool OnBattery()=>GetSystemPowerStatus(out var p)&&p.ACLineStatus==0;
}
