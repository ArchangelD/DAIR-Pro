using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow{
 internal static async Task VerifyMiniPaletteAsync(string dir){
  Directory.CreateDirectory(dir);if(new Preferences().Theme!="glass"||Library.Load().Theme!="glass"||Appearance.Themes[0].Id!="glass"||Appearance.Themes[1].Id!="aurora")throw new InvalidOperationException("Frosted glass must be first and fresh default; Aurora second");var invalid=new Preferences{Theme="invalid"};Appearance.Normalize(invalid);if(invalid.Theme!="glass")throw new InvalidOperationException("Invalid theme fallback");File.WriteAllText(Path.Combine(dir,"library.json"),"{\"Theme\":\"cinema\"}");if(Library.Load().Theme!="cinema-pulse")throw new InvalidOperationException("Legacy cinema migration");if(Appearance.Label("cinema-pulse") is not ("Кинозал" or "Cinema")||Appearance.Themes.Count(t=>t.Id=="cinema-pulse")!=1||Appearance.Themes.Any(t=>t.Id=="cinema"))throw new InvalidOperationException("Cinema label and menu entry");Library.Save(new Preferences{Theme="graphite",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var w=new MainWindow(){Width=1040,Height=760,ShowActivated=false,ShowInTaskbar=false};
  var checks=new List<string>();void Assert(bool yes,string s){if(!yes)throw new InvalidOperationException(s);checks.Add(s);}
  BitmapSource Art(byte r,byte g,byte b){var a=new byte[64*64*4];for(int i=0;i<a.Length;i+=4){a[i]=b;a[i+1]=g;a[i+2]=r;a[i+3]=255;}var bm=BitmapSource.Create(64,64,96,96,PixelFormats.Bgra32,null,a,256);bm.Freeze();return bm;}
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(230);w.miniPlayer?.UpdateLayout();}
  IEnumerable<DependencyObject> Desc(DependencyObject a){yield return a;for(int i=0;i<VisualTreeHelper.GetChildrenCount(a);i++)foreach(var b in Desc(VisualTreeHelper.GetChild(a,i)))yield return b;}
  byte[] Capture(string name){var v=w.miniPlayer!.WidgetContents;var b=new RenderTargetBitmap((int)v.ActualWidth,(int)v.ActualHeight,96,96,PixelFormats.Pbgra32);b.Render(v);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(b));using var fs=File.Create(Path.Combine(dir,name+".png"));png.Save(fs);var p=new byte[b.PixelWidth*b.PixelHeight*4];b.CopyPixels(p,b.PixelWidth*4,0);return p;}
  async Task Pick(string theme){var m=w.miniPlayer!;m.ThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();var tiles=Desc(w.themePicker!.Child).OfType<Button>().Where(b=>b.Tag is string).ToArray();Assert(Equals(tiles[0].Tag,"glass") && Equals(tiles[1].Tag,"aurora"),"Mini theme picker Glass first, Aurora second");var tile=tiles.Single(b=>Equals(b.Tag,theme));tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();await w.BackdropReady;await Idle();Assert(w.preferences.Theme==theme,"Widget menu selected "+theme);}
  try{w.Show();await Idle();w.CoverImage.Source=Art(225,65,21);w.RefreshBackdrop();await w.BackdropReady;w.EnterMiniPlayer();await Idle();Assert(w.miniPlayer!.IsVisible&&!w.IsVisible&&!w.audio.IsPlaying,"Real mini-entry while not playing");
   var gray=Capture("graphite");
   foreach(var theme in new[]{"deep","live","live-pulse","aurora","cinema-pulse","breath"}){await Pick(theme);Assert(w.miniPlayer.PaletteSurface.IsVisible,"Palette layer visible "+theme);Assert(!gray.SequenceEqual(Capture(theme+"-warm")),"Actual warm render differs from graphite "+theme);}
   await Pick("deep");var warm=Capture("deep-warm-again");w.CoverImage.Source=Art(15,100,230);w.RefreshBackdrop();await w.BackdropReady;await Idle();Assert(!warm.SequenceEqual(Capture("deep-cool")),"Paused mini window follows new artwork");
   await Pick("graphite");Assert(!w.miniPlayer.PaletteSurface.IsVisible&&w.miniPlayer.PaletteSurface.Effect is null,"Graphite clears palette and shader");
   await Pick("glass");Assert(!w.miniPlayer.PaletteSurface.IsVisible,"Frosted glass clears adaptive layer");
   var mini=w.miniPlayer!;Assert(mini.FindName("BrandLogo")==null&&mini.MiniWordmark.Margin.Left==0&&mini.MiniWordmark.Height==23&&mini.MiniWordmark.Width==91,"Mini wordmark alone at previous icon position with proportional smaller size");w.OpenAppearance();await Idle();var dialog=w.appearanceWindow!;
   var style=Desc(dialog).OfType<ComboBox>().Single(x=>x.Items.Count==3&&x.Items.Cast<object>().Any(y=>y.ToString() is "Перламутр" or "Mother-of-pearl"));
   var show=Desc(dialog).OfType<CheckBox>().Single(x=>x.Content?.ToString() is "Показывать логотип" or "Show logo");
   foreach(int i in new[]{0,1,2}){style.SelectedIndex=i;await Idle();Assert(mini.MiniWordmark.IsVisible,"Mini logo remains visible style "+i);Assert(i==2?mini.MiniPlainLogo.IsVisible&&mini.MiniWordmarkArt.Source==null:ReferenceEquals(mini.MiniWordmarkArt.Source,HeaderWordmarks.Get(i==0?"ice":"pearl")),"Mini uses exact shared asset/plain: "+i);Capture("mini-style-"+i);}
   show.IsChecked=false;show.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));await Idle();Assert(!mini.MiniWordmark.IsVisible&&mini.FindName("BrandLogo")==null,"Hide wordmark without extra mini icon");
   show.IsChecked=true;show.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));style.SelectedIndex=1;await Idle();Assert(mini.MiniWordmark.IsVisible&&mini.MiniWordmarkArt.IsVisible,"Re-show selected style");dialog.Close();
   w.ReturnFromMini();await Idle();Assert(w.DairProHeaderLogo.Source==HeaderWordmarks.Get("pearl"),"Main renderer and mini agree after return");Assert(w.IsVisible&&w.miniPlayer is null,"Return through normal path");File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);
  }finally{if(w.miniPlayer is not null)w.ReturnFromMini();w.Close();w.DisposePlayer();}
 }
}
