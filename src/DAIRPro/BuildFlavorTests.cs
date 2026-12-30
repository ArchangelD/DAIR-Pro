using System.IO;
using System.Net.Http;
namespace DAIRPro;
internal static class BuildFlavorTests
{
 sealed class NoNetwork:HttpMessageHandler{internal int Calls;protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){Calls++;throw new Exception("Unexpected network request");}}
 internal static async Task Run(string directory)
 {
  var lines=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);lines.Add("PASS "+label);}
  bool owner=BuildFlavor.Id=="private",unofficial=BuildFlavor.Id=="unofficial";
  Check(new Preferences().FooterRenderQuality==1&&System.Text.Json.JsonSerializer.Deserialize<Preferences>("{}")!.FooterRenderQuality==1,"Full blur defaults; existing explicit setting remains independent");
  Check(!LocalUpdates.LegacyChannelAllowed&&LocalUpdates.FlavorUpdateNotice.Length>0,"legacy unflavored updater blocked");
  var assembly=typeof(App).Assembly;
  Check((assembly.GetType("DAIRPro.VibeWave") is not null)==(!unofficial&&!owner),"Vibe model implementation only in Public");
  Check((assembly.GetType("DAIRPro.DiscogsWave") is not null)==unofficial,"Discogs implementation only in Unofficial");
  Check((assembly.GetType("DAIRPro.PersonalArtworkSource") is not null)==owner,"owner artwork adapter only in Private");
  Check((assembly.GetType("DAIRPro.MeritWave") is not null)==owner,"MERIT adapter only in Private");
  if(owner){
   Check(WaveEngine.Dimension==384,"default private external MERIT selected");
   Check(!Directory.Exists(Path.Combine(AppContext.BaseDirectory,"Models")),"private package contains no weights");
   Check(File.Exists(Path.Combine(AppContext.BaseDirectory,"PrivateResources","merit_worker.py")),"private worker present");
  }else{
   Check(WaveEngine.Dimension==(unofficial?2560:512)&&WaveEngine.Available,"compiled flavor selects expected local model");
   Check(!Directory.Exists(Path.Combine(AppContext.BaseDirectory,"Models",unofficial?"VibeEmbed":"Discogs")),"opposite model directory absent");
   Check(!Directory.Exists(Path.Combine(AppContext.BaseDirectory,"PrivateResources")),"owner private Python physically absent");
  }
  string portable=Path.Combine(directory,"portable"),local=Path.Combine(directory,"local");
  string[] ids=["public","unofficial","private"];string[] paths=ids.Select(i=>BuildFlavor.ProfilePath(portable,local,false,i)).ToArray();
  Check(paths.SequenceEqual(new[]{Path.Combine(portable,"Data"),Path.Combine(portable,"Data.Unofficial"),Path.Combine(portable,"Data.Private")}),"three portable profiles preserve Public upgrade path");
  Check(ids.Select(i=>BuildFlavor.ProfilePath(portable,local,true,i)).Distinct().Count()==3,"three installed profile paths");
  foreach(var i in ids)BuildFlavor.ClaimProfile(BuildFlavor.ProfilePath(portable,local,false,i),i);
  foreach(var i in ids)foreach(var j in ids.Where(x=>x!=i)){bool refused=false;try{BuildFlavor.ClaimProfile(BuildFlavor.ProfilePath(portable,local,false,i),j);}catch(InvalidOperationException){refused=true;}Check(refused,i+" refuses "+j);}
  string legacy=Path.Combine(directory,"legacy");Directory.CreateDirectory(legacy);File.WriteAllText(Path.Combine(legacy,"existing.txt"),"legacy");
  foreach(var i in new[]{"unofficial","private"}){bool refused=false;try{BuildFlavor.ClaimProfile(legacy,i);}catch(InvalidOperationException){refused=true;}Check(refused,"legacy profile cannot be claimed by "+i);}
  BuildFlavor.ClaimProfile(legacy,"public");Check(File.ReadAllText(Path.Combine(legacy,"existing.txt"))=="legacy","existing public data unchanged");
  using var noNetwork=new NoNetwork();using var client=new HttpClient(noNetwork);var search=new ArtworkSearch(client);
  var win=new ArtworkWindow(new(){Title="Fixture",Artist="Synthetic Artist",Album="Synthetic Album",Path="fixture.flac"},true,(_,_,_)=>Task.CompletedTask,search,automatic:false){Opacity=0,ShowInTaskbar=false};
  try{
   Check(win.ProviderChoice.Items.Count==(owner?6:5),"actual artwork chooser private source only in owner edition");
#if DAIRPRO_PRIVATE
   if(!PersonalArtworkSource.Configured){
    var lookup=await search.FindAcrossAsync("Synthetic Artist","Synthetic Album",ArtworkProvider.PersonalAuthorized,CancellationToken.None);
    Check(lookup.Rows.Count==0&&lookup.Status.Length>0&&noNetwork.Calls==0,"unconfigured authorized adapter blocked, no network");
   }
#else
   bool refused=false;try{await search.FindAcrossAsync("Synthetic Artist","Synthetic Album",(ArtworkProvider)5,CancellationToken.None);}catch(ArgumentOutOfRangeException){refused=true;}
   Check(refused&&noNetwork.Calls==0,"non-owner edition rejects private source before any request");
#endif
  }finally{win.Close();}
  File.WriteAllLines(Path.Combine(directory,"flavor-tests.txt"),lines);
  File.WriteAllText(Path.Combine(directory,"flavor-id.txt"),BuildFlavor.Id+"; "+WaveEngine.Name);
 }
}
