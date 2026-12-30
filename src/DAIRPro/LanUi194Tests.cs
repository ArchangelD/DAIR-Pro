using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
// Isolated presentation smoke: no listening socket, real dialog and controls.
internal static class LanUi194Tests
{
 internal static async Task Run(string dir)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  static IEnumerable<DependencyObject> Children(DependencyObject root){for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var c=VisualTreeHelper.GetChild(root,i);yield return c;foreach(var n in Children(c))yield return n;}}
  void Capture(Window w,string file,double scale=1){w.UpdateLayout();var bmp=new RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth*scale),(int)Math.Ceiling(w.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);bmp.Render(w);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using var output=File.Create(Path.Combine(dir,file));png.Save(output);}
  foreach(var lang in new[]{"ru","en"})
  {
   Localizer.Configure(lang);var network=new HomeNetwork();
   var track=new Track{Path=Path.Combine(dir,"silent.wav"),Title="Synthetic"};
   var settings=new OutputSettings(new Preferences{Language=lang},networkPanel:()=>network.Panel(()=>[track])){WindowStartupLocation=WindowStartupLocation.Manual,Left=-28000,Top=-28000,ShowInTaskbar=false,ShowActivated=false};
   try
   {
    settings.Show();await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
    var tabs=Children(settings).OfType<TabControl>().First();var tab=tabs.Items.OfType<TabItem>().Single(t=>Equals(t.Tag,"lan"));tabs.SelectedItem=tab;await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
    var scroll=(ScrollViewer)tab.Content;var box=(StackPanel)scroll.Content;var choices=Children(box).OfType<ComboBox>().ToArray();var scope=box.Children.OfType<TextBlock>().Single(t=>Equals(t.Tag,"lan-scope-hint"));var safety=box.Children.OfType<TextBlock>().Single(t=>Equals(t.Tag,"lan-safety-warning"));var help=box.Children.OfType<Expander>().Single();
    var toggle=box.Children.OfType<Button>().First();var feedback=(TextBlock)box.Children[box.Children.IndexOf(toggle)+1];var status=(TextBlock)box.Children[box.Children.IndexOf(toggle)+2];
    foreach(var control in choices.Cast<FrameworkElement>().Concat(Children(box).OfType<TextBox>().Where(x=>x.Visibility==Visibility.Visible)))Check(control.Parent is Grid {Parent:Border row} && row.Padding==new Thickness(11,7,11,7) && row.Background is null && row.BorderBrush is null && row.BorderThickness==new Thickness(0) && row.CornerRadius==new CornerRadius(0),lang+" transparent network settings row "+control.GetType().Name);
    Check(choices.Length==2&&choices[1].SelectedIndex==0&&scope.Text.Contains(lang=="ru"?"Отмеченные":"Marked")&&!scope.Text.Contains(lang=="ru"?"если":"if empty"),lang+" favorite-only contextual help");
    Check(safety.Visibility==Visibility.Visible&&safety.Text.Contains("HTTP")&&safety.Text.Contains(lang=="ru"?"Не открывай порт":"Never forward"),lang+" persistent safety warning");
    var warning=safety.Text;
    Check(!help.IsExpanded&&help.Focusable&&AutomationProperties.GetName(help).Length>0&&help.Content is TextBlock detail&&detail.Text.Contains("VPN"),lang+" accessible collapsed VPN disclosure");
    await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);settings.UpdateLayout();
    Check(status.TransformToAncestor(scroll).Transform(new Point(0,0)).Y+status.ActualHeight<=scroll.ActualHeight+1,lang+" default window shows connection status without scrolling");
    Capture(settings,lang+"-favorites.png");
    choices[1].SelectedIndex=1;Check(scope.Text.Contains(lang=="ru"?"если она пуста":"if empty")&&!scope.Text.Contains(lang=="ru"?"Отмеченные":"Marked")&&safety.Text==warning,lang+" selected scope swaps only contextual help");
    Capture(settings,lang+"-collection.png");
    choices[1].SelectedIndex=0;
    toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
    // If the host has no suitable adapter, the existing validation is still required.
    Check(network.Info is null&&feedback.Text.Length>0&&status.Visibility==Visibility.Visible,lang+" actionable error directly after primary button and status visible");
    choices[1].SelectedIndex=1;Check(feedback.Text==""&&safety.Text==warning,lang+" scope change clears error without hiding safety");
    var peer=UIElementAutomationPeer.CreatePeerForElement(help)??new ExpanderAutomationPeer(help);
    var expand=(IExpandCollapseProvider)peer.GetPattern(PatternInterface.ExpandCollapse)!;
    expand.Expand();Check(help.IsExpanded&&expand.ExpandCollapseState==ExpandCollapseState.Expanded,lang+" standard expand/collapse automation pattern");
    help.BringIntoView();await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(settings,lang+"-help-expanded.png");
    expand.Collapse();Check(!help.IsExpanded,lang+" collapse works");help.BringIntoView();await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Capture(settings,lang+"-help-collapsed.png");
    settings.Width=450;settings.Height=520;settings.UpdateLayout();scroll.ScrollToTop();await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
    Check(scroll.ExtentHeight>scroll.ViewportHeight&&scope.ActualWidth<=box.ActualWidth&&safety.ActualWidth<=box.ActualWidth,lang+" compact dialog vertically scrolls, text wraps");
    Capture(settings,lang+"-compact-150.png",1.5);
    safety.BringIntoView();await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
    Check(safety.ActualHeight>0&&safety.Visibility==Visibility.Visible,lang+" safety can be reached at minimum window size");Capture(settings,lang+"-compact-safety-150.png",1.5);
   }finally{settings.Close();}
  }
  File.WriteAllText(Path.Combine(dir,"lan-ui-194.json"),JsonSerializer.Serialize(new{passed=true,checks},new JsonSerializerOptions{WriteIndented=true}));
 }
}
