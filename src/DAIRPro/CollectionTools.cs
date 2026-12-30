using System.Collections;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
namespace DAIRPro;

internal static class ChannelBalanceControl
{
 internal static double Normalize(double value)=>Math.Clamp(double.IsFinite(value)?value:0,-1,1);
 internal static string Label(double value){value=Normalize(value);return Math.Abs(value)<.0001?"По центру":$"{(value<0?"L":"R")} {Math.Abs(value):P0}";}
}

internal static class CollectionOrdering
{
 internal static readonly (string Id,string Name)[] Choices=[("manual","Порядок добавления / плейлиста"),("artist","По исполнителю"),("album","По альбому"),("year","По году · новые сначала"),("quality","По разрешению · высокое сначала")];
 internal static string Normalize(string? id)=>Choices.Any(c=>c.Id==id)?id!:"manual";
 static string Artist(Track t)=>string.IsNullOrWhiteSpace(t.AlbumArtist)?t.Artist:t.AlbumArtist;
 static int Number(int n)=>n>0?n:int.MaxValue;
 internal static List<Track> AlbumTracks(IEnumerable<Track> tracks)=>tracks.OrderBy(t=>Number(t.DiscNumber)).ThenBy(t=>Number(t.TrackNumber)).ThenBy(t=>t.Title,StringComparer.CurrentCultureIgnoreCase).ThenBy(t=>t.Path,StringComparer.OrdinalIgnoreCase).ToList();
 internal sealed class Comparer(string mode):IComparer
 {
  static int Text(string a,string b)=>StringComparer.CurrentCultureIgnoreCase.Compare(a,b);
  public int Compare(object? x,object? y)
  {
   if(x is not Track a || y is not Track b)return 0;
   int result=mode switch {"year"=>b.Year.CompareTo(a.Year),"quality"=>b.SampleRate.CompareTo(a.SampleRate),"album"=>Text(a.Album,b.Album),_=>Text(Artist(a),Artist(b))};
   if(result!=0)return result;
   if(mode=="quality" && (result=b.Bits.CompareTo(a.Bits))!=0)return result;
   if(mode!="artist" && (result=Text(Artist(a),Artist(b)))!=0)return result;
   if((result=Text(a.Album,b.Album))!=0)return result;
   if((result=Number(a.DiscNumber).CompareTo(Number(b.DiscNumber)))!=0)return result;
   if((result=Number(a.TrackNumber).CompareTo(Number(b.TrackNumber)))!=0)return result;
   if((result=Text(a.Title,b.Title))!=0)return result;
   return StringComparer.OrdinalIgnoreCase.Compare(a.Identity,b.Identity);
  }
 }
}

internal static class TrackPassport
{
 internal static string Read(Track track)
 {
  static string Db(double? value)=>value is double v?$"{v:+0.00;-0.00;0.00} дБ":"не указан";
  static string Peak(double? value)=>value is double v?v.ToString("0.######",CultureInfo.CurrentCulture):"не указан";
  var lines=new List<string>{track.Title,track.Artist,"Альбом: "+track.Album,"", "Формат: "+track.Format,"Разрешение: "+track.Resolution,"Каналы: "+track.Channels,"Длительность: "+track.Duration,Library.FileSizeLabel(track)};
  try
  {
   using var file=TagLib.File.Create(track.Path);
   lines.Add($"Битрейт: {file.Properties.AudioBitrate} кбит/с");
   lines.Add("Кодек: "+file.Properties.Description);
   lines.Add("Год: "+(file.Tag.Year>0?file.Tag.Year.ToString():"—"));
   static string Count(uint number,uint total)=>(number>0?number.ToString():"—")+(total>0?$" / {total}":"");
   lines.Add($"Диск: {Count(file.Tag.Disc,file.Tag.DiscCount)} · трек: {Count((uint)Math.Max(0,track.TrackNumber),file.Tag.TrackCount)}");
   lines.Add("Исполнитель альбома: "+string.Join(", ",file.Tag.AlbumArtists));
   lines.Add("Жанры: "+string.Join(", ",file.Tag.Genres));
   lines.Add("Композиторы: "+string.Join(", ",file.Tag.Composers));
   lines.Add("Комментарий: "+file.Tag.Comment);
   lines.Add("Типы тегов: "+file.TagTypes);
  }
  catch(Exception ex){lines.Add("Метаданные недоступны: "+ex.Message);}
  lines.AddRange(["","ReplayGain · теги","По треку: "+Db(track.ReplayGainTrackGain)+" · пик "+Peak(track.ReplayGainTrackPeak),"По альбому: "+Db(track.ReplayGainAlbumGain)+" · пик "+Peak(track.ReplayGainAlbumPeak)]);
  if(track.AnalyzedGain is not null || track.AnalyzedAlbumGain is not null)lines.AddRange(["Анализ D’AIR Pro · кэш · оценка true peak","По треку: "+Db(track.AnalyzedGain)+" · пик "+Peak(track.AnalyzedPeak),"По альбому: "+Db(track.AnalyzedAlbumGain)+" · пик "+Peak(track.AnalyzedAlbumPeak)]);
  if(track.AnalyzedLufs is double lufs){lines.Add(Localizer.Phrase("Цифровая громкость файла: ","File digital loudness: ")+lufs.ToString("0.0",CultureInfo.CurrentCulture)+" LUFS");if(track.AnalyzedAlbumLufs is double albumLufs)lines.Add(Localizer.Phrase("Альбом: ","Album: ")+albumLufs.ToString("0.0",CultureInfo.CurrentCulture)+" LUFS");lines.Add(Localizer.Phrase("LUFS — уровень записи, не громкость в ухе (дБ SPL).","LUFS measures the recording, not sound pressure at the ear (dB SPL)."));}
  if(track.CuePath is not null)lines.AddRange(["","CUE: "+track.CuePath,$"Фрагмент исходного файла: {Library.Time(track.StartSeconds)} — {Library.Time(track.EndSeconds??track.StartSeconds+track.DurationSeconds)}","Размер и битрейт относятся к исходному файлу."]);
  lines.AddRange(["","Файл: "+track.Path]);return string.Join(Environment.NewLine,lines);
 }
}

internal sealed class TrackPassportWindow:StudioDialog
{
 internal TrackPassportWindow(string text)
 {
  Title=Localizer.T("Паспорт трека — D’AIR Pro");Width=630;Height=670;MinWidth=420;MinHeight=400;
  Content=new TextBox{Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(22),Background=(Brush)FindResource("Bg"),BorderThickness=new Thickness(0),FontSize=13};
 }
}

public partial class MainWindow
{
 bool showingClip;
 void InitializeCollectionTools()
 {
  AddButton.ContextMenu.Items.Add(new Separator());AddButton.ContextMenu.Items.Add(CreateSortMenu());
  foreach(var target in new FrameworkElement[]{TrackGrid,AlbumList}){target.ContextMenu??=new ContextMenu();target.ContextMenu.Items.Add(new Separator());target.ContextMenu.Items.Add(CreateSortMenu());}
  ViewTitle.ContextMenu=new ContextMenu();ViewTitle.ContextMenu.Items.Add(CreateSortMenu());
  var coverMenu=new ContextMenu();var booklet=new MenuItem{Header=Localizer.T("Обложки и буклет…")};booklet.Click+=async(_,_)=>await OpenCoverAsync();coverMenu.Items.Add(booklet);var details=new MenuItem{Header=Localizer.T("Паспорт трека…")};details.Click+=async(_,_)=>{if(inspectorTrack is Track t)await ShowTrackPassportAsync(t);};coverMenu.Items.Add(details);coverMenu.Opened+=(_,_)=>{booklet.IsEnabled=details.IsEnabled=inspectorTrack is not null;};CoverImage.ContextMenu=coverMenu;
 }
 MenuItem CreateSortMenu()
 {
  var menu=new MenuItem{Header=Localizer.T("Сортировка коллекции")};
  foreach(var choice in CollectionOrdering.Choices){var item=new MenuItem{Header=choice.Name,Tag=choice.Id,IsCheckable=true};item.Click+=(_,_)=>{preferences.CollectionSort=choice.Id;ApplyCollectionSort();};menu.Items.Add(item);}
  menu.SubmenuOpened+=(_,_)=>{foreach(var item in menu.Items.OfType<MenuItem>())item.IsChecked=(string)item.Tag==CollectionOrdering.Normalize(preferences.CollectionSort);};return menu;
 }
 internal void ApplyCollectionSort(bool save=true)
 {
  preferences.CollectionSort=CollectionOrdering.Normalize(preferences.CollectionSort);
  if(view is ListCollectionView list){list.CustomSort=preferences.CollectionSort=="manual"?null:new CollectionOrdering.Comparer(preferences.CollectionSort);UpdateCounts();}
  // Reordering a view must not interrupt playback or discard an explicit queue.
  if(save)SavePreferences();
 }
 async Task ShowTrackPassportAsync(Track track)
 {
  try{string text=await Task.Run(()=>TrackPassport.Read(track));if(!closing)new TrackPassportWindow(text){Owner=UtilityOwner}.Show();}
  catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.T("Не удалось открыть подробности: ")+ex.Message;}
 }
 void RefreshClipIndicator(){bool active=audio.IsPlaying && audio.RecentClipping;if(active==showingClip)return;showingClip=active;UpdateOutputLabels();}
 internal static string ClipStatus(string text,bool clipping)=>clipping?"⚠ Перегрузка · снизь усиление"+Environment.NewLine+text:text;
}
