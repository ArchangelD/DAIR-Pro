using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow{
 internal static async Task VerifyHeaderStylesAsync(string directory){
  Directory.CreateDirectory(directory);
  var checks=new List<string>();void Assert(bool yes,string text){if(!yes)throw new InvalidOperationException(text);checks.Add(text);}
  Assert(Library.Load().HeaderLogoStyle=="ice","Fresh default ice");
  foreach(var legacy in new[]{"airy","liquid-glass","matte","hybrid","unknown"}){
   File.WriteAllText(Path.Combine(directory,"library.json"),"{\"HeaderLogoStyle\":\""+legacy+"\",\"ShowIceLogo\":false}");
   var p=Library.Load();Assert(p.HeaderLogoStyle=="ice"&&!p.ShowHeaderLogo,"Migration preserves explicit hiding: "+legacy);
  }
  Library.Save(new Preferences{ShowHeaderLogo=true,HeaderLogoStyle="ice",AnimateGlassLogo=false,RestoreQueue=false,AutoFindLyrics=false});
  var w=new MainWindow(){Width=1100,Height=760,ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=30,Top=30};
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(180);w.UpdateLayout();}
  var frames=new List<byte[]>();void Save(string path,FrameworkElement visual){
   var b=new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth),(int)Math.Ceiling(visual.ActualHeight),96,96,PixelFormats.Pbgra32);b.Render(visual);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(b));using var fs=File.Create(Path.Combine(directory,path+".png"));png.Save(fs);
   if(path.StartsWith("header-")){var pixels=new byte[b.PixelWidth*b.PixelHeight*4];b.CopyPixels(pixels,b.PixelWidth*4,0);Assert(pixels.Where((_,i)=>i%4==3).Count(x=>x>200)>100,"Visible wordmark: "+path);frames.Add(pixels);}
  }
  IEnumerable<DependencyObject> Desc(DependencyObject a){yield return a; for(int i=0;i<VisualTreeHelper.GetChildrenCount(a);i++)foreach(var b in Desc(VisualTreeHelper.GetChild(a,i)))yield return b;}
  try{w.Show();await Idle();w.OpenAppearance();await Idle();var dialog=w.appearanceWindow!;
   var combo=Desc(dialog).OfType<ComboBox>().Single(x=>x.Items.Count==3&&x.Items.Cast<object>().Any(y=>y.ToString() is "Перламутр" or "Mother-of-pearl"));
   var show=Desc(dialog).OfType<CheckBox>().Single(x=>x.Content?.ToString() is "Показывать логотип" or "Show logo");
   foreach(var (i,style) in new[]{(0,"ice"),(1,"pearl"),(2,"plain")}){combo.SelectedIndex=i;await Idle();Assert(w.preferences.HeaderLogoStyle==style&&w.DairProLogoHost.IsVisible,"Real settings switch: "+style);
    Save("header-"+style,w.DairProLogoHost);Save("window-"+style,w.RootSurface);w.SavePreferences();Assert(Library.Load().HeaderLogoStyle==style,"Persisted "+style);}
   Assert(!frames[0].SequenceEqual(frames[1])&&!frames[1].SequenceEqual(frames[2]),"Rendered styles differ");
   Assert(w.DairProHeaderLogo.Source==null&&w.DairProHeaderLogo.Effect==null&&!w.glassWaterMotion!.Running,"Plain has no texture or animation");
   show.IsChecked=false;show.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));await Idle();w.SavePreferences();
   Assert(!w.DairProLogoHost.IsVisible&&!Library.Load().ShowHeaderLogo,"Hide control hides and persists");
   combo.SelectedIndex=1;await Idle();Assert(!w.DairProLogoHost.IsVisible,"Selection does not override hidden");
   show.IsChecked=true;show.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));await Idle();Assert(w.DairProLogoHost.IsVisible&&w.DairProHeaderLogo.Source==HeaderWordmarks.Get("pearl"),"Re-show restores selected pearl");
   File.WriteAllLines(Path.Combine(directory,"header-report.txt"),checks);dialog.Close();
  }finally{w.Close();w.DisposePlayer();}
 }
}
