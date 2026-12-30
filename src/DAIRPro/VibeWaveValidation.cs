using System.Diagnostics;
using System.IO;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;

internal static class VibeWaveValidation
{
 internal static async Task Parity(string dir)
 {
  List<string> checks=[];void Check(bool ok,string s){if(!ok)throw new Exception(s);checks.Add(s);}
  using var engine=new VibeWave();
  var chirp=new float[VibeWave.Window];
  for(int n=0;n<chirp.Length;n++){double t=n/(double)VibeWave.Rate;chirp[n]=(float)(.1*Math.Sin(2*Math.PI*(220*t+50*t*t)));}
  var got=engine.EmbedWindow(chirp);
  using var reference=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,VibeWave.RelativeModelFolder,"parity.json")));
  var expected=reference.RootElement.GetProperty("audio").GetProperty("mn20_as").EnumerateArray().Select(x=>x.GetSingle()).ToArray();
  double cosine=got.Zip(expected,(a,b)=>(double)a*b).Sum()/Math.Sqrt(got.Sum(a=>(double)a*a)*expected.Sum(a=>(double)a*a));
  Check(cosine>.999,$"Upstream parity chirp, cosine {cosine:F9}");
  Check(Math.Abs(got.Sum(a=>(double)a*a)-1)<.01,"upstream window unit normalization");
  var shorter=engine.EmbedWindow(chirp.AsSpan(0,VibeWave.Minimum).ToArray());
  Check(shorter.Length==512&&shorter.All(float.IsFinite),"short 2-second model window accepted");
  foreach(int rate in new[]{32000,44100,48000,96000,192000})
  {
   var f=new WaveFormat(rate,16,2);var file=Path.Combine(dir,$"window-{rate}.wav");
   using(var w=new WaveFileWriter(file,f)){
    var buf=new byte[rate*f.BlockAlign];
    // Silence, just checking exact duration and segmentation, not music.
    for(int second=0;second<14;second++)w.Write(buf,0,buf.Length);
   }
   using var reader=new WaveFileReader(file);
   List<int> lengths=[];
   VibeWave.ReadWindows(reader,new Track{StartSeconds=1,EndSeconds=13},s=>lengths.Add(s.Length),CancellationToken.None);
   Check(lengths.SequenceEqual(new[]{320000,64000}),$"CUE 12 s at {rate} Hz => 10 s + 2 s");
   lengths.Clear();VibeWave.ReadWindows(reader,new Track{StartSeconds=1,EndSeconds=12.99},s=>lengths.Add(s.Length),CancellationToken.None);
   Check(lengths.SequenceEqual(new[]{320000}),$"sub-2-second tail discarded at {rate} Hz");
   lengths.Clear();VibeWave.ReadWindows(reader,new Track{StartSeconds=1,EndSeconds=2.99},s=>lengths.Add(s.Length),CancellationToken.None);
   Check(lengths.Count==0,$"sub-2-second segment skipped at {rate} Hz");
  }
  var fixture=Library.ReadTrack(Path.Combine(dir,"window-32000.wav"));
  string legacyKey=new string((char)65,64);Check(VibeWave.Key(fixture)!=legacyKey,"model key namespaces differ");
  string oldRoot=Path.Combine(dir,"WaveIndex");Directory.CreateDirectory(oldRoot);
  string marker=Path.Combine(oldRoot,legacyKey+".bin");File.WriteAllBytes(marker,new byte[2560*4]);
  var before=File.ReadAllBytes(marker);
  Check(VibeWave.TryRead(legacyKey) is null,"Vibe reader cannot use Discogs vector");
  var vector=await engine.AnalyzeAsync(fixture,VibeWave.Key(fixture),CancellationToken.None);
  Check(vector.Length==512&&Math.Abs(vector.Sum(a=>(double)a*a)-1)<1e-5,"full-track normalized 512-vector");
  Check(File.ReadAllBytes(marker).SequenceEqual(before),"legacy index unchanged");
  Check(Directory.GetFiles(Path.Combine(dir,"WaveIndex-VibeEmbed-v1.2"),"*.bin").Length==1,"Vibe writes own directory only");
  var cancelled=fixture.MetadataCopy();cancelled.StartSeconds=.1;using var cts=new CancellationTokenSource();cts.Cancel();
  try{await engine.AnalyzeAsync(cancelled,VibeWave.Key(cancelled),cts.Token);throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}
  Check(VibeWave.TryRead(VibeWave.Key(cancelled)) is null,"cancelled analysis leaves no vector");
  File.WriteAllLines(Path.Combine(dir,"vibe-parity-tests.txt"),checks);
 }
#if DAIRPRO_COMPARISON_DIAGNOSTICS
 sealed class Sample
 {
  public string Path{get;set;}="";
  public string Category{get;set;}="";
  public string Folder{get;set;}="";
 }
 sealed record Row(int Id,string Category,string Folder,Track Track);
 sealed record Timing(int Id,double ElapsedMs,double CpuMs,long WorkingSet);
 sealed record Neighbour(int Id,string Artist,string Title,string Album,string Category,double Score);
 static bool SameAlbum(Row a,Row b)=>a.Track.Album.Length>0&&a.Track.Album.Equals(b.Track.Album,StringComparison.OrdinalIgnoreCase)&&a.Folder==b.Folder;
 static bool SameArtist(Row a,Row b)=>a.Track.Artist.Length>0&&a.Track.Artist.Equals(b.Track.Artist,StringComparison.OrdinalIgnoreCase)&&!a.Track.Artist.StartsWith("Неизвестный");
 static bool SameCategory(Row a,Row b)=>a.Category==b.Category;
 static object Metrics(Row[] rows,Dictionary<int,float[]> vectors,Func<float[],float[],double> similarity)
 {
  var hitAlbum=new List<double>();var recallAlbum=new List<double>();var hitArtist=new List<double>();var precisionCategory=new List<double>();var ndcg=new List<double>();var examples=new List<object>();
  foreach(var seed in rows)
  {
   var ranked=rows.Where(r=>r.Id!=seed.Id).Select(r=>(r,score:similarity(vectors[seed.Id],vectors[r.Id]))).OrderByDescending(t=>t.score).ThenBy(t=>t.r.Id).ToArray();
   var top=ranked.Take(5).Select(t=>t.r).ToArray();
   int possibleAlbum=rows.Count(r=>r.Id!=seed.Id&&SameAlbum(seed,r));
   if(possibleAlbum>0){hitAlbum.Add(top.Any(r=>SameAlbum(seed,r))?1:0);recallAlbum.Add(top.Count(r=>SameAlbum(seed,r))/(double)possibleAlbum);}
   if(rows.Any(r=>r.Id!=seed.Id&&SameArtist(seed,r)))hitArtist.Add(top.Any(r=>SameArtist(seed,r))?1:0);
   precisionCategory.Add(top.Count(r=>SameCategory(seed,r))/(double)top.Length);
   int Label(Row r)=>SameAlbum(seed,r)?3:SameArtist(seed,r)?2:SameCategory(seed,r)?1:0;
   double Dcg(IEnumerable<int> labels)=>labels.Select((grade,i)=>(Math.Pow(2,grade)-1)/Math.Log2(i+2)).Sum();
   double ideal=Dcg(ranked.Select(t=>Label(t.r)).OrderByDescending(x=>x).Take(5));
   if(ideal>0)ndcg.Add(Dcg(top.Select(Label))/ideal);
   examples.Add(new{seed.Id,seed.Track.Artist,seed.Track.Title,seed.Track.Album,seed.Category,
    Top=ranked.Take(5).Select(t=>new Neighbour(t.r.Id,t.r.Track.Artist,t.r.Track.Title,t.r.Track.Album,t.r.Category,t.score)).ToArray()});
  }
  return new{Queries=rows.Length,SameAlbumQueries=hitAlbum.Count,SameAlbumHitAt5=hitAlbum.DefaultIfEmpty().Average(),SameAlbumRecallAt5=recallAlbum.DefaultIfEmpty().Average(),
   SameArtistHitAt5=hitArtist.DefaultIfEmpty().Average(),SameCategoryPrecisionAt5=precisionCategory.Average(),
   MetadataNdcgAt5=ndcg.DefaultIfEmpty().Average(),Examples=examples};
 }
 static string GetArg(string[] args,string label){var i=Array.IndexOf(args,label);if(i<0||i+1>=args.Length)throw new ArgumentException(label);return args[i+1];}
 internal static async Task Compare(string dir,string[] args)
 {
  var samples=JsonSerializer.Deserialize<Sample[]>(File.ReadAllText(GetArg(args,"--sample-file")))??throw new InvalidDataException("Empty samples");
  List<Row> rows=[];List<object> failed=[];
  foreach(var s in samples)
   try{var t=Library.ReadTrack(s.Path);if(t.DurationSeconds<2||t.DurationSeconds>1200)throw new InvalidDataException("outside planned 2–1200s duration");rows.Add(new(rows.Count,s.Category,s.Folder,t));}
   catch(Exception ex){failed.Add(new{s.Category,s.Folder,Error=ex.GetType().Name});}
  var discogs=new Dictionary<int,float[]>();var vibe=new Dictionary<int,float[]>();
  List<Timing> dtime=[],vtime=[];
  var process=Process.GetCurrentProcess();process.PriorityClass=ProcessPriorityClass.BelowNormal;
  double startMs=0,initDiscogs=0,initVibe=0;
  Timing Timed(int id,Stopwatch w,TimeSpan oldCpu){w.Stop();process.Refresh();return new(id,w.Elapsed.TotalMilliseconds,(process.TotalProcessorTime-oldCpu).TotalMilliseconds,process.WorkingSet64);}
  void Progress(string message)=>File.AppendAllLines(Path.Combine(dir,"comparison-progress.txt"),[DateTime.Now.ToString("HH:mm:ss")+" "+message]);
  using(var engine=new DiscogsWave(GetArg(args,"--discogs-folder")))
  {
   var init=Stopwatch.StartNew();engine.EnsureSessions();initDiscogs=init.Elapsed.TotalMilliseconds;
   foreach(var row in rows)
   {
    var clock=Stopwatch.StartNew();var cpu=process.TotalProcessorTime;
    try{discogs[row.Id]=await engine.AnalyzeAsync(row.Track,DiscogsWave.Key(row.Track),CancellationToken.None);dtime.Add(Timed(row.Id,clock,cpu));}
    catch(Exception ex){failed.Add(new{row.Id,Model="Discogs",Error=ex.GetType().Name,ex.Message});}
    Progress($"Discogs {discogs.Count}/{rows.Count}, id {row.Id}");
   }
  }
  GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
  using(var engine=new VibeWave())
  {
   var init=Stopwatch.StartNew();engine.EnsureSessions();initVibe=init.Elapsed.TotalMilliseconds;
   foreach(var row in rows)
   {
    var clock=Stopwatch.StartNew();var cpu=process.TotalProcessorTime;
    try{vibe[row.Id]=await engine.AnalyzeAsync(row.Track,VibeWave.Key(row.Track),CancellationToken.None);vtime.Add(Timed(row.Id,clock,cpu));}
    catch(Exception ex){failed.Add(new{row.Id,Model="Vibe",Error=ex.GetType().Name,ex.Message});}
    Progress($"Vibe {vibe.Count}/{rows.Count}, id {row.Id}");
   }
  }
  var completed=rows.Where(r=>discogs.ContainsKey(r.Id)&&vibe.ContainsKey(r.Id)).ToArray();
  if(completed.Length<10)throw new InvalidDataException("Insufficient paired samples");
  object TimingSummary(List<Timing> all,double init)
  {
   var t=all.Where(r=>completed.Any(x=>x.Id==r.Id)).ToArray();
   var ms=t.Select(x=>x.ElapsedMs).Order().ToArray();
   return new{ModelInitMs=init,MeanMs=ms.Average(),MedianMs=ms[ms.Length/2],P90Ms=ms[(int)Math.Floor((ms.Length-1)*.9)],MeanCpuMs=t.Average(x=>x.CpuMs),MaxObservedWorkingSet=t.Max(x=>x.WorkingSet),TrackTimings=t};
  }
  var result=new{SampleCount=samples.Length,Completed=completed.Length,Categories=completed.GroupBy(r=>r.Category).Select(g=>new{Category=g.Key,Count=g.Count()}),Failures=failed,
   Caveat="Metadata proxies (same album/artist/curated directory category) are not human judgement of musical similarity. Vibe analyzes all 10 s windows; Discogs analyzes its existing capped 64 s excerpt. No playback.",
   Discogs=new{Metrics=Metrics(completed,discogs,DiscogsWave.Similarity),Performance=TimingSummary(dtime,initDiscogs)},
   Vibe=new{Metrics=Metrics(completed,vibe,VibeWave.Similarity),Performance=TimingSummary(vtime,initVibe)}};
  File.WriteAllText(Path.Combine(dir,"comparison.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
 }
#endif
}
