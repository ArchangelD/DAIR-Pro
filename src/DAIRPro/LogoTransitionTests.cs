using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyLogoTransitionAsync(string directory,bool expectLegacy)
 {
  Directory.CreateDirectory(directory);
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);checks.Add(label);}
  byte[] Picture(Color color){var bytes=new byte[64*64*4];for(int i=0;i<bytes.Length;i+=4){bytes[i]=color.B;bytes[i+1]=color.G;bytes[i+2]=color.R;bytes[i+3]=255;}var image=BitmapSource.Create(64,64,96,96,PixelFormats.Bgra32,null,bytes,256);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(image));using var ms=new MemoryStream();enc.Save(ms);return ms.ToArray();}
  Color warm=Color.FromRgb(210,65,35),cool=Color.FromRgb(25,112,215);
  var rows=new List<Track>();var colors=new[]{warm,warm,cool};
  for(int i=0;i<colors.Length;i++){
   string path=Path.Combine(directory,$"fixture-{i}.wav");
   using(var writer=new WaveFileWriter(path,new WaveFormat(48000,16,2)))writer.Write(new byte[48000*4*4],0,48000*4*4);
   using(var tags=TagLib.File.Create(path)){tags.Tag.Title=$"Synthetic {i}";tags.Tag.Performers=["QA"];tags.Tag.Album=$"QA {i}";tags.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(Picture(colors[i]))){Type=TagLib.PictureType.FrontCover}];tags.Save();}
   rows.Add(Library.ReadTrack(path));
  }
  Library.Save(new Preferences{HeaderLogoStyle="airy",Theme="deep",Mode="WASAPI Shared",Device="QA",InterfaceAnimations=true,EconomicalMotion=false,AnimateArtwork=true,AnimateGlassLogo=false,AutoFindLyrics=false,RestoreQueue=false,Gapless=false});
  CollectionOutput? output=null;var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),source=>output=new(source));
  var window=new MainWindow(player,_=>[new("QA","Fixture")]){Width=1140,Height=790,ShowInTaskbar=false,ShowActivated=false,Opacity=0,WindowStartupLocation=WindowStartupLocation.Manual,Left=20,Top=20};
  try{
   async Task Idle(int millis){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(millis);window.UpdateLayout();}
   byte[] Capture(string name,bool whole=false){FrameworkElement element=whole?window.RootSurface:window.DairProLogoHost;int w=(int)Math.Ceiling(element.ActualWidth),h=(int)Math.Ceiling(element.ActualHeight);var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bitmap.Render(element);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var fs=File.Create(Path.Combine(directory,name+".png")))png.Save(fs);var bytes=new byte[w*h*4];bitmap.CopyPixels(bytes,w*4,0);return bytes;}
   window.Show();window.timer.Stop();window.tracks.AddRange(rows);window.UpdateCounts();await Idle(100);
   await window.StartTrackAsync(rows[0],true);await window.InspectorReady;await window.BackdropReady;await Idle(2350);
   var motion=window.glassWaterMotion!;var tint=motion.DisplayTint;
   bool allowed=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
   Check(player.ActiveTrack==rows[0]&&output is not null,"actual silent track opens through normal playback entry");
   Check(!motion.Running&&!window.DairProLogoReflection.Active,"first track settled; interior disabled just for isolating sweep");
   var reference=Capture("before-switch");int width=(int)Math.Ceiling(window.DairProLogoHost.ActualWidth);Capture("before-window",true);
   await window.StartTrackAsync(rows[1],false);Check(player.ActiveTrack==rows[1],"second track opens via normal playback entry");
   bool triggered=window.DairProLogoReflection.Active;
   var frames=new List<object>();int maxChanged=0,maxOutsideD=0,maxDelta=0;
   foreach(int t in new[]{80,300,330,330,330,330}){
    await Idle(t);var pixels=Capture("switch-frame-"+frames.Count);int changed=0,outsideD=0,delta=0;
    for(int i=0;i<pixels.Length;i+=4){int difference=0;for(int j=0;j<4;j++)difference=Math.Max(difference,Math.Abs(pixels[i+j]-reference[i+j]));if(difference>1){changed++;if(i/4%width>=Math.Ceiling(width*.206)+1)outsideD++;}delta=Math.Max(delta,difference);}
    maxChanged=Math.Max(maxChanged,changed);maxOutsideD=Math.Max(maxOutsideD,outsideD);maxDelta=Math.Max(maxDelta,delta);
    frames.Add(new{active=window.DairProLogoReflection.Active,changed,outsideD,delta});
    if(frames.Count==3)Capture("switch-window",true);
   }
   await window.InspectorReady;await window.BackdropReady;await Idle(650);
   Check(motion.DisplayTint==tint,"same cover colour isolates extra animation from palette changes");
   if(expectLegacy&&allowed)Check(triggered&&maxOutsideD>0,"baseline reproduces separate visual sweep across AIR");
   else Check(!triggered&&maxChanged==0&&maxOutsideD==0,"no independent sweep or altered pixels while switching same-colour tracks");
   var settled=Capture("after-switch");Check(reference.SequenceEqual(settled),"logo returns to exact same static pixels");
   window.preferences.AnimateGlassLogo=true;window.ApplyTheme();await Idle(120);
   long count=motion.FrameCount;await window.StartTrackAsync(rows[2],false);await window.InspectorReady;await window.BackdropReady;await Idle(650);
   Check(player.ActiveTrack==rows[2]&&motion.DisplayTint!=tint&&motion.DisplayTint.Z>motion.DisplayTint.X,"new cool cover still drives actual palette change");
   Check(!allowed||motion.Running&&motion.ActivePeriod==8.5&&motion.FrameCount>count,"inner D airflow continues on track change");
   Capture("cool-window",true);
   File.WriteAllText(Path.Combine(directory,"logo-transition-report.json"),JsonSerializer.Serialize(new{passed=true,expectLegacy,allowed,triggered,maxChanged,maxOutsideD,maxDelta,frames,checks},new JsonSerializerOptions{WriteIndented=true}));
  }finally{window.Close();window.DisposePlayer();}
 }
}
