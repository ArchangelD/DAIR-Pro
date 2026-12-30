using Microsoft.Win32;
using System.IO;
using System.Windows;
namespace DAIRPro;

public partial class MainWindow
{
 bool lrcBusy;
 // Dialogs stay native, with replacement confirmation defaulting to No.
 internal Func<Track,string?>? ChooseLrcForTest;
 internal Func<string,bool>? ConfirmLrcForTest;
 string? PickLrc(Track t)
 {
  if(ChooseLrcForTest is not null)return ChooseLrcForTest(t);
  var picker=new OpenFileDialog{Title=Ly("Выбрать файл LRC","Choose LRC file"),Filter="LRC (*.lrc)|*.lrc",DefaultExt=".lrc",CheckFileExists=true,Multiselect=false,InitialDirectory=Path.GetDirectoryName(t.Path)};
  return picker.ShowDialog(this)==true?picker.FileName:null;
 }
 bool ConfirmLrc(string path)=>ConfirmLrcForTest?.Invoke(path)??MessageBox.Show(this,
  Ly("Файл .lrc уже есть. Заменить его?\n\n","An .lrc file already exists. Replace it?\n\n")+path,
  "D’AIR Pro",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
 string? LrcTarget(Track track)
 {
  string? reason=LrcExchange.Reason(track,tracks);
  if(reason is null)return LrcExchange.Target(track);
  LyricsStatus.Text=reason switch{
   "cue"=>Ly("CUE использует общий аудиофайл. Для отдельных треков сохраняй текст в базе.","CUE tracks share an audio file. Save their lyrics in the library cache."),
   "shared"=>Ly("Несколько записей имеют одинаковое имя файла .lrc. Сохрани текст в базе.","Several recordings share the same .lrc filename. Save lyrics in the library cache."),
   _=>Ly("Аудиофайл недоступен.","Audio file unavailable.")
  };
  return null;
 }
 void SetLrcBusy(bool busy)
 {
  lrcBusy=busy;
  LyricsImport.IsEnabled=!busy&&lyricTrack is not null;
  LyricsExport.IsEnabled=!busy&&lyricTrack is not null&&lyricSheet is {Timed:true,Rows.Length:>0};
 }
 bool SameLyricTrack(Track t)=>lyricOpen&&lyricTrack?.Identity==t.Identity;
 async void LyricsImport_Click(object sender,RoutedEventArgs e)
 {
  if(lrcBusy||lyricTrack is not {} track)return;
  string? target;
  try{target=LrcTarget(track);if(target is null)return;}catch(Exception ex){App.Log(ex);LyricsStatus.Text=Ly("Не удалось определить путь .lrc.","Could not determine LRC path.");return;}
  string? selected=PickLrc(track);if(selected is null)return;
  SetLrcBusy(true);
  try{
   var imported=await Task.Run(()=>LrcExchange.Import(selected));
   if(!SameLyricTrack(track))return;
   bool overwrite=File.Exists(target);
   if(!LrcExchange.IsSame(target,imported.Raw)){
    if(overwrite&&!ConfirmLrc(target))return;
    await Task.Run(()=>LrcExchange.Save(target,imported.Raw,overwrite));
   }
   // Re-read local sources: a more precise existing TTML may retain priority.
   CancelLyricLoad();
   var loaded=await Task.Run(()=>LyricSheet.Load(track));
   if(SameLyricTrack(track)){
    lyricSheet=loaded??imported;DrawLyrics();
    LyricsStatus.Text=Ly("Файл .lrc сохранён рядом с треком.","LRC saved beside the track.")+" · "+TimingText(lyricSheet);
    if(loaded?.Timing>imported.Timing)LyricsStatus.Text+=Ly(" · отображается более точный местный текст"," · showing more precise local lyrics");
   }
   if(footerLyricTrack?.Identity==track.Identity){
    footerFetch?.Cancel();footerGeneration++;footerSheet=loaded??imported;footerMessage="";footerLine=-2;PaintFooterLyric(audio.Position);
   }
  }catch(InvalidDataException){if(SameLyricTrack(track))LyricsStatus.Text=Ly("В файле нет корректных синхронных строк LRC или он слишком большой.","The file has no valid synchronized LRC lines or is too large.");}
  catch(Exception ex){App.Log(ex);if(SameLyricTrack(track))LyricsStatus.Text=Ly("Не удалось импортировать .lrc. Проверь доступ к папке.","Could not import LRC. Check folder access.");}
  finally{SetLrcBusy(false);}
 }
 async void LyricsExport_Click(object sender,RoutedEventArgs e)
 {
  if(lrcBusy||lyricTrack is not {} track||lyricSheet is not {Timed:true,Rows.Length:>0} sheet)return;
  string? target;
  try{target=LrcTarget(track);if(target is null)return;}catch(Exception ex){App.Log(ex);LyricsStatus.Text=Ly("Не удалось определить путь .lrc.","Could not determine LRC path.");return;}
  SetLrcBusy(true);
  try{
   string raw=await Task.Run(()=>LrcExchange.ExportText(sheet));
   if(!SameLyricTrack(track))return;
   bool overwrite=File.Exists(target);
   if(!LrcExchange.IsSame(target,raw)){
    if(overwrite&&!ConfirmLrc(target))return;
    await Task.Run(()=>LrcExchange.Save(target,raw,overwrite));
   }
   if(SameLyricTrack(track))LyricsStatus.Text=Ly("Файл .lrc сохранён рядом с треком.","LRC saved beside the track.")+
    (sheet.Ttml?Ly(" · TTML остаётся без изменений; LRC сохраняет начала строк и слов, но не все паузы."," · TTML is unchanged; LRC retains row and word starts but not all gaps."):"");
  }catch(Exception ex){App.Log(ex);if(SameLyricTrack(track))LyricsStatus.Text=Ly("Не удалось экспортировать .lrc. Проверь доступ к папке.","Could not export LRC. Check folder access.");}
  finally{SetLrcBusy(false);}
 }
}
