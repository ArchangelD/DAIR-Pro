using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace DAIRPro;
internal enum ReleaseCheckState { Unconfigured, SeparateEdition, Unavailable, NoStableRelease, Unverified, Current, Available }
internal sealed record ReleaseCheckResult(ReleaseCheckState State,Version? Version=null,string Notes="",Uri? Page=null,SignedReleaseV2? SignedOffer=null);
internal static class ReleaseUpdates
{
 const int Limit=512*1024;
 internal const string ConfigName="UpdateChannel.json";
 internal static bool SupportsGithub(string edition)=>edition=="public";
 internal static bool SupportsAutomaticInstallation=>false;
 internal static string? ReadRepository(string directory)
 {
  try
  {
   var path=Path.Combine(directory,ConfigName);
   if(!File.Exists(path))return null;
   using var json=JsonDocument.Parse(LocalUpdates.Small(path,4096));
   var r=json.RootElement;
   if(r.ValueKind!=JsonValueKind.Object||!r.TryGetProperty("edition",out var edition)||edition.GetString()!="public"||!r.TryGetProperty("repository",out var repo))return null;
   var value=repo.GetString();return ValidRepository(value)?value:null;
  }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or InvalidDataException){return null;}
 }
 internal static bool ValidRepository(string? value)=>value is not null&&Regex.IsMatch(value,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9._-]{0,99}\z",RegexOptions.CultureInvariant)&&!value.EndsWith(".git",StringComparison.OrdinalIgnoreCase);
 static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false}){Timeout=TimeSpan.FromSeconds(10)};
 internal static async Task<ReleaseCheckResult> CheckInstalledAsync(CancellationToken token)
 {
  string? repo=ReadRepository(AppContext.BaseDirectory);using var trust=ProductionUpdateTrust.Open(repo,BuildFlavor.Id);
  return await CheckAsync(Client,repo,BuildFlavor.Id,typeof(App).Assembly.GetName().Version!,token,trust).ConfigureAwait(false);
 }
 internal static async Task<ReleaseCheckResult> CheckAsync(HttpClient client,string? repository,string edition,Version current,CancellationToken cancel,RSA? signedTrust=null)
 {
  if(!SupportsGithub(edition))return new(ReleaseCheckState.SeparateEdition);
  if(!ValidRepository(repository))return new(ReleaseCheckState.Unconfigured);
  using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);timeout.CancelAfter(TimeSpan.FromSeconds(10));
  try
  {
   using var request=new HttpRequestMessage(HttpMethod.Get,$"https://api.github.com/repos/{repository}/releases/latest");
   request.Headers.UserAgent.ParseAdd("DAIRPro-ReleaseCheck/1.0");request.Headers.Accept.ParseAdd("application/vnd.github+json");request.Headers.Add("X-GitHub-Api-Version","2022-11-28");
   using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false);
   if(response.StatusCode==HttpStatusCode.NotFound)return new(ReleaseCheckState.NoStableRelease);
   if(!response.IsSuccessStatusCode||response.Content.Headers.ContentLength>Limit)return new(ReleaseCheckState.Unavailable);
   using var stream=await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);using var buffer=new MemoryStream();var bytes=new byte[8192];
   while(true){int n=await stream.ReadAsync(bytes.AsMemory(),timeout.Token).ConfigureAwait(false);if(n==0)break;if(buffer.Length+n>Limit)return new(ReleaseCheckState.Unavailable);buffer.Write(bytes,0,n);}
   using var json=JsonDocument.Parse(buffer.ToArray());var r=json.RootElement;
   if(r.ValueKind!=JsonValueKind.Object||!r.TryGetProperty("draft",out var draft)||draft.ValueKind!=JsonValueKind.False||!r.TryGetProperty("prerelease",out var pre)||pre.ValueKind!=JsonValueKind.False)return new(ReleaseCheckState.NoStableRelease);
   if(!r.TryGetProperty("tag_name",out var tag)||tag.ValueKind!=JsonValueKind.String)return new(ReleaseCheckState.NoStableRelease);
   string label=tag.GetString()??"",version=label.StartsWith("v",StringComparison.Ordinal)?label[1..]:label;
   if(!Version.TryParse(version,out var next)||next.Build<0||next.Revision!=-1||next.ToString(3)!=version)return new(ReleaseCheckState.NoStableRelease);
   string expected=$"DAIRPro-Public-{next}-Setup.exe";
   if(!r.TryGetProperty("assets",out var assets)||assets.ValueKind!=JsonValueKind.Array||!assets.EnumerateArray().Any(a=>a.ValueKind==JsonValueKind.Object&&a.TryGetProperty("name",out var name)&&name.ValueKind==JsonValueKind.String&&name.GetString()==expected&&a.TryGetProperty("state",out var state)&&state.ValueKind==JsonValueKind.String&&state.GetString()=="uploaded"))return new(ReleaseCheckState.NoStableRelease);
   if(next<=new Version(current.Major,current.Minor,Math.Max(0,current.Build)))return new(ReleaseCheckState.Current,next);
   SignedReleaseV2? verified=null;
   if(signedTrust is not null)
   {
    bool Has(string filename)=>assets.EnumerateArray().Count(a=>a.ValueKind==JsonValueKind.Object&&a.TryGetProperty("name",out var name)&&name.ValueKind==JsonValueKind.String&&name.GetString()==filename&&a.TryGetProperty("state",out var state)&&state.ValueKind==JsonValueKind.String&&state.GetString()=="uploaded")==1;
    if(!Has(SignedReleaseV2.ArchiveName(edition,next))||!Has(SignedReleaseV2.ManifestName(edition,next)))return new(ReleaseCheckState.Unverified,next);
    try{verified=await SignedGitHubUpdateV2.VerifyOfferAsync(client,repository!,label,edition,current,next,signedTrust,timeout.Token).ConfigureAwait(false);}
    catch(Exception e)when(e is HttpRequestException or IOException or InvalidOperationException or CryptographicException or FormatException or OperationCanceledException or InvalidDataException){return new(ReleaseCheckState.Unverified,next);}
   }
   string notes=r.TryGetProperty("body",out var body)&&body.ValueKind==JsonValueKind.String?body.GetString()??"":"";
   if(notes.Length>24000)notes=notes[..24000]+"\n…";
   notes=new string(notes.Where(c=>!char.IsControl(c)||c is '\r' or '\n' or '\t').ToArray());
   return new(ReleaseCheckState.Available,next,notes,new Uri($"https://github.com/{repository}/releases/tag/{label}"),verified);
  }
  catch(Exception e)when(e is HttpRequestException or IOException or JsonException or InvalidOperationException or OperationCanceledException or FormatException){return new(ReleaseCheckState.Unavailable);}
 }
 internal static string Describe(ReleaseCheckResult result)=>result.State switch
 {
  ReleaseCheckState.Unconfigured=>Localizer.Phrase("Канал GitHub пока не настроен. После публикации разработчик подключит официальный репозиторий.","GitHub channel is not configured yet. The developer will connect the official repository after publication."),
  ReleaseCheckState.SeparateEdition=>Localizer.Phrase("Эта редакция обновляется отдельно вручную. Публичный канал не используется.","This edition is updated separately, manually. The public channel is not used."),
  ReleaseCheckState.Unavailable=>Localizer.Phrase("Не удалось проверить обновления. Проверьте подключение к интернету и попробуйте позже.","Could not check for updates. Check your internet connection and try again later."),
  ReleaseCheckState.NoStableRelease=>Localizer.Phrase("В официальном канале пока нет стабильного установщика для этой редакции.","The official channel has no stable installer for this edition yet."),
  ReleaseCheckState.Unverified=>Localizer.Phrase("Не удалось подтвердить подпись пакета для этой редакции. Установка недоступна.","The package signature could not be verified for this edition. Installation unavailable."),
  ReleaseCheckState.Current=>Localizer.Phrase("Установлена актуальная версия.","The installed version is up to date."),
  _=>Localizer.Phrase($"Доступна новая версия {result.Version}.",$"Version {result.Version} is available.")
 };
}
internal static class ReleaseUpdateUi
{
 internal static StackPanel Settings(Preferences preferences,Action? toggle,Action? check)
 {
  var p=new StackPanel{Margin=new(0,15,0,0)};
  p.Children.Add(new TextBlock{Text=$"D’AIR Pro {App.VersionLabel} · {BuildFlavor.DisplayName}",FontSize=21,FontWeight=FontWeights.SemiBold,Margin=new(0,0,0,12)});
  p.Children.Add(new TextBlock{Text=Localizer.Phrase("Обновления","Updates"),FontSize=16,Margin=new(0,0,0,8)});
  var button=new Button{Name="CheckReleaseUpdatesButton",Content=Localizer.Phrase("Проверить обновления","Check for updates"),IsEnabled=check!=null,HorizontalAlignment=HorizontalAlignment.Left,Padding=new(14,9,14,9)};button.Click+=(_,_)=>check?.Invoke();p.Children.Add(button);
  var auto=new CheckBox{Name="AutomaticReleaseCheck",Content=Localizer.Phrase("Проверять обновления автоматически","Automatically check for updates"),IsChecked=preferences.AutomaticReleaseCheck,IsEnabled=toggle!=null&&ReleaseUpdates.SupportsGithub(BuildFlavor.Id),Margin=new(0,15,0,6)};
  auto.Click+=(_,_)=>{preferences.AutomaticReleaseCheck=auto.IsChecked==true;toggle?.Invoke();};p.Children.Add(auto);
  var install=new CheckBox{Name="AutomaticReleaseInstall",Content=Localizer.Phrase("Устанавливать обновления автоматически","Install updates automatically"),IsChecked=false,IsEnabled=ReleaseUpdates.SupportsAutomaticInstallation,Margin=new(0,6,0,6)};p.Children.Add(install);
  p.Children.Add(new TextBlock{Text=Localizer.Phrase("Автоустановка станет доступна после подключения подписанного канала и проверенного помощника для этой редакции. Сейчас ничего не скачивается и не устанавливается автоматически.","Automatic installation requires a signed channel and a verified update helper for this edition. Nothing is downloaded or installed automatically now."),TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,12)});
  var status=!ReleaseUpdates.SupportsGithub(BuildFlavor.Id)?ReleaseUpdates.Describe(new(ReleaseCheckState.SeparateEdition)):ReleaseUpdates.ReadRepository(AppContext.BaseDirectory)==null?ReleaseUpdates.Describe(new(ReleaseCheckState.Unconfigured)):Localizer.Phrase("Официальный канал GitHub подключён.","Official GitHub channel configured.");
  p.Children.Add(new TextBlock{Text=status,TextWrapping=TextWrapping.Wrap});return p;
 }
 internal static StudioDialog Dialog(Window owner,ReleaseCheckResult result)
 {
  var d=new StudioDialog{Owner=owner,Title=Localizer.Phrase("Обновления D’AIR Pro","D’AIR Pro updates"),Width=520,Height=result.State==ReleaseCheckState.Available?470:250,MinWidth=360,MinHeight=200,ShowInTaskbar=false};
  var p=new DockPanel{Margin=new(20,18,20,18)};d.Content=p;
  var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,12,0,0)};DockPanel.SetDock(buttons,Dock.Bottom);p.Children.Add(buttons);
  if(result.State==ReleaseCheckState.Available&&result.Page!=null){var open=new Button{Content=Localizer.Phrase("Открыть релиз на GitHub","Open GitHub release"),Margin=new(0,0,8,0),Padding=new(12,8,12,8)};open.Click+=(_,_)=>{try{Process.Start(new ProcessStartInfo(result.Page.AbsoluteUri){UseShellExecute=true});}catch(Exception){MessageBox.Show(d,Localizer.Phrase("Не удалось открыть браузер.","Could not open the browser."));}};buttons.Children.Add(open);}
  var close=new Button{Content=Localizer.Phrase("Закрыть","Close"),Padding=new(12,8,12,8)};close.Click+=(_,_)=>d.Close();buttons.Children.Add(close);
  var stack=new StackPanel();p.Children.Add(new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  stack.Children.Add(new TextBlock{Text=ReleaseUpdates.Describe(result),FontSize=20,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold,Margin=new(0,0,0,10)});
  stack.Children.Add(new TextBlock{Text=$"D’AIR Pro {App.VersionLabel} · {BuildFlavor.DisplayName}",Margin=new(0,0,0,8),TextWrapping=TextWrapping.Wrap});
  if(result.State==ReleaseCheckState.Available){stack.Children.Add(new TextBlock{Text=result.SignedOffer is not null?Localizer.Phrase("Подпись метаданных пакета подтверждена; автоустановка пока отключена.","Package metadata signature verified; automatic installation remains disabled."):Localizer.Phrase("Подписанный канал ещё не подключён; это только уведомление о релизе.","Signed channel not provisioned yet; this is a release notification only."),TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,8)});stack.Children.Add(new TextBlock{Text=Localizer.Phrase("Что нового","What's new"),FontWeight=FontWeights.SemiBold,Margin=new(0,10,0,5)});stack.Children.Add(new TextBlock{Name="ReleaseNotesText",Text=string.IsNullOrWhiteSpace(result.Notes)?Localizer.Phrase("Описание изменений отсутствует.","No release notes supplied."):result.Notes,TextWrapping=TextWrapping.Wrap});stack.Children.Add(new TextBlock{Text=Localizer.Phrase("Плеер не будет закрыт. Установка только вручную после проверки пакета.","The player will not close. Installation is manual after package verification."),TextWrapping=TextWrapping.Wrap,Margin=new(0,14,0,0)});}
  return d;
 }
}
public partial class MainWindow
{
 readonly DispatcherTimer releaseTimer=new(){Interval=TimeSpan.FromSeconds(30)};
 CancellationTokenSource? releaseCancellation;
 DateTimeOffset nextReleaseCheck;
 StudioDialog? releaseWindow;
 internal Func<CancellationToken,Task<ReleaseCheckResult>> ReleaseCheck=ReleaseUpdates.CheckInstalledAsync;
 void InitializeReleaseUpdates(){Loaded+=(_,_)=>ScheduleReleaseChecks();Closed+=(_,_)=>StopReleaseChecks();releaseTimer.Tick+=async(_,_)=>{if(DateTimeOffset.UtcNow>=nextReleaseCheck&&IsActive&&WindowState!=WindowState.Minimized)await CheckReleaseUpdatesAsync(this,false);};}
 void ScheduleReleaseChecks(){releaseTimer.Stop();if(preferences.AutomaticReleaseCheck&&ReleaseUpdates.SupportsGithub(BuildFlavor.Id)&&ReleaseUpdates.ReadRepository(AppContext.BaseDirectory)!=null){nextReleaseCheck=DateTimeOffset.UtcNow.AddSeconds(15);releaseTimer.Start();}}
 void AutomaticReleaseCheckChanged(){SavePreferences();if(!preferences.AutomaticReleaseCheck)releaseCancellation?.Cancel();ScheduleReleaseChecks();}
 void StopReleaseChecks(){releaseTimer.Stop();releaseCancellation?.Cancel();releaseWindow?.Close();}
 async void CheckReleaseUpdates(Window owner)=>await CheckReleaseUpdatesAsync(owner,true);
 internal async Task CheckReleaseUpdatesAsync(Window owner,bool manual)
 {
  if(closing||releaseCancellation!=null||(!manual&&!preferences.AutomaticReleaseCheck))return;
  if(!manual&&!ReleaseUpdates.SupportsGithub(BuildFlavor.Id))return;
  nextReleaseCheck=DateTimeOffset.UtcNow.AddHours(6);
  if(releaseWindow is {IsVisible:true}){if(manual)releaseWindow.Activate();return;}
  using var cancel=new CancellationTokenSource();releaseCancellation=cancel;
  try
  {
   var r=await ReleaseCheck(cancel.Token);
   if(cancel.IsCancellationRequested||closing||!owner.IsLoaded||(!manual&&!preferences.AutomaticReleaseCheck))return;
   if(!manual&&(r.State!=ReleaseCheckState.Available||r.Version?.ToString()==preferences.LastNotifiedRelease))return;
   if(!manual&&(!IsActive||WindowState==WindowState.Minimized)){nextReleaseCheck=DateTimeOffset.UtcNow.AddMinutes(2);return;}
   releaseWindow=ReleaseUpdateUi.Dialog(owner,r);releaseWindow.Closed+=(_,_)=>releaseWindow=null;
   if(r.State==ReleaseCheckState.Available){preferences.LastNotifiedRelease=r.Version!.ToString();SavePreferences();}
   releaseWindow.PresentModeless();
  }finally{releaseCancellation=null;}
 }
}
