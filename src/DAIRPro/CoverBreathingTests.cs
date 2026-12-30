using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow{
 internal static async Task VerifyCoverBreathingAsync(string dir){
  Directory.CreateDirectory(dir);string path=Path.Combine(dir,"Bass test.wav");const int rate=44100;
  using(var writer=new WaveFileWriter(path,new WaveFormat(rate,16,2)))for(int i=0;i<rate*4;i++){double f=i<rate?0:i<rate*2?60:i<rate*3?3500:0;short x=(short)(15000*Math.Sin(2*Math.PI*f*i/rate));writer.WriteSample(x/32768f);writer.WriteSample(-x/32768f);}
  using(var tag=TagLib.File.Create(path)){tag.Tag.Title="Bass reaction";tag.Tag.Performers=["Synthetic"];tag.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(EmbeddedArtworkTests.Picture(160)))];tag.Save();}
  var t=new Track{Path=path,Title="Bass reaction",Artist="Synthetic",DurationSeconds=4};var old=await WaveformAnalyzer.GetAsync(t,path,default);var richer=await WaveformAnalyzer.GetAsync(t,path,default,true);var bass=richer.Bass!;
  if(bass[30]<.08||bass[50]>bass[30]*.1||bass[10]>.001)throw new Exception("Bass filter did not distinguish 60 Hz and 3500 Hz.");
  var audio=new AudioPlayer((p,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(p))),src=>new CollectionOutput(src));var window=new MainWindow(audio){ShowActivated=false,ShowInTaskbar=false,Top=40,Left=40,WindowStartupLocation=WindowStartupLocation.Manual,Width=1120,Height=760};window.timer.Stop();
  try{window.Show();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();await window.StartTrackAsync(t,false);window.UpdateInspector(t,true);var cover=new BitmapImage();using(var st=new MemoryStream(EmbeddedArtworkTests.Picture(160))){cover.BeginInit();cover.CacheOption=BitmapCacheOption.OnLoad;cover.StreamSource=st;cover.EndInit();}cover.Freeze();window.CoverImage.Source=cover;window.preferences.Theme="breath";window.preferences.InterfaceAnimations=true;window.waveform=richer;window.RefreshCoverBreathing();window.UpdateLayout();
   var start=window.CoverFrame.TranslatePoint(new Point(),window.RootSurface);var rect=new Int32Rect((int)start.X-9,(int)(start.Y+window.CoverFrame.ActualHeight*.25),6,48);
   double[] profile=[],seam=[]; async Task<double> Capture(string name){await Task.Delay(260);window.UpdateLayout();var im=new RenderTargetBitmap((int)window.RootSurface.ActualWidth,(int)window.RootSurface.ActualHeight,96,96,PixelFormats.Pbgra32);im.Render(window.RootSurface);var native=ThemeScreenCapture.CaptureTestHwnd(window)??throw new Exception("Native capture unavailable");var di=VisualTreeHelper.GetDpi(window);var o=window.CoverFrame.TranslatePoint(new Point(),window.RootSurface);profile=new[]{2,5,8,11,14}.Select(d=>{var r=new Int32Rect((int)((o.X-d)*di.DpiScaleX),(int)((o.Y+window.CoverFrame.ActualHeight*.50)*di.DpiScaleY),1,3);var pixels=new byte[12];if(r.X<0||r.Y<0||r.X+1>native.PixelWidth||r.Y+3>native.PixelHeight)throw new Exception($"Bad probe {r} vs {native.PixelWidth}x{native.PixelHeight}, origin={o}, dpi={di.DpiScaleX}");native.CopyPixels(r,pixels,4,0);return (pixels[2]+pixels[6]+pixels[10])/3.0;}).ToArray();var edge=window.InspectorSurface.TranslatePoint(new Point(window.InspectorSurface.ActualWidth,0),window.RootSurface);
seam=new[]{-2,2,20,45}.Select(d=>{var p=new byte[4];native.CopyPixels(new Int32Rect((int)((edge.X+d)*di.DpiScaleX),(int)((o.Y+window.CoverFrame.ActualHeight*.50)*di.DpiScaleY),1,1),p,4,0);return (double)p[2];}).ToArray();
var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(im));using(var fs=File.Create(Path.Combine(dir,name+".png")))png.Save(fs);var bytes=new byte[rect.Width*rect.Height*4];im.CopyPixels(rect,bytes,rect.Width*4,0);return Enumerable.Range(0,bytes.Length/4).Average(i=>bytes[i*4+2]);}
   audio.Seek(.6,window.preferences);window.RefreshCoverBreathing();double quiet=await Capture("quiet");audio.Seek(1.55,window.preferences);window.RefreshCoverBreathing();double beat=await Capture("bass");var bright=profile;var seamBright=seam;
   if(window.CoverFrame.TranslatePoint(new Point(),window.RootSurface)!=start||window.breathingGlow==null||beat<quiet+2)throw new Exception($"Halo not visible outside stationary cover: {quiet}/{beat}");audio.Pause();window.RefreshCoverBreathing();double paused=await Capture("paused");if(window.breatheScale.ScaleX!=1||paused>=beat)throw new Exception("Halo did not rest on pause");
   var response=bright.Zip(profile,(b,p)=>b-p).ToArray();if(response[0]<response[4]+4||response.Zip(response.Skip(1),(a,b)=>a-b).Any(v=>v < -3)) throw new Exception("Native falloff "+string.Join(",",response));var seamDelta=seamBright.Zip(seam,(a,b)=>a-b).ToArray();
   if(window.breathingHost?.Parent!=window.MainContents||seamDelta[1]<5||Math.Abs(seamDelta[0]-seamDelta[1])>5||seamDelta[2]<3||seamDelta[3]>seamDelta[2]+2)
    throw new Exception("Halo cut at old inspector edge: "+string.Join(",",seamDelta));
   File.WriteAllText(Path.Combine(dir,"verified.txt"),"seam -2/2/20/45dip="+string.Join(",",seamDelta)+" native falloff="+string.Join(",",response)+" "+$"60Hz={bass[30]} 3500Hz={bass[50]} silence={bass[10]} haloRed quiet/bass/paused={quiet}/{beat}/{paused}");
  }finally{window.Close();}
 }
}