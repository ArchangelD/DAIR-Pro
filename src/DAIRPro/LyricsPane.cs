using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace DAIRPro;

public partial class MainWindow
{
 static string Ly(string ru,string en)=>Localizer.Phrase(ru,en);
 Track? lyricTrack;
 LyricSheet? lyricSheet;
 CancellationTokenSource? lyricCancel;
 readonly List<(Button Row,TextBlock Text)> lyricViews=[];
 readonly List<(Run Text,LyricCue Cue)[]> lyricWords=[];
 readonly LinearGradientBrush currentWordBrush=new(Colors.White,Colors.Silver,0);
 SolidColorBrush? wordDim,wordInk,wordAccent;
 int lyricWordIndex=-2;
 string TimingText(LyricSheet sheet)=>sheet.Timing switch{
  2=>Ly("По словам","Word by word"),
  1=>Ly("По строкам","Line timing"),
  _=>Ly("Без таймингов · караоке недоступно","No timing · karaoke unavailable")
 };
 int lyricActive=-1;
 bool lyricOpen;
 long lyricManualUntil;
 double lyricGoal=double.NaN,lyricTick;
 readonly LinearGradientBrush lyricSweep=new(Colors.White,Colors.Silver,0);
 bool LyricMotion=>SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
 void Lyrics_Click(object sender,RoutedEventArgs e)
 {
  if(lyricOpen){CloseLyrics();return;}
  lyricOpen=true;LyricsPanel.Visibility=Visibility.Visible;
  LyricsClose.SetValue(AutomationProperties.NameProperty,Ly("Закрыть текст","Close lyrics"));
  LyricsFind.Content=Ly("Найти онлайн","Find online");LyricsSave.Content=Ly("Сохранить","Save");LyricsImport.Content=Ly("Импорт .lrc","Import .lrc");LyricsExport.Content=Ly("Экспорт .lrc","Export .lrc");LyricsImport.ToolTip=Ly("Выбрать локальный файл .lrc и сохранить рядом с текущим треком","Choose a local LRC file and save beside the current track");LyricsExport.ToolTip=Ly("Создать файл .lrc рядом с текущим треком","Create an LRC file beside the current track");
  var tint=footerArtworkTint;LyricsPanel.Background=SystemParameters.HighContrast?SystemColors.WindowBrush:
   new LinearGradientBrush(Color.FromRgb((byte)(30+tint.R/5),(byte)(30+tint.G/5),(byte)(33+tint.B/5)),Color.FromRgb(25,25,29),90);
  lyricTick=0;CompositionTarget.Rendering+=Lyrics_Render;
  if(LyricMotion){
   var shift=new TranslateTransform();LyricsPanel.RenderTransform=shift;
   shift.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(14,0,TimeSpan.FromMilliseconds(260)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
   LyricsPanel.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(260)));
  }
  ReadLyrics(current??TrackGrid.SelectedItem as Track,true);
  LyricsClose.Focus();
 }
 void CloseLyrics()
 {
  if(!lyricOpen)return;
  lyricOpen=false;CompositionTarget.Rendering-=Lyrics_Render;CancelLyricLoad();lyricTrack=null;lyricSheet=null;
  LyricsPanel.BeginAnimation(OpacityProperty,null);LyricsPanel.Visibility=Visibility.Collapsed;
 }
 void LyricsClose_Click(object sender,RoutedEventArgs e){CloseLyrics();FooterLyricButton.Focus();}
 void LyricsScroll_MouseWheel(object sender,MouseWheelEventArgs e){lyricManualUntil=Environment.TickCount64+3500;lyricGoal=double.NaN;}
 void CancelLyricLoad(){lyricCancel?.Cancel();lyricCancel?.Dispose();lyricCancel=null;}
 async void ReadLyrics(Track? track,bool lookupOnOpen=false)
 {
  CancelLyricLoad();lyricTrack=track;lyricSheet=null;DrawLyrics();lyricManualUntil=0;
  LyricsTitle.Text=track?.Title??Ly("Текст песни","Lyrics");
  if(track is null){LyricsStatus.Text=Ly("Выбери трек.","Select a track.");return;}
  var cancellation=new CancellationTokenSource();lyricCancel=cancellation;var token=cancellation.Token;
  LyricsStatus.Text=Ly("Читаю локальный текст…","Reading local lyrics…");
  try{
   var sheet=await Task.Run(()=>LyricSheet.Load(track),token);
   if(token.IsCancellationRequested || !lyricOpen)return;
   if(sheet is null&&lookupOnOpen&&preferences.AutoFindLyrics&&footerLyricTrack?.Identity!=track.Identity){LyricsFind_Click(LyricsFind,new RoutedEventArgs());return;}
   lyricSheet=sheet;DrawLyrics();
   LyricsStatus.Text=sheet is null?Ly("Текста нет. Можно найти его онлайн.","No local lyrics. Try an online lookup."):TimingText(sheet);
  }catch(OperationCanceledException){}catch(Exception ex){App.Log(ex);if(!token.IsCancellationRequested&&lyricOpen)LyricsStatus.Text=Ly("Не удалось прочитать текст.","Could not read the lyrics.");}
 }
 async void LyricsFind_Click(object sender,RoutedEventArgs e)
 {
  var track=lyricTrack;if(track is null)return;
  CancelLyricLoad();lyricCancel=new CancellationTokenSource();var token=lyricCancel.Token;
  LyricsFind.IsEnabled=false;LyricsStatus.Text=Ly("Ищу в LRCLIB…","Searching LRCLIB…");
  try{
   var (sheet,source)=await LyricSheet.FindWithFallback(track,token);
   if(token.IsCancellationRequested||!lyricOpen)return;
   if(sheet is not null){lyricSheet=sheet;DrawLyrics();if(footerLyricTrack?.Identity==track.Identity){footerFetch?.Cancel();footerSheet=sheet;footerMessage=sheet.Timed?"":Ly("Текст без синхронизации ›","Unsynced lyrics ›");footerLine=-2;PaintFooterLyric(audio.Position);}
    try{if(!File.Exists(LyricSheet.Cache(track)))LyricSheet.SaveText(LyricSheet.Cache(track),sheet.Raw,false);}catch(IOException){}catch(UnauthorizedAccessException){}
   }
   LyricsStatus.Text=sheet is null?Ly("Подходящего текста нет.","No matching lyrics."):source+" · "+TimingText(sheet);
  }catch(OperationCanceledException) when(token.IsCancellationRequested){}catch(Exception ex){App.Log(ex);if(!token.IsCancellationRequested&&lyricOpen)LyricsStatus.Text=Ly("Не удалось подключиться к источникам.","Couldn't reach lyrics providers.");}
  finally{if(!token.IsCancellationRequested&&lyricOpen)LyricsFind.IsEnabled=lyricTrack is not null;}
 }
 async void LyricsSave_Click(object sender,RoutedEventArgs e)
 {
  var track=lyricTrack;var sheet=lyricSheet;if(track is null||sheet is null)return;
  var mode=preferences.LyricsStorage;if(track.CuePath is not null)mode="cache";
  if(mode=="tag" && audio.HasTrack && current?.Identity==track.Identity){LyricsStatus.Text=Ly("Останови трек перед записью в аудиофайл.","Stop the track before writing to the audio file.");return;}
  string? path=mode=="tag"?null:mode=="cache"?LyricSheet.Cache(track):(sheet.Ttml?Path.ChangeExtension(track.Path,".ttml"):LyricSheet.Sidecar(track,sheet.Timed));
  bool overwrite=path is not null&&File.Exists(path);
  if((mode=="tag"||overwrite)&&MessageBox.Show(this,mode=="tag"?Ly("Записать текст в тег аудиофайла? Существующий текст в теге будет заменён.","Write lyrics to the audio file and replace any existing lyrics tag?"):Ly("Заменить сохранённый текст?","Replace the saved lyrics?"),"D’AIR Pro",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
  LyricsSave.IsEnabled=false;
  try{
   await Task.Run(()=>{
    if(path is not null) LyricSheet.SaveText(path,sheet.Raw,overwrite);
    else{
     if(Path.GetExtension(track.Path).ToLowerInvariant() is not (".mp3" or ".flac" or ".m4a"))throw new NotSupportedException();
     using var file=TagLib.File.Create(track.Path);file.Tag.Lyrics=sheet.Raw;file.Save();
    }
   });
   if(lyricOpen&&lyricTrack==track)LyricsStatus.Text=mode=="cache"?Ly("Сохранено в базе D’AIR Pro.","Saved in D’AIR Pro."):mode=="tag"?Ly("Сохранено в теге.","Saved in audio tag."):Ly("Сохранено рядом с треком.","Saved beside the track.");
  }catch(NotSupportedException){if(lyricOpen&&lyricTrack==track)LyricsStatus.Text=Ly("Для этого формата выбери .lrc или базу D’AIR Pro.","Choose .lrc or D’AIR Pro storage for this format.");}
  catch(Exception ex){App.Log(ex);if(lyricOpen&&lyricTrack==track)LyricsStatus.Text=Ly("Не удалось сохранить текст.","Could not save lyrics.");}
  finally{if(lyricOpen&&lyricTrack==track)LyricsSave.IsEnabled=true;}
 }
 void DrawLyrics()
 {
  lyricViews.Clear();lyricWords.Clear();LyricsLines.Children.Clear();lyricActive=-1;lyricWordIndex=-2;lyricGoal=double.NaN;LyricsScroll.ScrollToTop();
  LyricsFind.IsEnabled=lyricTrack is not null;LyricsSave.IsEnabled=lyricSheet is {Rows.Length:>0};SetLrcBusy(lrcBusy);
  if(lyricSheet is not {} sheet)return;
  var font=new FontFamily(new Uri("pack://application:,,,/"),"./Assets/Lyrics/#Roboto, Segoe UI");
  foreach(var line in sheet.Rows){
   var text=new TextBlock{Text=line.Text,FontFamily=font,FontWeight=FontWeights.Bold,FontSize=28,LineHeight=34,TextWrapping=TextWrapping.Wrap,Opacity=sheet.Timed?.43:1};
   text.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
   var button=new Button{Content=text,HorizontalContentAlignment=HorizontalAlignment.Stretch,HorizontalAlignment=HorizontalAlignment.Stretch,Background=Brushes.Transparent,BorderThickness=new(0),Padding=new(4,4,4,7),Focusable=sheet.Timed};
   if(sheet.Timed)button.Click+=(_,_)=>{if(lyricTrack is not null&&current?.Identity==lyricTrack.Identity){lyricManualUntil=0;SafeSeek(line.At);}};
   else button.IsHitTestVisible=false;
   lyricViews.Add((button,text));lyricWords.Add(BuildWordRuns(text,line));LyricsLines.Children.Add(button);
  }
 }
 static (Run Text,LyricCue Cue)[] BuildWordRuns(TextBlock block,LyricRow line)
 {
  if(line.Cues is not {Length:>0} cues)return [];
  var clean=cues.Where(x=>x.Offset>=0&&x.Offset<line.Text.Length&&double.IsFinite(x.At))
   .GroupBy(x=>x.Offset).Select(g=>g.First()).OrderBy(x=>x.Offset).ToArray();
  if(clean.Length==0)return [];
  block.Inlines.Clear();int cursor=0;
  var parts=new List<(Run,LyricCue)>();
  for(int n=0;n<clean.Length;n++){
   var cue=clean[n];int limit=n+1<clean.Length?clean[n+1].Offset:line.Text.Length;
   int end=Math.Min(limit,cue.Offset+Math.Clamp(cue.Length??(limit-cue.Offset),0,limit-cue.Offset));
   if(end<=cue.Offset)continue;
   if(cue.Offset>cursor)block.Inlines.Add(new Run(line.Text[cursor..cue.Offset]));
   var run=new Run(line.Text[cue.Offset..end]);block.Inlines.Add(run);parts.Add((run,cue));cursor=end;
  }
  if(cursor<line.Text.Length)block.Inlines.Add(new Run(line.Text[cursor..]));
  return parts.ToArray();
 }
 internal static int KaraokeWordIndex(LyricCue[] cues,double time,double lineEnd)
 {
  for(int i=cues.Length-1;i>=0;i--){
   if(time<cues[i].At)continue;
   return time<WordEnd(cues[i],i+1<cues.Length?cues[i+1].At:lineEnd)?i:-1;
  }
  return -1;
 }
 static double WordEnd(LyricCue cue,double next)=>Math.Max(cue.At+.01,Math.Min(cue.End??next,next));
 void PaintWords(int row,double now,double lineEnd)
 {
  var words=lyricWords[row];int active=-1;
  for(int i=words.Length-1;i>=0;i--){
   if(now<words[i].Cue.At)continue;
   if(now<WordEnd(words[i].Cue,i+1<words.Length?words[i+1].Cue.At:lineEnd))active=i;
   break;
  }
  var ink=(TryFindResource("Ink") as SolidColorBrush)?.Color??Colors.White;
  var accent=SystemParameters.HighContrast?SystemColors.HotTrackColor:((TryFindResource("FocusInk") as SolidColorBrush)?.Color??Colors.LightSkyBlue);
  var dim=ink;dim.A=125;
  bool styleChanged=wordInk?.Color!=ink||wordAccent?.Color!=accent;
  if(styleChanged){wordInk=new(ink);wordAccent=new(accent);wordDim=new(dim);}
  if(styleChanged||active!=lyricWordIndex||active==-1){
   for(int i=0;i<words.Length;i++)words[i].Text.Foreground=i==active
    ?(LyricMotion?currentWordBrush:wordAccent):now>=words[i].Cue.At?wordInk:wordDim;
   lyricWordIndex=active;
  }
  if(active<0||!LyricMotion)return;
  var cue=words[active].Cue;
  double until=WordEnd(cue,active+1<words.Length?words[active+1].Cue.At:lineEnd);
  double phase=Math.Clamp((now-cue.At)/(until-cue.At),0,1);
  currentWordBrush.GradientStops[0].Color=accent;currentWordBrush.GradientStops[1].Color=dim;
  currentWordBrush.GradientStops[0].Offset=Math.Max(0,phase-.1);currentWordBrush.GradientStops[1].Offset=Math.Min(1,phase+.1);
 }
 void Lyrics_Render(object? sender,EventArgs e)
 {
  if(!lyricOpen)return;
  var track=current??(TrackGrid.SelectedItem as Track);
  if(!ReferenceEquals(lyricTrack,track)){ReadLyrics(track);return;}
  if(lyricSheet is not {Timed:true} sheet||track is null||current?.Identity!=track.Identity)return;
  double now=audio.Position;int index=sheet.At(now);
  if(index!=lyricActive){
   if(lyricActive>=0){var old=lyricViews[lyricActive].Text;old.BeginAnimation(OpacityProperty,null);old.Opacity=.43;old.SetResourceReference(TextBlock.ForegroundProperty,"Ink");foreach(var part in lyricWords[lyricActive])part.Text.ClearValue(TextElement.ForegroundProperty);}
   lyricGoal=double.NaN;lyricActive=index;lyricWordIndex=-2;
   if(index>=0&&lyricWords[index].Length>0)foreach(var part in lyricWords[index])part.Text.ClearValue(TextElement.ForegroundProperty);
   if(index>=0){
    var (row,label)=lyricViews[index];label.Opacity=1;
    if(LyricMotion){
     var slide=new TranslateTransform();label.RenderTransform=slide;
     slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(6,0,TimeSpan.FromMilliseconds(260)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
     label.BeginAnimation(OpacityProperty,new DoubleAnimation(.45,1,TimeSpan.FromMilliseconds(260)));
    }
    if(Environment.TickCount64>=lyricManualUntil&&row.IsArrangeValid)lyricGoal=Math.Clamp(row.TranslatePoint(new Point(),LyricsLines).Y-LyricsScroll.ViewportHeight*.36,0,LyricsScroll.ScrollableHeight);
   }
  }
  if(index>=0&&lyricWords[index].Length>0){
   double next=index+1<sheet.Rows.Length?sheet.Rows[index+1].At:Math.Max(sheet.Rows[index].At+1,audio.Duration);
   PaintWords(index,now,sheet.Rows[index].End??next);
  }
  double tick=Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
  if(double.IsFinite(lyricGoal)){
   double offset=LyricsScroll.VerticalOffset,delta=lyricGoal-offset;
   if(!LyricMotion||Math.Abs(delta)<.6){LyricsScroll.ScrollToVerticalOffset(lyricGoal);lyricGoal=double.NaN;}
   else LyricsScroll.ScrollToVerticalOffset(offset+delta*(1-Math.Exp(-Math.Clamp(tick-lyricTick,.008,.05)*14)));
  }
  lyricTick=tick;
 }
}
