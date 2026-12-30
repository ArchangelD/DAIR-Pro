using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;

internal sealed class OfflineLyricsWindow:StudioDialog
{
 internal bool IsBusy=>stop!=null;
 bool ending;readonly Button background=new(){Content="В фон"};
 internal void EndSession(){ending=true;stop?.Cancel();Close();}
 readonly Button recover=new(){Content="Найти тексты для пропущенных"};readonly TextBox contact=new();readonly Button start=new(){Content="Начать / продолжить"},pause=new(){Content="Пауза",IsEnabled=false};readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap};CancellationTokenSource? stop;
 internal async Task VerifyBackgroundFlow(Track synthetic,MainWindow main){
  var began=new TaskCompletionSource<bool>();var release=new TaskCompletionSource<bool>();int calls=0;
  var test=new OfflineLyricsWindow(()=>[synthetic],async (t,id,ct)=>{calls++;began.TrySetResult(true);await release.Task.WaitAsync(ct);return null;},TimeSpan.Zero){Owner=main};
  try{test.Show();test.contact.Text="https://example.org/project";test.recover.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   await began.Task.WaitAsync(TimeSpan.FromSeconds(8));test.background.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(test.IsVisible||!main.IsEnabled||test.stop is null)throw new Exception("Background locked player or canceled queue");
   test.Show();if(test.start.IsEnabled||calls!=1)throw new Exception("Reopen started a second queue");
   test.pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));for(int n=0;n<60&&test.stop!=null;n++)await Task.Delay(20);
   if(test.stop!=null||!test.start.IsEnabled)throw new Exception("Could not pause from reopened progress");
  }finally{release.TrySetResult(true);test.EndSession();}
 }
 internal bool VerifyEmptyStart(){start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return stop==null && status.Text.Contains("HTTPS");}
 internal OfflineLyricsWindow(Track[] tracks):this(()=>tracks){}
 internal OfflineLyricsWindow(Func<Track[]> getTracks,Func<Track,string,CancellationToken,Task<LyricSheet?>>? lookup=null,TimeSpan? spacing=null){
  var tracks=getTracks();
  Title="Синхронные тексты для офлайна · D’AIR Pro";Width=540;Height=360;MinHeight=310;MinWidth=420;WindowStartupLocation=WindowStartupLocation.CenterOwner;
  var panel=new StackPanel{Margin=new Thickness(20)};Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  void Note(string s)=>panel.Children.Add(new TextBlock{Text=s,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,7)});
  Note($"Треков в библиотеке: {tracks.Length}. Проверенные тексты останутся в базе плеера. Аудиофайлы и теги не изменяются.");
  Note("Только после запуска LRCLIB получит название, исполнителя, альбом и длительность одной записи за запрос. Публичная ссылка проекта или контактный email ниже будет передан LRCLIB в заголовке запроса. Не указывайте приватный контакт, если не хотите им делиться.");
  panel.Children.Add(contact);var buttons=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,10,0,10)};buttons.Children.Add(start);buttons.Children.Add(pause);buttons.Children.Add(background);background.Click+=(_,_)=>{Hide();Owner?.Activate();};panel.Children.Add(buttons);panel.Children.Add(recover);Note("Для треков без текста: сначала ищем точную версию с метками, затем без синхронизации.");panel.Children.Add(status);
  status.Text="«В фон» продолжает загрузку. Вернуться: Настройки → Тексты песен → Скачать. Крестик и выход из D’AIR Pro ставят её на паузу.";
  pause.Click+=(_,_)=>stop?.Cancel();Closing+=(_,e)=>{stop?.Cancel();if(!ending&&stop!=null){e.Cancel=true;Hide();}else if(!ending&&Owner is MainWindow){e.Cancel=true;Hide();}};
  start.Click+=async(_,_)=>await Begin(false);recover.Click+=async(_,_)=>await Begin(true);async Task Begin(bool recovery){
   var id=contact.Text.Trim();if(!BulkLyrics.ValidContact(id)){status.Text="Введите публичный HTTPS-адрес страницы проекта или контактный email.";return;}
   if(stop!=null)return;stop=new();tracks=getTracks();var token=stop.Token;start.IsEnabled=recover.IsEnabled=false;contact.IsEnabled=false;pause.IsEnabled=true;
   try{var progress=new Progress<string>(v=>status.Text=v);var message=await Task.Run(()=>BulkLyrics.Run(tracks,id,lookup??BulkLyrics.Fetch,spacing??TimeSpan.FromSeconds(4),progress,token,recovery));status.Text=message;}
   catch(OperationCanceledException){status.Text="На паузе. Уже обработанные результаты сохранены.";}
   catch(Exception ex){App.Log(ex);status.Text="Не удалось сохранить прогресс. Проверьте доступ к папке данных.";}
   finally{stop.Dispose();stop=null;start.IsEnabled=recover.IsEnabled=true;contact.IsEnabled=true;pause.IsEnabled=false;}
  }
 }
}
internal static class BulkLyrics
{
 static readonly HttpClient Client=new(){Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=2*1024*1024};
 internal static bool ValidContact(string s)=>s.Length is >2 and <=220&&s.All(c=>c>=33&&c<=126&&c!='('&&c!=')')&&
  ((Uri.TryCreate(s,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.Host.Contains('.')&&u.UserInfo==""&&u.Query==""&&u.Fragment=="")||
  (MailAddress.TryCreate(s,out var mail)&&mail.Address==s&&mail.Host.Contains('.')));
 internal sealed class SlowDown(TimeSpan delay):Exception{internal TimeSpan Delay=>delay;}
 internal static async Task<LyricSheet?> Fetch(Track t,string id,CancellationToken token){
  var q="track_name="+Uri.EscapeDataString(t.Title)+"&artist_name="+Uri.EscapeDataString(t.Artist);
  if(!string.IsNullOrWhiteSpace(t.Album))q+="&album_name="+Uri.EscapeDataString(t.Album);
  q+="&duration="+Math.Round(t.DurationSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
  using var req=new HttpRequestMessage(HttpMethod.Get,"https://lrclib.net/api/search?"+q);req.Headers.UserAgent.ParseAdd($"DAIRPro/{App.VersionLabel.TrimStart('v')} ({id})");
  using var res=await Client.SendAsync(req,token);if((int)res.StatusCode==429||(int)res.StatusCode>=500){var retry=res.Headers.RetryAfter;var delay=retry?.Delta??(retry?.Date-DateTimeOffset.UtcNow)??TimeSpan.FromMinutes(1);throw new SlowDown(delay<TimeSpan.FromSeconds(10)?TimeSpan.FromSeconds(10):delay);}
  if(res.StatusCode==HttpStatusCode.NotFound)return null;res.EnsureSuccessStatusCode();using var doc=JsonDocument.Parse(await res.Content.ReadAsStringAsync(token));
  if(doc.RootElement.ValueKind!=JsonValueKind.Array)throw new InvalidDataException("Invalid catalog response");
  return Best(t,doc.RootElement);
 }
 internal static LyricSheet? Best(Track t,JsonElement records){
  LyricSheet? best=null;
  foreach(var rec in records.EnumerateArray()){
   if(!LyricSheet.Matches(t,rec))continue;
   var candidate=LyricSheet.FromRecord(rec,["syncedLyrics","plainLyrics"]);
   if(candidate!=null&&(best==null||candidate.Timing>best.Timing))best=candidate;
   if(best?.Timing==2)break;
  }
  return best;
 }
 internal static async Task<string> Run(Track[] tracks,string id,Func<Track,string,CancellationToken,Task<LyricSheet?>> fetch,TimeSpan interval,IProgress<string> progress,CancellationToken token,bool recovery=false){
  if(!ValidContact(id))throw new ArgumentException(nameof(id));string dir=Path.Combine(App.DataDirectory,"Lyrics");Directory.CreateDirectory(dir);
  var journal=Path.Combine(dir,recovery?"offline-recovery.tsv":"offline-progress.tsv");var cooldown=Path.Combine(dir,"offline-retry.txt");var misses=new HashSet<string>();
  if(File.Exists(journal))foreach(var line in File.ReadLines(journal)){var parts=line.Split(' ');if(parts.Length==2&&long.TryParse(parts[1],out var tick)&&tick>=DateTime.UtcNow.AddDays(-7).Ticks)misses.Add(parts[0]);}
  int i=0,local=0,found=0,plain=0,missing=0,errors=0;string Summary()=>$"{i}/{tracks.Length} · уже есть: {local} · с метками: {found} · без синхронизации: {plain} · не найдено: {missing} · ошибки: {errors}";
  DateTime allow=DateTime.MinValue;if(File.Exists(cooldown)&&long.TryParse(File.ReadAllText(cooldown),out long until)&&until>=0&&until<=DateTime.MaxValue.Ticks)allow=new DateTime(until,DateTimeKind.Utc);
  foreach(var t in tracks){
   token.ThrowIfCancellationRequested();var existing=LyricSheet.Load(t);if(existing!=null&&(recovery||existing.Timed)){local++;i++;if(i%20==0)progress.Report(Summary());continue;}
   var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|",t.Identity,t.Artist,t.Title,t.Album,t.DurationSeconds.ToString("R",System.Globalization.CultureInfo.InvariantCulture)))));
   if(misses.Contains(hash)||string.IsNullOrWhiteSpace(t.Artist)||string.IsNullOrWhiteSpace(t.Title)||!(t.DurationSeconds>0)){missing++;i++;continue;}
   var remaining=allow-DateTime.UtcNow;if(remaining>TimeSpan.Zero){progress.Report("Ожидание лимита LRCLIB · "+Summary());while((remaining=allow-DateTime.UtcNow)>TimeSpan.Zero)await Task.Delay(remaining<TimeSpan.FromMinutes(1)?remaining:TimeSpan.FromMinutes(1),token);}
   progress.Report("Проверка · "+Summary());
   try{
    allow=DateTime.UtcNow+interval;File.WriteAllText(cooldown,allow.Ticks.ToString());
    var s=await fetch(t,id,token);token.ThrowIfCancellationRequested();
    if(s is {Timed:true}){var path=LyricSheet.Cache(t);if(LyricSheet.Load(t) is not {Timed:true})LyricSheet.SaveText(path,s.Raw,File.Exists(path));found++;}
    else if(recovery && s is {Timed:false} && s.Rows.Length>0){if(LyricSheet.Load(t)==null)LyricSheet.SaveText(LyricSheet.Cache(t),s.Raw,false);plain++;}
    else{File.AppendAllText(journal,hash+" "+DateTime.UtcNow.Ticks+Environment.NewLine);misses.Add(hash);missing++;}
   }catch(SlowDown wait){errors++;allow=DateTime.UtcNow+wait.Delay;File.WriteAllText(cooldown,allow.Ticks.ToString());return $"Пауза по ответу LRCLIB до {allow.ToLocalTime():g}. Нажмите «Продолжить» позже. "+Summary();}
   catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
   catch(Exception ex)when(ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException){errors++;return "Пауза: источник недоступен. Нажмите «Продолжить» позже. "+Summary();}
   i++;progress.Report(Summary());
  }
  return "Готово · "+Summary();
 }
}
