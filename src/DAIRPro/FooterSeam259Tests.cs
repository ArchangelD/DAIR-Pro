using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyFooterSeam259Async(string dir){
  Directory.CreateDirectory(dir);var checks=new List<string>();
  void Check(bool good,string label){checks.Add((good?"PASS ":"FAIL ")+label);File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);if(!good)throw new Exception(label);}
  Library.Save(new Preferences{Theme="glass",FooterTransparency=.4,FooterBlurAmount=.8762475,FooterRenderQuality=1,FooterEdgeSoftness=.5520625,InterfaceAnimations=true,RestoreQueue=false,AutoFindLyrics=false});
  using var audio=new AudioPlayer((_,_)=>throw new Exception("No audio requested"),p=>new CollectionOutput(p));
  var w=new MainWindow(audio,_=>[new("fixture","Fixture")]){Width=1100,Height=760,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
  async Task Idle(int delay=120){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();await Task.Delay(delay);}
  BitmapSource Capture(string name,bool root=false){var el=root?(FrameworkElement)w.RootSurface:w.FooterFrostLayer;double dpi=1.5;var b=new RenderTargetBitmap((int)Math.Floor(el.ActualWidth*dpi),(int)Math.Floor(el.ActualHeight*dpi),96*dpi,96*dpi,PixelFormats.Pbgra32);b.Render(el);var p=new PngBitmapEncoder();p.Frames.Add(BitmapFrame.Create(b));using var fs=File.Create(Path.Combine(dir,name+".png"));p.Save(fs);return b;}
  int Alpha(BitmapSource b,int x,int y){byte[] c=new byte[4];b.CopyPixels(new Int32Rect(x,y,1,1),c,4,0);return c[3];}
  void Edge(string name){var b=Capture(name);var xs=new[]{b.PixelWidth/5,b.PixelWidth/2,4*b.PixelWidth/5};var upper=xs.Select(x=>Alpha(b,x,0)).Max();var lower=xs.Select(x=>Alpha(b,x,Math.Min(40,b.PixelHeight-1))).Max();Check(upper<=3,name+" first-row alpha="+upper+", below="+lower);}
  try{
   w.Show();await Idle();var marker=new Border{Background=Brushes.LightSkyBlue,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Top,Height=220,Margin=new Thickness(10,w.FooterSurface.TranslatePoint(new Point(),w.BodyGrid).Y-70,10,0)};Grid.SetColumnSpan(marker,2);Panel.SetZIndex(marker,999);w.BodyGrid.Children.Add(marker);await Idle();
   Check(w.FooterFrostLayer.ClipToBounds&&w.FooterBlur.OpacityMask is null&&w.FooterTint.OpacityMask is null,"one clipped post-effect edge mask; no independent masks");
   foreach(var theme in Appearance.Themes.Select(t=>t.Id)){
    w.preferences.Theme=theme;w.ApplyTheme();await Idle();
    foreach(var mode in new[]{1,2,0}){w.preferences.FooterRenderQuality=mode;w.ApplyFooterGlass();await Idle();Edge(theme+"-mode"+mode);Check(w.FooterFrostLayer.OpacityMask==w.customFooterMask&&w.PlayButton.IsHitTestVisible&&w.PlayButton.Opacity==1,"shared mask and unchanged controls "+theme+" "+mode);}
   }
   w.preferences.Theme="glass";w.preferences.FooterRenderQuality=1;w.ApplyTheme();await Idle();Capture("matte-composite",true);
   // Re-create the old arrangement without changing geometry or user settings.
   var post=w.FooterFrostLayer.OpacityMask;w.FooterFrostLayer.OpacityMask=null;w.FooterBlur.OpacityMask=post;w.FooterTint.OpacityMask=post;await Idle();Capture("legacy-composite",true);var before=Capture("legacy-frost");
   w.FooterBlur.OpacityMask=null;w.FooterTint.OpacityMask=null;w.FooterFrostLayer.OpacityMask=post;await Idle();var after=Capture("new-frost");Capture("new-composite",true);
   int x=after.PixelWidth/2;Check(Alpha(after,x,0)<=3,"fixed gradient first row alpha: old="+Alpha(before,x,0)+", now="+Alpha(after,x,0));
   foreach(var theme in new[]{"glass","aurora","deep"}){
    w.preferences.Theme=theme;w.preferences.FooterRenderQuality=1;w.ApplyTheme();await Idle();w.FooterBlur.SetRenderQuality(true,w.preferences.FooterBlurAmount,true);Edge(theme+"-fade-start");await Idle(80);Edge(theme+"-fade-middle");await Idle(350);Edge(theme+"-fade-end");w.FooterBlur.SetRenderQuality(false,w.preferences.FooterBlurAmount,true);Edge(theme+"-restore-start");await Idle(400);Edge(theme+"-restore-end");
   }
   Check(!audio.HasTrack&&!audio.HasOutput,"synthetic testing only; no music playback");
  }finally{w.Close();w.DisposePlayer();}
 }
}