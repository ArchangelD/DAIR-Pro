using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyIceWordmarkAsync(string directory)
 {
  Directory.CreateDirectory(directory);
  var checks=new List<string>();
  void Check(bool success,string label){if(!success)throw new InvalidOperationException(label);checks.Add(label);}
  // Old Ice choice migrates to Airy without overriding explicit visibility or glass choice.
  File.WriteAllText(Path.Combine(directory,"library.json"),"""{"Language":"ru","Mode":"WASAPI Shared","Device":"fixture","Theme":"graphite","HeaderLogoStyle":"ice","HeaderLogoDefaultsVersion":1,"ShowIceLogo":false,"InterfaceAnimations":false,"AutoFindLyrics":false,"RestoreQueue":false}""");
  var fresh=new Preferences();var migrated=Library.Load();
  Check(fresh.ShowHeaderLogo&&fresh.HeaderLogoStyle=="airy","fresh profile defaults to visible Airy");
  Check(!migrated.ShowHeaderLogo&&migrated.HeaderLogoStyle=="airy"&&migrated.HeaderLogoDefaultsVersion==2,"legacy hidden Ice migrates to Airy while remaining hidden");
  migrated.ShowHeaderLogo=true;Library.Save(migrated);
  var window=new MainWindow(new AudioPlayer(),_=>[new("fixture","Test")]){Width=1140,Height=790,ShowInTaskbar=false,ShowActivated=false,Opacity=0,WindowStartupLocation=WindowStartupLocation.Manual,Left=20,Top=20};
  AppearanceWindow? settings=null;
  try{
   window.Show();window.timer.Stop();await Idle();
   Check(window.preferences.ShowHeaderLogo&&window.preferences.HeaderLogoStyle=="airy"&&window.DairProLogoHost.IsVisible&&ReferenceEquals(window.DairProHeaderLogo.Source,AiryWordmark.Source)&&window.DairProLogoHost.OpacityMask is null,"initial real window shows the native-alpha Airy wordmark");
   settings=new AppearanceWindow(window.preferences,window.AppearanceChanged){Owner=window,ShowActivated=false,ShowInTaskbar=false,Opacity=0};settings.Show();
   await Idle();
   var toggle=LogoChildren<CheckBox>(settings).Single(x=>x.Content?.ToString()=="Показывать логотип");
   var style=LogoChildren<ComboBox>(settings).Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="Стиль логотипа");
   Check(toggle.IsChecked==true&&style.SelectedIndex==1,"actual settings select visible Airy by default");
   async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(100);window.UpdateLayout();}
   async Task SetLogo(bool value){toggle.IsChecked=value;toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));await Idle();}
   async Task SetStyle(int value){style.SelectedIndex=value;await Idle();}
   Rect Bounds(FrameworkElement el)=>new(el.TranslatePoint(new Point(),window.RootSurface),el.RenderSize);
   Rect[] Geometry()=>new[]{Bounds(window.CoverFrame),Bounds(window.LibraryPanel),Bounds(window.TransportCommands),Bounds(window.SeekBar),Bounds(window.FullscreenButton),Bounds(window.CloseButton)};
   bool Equal(Rect[] a,Rect[] b)=>a.Zip(b).All(x=>Math.Abs(x.First.X-x.Second.X)<.11&&Math.Abs(x.First.Y-x.Second.Y)<.11&&Math.Abs(x.First.Width-x.Second.Width)<.11&&Math.Abs(x.First.Height-x.Second.Height)<.11);
   void Capture(string name)
   {
    int w=(int)Math.Ceiling(window.RootSurface.ActualWidth),h=(int)Math.Ceiling(window.RootSurface.ActualHeight);
    var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(window.RootSurface);
    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
    using var file=File.Create(Path.Combine(directory,name+".png"));encoder.Save(file);
   }
   async Task Pair(string name,double? expectedTop=null)
   {
    await SetLogo(false);
    var baseline=Geometry();var rootWidth=window.RootSurface.ActualWidth;var rootHeight=window.RootSurface.ActualHeight;
    Check(window.DairProLogoHost.Visibility==Visibility.Collapsed&&window.TitleBarRow.Height.Value==51,name+": hidden with original title height");
    if(expectedTop is double y)Check(Math.Abs(window.CoverFrame.TranslatePoint(new Point(),window.MainContents).Y-y)<1,name+": original cover top");
    Capture(name+"-off");
    await SetLogo(true);
    var logo=Bounds(window.DairProLogoHost);var cover=Bounds(window.CoverFrame);var buttons=Bounds(window.FullscreenButton);var title=Bounds(window.TitleBar);
    bool chosen=window.preferences.HeaderLogoStyle=="airy"?ReferenceEquals(window.DairProHeaderLogo.Source,AiryWordmark.Source)&&window.DairProLogoHost.OpacityMask is null:window.DairProHeaderLogo.Source is DrawingImage&&window.DairProLogoHost.OpacityMask is null;
    Check(window.preferences.ShowHeaderLogo&&window.DairProLogoHost.IsVisible&&chosen&&window.MainBrandName.Visibility==Visibility.Collapsed,name+": only selected wordmark is displayed");
    Check(logo.Width>=132&&logo.Width<=185&&logo.Height>=29&&logo.Height<=44&&logo.Left>=0&&logo.Top>=title.Top&&logo.Bottom<=title.Bottom+.1,name+": compact within header");
    Check(logo.Right+8<=buttons.Left&&logo.Bottom<=cover.Top&&Bounds(window.CloseButton).Right<=window.RootSurface.ActualWidth+.1,name+": no overlap with title controls or cover");
    Capture(name+"-on");await SetLogo(false);
    Check(Equal(baseline,Geometry())&&Math.Abs(rootWidth-window.RootSurface.ActualWidth)<.1&&Math.Abs(rootHeight-window.RootSurface.ActualHeight)<.1,name+": hiding restores exact cover, library, transport and title geometry");
   }
   // Actual compact and wide native windows; use native maximized/fullscreen
   // layout while the private QA window remains unactivated and transparent.
   window.Width=850;window.Height=630;await Idle();await Pair("compact");
   window.Width=1140;window.Height=790;await Idle();await Pair("windowed",30);
   window.Width=1520;window.Height=850;await Idle();await Pair("wide",30);
   window.WindowState=WindowState.Maximized;await Idle();
   Check(window.WindowState==WindowState.Maximized,"actual maximized state");await Pair("maximized",window.RootSurface.ActualWidth>=1000?27:null);
   window.WindowState=WindowState.Normal;await Idle();window.EnterFullscreenCore();await Idle();
   Check(window.fullscreen&&window.WindowState==WindowState.Normal,"actual borderless fullscreen state");
   await Pair("fullscreen",window.RootSurface.ActualWidth>=1000?30:null);
   window.ExitFullscreenCore();await Idle();
   window.Width=1140;window.Height=790;await Idle();await SetLogo(true);
   await SetStyle(0);Capture("glass-default");var sameArt=window.DairProHeaderLogo.Source;
   window.ShowTrackLogoReflection(new Track{Path=Path.Combine(directory,"glass-test.wav")});
   Check(!window.DairProLogoReflection.Active&&ReferenceEquals(sameArt,window.DairProHeaderLogo.Source),"glass has no track-change reflection; global motion off keeps its source static");
   await SetStyle(1);Check(ReferenceEquals(window.DairProHeaderLogo.Source,AiryWordmark.Source)&&window.DairProLogoHost.IsVisible,"visible style switch replaces glass with Airy without toggling");
   await Pair("ice-windowed",30);
   await SetLogo(true);
   Check(ReferenceEquals(window.DairProHeaderLogo.Source,AiryWordmark.Source)&&AiryWordmark.Pixels.PixelWidth==1100&&AiryWordmark.Pixels.PixelHeight==224&&window.DairProLogoHost.OpacityMask is null&&window.DairProLogoReflection.OpacityMask is ImageBrush,"correct source crop, native alpha and reflection isolated mask");
   var mask=new FormatConvertedBitmap(AiryWordmark.Pixels,PixelFormats.Bgra32,null,0);
   byte[] alpha=new byte[mask.PixelWidth*mask.PixelHeight*4];mask.CopyPixels(alpha,mask.PixelWidth*4,0);
   byte A(int x,int y)=>alpha[(y*mask.PixelWidth+x)*4+3];
   Check(A(0,0)==0&&A(mask.PixelWidth-1,0)==0&&A(0,mask.PixelHeight-1)==0&&A(mask.PixelWidth-1,mask.PixelHeight-1)==0&&A(110,60)==255,"transparent background pixels and opaque ice lettering");
   var opaque=Enumerable.Range(0,mask.PixelWidth*mask.PixelHeight).Count(i=>alpha[i*4+3]==255);
   Check(opaque>74000&&opaque<79000,"mask preserves the approved silhouette rather than a rectangular image");
   window.SavePreferences();Check(Library.Load().ShowHeaderLogo&&Library.Load().HeaderLogoStyle=="airy"&&Library.Load().HeaderLogoDefaultsVersion==2,"explicit Airy choice and visibility persist after migration");
   await SetLogo(false);window.SavePreferences();Check(!Library.Load().ShowHeaderLogo&&Library.Load().HeaderLogoStyle=="airy"&&Library.Load().HeaderLogoDefaultsVersion==2,"manual hide and style survive subsequent reload, migration is not repeated");
   await SetStyle(0);Check(!window.DairProLogoHost.IsVisible,"switching style while hidden does not reveal the logo");
   await SetLogo(true);Check(window.DairProHeaderLogo.Source is DrawingImage&&window.DairProLogoHost.IsVisible,"showing after a hidden style change renders glass");
   await SetLogo(false);window.SavePreferences();Check(!Library.Load().ShowHeaderLogo&&Library.Load().HeaderLogoStyle=="liquid-glass","manual hidden liquid glass remains hidden after reload");
   Localizer.Configure("en");var en=new AppearanceWindow(window.preferences,()=>{}){Owner=window,ShowActivated=false,ShowInTaskbar=false,Opacity=0};en.Show();
   try{await Idle();Check(LogoChildren<CheckBox>(en).Any(x=>x.Content?.ToString()=="Show logo"&&x.IsChecked==false),"localized EN checkbox");Check(LogoChildren<ComboBox>(en).Any(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="Logo style"&&x.SelectedIndex==0),"localized EN logo style");}finally{en.Close();Localizer.Configure("ru");}
   File.WriteAllText(Path.Combine(directory,"ice-logo-report.json"),JsonSerializer.Serialize(new{passed=true,checks,approvedAiryPng="11147d22dff46ee30c0cd12f12cd8df58fa6abadb62fd2d32ef05090a10655ad",sharedAndroidGlass="5CFCF7F776ABE67BD84E153863DC945E0D7446786C56B244B162600C0DBFD4FE",glassPro="F57D419209CDB7851CA80C137EFDE130B1DFFB603D42F70FCB7187445517C8BD",opaquePixels=opaque,network=false,audio=false},new JsonSerializerOptions{WriteIndented=true}));
  }finally{if(window.fullscreen)window.ExitFullscreenCore();settings?.Close();window.Close();}
 }
 static IEnumerable<T> LogoChildren<T>(DependencyObject root) where T:DependencyObject
 {
  for(int n=0;n<VisualTreeHelper.GetChildrenCount(root);n++){
   var child=VisualTreeHelper.GetChild(root,n);if(child is T t)yield return t;
   foreach(var sub in LogoChildren<T>(child))yield return sub;
  }
 }
}
