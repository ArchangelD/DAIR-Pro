using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyFooterRenderQualityAsync(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();
  void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);File.WriteAllLines(Path.Combine(directory,"result.txt"),checks);}
  Check(System.Text.Json.JsonSerializer.Deserialize<Preferences>("{}")!.FooterRenderQuality==1,"legacy profile defaults to Full blur");
  foreach(var hz in new[]{60,75,120,144,165}){
   var p=new FooterCadencePolicy();for(int i=0;i<hz*5;i++)p.Observe(1d/hz,hz);Check(!p.Fast,"full speed remains full at "+hz);
   for(int i=0;i<30*3;i++)p.Observe(1d/30,hz);Check(p.Fast,"slow rendering selects simplified at "+hz);
   for(int i=0;i<hz*3;i++)p.Observe(1d/hz,hz);Check(p.Fast,"no rapid switching at "+hz);p.Reset();Check(!p.Fast,"reset restores full at "+hz);
  }
  var transient=new FooterCadencePolicy();for(int i=0;i<16;i++)transient.Observe(1d/16,144);Check(!transient.Fast,"one slow window is insufficient");
  for(int i=0;i<360;i++)transient.Observe(1d/140,144);Check(!transient.Fast,"healthy window clears transient slowdown");
  Library.Save(new Preferences{Theme="glass",FooterTransparency=.35,FooterBlurAmount=.8,FooterRenderQuality=0,RestoreQueue=false,AutoFindLyrics=false});
  using var audio=new AudioPlayer((_,_)=>throw new Exception("No audio requested"),p=>new CollectionOutput(p));
  var w=new MainWindow(audio,_=>[new("fixture","Fixture")]){ShowInTaskbar=false,ShowActivated=false};w.timer.Stop();
  try{
   w.Show();w.tracks.AddRange(Enumerable.Range(0,100).Select(i=>new Track{Path=Path.Combine(directory,i+".wav"),Title="Track "+i,Album="Album "+i,Artist="Fixture"}));w.UpdateCounts();w.SetAlbumView(true,false);
   await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();
   Check(Math.Abs(w.FooterBlur.BlurRadius-38.4)<.01&&!w.FooterBlur.FastMode,"Auto starts at full requested radius");
   Check(w.AlbumList.IsVisible,"gallery visible");
   for(int i=0;i<90;i++)w.ObserveFooterCadence(w.AlbumList,1d/30);
   if(SystemParameters.ClientAreaAnimation){
    Check(!w.FooterBlur.FastMode&&w.FooterBlur.BlurRadius>0,"automatic transition retains blur initially");
    await Task.Delay(130);
    Check(w.FooterBlur.ContentOpacity>0&&w.FooterBlur.ContentOpacity<1,"automatic blur smoothly fades");
    await Task.Delay(450);
   }
   Check(w.FooterBlur.FastMode&&w.FooterBlur.BlurRadius==0,"Auto simplifies only after low cadence");
   Check(w.preferences.FooterTransparency==.35&&w.preferences.FooterBlurAmount==.8&&w.AllowsTransparency,"does not alter transparency or user's saved radius");
   Check(w.PlayButton.IsHitTestVisible&&w.PlayButton.Opacity==1,"playback controls preserved");
   w.SetAlbumView(false,false);await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   if(SystemParameters.ClientAreaAnimation){
    await Task.Delay(450);
    Check(Math.Abs(w.FooterBlur.ContentOpacity-1)<.01,"restored blur finishes fully opaque");
   }
   Check(!w.FooterBlur.FastMode&&Math.Abs(w.FooterBlur.BlurRadius-38.4)<.01,"list view restores full quality");
   w.preferences.FooterRenderQuality=2;w.ApplyFooterGlass();Check(w.FooterBlur.FastMode&&w.FooterBlur.BlurRadius==0,"manual no blur");
   w.preferences.FooterRenderQuality=1;w.ApplyFooterGlass();Check(!w.FooterBlur.FastMode&&Math.Abs(w.FooterBlur.BlurRadius-38.4)<.01,"manual full overrides adaptive");
   w.SavePreferences();Check(Library.Load().FooterRenderQuality==1&&Library.Load().FooterTransparency==.35,"manual setting persists independently");
   Check(!audio.HasTrack&&!audio.HasOutput,"no audio playback");
  }finally{w.Close();w.DisposePlayer();}
 }
}
