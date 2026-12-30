using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]static extern int MaterialDwmAttribute(IntPtr hwnd,int attr,out int value,int size);
 internal static async Task VerifyWindowMaterialAsync(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();void Check(bool ok,string s){if(!ok)throw new InvalidOperationException(s);checks.Add(s);}
  var path=Path.Combine(directory,"library.json");File.WriteAllText(path,"{\"WindowRounding\":1}");
  var legacy=Library.Load();Check(legacy.WindowRounding==.5&&legacy.WindowRoundingVersion==2,"Legacy 100% migrates once to new 50%");Library.Save(legacy);Check(Library.Load().WindowRounding==.5,"Reload does not re-migrate");
  Check(new Preferences().WindowRounding==.5&&new Preferences().WindowTransparency==0,"Fresh defaults 50% corners and old opaque material");
  Library.Save(new Preferences{Theme="breath",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var w=new MainWindow(){Width=1100,Height=760,ShowActivated=false,ShowInTaskbar=false};var windows=new List<Window>();
  async Task Idle(Window owner){await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(180);owner.UpdateLayout();}
  IEnumerable<DependencyObject> Desc(DependencyObject a){yield return a;for(int i=0;i<VisualTreeHelper.GetChildrenCount(a);i++)foreach(var b in Desc(VisualTreeHelper.GetChild(a,i)))yield return b;}
  Slider MaterialSlider(StudioDialog a)=>Desc(a).OfType<Slider>().Single(s=>AutomationProperties.GetName(s) is "Прозрачность фона окон" or "Window background transparency");
  int Cut(Window window){var region=CreateRectRgn(0,0,0,0);try{var hwnd=new WindowInteropHelper(window).Handle;if(GetWindowRgn(hwnd,region)==0||GetRgnBox(region,out var bounds)==0)return 0;int pixels=0;for(int x=0;x<64;x++)for(int y=0;y<64;y++)if(!PtInRegion(region,bounds.Left+x,bounds.Top+y))pixels++;return pixels;}finally{DeleteObject(region);}}
  void Capture(Window win,FrameworkElement visual,string tag){
   if(ThemeScreenCapture.CaptureTestHwnd(win) is BitmapSource native)Save(native,tag+"-hwnd.png");
   foreach(double scale in new[]{1d,1.5}){var b=new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth*scale),(int)Math.Ceiling(visual.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);b.Render(visual);Save(b,tag+"-"+(int)(100*scale)+".png");}
  }
  void Save(BitmapSource b,string name){var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));using var fs=File.Create(Path.Combine(directory,name));enc.Save(fs);}
  StudioCompositionHost? Host(Window window)=>window is MainWindow m?m.MainCompositionHost:window is StudioDialog d?d.SettingsStudio?d.CompositionHost:d.SpecializedCompositionHost:null;
  void Glass(Window window,string label){var host=Host(window);Check(host?.Active==true&&window.AllowsTransparency,label+" live compositor host and layered WPF");Check(host!.Active,label+" real native host backdrop");}

  try{
   w.Show();await Idle(w);w.OpenAppearance();var a=w.appearanceWindow!;await Idle(a);var slider=MaterialSlider(a);Check(slider.Value==0&&slider.IsEnabled&&slider.Focusable&&slider.ToolTip is ToolTip,"Live Hi-Fi control defaults opaque and accessible");
   async Task SelectTheme(string id)
   {
    var combo=Desc(a).OfType<ComboBox>().Single(c=>c.Items.Count==Appearance.Themes.Length&&Equals(c.Items[0],Appearance.Label("glass")));
    combo.SelectedIndex=Array.FindIndex(Appearance.Themes,t=>t.Id==id);await Idle(a);await Idle(w);await w.BackdropReady;
    Check(w.preferences.Theme==id&&a.SelectedThemeIndex==combo.SelectedIndex,"Actual appearance picker selects "+id);
   }
   slider.Value=.73;await Idle(a);await Idle(w);
   double savedFooter=w.preferences.FooterTransparency,savedBlur=w.preferences.FooterBlurAmount;int savedQuality=w.preferences.FooterRenderQuality;
   foreach(string opaque in new[]{"graphite","album"})
   {
    await SelectTheme(opaque);
    Check(!slider.IsEnabled&&slider.Value==0&&AutomationProperties.GetHelpText(slider).Length>10,"Disabled slider at zero with accessible explanation "+opaque);
    Check(Desc(a).OfType<TextBlock>().Any(t=>t.Text==AutomationProperties.GetHelpText(slider)&&t.Visibility==Visibility.Visible),"Visible opacity explanation "+opaque);
    Check(w.DialogWindowTransparency==0&&w.preferences.WindowTransparency==.73&&w.MainCompositionHost?.Visible!=true&&((Brush)w.FindResource("MainBg")).Opacity==1,"Effective opaque main background, saved setting unchanged "+opaque);
    Check(w.CoverImage.Opacity==1&&w.MainContents.Opacity==1&&Desc(a).OfType<Slider>().Where(s=>AutomationProperties.GetName(s) is "Прозрачность нижней панели" or "Playback panel transparency" or "Размытие нижней панели" or "Playback panel blur").All(s=>s.IsEnabled),"Cover, content and independent footer controls unaffected "+opaque);
    w.SavePreferences();Check(Library.Load().WindowTransparency==.73&&w.preferences.FooterTransparency==savedFooter&&w.preferences.FooterBlurAmount==savedBlur&&w.preferences.FooterRenderQuality==savedQuality,"Persisted global setting/footer values retained "+opaque);
    a.RenderPreview(Path.Combine(directory,"opaque-"+opaque+"-settings.png"),1.5);
    w.ShowThemePicker(w.ThemeButton);await Idle(w);
    Check(w.themePickerCompositionHost?.Visible!=true||Math.Abs(w.themePickerCompositionHost.Tint.A-255*.66)<=1,"Theme picker uses zero effective global transparency "+opaque);
    w.themePicker!.IsOpen=false;w.themePicker=null;
   }
   await SelectTheme("glass");Check(slider.IsEnabled&&slider.Value==.73&&Math.Abs(w.DialogWindowTransparency-.73)<.001,"Glass restores saved transparency without rewrite");
   await SelectTheme("breath");Check(slider.IsEnabled&&slider.Value==.73&&Math.Abs(w.DialogWindowTransparency-.73)<.001,"Other compatible theme restores saved transparency");
   slider.Value=0;await Idle(a);await Idle(w);
   Check(w.AllowsTransparency&&w.RootSurface.CornerRadius.TopLeft>0&&w.RootSurface.BorderThickness.Left==0,"Normal main uses real layered rounded visual without a rim");double popupAlpha=-1;
   foreach(double value in new[]{0d,.5,1d}){
    slider.Value=value;await Idle(a);await Idle(w);Check(w.preferences.WindowTransparency==value,"Preference follows slider");
    var brush=(Brush)w.FindResource("MainBg");Check(Math.Abs(brush.Opacity-WindowBackdrop.Factor(value))<.01,"Main background-only opacity "+value);
    Check(w.Opacity==1&&w.CoverImage.Opacity==1&&w.MainContents.Opacity==1,"Main window/cover/content not faded");
    if(value>0){Glass(w,"main "+value);Glass(a,"appearance "+value);Check(w.MainCompositionHost?.RadiusPixels>0&&a.CompositionHost?.RadiusPixels>0&&((FrameworkElement)a.Content).Clip is RectangleGeometry,"Main native region and dialog AA geometry preserved during translucent DWM");Check(Math.Abs(a.CompositionHost!.TransparencyFactor-WindowBackdrop.Factor(value))<.01,"Dialog changes compositor material transparency only");}
    Capture(w,w.RootSurface,"material-main-"+(int)(value*100));a.RenderPreview(Path.Combine(directory,"material-dialog-"+(int)(value*100)+"-100.png"),1);a.RenderPreview(Path.Combine(directory,"material-dialog-"+(int)(value*100)+"-150.png"),1.5);
    w.ShowThemePicker(w.ThemeButton);await Idle(w);var panel=(Border)w.themePicker!.Child;double alpha=w.themePickerCompositionHost?.Visible==true?w.themePickerCompositionHost.Tint.A:((LinearGradientBrush)panel.Background).GradientStops.Last().Color.A;Check(popupAlpha<0||alpha<popupAlpha,"Palette popup becomes more transparent "+value);popupAlpha=alpha;Check(panel.Opacity==1&&Desc(panel).OfType<Button>().All(b=>b.Opacity==1),"Palette text/tiles unchanged opacity");
    Capture(w,panel,"material-picker-"+(int)(value*100));w.themePicker.IsOpen=false;w.themePicker=null;
   }
   Check(w.preferences.GlassOpacity==new Preferences().GlassOpacity&&w.preferences.FooterTransparency==new Preferences().FooterTransparency,"Independent glass and footer settings unchanged");
   a.Width=a.MinWidth;await Idle(a);slider.BringIntoView();await Idle(a);Check(slider.ActualWidth>40,"Narrow appearance setting accessible");a.Close();
   w.preferences.Theme="glass";w.ApplyTheme();await Idle(w);Glass(w,"glass theme stays native");Check(Math.Abs(((Brush)w.FindResource("MainBg")).Opacity-.55)<.01,"Existing glass material independently attenuated");
   w.preferences.Theme="deep";w.ApplyTheme();await Idle(w);Check(Math.Abs(w.DeepSurface.Opacity-.55)<.01&&w.MainContents.Opacity==1,"Adaptive artwork palette opacity, not content");
   w.WindowState=WindowState.Maximized;await Idle(w);Check(w.RootSurface.CornerRadius.TopLeft==0,"Translucent maximized main stays square");w.WindowState=WindowState.Normal;await Idle(w);Check(w.MainCompositionHost?.RadiusPixels>0,"Restored translucent main retains rounded AA compositor shape");
   w.EnterMiniPlayer();var mini=w.miniPlayer!;await Idle(mini);w.OpenAppearance();a=w.appearanceWindow!;await Idle(a);slider=MaterialSlider(a);
   slider.Value=.73;await Idle(a);await Idle(mini);
   foreach(string opaque in new[]{"graphite","album"}){await SelectTheme(opaque);await Idle(mini);Check(!slider.IsEnabled&&slider.Value==0&&mini.SpecializedCompositionHost?.Visible!=true&&mini.Surface.Background is SolidColorBrush{Color.A:255,Opacity:1}&&mini.AlbumBackground.Opacity==1,"Mini opaque background without altering saved setting "+opaque);}
   await SelectTheme("deep");await Idle(mini);Check(slider.IsEnabled&&slider.Value==.73&&Math.Abs(mini.PaletteSurface.Opacity-WindowBackdrop.Factor(.73))<.01,"Mini restores compatible transparency");
   foreach(double value in new[]{0d,.5,1d}){slider.Value=value;await Idle(a);await Idle(mini);Check(mini.Opacity==1&&mini.Cover.Opacity==1&&mini.WidgetContents.Opacity==1,"Native mini player content opaque "+value);if(value>0){Glass(mini,"mini "+value);Check(mini.SpecializedCompositionHost?.RadiusPixels>0&&Math.Abs(mini.PaletteSurface.Opacity-WindowBackdrop.Factor(value))<.01,"Mini actual region and palette-only opacity");}Capture(mini,mini.Surface,"material-mini-"+(int)(value*100));}
   a.Close();w.ReturnFromMini();await Idle(w);
   var p=new OutputSettings(w.preferences){Owner=w,ShowActivated=false,ShowInTaskbar=false};windows.Add(p);p.Show();await Idle(p);Glass(p,"output dialog");Check(p.Opacity==1&&p.CompositionHost?.RadiusPixels>0,"Output dialog compositor corners and content");
   var browser=new FileBrowserWindow(directory,[],_=>Task.FromResult(false),_=>{},_=>{},false,120,(_,_)=>{}){Owner=w,ShowActivated=false,ShowInTaskbar=false};windows.Add(browser);browser.Show();await Idle(browser);Glass(browser,"file browser");   Check(browser.Opacity==1&&browser.SpecializedCompositionHost?.RadiusPixels>0,"Browser compositor corners and content");
   w.preferences.Theme="glass";w.preferences.GlassOpacity=.62;w.preferences.WindowTransparency=.81;w.ApplyTheme();await Idle(w);await Idle(browser);
   Check(browser.SpecializedCompositionHost?.Active==true&&browser.SpecializedCompositionHost!.Visible,"browser still samples real blurred backdrop");
   Check(browser.BrowserGlassFill is SolidColorBrush clear&&clear.Color.A==1&&clear.Opacity==1,"browser glass paints no second dark WPF tint");
   Check(Math.Abs(browser.SpecializedCompositionHost!.Tint.A-255*.62*WindowBackdrop.Factor(.81))<=1,"single native tint preserves main player transparency");
   Check(browser.BrowserBaseFill==Brushes.Transparent&&browser.Opacity==1&&browser.entries.Opacity==1,"browser background only; text and controls sharp");
   Capture(browser,(FrameworkElement)browser.Content,"browser-single-pass-glass");
   foreach(string opaque in new[]{"graphite","album"})
   {
    w.ChangeTheme(opaque);await Idle(w);await w.BackdropReady;await Idle(browser);await Idle(p);
    Check(browser.SpecializedCompositionHost?.Visible!=true&&browser.BrowserBaseFill is SolidColorBrush{Color.A:255,Opacity:1}&&browser.entries.Opacity==1,"File browser uses opaque theme backdrop "+opaque);
    Check(p.CompositionHost?.Active!=true||Math.Abs(p.CompositionHost.TransparencyFactor-1)<.01,"Settings studio independent material not attenuated "+opaque);
    Check(w.preferences.WindowTransparency==.81,"Browser theme switch preserves saved setting "+opaque);
   }
   w.ChangeTheme("glass");await Idle(w);await w.BackdropReady;await Idle(browser);Check(browser.SpecializedCompositionHost?.Visible==true&&Math.Abs(browser.SpecializedCompositionHost.Tint.A-255*.62*WindowBackdrop.Factor(.81))<=1,"Browser restores saved glass transparency");
   w.preferences.Theme="deep";w.preferences.WindowTransparency=1;w.ApplyTheme();await Idle(w);
   foreach(var dialog in windows)dialog.Close();windows.Clear();w.SavePreferences();Check(Library.Load().WindowTransparency==1&&Library.Load().WindowRounding==.5,"Both settings persisted and rounding not re-migrated");
   File.WriteAllLines(Path.Combine(directory,"result.txt"),checks);
  }finally{foreach(var dialog in windows)dialog.Close();w.appearanceWindow?.Close();if(w.miniPlayer!=null)w.ReturnFromMini();w.Close();w.DisposePlayer();}
 }
}
