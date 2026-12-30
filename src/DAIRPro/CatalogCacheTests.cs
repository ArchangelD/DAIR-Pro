using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace DAIRPro;

public partial class MainWindow
{
 // Same fixture and timed entry points run against untouched .165 and .166.
 static async Task VerifyCatalogCacheAsync(string directory)
 {
  static int? Builds(MainWindow w,string name)=>
   (int?)typeof(MainWindow).GetProperty(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)?.GetValue(w);
  var checks=new List<string>();
  void Check(bool success,string label){if(!success)throw new Exception(label);checks.Add(label);}
  Track Row(int i)=>new(){Path=Path.Combine(directory,"Music","Album"+i/4,"Track"+i+".wav"),Title="Song "+i.ToString("00000"),
   Artist="Artist "+(i/4%31),Album="Album "+(i/4).ToString("00000"),Genre="Genre "+(i%20),Year=1990+i%33,
   Format="WAV",SampleRate=48000,Bits=24,DurationSeconds=180,TrackNumber=i%4+1};
  var results=new List<object>();
  foreach(int count in new[]{7000,20000})
  {
   Library.Save(new Preferences{Mode="WASAPI Shared",AutoFindLyrics=false,Gapless=false,InterfaceAnimations=false});
   var player=new AudioPlayer((_,_)=>throw new Exception("Cache probe must not decode audio"),s=>new CollectionOutput(s));
   var w=new MainWindow(player,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
   try
   {
    w.Show();var rows=Enumerable.Range(0,count).Select(Row).ToArray();w.tracks.AddRange(rows);
    await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateCounts();
    var initial=w.albums[0];var albumBefore=Builds(w,"AlbumBuilds");
    object Measure(Action run){var begin=GC.GetAllocatedBytesForCurrentThread();var t=Stopwatch.StartNew();run();t.Stop();return new{ms=t.Elapsed.TotalMilliseconds,bytes=GC.GetAllocatedBytesForCurrentThread()-begin};}
    var repeatedAlbums=Enumerable.Range(0,5).Select(_=>Measure(w.UpdateCounts)).ToArray();
    if(albumBefore.HasValue)Check(albumBefore==Builds(w,"AlbumBuilds")&&ReferenceEquals(initial,w.albums[0]),"same album data keeps the original cards");
    w.waveTestVectors=true;w.current=rows[0];w.ShowWave();
    var recommended=w.waveCandidates.ToArray();var radioBefore=Builds(w,"RadioBuilds");
    var queries=new[]{"Song","Song 000","Artist","Song 001","Song 002"};
    var repeatedWave=queries.Select(q=>Measure(()=>{w.SearchBox.Text=q;w.ApplySearch();})).ToArray();
    if(radioBefore.HasValue)Check(radioBefore==Builds(w,"RadioBuilds"),"Wave queries do not rebuild candidates");
    Check(w.waveCandidates.SequenceEqual(recommended)&&w.WaveList.Items.OfType<Track>().SequenceEqual(recommended.Where(t=>MusicSearch.Parse(queries[^1]).Matches(t))),"Wave search preserves ordered choices and correct filtering");
    Check(w.waveCandidates.Count==0,"unindexed fixture does not recommend by metadata");
    w.HideWave();w.SearchBox.Clear();w.ApplySearch();
    if(albumBefore.HasValue)
    {
     albumBefore=Builds(w,"AlbumBuilds");
     w.SearchBox.Text="title:\"Song 00001\"";w.ApplySearch();
     Check(Builds(w,"AlbumBuilds")==++albumBefore&&w.albums.Count==1,"collection filter invalidates album grouping");
     w.SearchBox.Clear();w.ApplySearch();albumBefore=Builds(w,"AlbumBuilds");
     rows[0].Album="Renamed release";w.UpdateCounts();
     Check(Builds(w,"AlbumBuilds")==++albumBefore&&w.albums.Any(c=>c.Title=="Renamed release"),"in-place album metadata invalidates album grouping");
     var first=w.albums[0];w.preferences.AlbumVersionChoices[first.Key]=first.SelectedVersion!.Key;w.UpdateCounts();
     Check(Builds(w,"AlbumBuilds")==++albumBefore,"selected edition preference invalidates album grouping");
     int index=w.tracks.IndexOf(rows[0]);w.tracks[index]=rows[0].MetadataCopy();w.UpdateCounts();
     Check(Builds(w,"AlbumBuilds")==++albumBefore,"replacement object invalidates album grouping");
    }
    results.Add(new{count,repeatedAlbums,repeatedWave});
   }
   finally{w.current=null;w.Close();}
  }
  File.WriteAllText(Path.Combine(directory,"catalog-cache.json"),JsonSerializer.Serialize(new{version=App.VersionLabel,checks,results,soundPlayed=false},new JsonSerializerOptions{WriteIndented=true}));
 }
}
