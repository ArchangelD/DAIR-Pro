using System.Diagnostics;
using System.IO;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyPerf193Async(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  var root=Path.Combine(directory,"synthetic");Directory.CreateDirectory(root);
  string Make(string name){string path=Path.Combine(root,name);using var writer=new WaveFileWriter(path,new WaveFormat(48000,16,2));writer.Write(new byte[48000*4*2],0,48000*4*2);return path;}
  string a=Make("a.wav"),b=Make("b.wav"),c=Make("c.wav");
  File.WriteAllText(Path.Combine(root,"bad.wav"),"malformed");
  var plan=PrepareExplorerOpen([b]);Check(plan.First.Count==1 && plan.First[0].Path==b && plan.Neighbors.Length==4,"initial selected track independent of neighboring bad tags");
  var expanded=ExpandExplorerOpen(plan,CancellationToken.None);Check(expanded.Select(t=>t.Path).SequenceEqual(new[]{a,b,c}) && ReferenceEquals(expanded[1],plan.First[0]),"folder order, invalid skipped, selected identity instance retained");
  using(var cancelled=new CancellationTokenSource()){cancelled.Cancel();bool rejected=false;try{ExpandExplorerOpen(plan,cancelled.Token);}catch(OperationCanceledException){rejected=true;}Check(rejected,"cancelled expansion never applied");}
  File.WriteAllText(Path.Combine(root,"b.cue"),"FILE \"b.wav\" WAVE\n TRACK 01 AUDIO\n INDEX 01 00:00:00\n TRACK 02 AUDIO\n INDEX 01 00:01:00\n");
  plan=PrepareExplorerOpen([b]);Check(plan.First.Count==2 && plan.First.All(t=>t.CuePath is not null),"raw CUE image resolves to segments first");
  expanded=ExpandExplorerOpen(plan,CancellationToken.None);Check(expanded.Count==4 && expanded.Count(t=>t.Path==b)==2 && expanded.All(t=>t.Path!=b||t.CuePath is not null),"CUE image is not duplicated as raw audio");
  var rows=Enumerable.Range(0,10000).Select(i=>new Track{Path=Path.Combine(root,$"s{i}.wav"),Title=$"Synthetic {i}",DurationSeconds=2}).ToList();
  var ids=rows.Select(t=>t.Identity).ToList();var snapshot=new SessionSnapshot(1,rows,ids,ids[0],0,"all",false,false,false,"",null,false,0,ids);
  var store=new SessionStore(directory);store.Save(snapshot);await store.FlushAsync();string file=Path.Combine(directory,"last-session.json");var initial=File.ReadAllBytes(file);
  for(int i=1;i<=200;i++)store.Save(snapshot with{Current=ids[i],Position=i/100d});
  await store.FlushAsync();Check(initial.SequenceEqual(File.ReadAllBytes(file)),"position updates never rewrite 10k-track snapshot");
  var loaded=store.Load();Check(loaded?.Current==ids[200] && loaded.Position==2 && loaded.Tracks.Count==10000,"coalesced checkpoint restores latest current and position");
  long fullBytes=initial.Length,cursorBytes=new FileInfo(file+".checkpoint").Length;
  var changed=snapshot with{Tracks=rows.Take(9999).ToList(),Queue=ids.Take(9999).ToList(),Visible=ids.Take(9999).ToList(),Position=.3};store.Save(changed);await store.FlushAsync();
  Check(store.Load() is {Position:.3} restored && restored.Tracks.Count==9999,"new snapshot rejects older checkpoint");
  File.WriteAllText(file+".checkpoint","{bad");Check(store.Load()?.Position==.3,"corrupt checkpoint falls back to structural snapshot");
  // Exercise old reader-compatible schema by removing only the optional generation ID.
  var legacy=JsonSerializer.Serialize(changed with{SnapshotId=null});File.WriteAllText(file,legacy);Check(store.Load()?.Tracks.Count==9999,"legacy session schema loads");
  var pref=new Preferences{EqualizerEnabled=true,AutoHeadroom=true,EqualizerBands=Enumerable.Repeat(1.5,18).ToArray()};
  var fmt=new WaveFormat(48000,16,2);var provider=new DspProvider(new SilenceProvider(fmt),pref);
  var readings=new List<double>();bool running=true;
  var renderer=Task.Run(()=>{var pcm=new byte[128*4];while(Volatile.Read(ref running)){long tick=Stopwatch.GetTimestamp();int n=provider.Read(pcm,0,pcm.Length);if(n!=pcm.Length)throw new Exception("incomplete PCM");readings.Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);Thread.Sleep(1);}});
  await Task.Run(()=>{for(int i=0;i<80;i++){pref.EqualizerBands[0]=i%2+1;provider.Configure(pref);}});
  Volatile.Write(ref running,false);await renderer;Check(readings.Count>20,"audio continues rendering during EQ recalculation");readings.Sort();
  Check(double.IsFinite(provider.HeadroomDb) && provider.HeadroomDb<0,"auto headroom preserved");
  File.WriteAllText(Path.Combine(directory,"perf193.json"),JsonSerializer.Serialize(new{passed=true,checks,fullBytes,cursorBytes,renderReads=readings.Count,renderP95=readings[(int)(readings.Count*.95)],renderMax=readings[^1]},new JsonSerializerOptions{WriteIndented=true}));
 }
}
