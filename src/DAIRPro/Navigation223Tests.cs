using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Documents;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyNavigation223Async(string dir)
 {
  Library.Save(new Preferences{Theme="graphite",Mode="WASAPI Shared",RestoreQueue=false,InterfaceAnimations=true,AutoFindLyrics=false});
  var player=new AudioPlayer((_,_)=>throw new InvalidOperationException("No audio"),_=>throw new InvalidOperationException("No output"));
  var w=new MainWindow(player,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
  var report=new List<string>();
  try{
   w.Show();await w.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   w.tracks.AddRange(Enumerable.Range(0,8000).Select(i=>new Track{Path=Path.Combine(dir,"synthetic-"+i+".flac"),Title="Track "+i,Artist="Artist "+i/20,Album="Album "+i/8,DurationSeconds=180,Bits=i%3==0?24:16,SampleRate=i%3==0?96000:44100,IsFavorite=i%11==0}));
   w.UpdateCounts();w.SetAlbumView(false,false);await w.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   void Verify(Button expected){
    var active=w.NavigationPanel.Children.OfType<Button>().Where(b=>b.Background is SolidColorBrush {Color.A:>0}).ToArray();
    if(active.Length!=1||active[0]!=expected)throw new Exception("Stale tabs, expected "+expected.Name+" got "+string.Join(",",active.Select(x=>x.Name)));
    if(w.ActiveNavigationTab()!=expected)throw new Exception("Active mode mismatch");
   }
   void Check(string name,Button expected,Action action){var sw=Stopwatch.StartNew();action();sw.Stop();Verify(expected);report.Add($"{name}: {sw.Elapsed.TotalMilliseconds:F1} ms");}
   Check("cold Albums",w.AlbumsButton,()=>w.Albums_Click(w,new()));
   Check("cold HiRes",w.HiResButton,()=>w.HiRes_Click(w,new()));
   Check("cold Favorites",w.FavButton,()=>w.Favorites_Click(w,new()));
   Check("return Tracks",w.AllButton,()=>w.All_Click(w,new()));
   var builds=w.AlbumBuilds;
   for(int i=0;i<3;i++){
    Check("warm Albums",w.AlbumsButton,()=>w.Albums_Click(w,new()));
    Check("warm HiRes",w.HiResButton,()=>w.HiRes_Click(w,new()));
    Check("warm Favorites",w.FavButton,()=>w.Favorites_Click(w,new()));
    Check("warm Tracks",w.AllButton,()=>w.All_Click(w,new()));
   }
   if(w.AlbumBuilds!=builds)throw new Exception("Warm tab visits rebuilt album groups");
   Check("HiRes direct",w.HiResButton,()=>w.HiRes_Click(w,new()));Check("Albums direct from filtered view",w.AlbumsButton,()=>w.Albums_Click(w,new()));Check("History",w.HistoryButton,()=>w.History_Click(w,new()));
   Check("Wave",w.WaveButton,()=>w.Wave_Click(w,new()));
   Check("Albums after Wave",w.AlbumsButton,()=>w.Albums_Click(w,new()));
   await Task.Delay(500);Verify(w.AlbumsButton);
   if(AdornerLayer.GetAdornerLayer(w.NavigationPanel)?.GetAdorners(w.NavigationPanel)?.Any(a=>a.GetType().Name=="NavigationHighlight")==true)throw new Exception("Stale highlight adorner");
   report.Add("PASS: 8000 synthetic tracks; single active tab throughout; zero repeat album rebuilds; no lingering overlay.");
   File.WriteAllLines(Path.Combine(dir,"navigation-223-report.txt"),report);
  }finally{w.Close();player.Dispose();}
 }
}