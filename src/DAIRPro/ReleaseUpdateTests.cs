using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;
internal sealed class ReleaseMock : HttpMessageHandler
{
 internal int Requests;
 internal string Body="";
 internal HttpStatusCode Status=HttpStatusCode.OK;
 internal bool Fail;
 internal Uri? RequestUri;
 internal bool ValidHeaders;
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
 {
  Requests++;RequestUri=request.RequestUri;ValidHeaders=request.Method==HttpMethod.Get&&request.Headers.UserAgent.Count>0&&request.Headers.Authorization==null;
  if(Fail)throw new HttpRequestException("offline");
  cancel.ThrowIfCancellationRequested();
  return Task.FromResult(new HttpResponseMessage(Status){Content=new StringContent(Body)});
 }
}
public partial class MainWindow
{
 internal static async Task VerifyReleaseUpdatesAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  var m=new ReleaseMock();using var client=new HttpClient(m);
  string json(string tag="v9.0.1",bool draft=false,bool pre=false,string asset="DAIRPro-Public-9.0.1-Setup.exe",string note="Notes <script> inert")=>JsonSerializer.Serialize(new{tag_name=tag,draft,prerelease=pre,body=note,html_url="https://attacker.invalid/",assets=new[]{new{name=asset,state="uploaded",browser_download_url="https://attacker.invalid/a.exe"}}});
  var current=new Version(0,7,248);
  async Task<ReleaseCheckResult> Test(string? repo="qa-owner/demo-repo",string edition="public")=>await ReleaseUpdates.CheckAsync(client,repo,edition,current,CancellationToken.None);
  Check(!ReleaseUpdates.SupportsAutomaticInstallation&&!LocalUpdates.LegacyChannelAllowed,"No automatic installer and legacy channel disabled");
  Check((await Test(null)).State==ReleaseCheckState.Unconfigured&&m.Requests==0,"Absent channel: no network");
  foreach(string invalid in new[]{"https://example.com/owner/repo","owner/../repo","owner/repo?x=1","owner/repo.git","user:token@owner/repo","owner/repo#tag"})Check((await Test(invalid)).State==ReleaseCheckState.Unconfigured&&m.Requests==0,"Invalid channel rejected: "+invalid);
  foreach(string flavor in new[]{"private","unofficial"})Check((await Test("qa-owner/demo-repo",flavor)).State==ReleaseCheckState.SeparateEdition&&m.Requests==0,"No public request from "+flavor);
  var config=Path.Combine(directory,ReleaseUpdates.ConfigName);File.WriteAllText(config,"{\"repository\":\"qa-owner/demo-repo\",\"edition\":\"public\"}");Check(ReleaseUpdates.ReadRepository(directory)=="qa-owner/demo-repo","Explicit author configuration");
  File.WriteAllText(config,"{\"repository\":\"qa-owner/demo-repo\",\"edition\":\"private\"}");Check(ReleaseUpdates.ReadRepository(directory)==null,"Non-public channel rejected");File.Delete(config);
  m.Body=json();var good=await Test();Check(good.State==ReleaseCheckState.Available&&good.Version==new Version(9,0,1)&&good.Notes=="Notes <script> inert","Stable newer Public result");
  Check(good.Page?.AbsoluteUri=="https://github.com/qa-owner/demo-repo/releases/tag/v9.0.1"&&m.RequestUri?.AbsoluteUri=="https://api.github.com/repos/qa-owner/demo-repo/releases/latest"&&m.ValidHeaders,"Canonical HTTPS, read-only request, untrusted URLs ignored");
  m.Body=json(draft:true);Check((await Test()).State==ReleaseCheckState.NoStableRelease,"Draft ignored");
  m.Body=json(pre:true);Check((await Test()).State==ReleaseCheckState.NoStableRelease,"Prerelease ignored");
  m.Body=json(tag:"v9.0.1-rc1");Check((await Test()).State==ReleaseCheckState.NoStableRelease,"Pre-release version string ignored");
  m.Body=json(asset:"DAIRPro-Private-9.0.1-Setup.exe");Check((await Test()).State==ReleaseCheckState.NoStableRelease,"Private artifact ignored");
  m.Body=json(asset:"DAIRPro-Unofficial-9.0.1-Setup.exe");Check((await Test()).State==ReleaseCheckState.NoStableRelease,"Unofficial artifact ignored");
  m.Body=json(tag:"0.7.248",asset:"DAIRPro-Public-0.7.248-Setup.exe");Check((await Test()).State==ReleaseCheckState.Current,"Equal version");
  m.Body=json(tag:"0.7.247",asset:"DAIRPro-Public-0.7.247-Setup.exe");Check((await Test()).State==ReleaseCheckState.Current,"No downgrade");
  m.Status=HttpStatusCode.NotFound;Check((await Test()).State==ReleaseCheckState.NoStableRelease,"No release yet");
  m.Status=HttpStatusCode.Forbidden;Check((await Test()).State==ReleaseCheckState.Unavailable,"Rate limit/forbidden");
  m.Status=HttpStatusCode.Redirect;Check((await Test()).State==ReleaseCheckState.Unavailable,"Redirect refused");
  m.Status=HttpStatusCode.OK;m.Fail=true;Check((await Test()).State==ReleaseCheckState.Unavailable,"Offline gracefully");m.Fail=false;
  m.Body="invalid";Check((await Test()).State==ReleaseCheckState.Unavailable,"Malformed response");
  m.Body=new string('x',530000);Check((await Test()).State==ReleaseCheckState.Unavailable,"Oversize response bounded");
  m.Body=json(note:new string('a',26000));Check((await Test()).Notes.Length<=24002,"Notes bounded");
  Check(!new Preferences().AutomaticReleaseCheck,"Opt-in default");
  Library.Save(new Preferences{Mode="WASAPI Shared",RestoreQueue=false,InterfaceAnimations=false});
  var w=new MainWindow{Width=1050,Height=740,ShowActivated=false,ShowInTaskbar=false,Opacity=0};OutputSettings? settings=null;
  IEnumerable<DependencyObject> Desc(DependencyObject a){yield return a;for(int i=0;i<VisualTreeHelper.GetChildrenCount(a);i++)foreach(var b in Desc(VisualTreeHelper.GetChild(a,i)))yield return b;}
  async Task Idle(Window owner){await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(150);owner.UpdateLayout();}
  int calls=0;w.ReleaseCheck=_=>{calls++;return Task.FromResult(BuildFlavor.Id=="public"?good:new ReleaseCheckResult(ReleaseCheckState.SeparateEdition));};
  try
  {
   w.Show();await Idle(w);
   await w.CheckReleaseUpdatesAsync(w,false);Check(calls==0,"Disabled background checks do not request");
   settings=new OutputSettings(w.preferences,checkUpdates:w.CheckReleaseUpdates,automaticUpdatesChanged:w.AutomaticReleaseCheckChanged){Owner=w,ShowActivated=false,ShowInTaskbar=false,Opacity=0};
   settings.Show();await Idle(settings);var tabs=Desc(settings).OfType<TabControl>().Single();tabs.SelectedItem=tabs.Items.OfType<TabItem>().Single(t=>Equals(t.Tag,"about"));await Idle(settings);
   var check=Desc(settings).OfType<Button>().Single(b=>b.Name=="CheckReleaseUpdatesButton");var auto=Desc(settings).OfType<CheckBox>().Single(b=>b.Name=="AutomaticReleaseCheck");var install=Desc(settings).OfType<CheckBox>().Single(b=>b.Name=="AutomaticReleaseInstall");
   Check(check.IsEnabled&&check.ActualWidth>40&&!install.IsEnabled&&install.IsChecked==false,"About tab real controls and automatic installation locked");
   Check(auto.IsEnabled==(BuildFlavor.Id=="public"),"Auto check is public only");
   if(BuildFlavor.Id=="public"){
    auto.IsChecked=true;auto.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Check(Library.Load().AutomaticReleaseCheck&&!w.releaseTimer.IsEnabled,"Auto choice persisted, no channel means no timer");
    var channel=Path.Combine(AppContext.BaseDirectory,ReleaseUpdates.ConfigName);
    if(File.Exists(channel))throw new Exception("Test requires no existing deployment config");
    try{
     File.WriteAllText(channel,"{\"repository\":\"qa-owner/demo-repo\",\"edition\":\"public\"}");w.ScheduleReleaseChecks();
     Check(w.releaseTimer.IsEnabled&&w.nextReleaseCheck>DateTimeOffset.UtcNow&&calls==0,"Configured auto check schedules asynchronously, no immediate request");
     auto.IsChecked=false;auto.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Check(!Library.Load().AutomaticReleaseCheck&&!w.releaseTimer.IsEnabled,"Disable stops configured auto timer and persists");
    }finally{File.Delete(channel);}
    Check((await ReleaseUpdates.CheckInstalledAsync(CancellationToken.None)).State==ReleaseCheckState.Unconfigured,"Actual production check safely unconfigured");
   }
   check.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle(settings);Check(calls==1&&w.releaseWindow is {IsVisible:true},"Actual update button opens result dialog");
   if(BuildFlavor.Id=="public"){Check(Desc(w.releaseWindow!).OfType<TextBlock>().Any(x=>x.Name=="ReleaseNotesText"&&x.Text==good.Notes),"Plain-text release notes displayed");Check(Library.Load().LastNotifiedRelease=="9.0.1","Version remembered for non-repeat");}
   w.releaseWindow!.RenderPreview(Path.Combine(directory,"release-dialog.png"));settings.RenderPreview(Path.Combine(directory,"about-settings.png"));w.releaseWindow.Close();
   w.preferences.AutomaticReleaseCheck=true;await w.CheckReleaseUpdatesAsync(w,false);Check(w.releaseWindow==null,"No duplicate notification / non-public background blocked");
   Check(!w.releaseTimer.IsEnabled,"No automatic requests until publisher config");
   File.WriteAllLines(Path.Combine(directory,"release-update-tests.txt"),checks);
  }finally{w.releaseWindow?.Close();settings?.Close();w.Close();w.DisposePlayer();}
 }
}