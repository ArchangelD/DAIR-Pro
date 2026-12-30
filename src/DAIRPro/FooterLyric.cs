using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace DAIRPro;

public partial class MainWindow
{
 Track? footerLyricTrack;LyricSheet? footerSheet;
 int footerLine=-2,footerWord=-2,footerGeneration;
 string footerMessage="";CancellationTokenSource? footerFetch;
 readonly Dictionary<string,DateTime> footerMisses=new();
 Func<Track,CancellationToken,Task<(LyricSheet? Sheet,string Source)>> footerLookup=LyricSheet.FindWithFallback;
 bool footerRendering;
 void SetFooterFrames(bool on){if(on==footerRendering)return;footerRendering=on;if(on)CompositionTarget.Rendering+=FooterFrame;else CompositionTarget.Rendering-=FooterFrame;}
 void FooterFrame(object? sender,EventArgs e){if(closing||!IsVisible||!audio.IsPlaying||seeking){SetFooterFrames(false);return;}PaintFooterLyric(audio.Position);}
 static void FadeLine(CompactLyricVisual v,bool incoming,bool motion){
  v.BeginAnimation(OpacityProperty,null);v.Opacity=incoming?1:0;var tr=new TranslateTransform();v.RenderTransform=tr;if(!motion)return;
  var ease=new CubicEase{EasingMode=EasingMode.EaseOut};double h=Math.Max(14,v.ActualHeight)/3;
  tr.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(incoming?h:0,incoming?0:-h,TimeSpan.FromMilliseconds(incoming?260:200)){EasingFunction=ease});
  v.BeginAnimation(OpacityProperty,new DoubleAnimation(incoming?0:1,incoming?1:0,TimeSpan.FromMilliseconds(incoming?260:170)){EasingFunction=ease});
 }
 void FooterLyric_Click(object sender,RoutedEventArgs e){if(!lyricOpen)Lyrics_Click(FooterLyricButton,e);else LyricsClose.Focus();}
 void RefreshFooterLyric(Track? t,double now){
  if(footerLyricTrack?.Identity!=t?.Identity){
   footerFetch?.Cancel();footerFetch?.Dispose();footerFetch=null;footerMessage=Ly("Читаю текст…","Reading lyrics…");int generation=++footerGeneration;footerLyricTrack=t;footerSheet=null;footerLine=-2;PaintFooterLyric(now);
   if(t!=null){footerFetch=new();ReadFooterLyric(t,generation,footerFetch.Token);}
  }
  PaintFooterLyric(now);SetFooterFrames(!closing&&IsVisible&&audio.IsPlaying&&!seeking&&footerSheet?.Timed==true);
 }
 async void ReadFooterLyric(Track track,int generation,CancellationToken token){
  bool Stale()=>token.IsCancellationRequested||generation!=footerGeneration||closing;
  void Show(LyricSheet? sheet,string message){footerSheet=sheet;if(sheet!=null&&lyricOpen&&lyricTrack?.Identity==track.Identity&&lyricSheet==null){lyricSheet=sheet;DrawLyrics();LyricsStatus.Text=TimingText(sheet);}footerMessage=message;footerLine=-2;PaintFooterLyric(audio.Position);}
  try{
   var sheet=await Task.Run(()=>LyricSheet.Load(track),token);if(Stale())return;
   if(sheet==null&&preferences.AutoFindLyrics&&(!footerMisses.TryGetValue(track.Identity,out var missed)||DateTime.UtcNow-missed>TimeSpan.FromMinutes(10))){
    Show(null,Ly("Ищу текст…","Finding lyrics…"));await Task.Delay(350,token);
    (sheet,_)=await footerLookup(track,token);if(Stale())return;
    if(sheet!=null){try{if(!System.IO.File.Exists(LyricSheet.Cache(track)))LyricSheet.SaveText(LyricSheet.Cache(track),sheet.Raw,false);}catch(System.IO.IOException){}catch(UnauthorizedAccessException){}}
    else{if(footerMisses.Count>=128)footerMisses.Clear();footerMisses[track.Identity]=DateTime.UtcNow;}
   }
   Show(sheet,sheet==null?(preferences.AutoFindLyrics?Ly("Текст не найден ›","Lyrics not found ›"):Ly("Нет локального текста ›","No local lyrics ›")):sheet.Timed?Ly("Ожидание строки…","Waiting for lyrics…"):Ly("Текст без синхронизации ›","Unsynced lyrics ›"));
  }catch(OperationCanceledException) when(token.IsCancellationRequested){}catch(Exception ex){if(!Stale()){App.Log(ex);Show(null,Ly("Не удалось загрузить текст ›","Could not load lyrics ›"));}}
 }
 void UpdateFooterLyricSpacing(bool compact){double inset=footerLyricTrack is null?0:8;FooterLyricButton.Margin=new Thickness(0,inset,0,0);TransportPanel.RowDefinitions[1].Height=new GridLength((compact?10:12)-inset);}
 void PaintFooterLyric(double now){
  if(FooterLyricText==null)return;
  int i=footerSheet?.At(now)??-1;
  if(i>=0&&footerSheet!.Rows[i].End is double end&&now>=end){
   // Hold a short, silent gap dimmed; never carry a lyric through an instrumental.
   if(i+1>=footerSheet.Rows.Length||footerSheet.Rows[i+1].At-end>.65)i=-1;
  }
  if(i!=footerLine){
   var transition=footerLine>=0&&i>=0;FooterOldLyric.CopyFrom(FooterLyricText);
   footerLine=i;
   bool hasContent=footerSheet is {Timed:true,Rows.Length:>0};
   FooterLyricButton.Visibility=footerLyricTrack is null?Visibility.Collapsed:hasContent?Visibility.Visible:Visibility.Hidden;
   TransportPanel.RowDefinitions[2].Height=new GridLength(footerLyricTrack is null?43:34);UpdateFooterLyricSpacing(Grid.GetRow(TransportPanel)==1);
   var row=i<0?null:footerSheet!.Rows[i];
   FooterLyricText.SetRow(row,row?.Text??"",i<0?0:row!.End??(i+1<footerSheet!.Rows.Length?footerSheet.Rows[i+1].At:footerLyricTrack!.DurationSeconds));
   FooterLyricButton.ToolTip=row?.Text??Ly("Открыть текст песни","Open lyrics");
   FadeLine(FooterOldLyric,false,transition&&LyricMotion);FadeLine(FooterLyricText,true,transition&&LyricMotion);
  }
  FooterLyricText.SetTime(now);footerWord=FooterLyricText.Word;
 }
}
