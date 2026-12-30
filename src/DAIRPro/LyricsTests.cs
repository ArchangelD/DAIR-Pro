using System.IO;
using System.Text.Json;
namespace DAIRPro;
internal static class LyricsTests
{
 internal static async Task RunAsync(string path)
 {
  LocalUpdateTests.Verify(path);
  void Check(bool success,string label){if(!success)throw new Exception(label);}
  var flac=await EmbeddedArtworkTests.FlacAsync(EmbeddedArtworkTests.Wave(path));var ft=new Track{Path=flac,Artist="QA",Title="Portable"};var guards=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  using(var f=TagLib.File.Create(flac)){f.Tag.Title="Preserved title";f.Save();}
  var payload=ArtworkFile.Payload(flac,default);var fixtureText="[00:01.00]Synthetic line";LyricSheet.SaveText(LyricSheet.Cache(ft),fixtureText,false);
  var oldHash=EmbeddedArtworkTests.Hash(flac);Check(EmbedFlacLyrics.Reason(ft,guards,flac)!=null,"Skip active");Check(EmbedFlacLyrics.Reason(ft,new(){flac},null)!=null,"Skip shared CUE source");
  try{EmbedFlacLyrics.Write(ft,guards,()=>null,new CancellationToken(true));throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}
  using(var locked=new FileStream(flac,FileMode.Open,FileAccess.Read,FileShare.Read)){try{EmbedFlacLyrics.Write(ft,guards,()=>null,default);throw new Exception("Replaced locked file");}catch(IOException){}}
  Check(oldHash==EmbeddedArtworkTests.Hash(flac),"Refusal and cancellation preserve original");
  EmbedFlacLyrics.Write(ft,guards,()=>null,default);using(var f=TagLib.File.Create(flac))Check(f.Tag.Lyrics==fixtureText&&f.Tag.Title=="Preserved title","Portable lyrics without cache; title unchanged");
  Check(ArtworkFile.Payload(flac,default)==payload&&EmbedFlacLyrics.Reason(ft,guards,null)!=null,"Audio bytes identical and existing lyric protected");
  var s=LyricSheet.Parse("[ar:Artist]\n[offset:+200]\n[00:02.30][00:05.001]Second\n[00:01.00]First");
  Check(s.Timed&&s.Rows.Length==3&&s.At(.9)==-1&&s.At(1.2)==0&&s.At(2.51)==1&&s.At(6)==2,"LRC order, multiple timestamps and offset");
  var tt=LyricSheet.Parse("<tt xmlns='http://www.w3.org/ns/ttml'><body><div><p begin='1s' end='4s'><span begin='1s'>First </span><span begin='2.5s'>second</span></p></div></body></tt>");
  Check(tt.Ttml&&tt.Timed&&tt.At(1.2)==0&&tt.Rows[0].Text=="First second"&&Math.Abs(LyricSheet.Sweep(tt.Rows[0],2.5,4)-.5)<.001,"WaveFlow TTML sidecars and word accents");
  var plain=LyricSheet.Parse("one\n\nsecond");Check(!plain.Timed&&plain.Rows.Length==2&&plain.At(5)==-1,"Plain text fallback");
  var t=new Track{Path=Path.Combine(path,"fixture.mp3"),Artist="Test",Title="Fixture",DurationSeconds=10};
  using(var j=JsonDocument.Parse("""{"trackName":"Fixture","artistName":"Test","duration":10}"""))Check(LyricSheet.Matches(t,j.RootElement),"Exact recording");
  using(var j=JsonDocument.Parse("""{"trackName":"Fixture (Live)","artistName":"Test","duration":10}"""))Check(!LyricSheet.Matches(t,j.RootElement),"Reject other version");
  using(var j=JsonDocument.Parse("""{"trackName":"Fixture","artistName":"Test","duration":25}"""))Check(!LyricSheet.Matches(t,j.RootElement),"Reject mismatched duration");
  using(var j=JsonDocument.Parse("""[{"trackName":"Fixture","artistName":"Test","duration":10,"plainLyrics":"Words"},{"trackName":"Fixture","artistName":"Test","duration":10,"syncedLyrics":"[00:01.00]Words"},{"trackName":"Fixture","artistName":"Test","duration":10,"syncedLyrics":"[00:01.00]<00:01.00>Two <00:01.50>words"}]"""))Check(BulkLyrics.Best(t,j.RootElement)?.Timing==2,"Rank all exact records; real words beat line and plain");
  LyricSheet.SaveText(LyricSheet.Sidecar(t,true),s.Raw,false);
  Check(LyricSheet.Load(t)?.At(6)==2,"Sidecar read/write");
  LyricSheet.SaveText(LyricSheet.Cache(t),plain.Raw,false);Check(LyricSheet.Load(t)?.Timed==true,"Timed sidecar preferred over an untimed cache");
  var lrc=LyricSheet.Parse("[00:01.00]<00:01.00>silver <00:01.50>sky<00:02.30>");
  Check(lrc.Timing==2&&lrc.Rows[0].Text=="silver sky"&&lrc.Rows[0].Cues!.Length==2,"Enhanced LRC parses real word markers without drawing them");
  var cues=lrc.Rows[0].Cues!;
  Check(MainWindow.KaraokeWordIndex(cues,.99,3)==-1&&MainWindow.KaraokeWordIndex(cues,1.4,3)==0&&MainWindow.KaraokeWordIndex(cues,1.5,3)==1&&MainWindow.KaraokeWordIndex(cues,2.4,3)==-1,"Current word follows exact starts, stops and seeks");
  var yf=LyricSheet.ParseLyricsfile("version: 1.0\nlines:\n- text: silver sky\n  start_ms: 1000\n  end_ms: 2300\n  words:\n  - text: silver\n    start_ms: 1000\n    end_ms: 1300\n  - text: sky\n    start_ms: 1500\n");
  Check(yf is {Timing:2,Ttml:true}&&yf.Rows[0].Cues![0].End==1.3,"LRCLIB lyricsfile preserves word timing and save format");
  Check(LyricSheet.ParseLyricsfile("a: &a [*a]")==null,"Do not resolve external YAML aliases");
  LyricSheet.SaveText(LyricSheet.Sidecar(t,true),"[00:00.00]<00:00.00>silver <00:00.50>sky\n[00:02.00]second",true);
  var bulkTrack=new Track{Artist="QA",DurationSeconds=10,Path=Path.Combine(path,"bulk-mock.mp3"),Title="Bulk fixture"};
  var missTrack=new Track{Artist="QA",DurationSeconds=10,Path=Path.Combine(path,"missing-mock.mp3"),Title="Missing fixture"};
  LyricSheet.SaveText(LyricSheet.Cache(bulkTrack),"plain text",false);int calls=0;var progress=new Progress<string>();const string example="https://example.org/project";
  async Task<LyricSheet?> Mock(Track tr,string id,CancellationToken ct){await Task.Yield();calls++;return tr==bulkTrack?s:null;}
  await BulkLyrics.Run([t,bulkTrack,missTrack],example,Mock,TimeSpan.Zero,progress,default);if(calls!=2||LyricSheet.Load(bulkTrack)?.Timed!=true)throw new Exception("Bulk local skip / plain upgrade");
  await BulkLyrics.Run([t,bulkTrack,missTrack],example,Mock,TimeSpan.Zero,progress,default);if(calls!=2)throw new Exception("Bulk cached resume");
  int retried=0;
  Task<LyricSheet?> Plain(Track tr,string id,CancellationToken ct){retried++;return Task.FromResult<LyricSheet?>(LyricSheet.Parse("Only synthetic words"));}
  var recovered=await BulkLyrics.Run([t,bulkTrack,missTrack],example,Plain,TimeSpan.Zero,progress,default,true);
  await BulkLyrics.Run([missTrack],example,Plain,TimeSpan.Zero,progress,default,true);
  if(retried!=1||LyricSheet.Load(missTrack)?.Timed!=false||!recovered.Contains("без синхронизации: 1"))throw new Exception("Recover previous miss and keep plain cache");
  using(var cancel=new CancellationTokenSource()){cancel.Cancel();try{await BulkLyrics.Run([t],example,Mock,TimeSpan.Zero,progress,cancel.Token);throw new Exception("Cancel ignored");}catch(OperationCanceledException){}}
  var errorTrack=new Track{Artist="QA",DurationSeconds=10,Path=Path.Combine(path,"offline-mock.mp3"),Title="Error fixture"};
  var offline=await BulkLyrics.Run([errorTrack],example,(_,_,_)=>throw new System.Net.Http.HttpRequestException(),TimeSpan.Zero,progress,default);if(!offline.Contains("Пауза"))throw new Exception("Offline pause");
  var rate=await BulkLyrics.Run([errorTrack],example,(_,_,_)=>throw new BulkLyrics.SlowDown(TimeSpan.FromMinutes(2)),TimeSpan.Zero,progress,default);if(!rate.Contains("Пауза по ответу"))throw new Exception("Retry-After pause");
  var window=new MainWindow(){Opacity=1,ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=System.Windows.WindowStartupLocation.Manual,Left=-16000,Top=-16000};
  try{window.Show();await window.VerifyLyricsPaneAsync(t);}finally{window.Close();}
  File.WriteAllText(Path.Combine(path,"lyrics-test.json"),JsonSerializer.Serialize(new{passed=true,lrc=true,sidecar=true,cache=true,ui=true,network=false}));
 }
}
public partial class MainWindow
{
 internal async Task VerifyLyricsPaneAsync(Track fixture)
 {
  var demo=new Track{Path=await EmbeddedArtworkTests.FlacAsync(EmbeddedArtworkTests.Wave(App.DataDirectory,44100,16)),Title="UI fixture",Artist="QA"};
  LyricSheet.SaveText(LyricSheet.Cache(demo),"Synthetic plain verse",false);
  EmbedLyricsWindow? embed=null;var options=new OutputSettings(preferences,embedLyrics:owner=>{embed=new EmbedLyricsWindow([demo,fixture],()=>null){Owner=owner};embed.Show();}){Owner=this};
  options.Show();options.EmbedButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));if(embed==null)throw new Exception("Embedding entry missing");try{await embed.VerifyManualButtons(demo);}finally{embed.Close();options.Close();}
  bool panelOpened=false;var settings=new OutputSettings(preferences,bulkLyrics:owner=>{var dialog=new OfflineLyricsWindow([fixture]){Owner=owner};dialog.Show();panelOpened=dialog.VerifyEmptyStart();dialog.Close();}){Owner=this};settings.Show();settings.BulkButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));settings.Close();if(!panelOpened)throw new Exception("Offline button or contact gate");
  var host=new OfflineLyricsWindow([fixture]);try{File.WriteAllText(Path.Combine(App.DataDirectory,"Lyrics","offline-retry.txt"),"0");await host.VerifyBackgroundFlow(new Track{Path=Path.Combine(App.DataDirectory,"background-qa.mp3"),Title="Background",Artist="QA",DurationSeconds=10},this);}finally{host.EndSession();}
  int calls=0;footerLookup=(t,ct)=>{calls++;return Task.FromResult<(LyricSheet?,string)>((LyricSheet.Parse("[00:00.00]original controlled online fixture"),"fixture"));};
  current=fixture;RefreshPlaybackPosition();for(int n=0;n<80&&footerSheet==null;n++)await Task.Delay(25);
  if(lyricOpen||FooterLyricText.Text!="silver sky"||calls!=0)throw new Exception("Local LRC without click failed");
  var remote=new Track{Path=Path.Combine(App.DataDirectory,"qa-remote.mp3"),Artist="QA",Title="QA controlled lookup",DurationSeconds=40};
  current=remote;RefreshPlaybackPosition();for(int n=0;n<80&&footerSheet==null;n++)await Task.Delay(25);RefreshPlaybackPosition();UpdateLayout();
  if(calls!=1||FooterLyricText.Text!="original controlled online fixture"||FooterLyricText.ActualHeight<15||FooterLyricText.ActualWidth<60)throw new Exception("No-click transport resolution or visible text size failed");
  await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);var captured=new System.Windows.Media.Imaging.RenderTargetBitmap((int)FooterLyricButton.ActualWidth,20,96,96,System.Windows.Media.PixelFormats.Pbgra32);var shot=new System.Windows.Media.DrawingVisual();using(var dc=shot.RenderOpen()){dc.DrawRectangle(new System.Windows.Media.VisualBrush(FooterLyricButton){Stretch=System.Windows.Media.Stretch.Fill},null,new System.Windows.Rect(0,0,captured.PixelWidth,20));}captured.Render(shot);var capturePng=new System.Windows.Media.Imaging.PngBitmapEncoder();capturePng.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(captured));using(var f=File.Create(Path.Combine(App.DataDirectory,"actual-transport.png")))capturePng.Save(f);var scan=new byte[captured.PixelWidth*20*4];captured.CopyPixels(scan,captured.PixelWidth*4,0);if(!scan.Where((v,i)=>i%4==3).Any(v=>v>64))throw new Exception($"Empty footer bitmap {FooterLyricButton.ActualWidth}/{FooterLyricText.ActualWidth}x{FooterLyricText.ActualHeight} vis={FooterLyricText.IsVisible} op={FooterLyricText.Opacity} text={FooterLyricText.Text} grid={TransportPanel.ActualHeight}");
  var plainFixture=new Track{Path=Path.Combine(App.DataDirectory,"qa-plain.mp3"),Title="Plain"};LyricSheet.SaveText(LyricSheet.Cache(plainFixture),"Original plain text",false);current=plainFixture;RefreshPlaybackPosition();for(int n=0;n<80&&footerSheet==null;n++)await Task.Delay(25);if(footerSheet?.Timed!=false||calls!=1||FooterLyricText.Text!=""||FooterLyricButton.Visibility!=System.Windows.Visibility.Hidden)throw new Exception("Plain footer must be empty and reserved");var plainMenu=CoverFrame.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>().Single(x=>x.Header?.ToString()=="Текст текущей песни…");plainMenu.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));for(int n=0;n<80&&lyricViews.Count!=1;n++)await Task.Delay(25);if(!lyricOpen||lyricSheet?.Timed!=false||lyricSheet.Rows[0].Text!="Original plain text")throw new Exception("Plain reader not accessible from cover");CloseLyrics();
  var beforeSeek=SeekBar.TranslatePoint(new System.Windows.Point(),this).Y;var beforeCmd=TransportCommands.TranslatePoint(new System.Windows.Point(),this).Y;
  var previous=footerMessage;var priorFooterSheet=footerSheet;foreach(var noText in new LyricSheet?[]{null,LyricSheet.Parse("[Instrumental]")}){footerSheet=noText;footerLine=-2;footerMessage="Текст не найден ›";PaintFooterLyric(1);UpdateLayout();if(FooterLyricButton.IsVisible||FooterLyricButton.IsHitTestVisible&&FooterLyricButton.InputHitTest(new System.Windows.Point(5,5))!=null||FooterLyricText.Text!=""||Math.Abs(beforeSeek-SeekBar.TranslatePoint(new System.Windows.Point(),this).Y)>1||Math.Abs(beforeCmd-TransportCommands.TranslatePoint(new System.Windows.Point(),this).Y)>1)throw new Exception("Missing lyric hit area or footer position");}
  footerSheet=priorFooterSheet;footerMessage=previous;footerLine=-2;
  current=fixture;RefreshPlaybackPosition();FooterLyric_Click(FooterLyricButton,new System.Windows.RoutedEventArgs());
  for(int n=0;n<40&&lyricViews.Count!=2;n++)await Task.Delay(25);
  if(!lyricOpen||lyricViews.Count!=2||LyricsTitle.Text!=fixture.Title||!LyricsSave.IsEnabled)throw new Exception("Lyrics panel did not display the local fixture");
  if(lyricWords[0].Length!=2)throw new Exception("WPF did not render two separate timed words");
  PaintWords(0,.7,2);if(lyricWordIndex!=1)throw new Exception("WPF did not highlight the second word");
  PaintWords(0,.2,2);if(lyricWordIndex!=0)throw new Exception("WPF did not restore the first word on seek");
  footerLyricTrack=fixture;footerSheet=lyricSheet;footerLine=-2;PaintFooterLyric(.2);if(footerLine!=0||footerWord!=0||FooterLyricButton.Visibility!=System.Windows.Visibility.Visible)throw new Exception("Footer first timed word");
  PaintFooterLyric(.75);if(footerWord!=1)throw new Exception("Footer second timed word");
  PaintFooterLyric(2.1);if(footerLine!=1||FooterLyricText.Text!="second")throw new Exception("Footer next line");
  PaintFooterLyric(.2);if(footerWord!=0)throw new Exception("Footer seek back");FooterLyricButton.UpdateLayout();
  if(FooterLyricButton.ActualHeight<15||FooterLyricButton.TranslatePoint(new System.Windows.Point(),TransportPanel).Y>=SeekBar.TranslatePoint(new System.Windows.Point(),TransportPanel).Y)throw new Exception("Footer lyric not above seek bar");
  if(FooterLyricButton.TranslatePoint(new System.Windows.Point(0,FooterLyricButton.ActualHeight),TransportPanel).Y>TransportCommands.TranslatePoint(new System.Windows.Point(),TransportPanel).Y+.1||TransportCommands.TranslatePoint(new System.Windows.Point(0,TransportCommands.ActualHeight),TransportPanel).Y>SeekBar.TranslatePoint(new System.Windows.Point(),TransportPanel).Y+1)throw new Exception("Footer controls overlap lyrics or seek");
  var wave=(System.Windows.FrameworkElement)SeekBar.Template.FindName("WaveVisual",SeekBar);if(wave.ActualHeight!=36||SeekBar.ActualHeight!=36)throw new Exception("Waveform or seek hit area height");
  double LyricTop()=>FooterLyricButton.TranslatePoint(new System.Windows.Point(),this).Y;
  double SeekMiddle()=>SeekBar.TranslatePoint(new System.Windows.Point(0,SeekBar.ActualHeight/2),this).Y;
  double before=LyricTop(),seek=SeekMiddle(),space=TransportPanel.RowDefinitions[1].Height.Value;
  if(space<2||space>4||FooterLyricButton.Margin.Top!=8||FooterLyricButton.TranslatePoint(new System.Windows.Point(),FooterSurface).Y<24||ActualHeight-seek<20||ActualHeight-seek>75)throw new Exception($"Unsafe footer spacing {space}/{ActualHeight-seek}");
  TransportPanel.RowDefinitions[1].Height=new System.Windows.GridLength(0);UpdateLayout();
  if(Math.Abs(before-LyricTop())>1||Math.Abs(seek-SeekMiddle()-space)>1)throw new Exception("Footer text moved or seek did not move by requested gap");
  TransportPanel.RowDefinitions[1].Height=new System.Windows.GridLength(space);UpdateLayout();
  var longLine=LyricSheet.Parse("[00:00.00]<00:00.00>First original section <00:02.00>middle synthetic passage <00:04.00>ending phrase<00:06.00>");
  
  double prior=-1;foreach(var tm in new[]{0d,3d,5.9}){var visual=new CompactLyricVisual();visual.SetRow(longLine.Rows[0],longLine.Rows[0].Text,6);visual.SetTime(tm);visual.Measure(new System.Windows.Size(112,20));visual.Arrange(new System.Windows.Rect(0,0,112,20));visual.UpdateLayout();var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(112,20,96,96,System.Windows.Media.PixelFormats.Pbgra32);bitmap.Render(visual);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var f=File.Create(Path.Combine(App.DataDirectory,"compact-"+tm.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+".png"));png.Save(f);if(visual.Shift<=prior)throw new Exception("Footer tracking failed "+tm);prior=visual.Shift;}
  var gaps=LyricSheet.Parse("<tt><body><p begin='1s' end='2.4s'><span begin='1s' end='1.3s'>one </span><span begin='1.6s' end='2.1s'>two</span></p><p begin='2.7s' end='3s'>next</p><p begin='9s'>later</p></body></tt>");
  footerSheet=gaps;footerLine=-2;footerMessage="stale unsynced placeholder";
  PaintFooterLyric(.5);if(FooterLyricText.Text!="")throw new Exception("Stale message before first timed row");
  PaintFooterLyric(1.22);if(footerWord!=0)throw new Exception("Active first cue");
  PaintFooterLyric(1.4);if(footerWord!=-1||FooterLyricText.Text!="one two")throw new Exception("Inter-word microgap");
  PaintFooterLyric(2.55);if(footerWord!=-1||FooterLyricText.Text!="one two")throw new Exception("Dimmed microgap between rows");
  PaintFooterLyric(2.7);if(FooterLyricText.Text!="next")throw new Exception("Next line timing");
  PaintFooterLyric(4);if(FooterLyricText.Text!="")throw new Exception("Instrumental gap");
  PaintFooterLyric(1.6);if(footerWord!=1)throw new Exception("Rewind to exact second cue");
  var font=lyricViews[0].Text.FontFamily;
  if(!font.GetTypefaces().Any(t=>t.TryGetGlyphTypeface(out var g)&&g.FontUri.ToString().Contains("Roboto",StringComparison.OrdinalIgnoreCase)))throw new Exception("Embedded Roboto font was not selected");
  if(LyricsClose.Background!=System.Windows.Media.Brushes.Transparent||LyricsClose.BorderThickness.Left!=0)throw new Exception("Lyrics close button is not transparent");
  CloseLyrics();
  var panel=InspectorTitle;
  foreach(var width in new[]{156d,284d}){
   panel.Width=width;panel.Text="Opening phrase // An original synthetic recording with a very long title // Final words";
   await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   var label=(System.Windows.Controls.TextBlock)panel.Template.FindName("MarqueeLabel",panel);
   if(!panel.IsScrolling||label.ActualWidth<=width||System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(label)!=null||Math.Abs(panel.ScrollOffset)>0.01)throw new Exception("Inspector marquee lost its uncut label or initial pause");
  }
  panel.Text="Short";await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  if(panel.IsScrolling||panel.ScrollOffset!=0)throw new Exception("Short inspector title did not reset");
  if(Environment.GetEnvironmentVariable("DAIR_QA_LYRICS_ONLY")!="1")await VerifyGalleryComet(fixture);
 }
}
