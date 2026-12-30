using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;

internal sealed class LrcLibraryWindow:StudioDialog
{
 readonly Track[] tracks;
 CancellationTokenSource? active;bool closeWhenDone;
 readonly TextBlock info=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,14)};
 internal readonly Button StartButton=new(){Padding=new(12,7,12,7)};
 internal readonly Button PauseButton=new(){Padding=new(12,7,12,7),Margin=new(8,0,0,0),IsEnabled=false};
 internal LrcExchange.Summary? Result{get;private set;}
 internal bool Busy=>active is not null;
 static string L(string ru,string en)=>Localizer.Phrase(ru,en);
 internal LrcLibraryWindow(Track[] library)
 {
  tracks=library;Title=L("Экспорт библиотеки в .lrc","Export library to LRC");Width=520;Height=315;MinWidth=420;MinHeight=265;
  var body=new StackPanel{Margin=new(20)};
  body.Children.Add(new TextBlock{Text=L("Только локальные синхронные тексты","Local synchronized lyrics only"),FontSize=18,Margin=new(0,0,0,8)});
  body.Children.Add(new TextBlock{Text=L("Создаёт .lrc рядом с треками из уже сохранённых текстов. Существующие .lrc, общие CUE-файлы и совпадающие имена пропускаются. Теги и аудиофайлы не изменяются. TTML остаётся на месте: LRC передаёт начала строк и слов, но не все паузы. Запросов в интернет нет.","Creates LRC files beside tracks from already saved lyrics. Existing LRC, shared CUE files and conflicting names are skipped. Audio and tags remain unchanged. TTML stays intact: LRC retains row and word starts but not all gaps. No internet requests."),TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,12)});
  StartButton.Content=L("Экспортировать .lrc","Export LRC");PauseButton.Content=L("Остановить","Stop");var buttons=new WrapPanel{Margin=new(0,0,0,12)};
  buttons.Children.Add(StartButton);buttons.Children.Add(PauseButton);body.Children.Add(buttons);body.Children.Add(info);
  info.Text=L("Треков в библиотеке: ","Tracks in library: ")+tracks.Length;Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  StartButton.Click+=async(_,_)=>await Export();PauseButton.Click+=(_,_)=>active?.Cancel();
  Closing+=(_,e)=>{if(active is not null){e.Cancel=true;closeWhenDone=true;active.Cancel();}};
 }
 async Task Export()
 {
  if(active is not null)return;
  active=new();var token=active.Token;StartButton.IsEnabled=false;PauseButton.IsEnabled=true;Result=null;
  try{var progress=new Progress<string>(v=>info.Text=v);Result=await Task.Run(()=>LrcExchange.ExportLibrary(tracks,progress,token));info.Text=Result.Text;}
  catch(OperationCanceledException){info.Text=L("Остановлено. Созданные файлы сохранены.","Stopped. Created files are kept.");}
  catch(Exception ex){App.Log(ex);info.Text=L("Не удалось завершить экспорт.","Could not finish export.");}
  finally{active.Dispose();active=null;StartButton.IsEnabled=true;PauseButton.IsEnabled=false;if(closeWhenDone)Close();}
 }
}
