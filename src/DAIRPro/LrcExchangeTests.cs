using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using NAudio.Wave;
namespace DAIRPro;

internal static class LrcExchangeTests
{
 internal const string Enhanced="[ar:QA]\r\n[offset:+120]\r\n[00:00.500]<00:00.500>Синий <00:01.000>кадр<00:01.300>\r\n[00:02.000]Тест";
 internal static Track Wave(string dir,string name)
 {
  Directory.CreateDirectory(dir);string path=Path.Combine(dir,name+".wav");
  using(var writer=new WaveFileWriter(path,new WaveFormat(8000,16,1)))writer.Write(new byte[48000],0,48000);
  return new Track{Path=path,Title=name,Artist="QA",DurationSeconds=3};
 }
 internal static void Check(bool success,string name){if(!success)throw new Exception(name);}
 internal static async Task Run(string path)
 {
  var qa=Path.Combine(path,"fixtures");Directory.CreateDirectory(qa);
  var one=Wave(qa,"import");
  string source=Path.Combine(qa,"provided.lrc");
  Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);File.WriteAllText(source,Enhanced,Encoding.GetEncoding(1251));
  var sheet=LrcExchange.Import(source);
  Check(sheet.Timing==2&&sheet.Rows.Length==2&&sheet.Rows[0].Text=="Синий кадр"&&Math.Abs(sheet.Rows[0].At-.62)<.00001&&Math.Abs(sheet.Rows[0].Cues![1].At-1.12)<.00001,"CP1251, enhanced timings, offset");
  var raw=LrcExchange.ExportText(sheet);Check(raw==Enhanced,"Raw timestamps, offset, metadata, CRLF retained");
  var bom=Path.Combine(qa,"utf16.lrc");File.WriteAllText(bom,Enhanced,Encoding.Unicode);Check(LrcExchange.Import(bom).Raw==Enhanced,"UTF16 BOM");
  string invalid=Path.Combine(qa,"not-timed.lrc");File.WriteAllText(invalid,"QA only, no timestamps");try{LrcExchange.Import(invalid);throw new Exception("Plain file accepted");}catch(InvalidDataException){}
  string big=Path.Combine(qa,"oversize.lrc");File.WriteAllBytes(big,new byte[1024*1024+1]);try{LrcExchange.Import(big);throw new Exception("Oversized file accepted");}catch(InvalidDataException){}
  var corrupt=Wave(qa,"corrupt");File.WriteAllBytes(LrcExchange.Target(corrupt),[0xff,0xfe,0x01]);LyricSheet.SaveText(LyricSheet.Cache(corrupt),Enhanced,false);Check(LyricSheet.Load(corrupt)?.Raw==Enhanced&&!LrcExchange.IsSame(LrcExchange.Target(corrupt),Enhanced),"Corrupt LRC does not hide valid cache or prevent confirmed replacement");var ttml=LyricSheet.Parse("<tt><body><p begin='0.5s' end='1.5s'><span begin='0.5s' end='0.8s'>Один </span><span begin='1.0s' end='1.5s'>кадр</span></p><p begin='2s'>второй</p></body></tt>");
  var fromTtml=LyricSheet.Parse(LrcExchange.ExportText(ttml));Check(fromTtml.Timing==2&&fromTtml.Rows[0].Text=="Один кадр"&&fromTtml.Rows[0].Cues!.Length==2&&fromTtml.Rows[0].Cues![1].At==1&&fromTtml.Rows[0].End==1.5,"TTML row and word starts + last end");
  var batch=Wave(qa,"batch");var existing=Wave(qa,"existing");var plain=Wave(qa,"plain");var no=Wave(qa,"nothing");var cue=Wave(qa,"cue");cue.CuePath=Path.Combine(qa,"album.cue");
  var shared=Wave(qa,"shared");var sameStem=new Track{Path=Path.ChangeExtension(shared.Path,".flac"),Title="Same stem",Artist="QA"};File.Copy(shared.Path,sameStem.Path);
  var missing=new Track{Path=Path.Combine(qa,"missing.wav")};
  LyricSheet.SaveText(LyricSheet.Cache(batch),Enhanced,false);LyricSheet.SaveText(LyricSheet.Cache(plain),"QA untimed",false);
  LyricSheet.SaveText(LrcExchange.Target(existing),"[00:01.000]Существующий",false);
  LyricSheet.SaveText(LyricSheet.Cache(existing),Enhanced,false);
  LyricSheet.SaveText(LyricSheet.Cache(shared),Enhanced,false);LyricSheet.SaveText(LyricSheet.Cache(cue),Enhanced,false);
  var ttmlTrack=Wave(qa,"ttml");LyricSheet.SaveText(Path.ChangeExtension(ttmlTrack.Path,".ttml"),ttml.Raw,false);
  var library=new[]{batch,existing,plain,no,cue,shared,sameStem,missing,ttmlTrack};
  var hashes=library.Where(x=>File.Exists(x.Path)).DistinctBy(x=>x.Path).ToDictionary(x=>x.Path,x=>EmbeddedArtworkTests.Hash(x.Path));
  var res=LrcExchange.ExportLibrary(library,null,default);
  Check(res.Written==2&&res.Existing==1&&res.NoText==2&&res.Unsupported==4&&res.Failed==0&&res.Converted==1,"Batch counts");
  Check(File.ReadAllText(LrcExchange.Target(batch))==Enhanced&&File.ReadAllText(LrcExchange.Target(existing))=="[00:01.000]Существующий","Batch raw and existing file protection");
  Check(LyricSheet.Load(batch)?.Timing==2&&LyricSheet.Load(ttmlTrack)?.Timing==2,"Reopen exported synced LRC");
  Check(!File.Exists(LrcExchange.Target(shared))&&!File.Exists(LrcExchange.Target(cue))&&!File.Exists(LrcExchange.Target(plain)),"Shared/CUE/untimed skip");
  Check(File.ReadAllText(Path.ChangeExtension(ttmlTrack.Path,".ttml"))==ttml.Raw,"TTML original unchanged");
  Check(hashes.All(x=>EmbeddedArtworkTests.Hash(x.Key)==x.Value),"All audio fixture bytes unchanged");
  Check(LrcExchange.ExportLibrary(library,null,default).Written==0,"Repeat is idempotent");
  try{LrcExchange.Save(LrcExchange.Target(existing),Enhanced,false);throw new Exception("Overwrite guard failed");}catch(IOException){}
  using(var c=new CancellationTokenSource()){c.Cancel();try{LrcExchange.ExportLibrary(library,null,c.Token);throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}}
  Check(LrcExchange.Reason(shared,library)=="shared"&&LrcExchange.Reason(cue,library)=="cue","Single collision guard");
  var w=new MainWindow{Width=1200,Height=820,ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-16000,Top=-16000};
  try{w.Show();await w.VerifyLrcExchangeUi(one,source,qa);}finally{w.Close();}
  File.WriteAllText(Path.Combine(path,"lrc-exchange-report.json"),JsonSerializer.Serialize(new{passed=true,encoding=true,wordTiming=true,overwriteProtection=true,batch=res,ui=true,network=false,audioChanged=false}));
 }
}
public partial class MainWindow
{
 internal async Task VerifyLrcExchangeUi(Track fixture,string source,string qa)
 {
  void Verify(bool ok,string label)=>LrcExchangeTests.Check(ok,label);
  async Task Wait(Func<bool> done){for(int i=0;i<160&&!done();i++)await Task.Delay(25);Verify(done(),"UI wait timeout");}
  preferences.AutoFindLyrics=false;footerLookup=(_,_)=>throw new Exception("Unexpected online lookup");
  string target=LrcExchange.Target(fixture),hash=EmbeddedArtworkTests.Hash(fixture.Path);
  LyricSheet.SaveText(target,"[00:01.000]Старый",false);
  current=fixture;Lyrics_Click(FooterLyricButton,new RoutedEventArgs());await Wait(()=>lyricSheet is {Timed:true});
  Verify(LyricsImport.IsEnabled&&LyricsExport.IsEnabled&&LyricsImport.IsVisible&&LyricsExport.IsVisible,"Visible import/export actions");
  ChooseLrcForTest=_=>source;int confirms=0;ConfirmLrcForTest=_=>{confirms++;return false;};
  LyricsImport.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));await Wait(()=>!lrcBusy&&confirms==1);
  Verify(File.ReadAllText(target)=="[00:01.000]Старый","Import decline preserves old sidecar");
  ConfirmLrcForTest=_=>{confirms++;return true;};
  LyricsImport.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));await Wait(()=>!lrcBusy&&lyricSheet?.Timing==2&&confirms==2);
  Verify(File.ReadAllText(target)==LrcExchangeTests.Enhanced&&lyricWords[0].Length==2,"Import confirmed, actual reader word marks");
  var exported="[00:00.010]<00:00.010>QA <00:01.010>export<00:02.010>";
  lyricSheet=LyricSheet.Parse(exported);DrawLyrics();
  ConfirmLrcForTest=_=>{confirms++;return false;};LyricsExport.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));await Wait(()=>!lrcBusy&&confirms==3);
  Verify(File.ReadAllText(target)==LrcExchangeTests.Enhanced,"Export decline preserves sidecar");
  ConfirmLrcForTest=_=>{confirms++;return true;};LyricsExport.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));await Wait(()=>!lrcBusy&&confirms==4);
  Verify(File.ReadAllText(target)==exported&&EmbeddedArtworkTests.Hash(fixture.Path)==hash,"Export confirmed without audio changes");
  RenderPreview(Path.Combine(qa,"lrc-panel.png"));ChooseLrcForTest=null;ConfirmLrcForTest=null;CloseLyrics();
  LrcLibraryWindow? window=null;
  var batch=LrcExchangeTests.Wave(qa,"ui-batch");LyricSheet.SaveText(LyricSheet.Cache(batch),exported,false);
  var settings=new OutputSettings(preferences,exportLrc:owner=>{window=new LrcLibraryWindow([batch]){Owner=owner};window.Show();}){Owner=this};
  settings.Show();settings.LrcExportButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));Verify(window is not null,"Batch settings entry");
  try{window!.StartButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));await Wait(()=>window.Result is not null&&!window.Busy);Verify(window.Result!.Written==1&&File.ReadAllText(LrcExchange.Target(batch))==exported,"Batch start via actual dialog");window.RenderPreview(Path.Combine(qa,"lrc-batch.png"));}
  finally{window?.Close();settings.Close();}
 }
}
