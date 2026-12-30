using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyMiniSwitchIcon228Async(string directory)
 {
  Directory.CreateDirectory(directory);var checks=new List<string>();void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);}
  Library.Save(new Preferences{Mode="WASAPI Shared",Theme="graphite",Gapless=false,RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  string seed=Path.Combine(directory,"mini-icon-silent.wav");using(var writer=new WaveFileWriter(seed,new WaveFormat(44100,16,2)))writer.Write(new byte[44100*4*4],0,44100*4*4);
  CollectionOutput? output=null;int decodes=0;var player=new AudioPlayer((_,_)=>{decodes++;return Task.FromResult(new DecodedTrack(new WaveFileReader(seed)));},source=>output=new CollectionOutput(source));
  var w=new MainWindow(player){Opacity=0,ShowInTaskbar=false,ShowActivated=false};w.timer.Stop();
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.UpdateLayout();w.miniPlayer?.UpdateLayout();}
  Canvas Inspect(Button button,string name,double width,double height=0)
  {
   Check(button.IsVisible&&button.IsEnabled&&button.Focusable&&button.ActualWidth==width&&(height==0||button.ActualHeight==height),name+" unchanged accessible click target");
   Check(button.Content is Canvas,name+" vector content");
   var canvas=(Canvas)button.Content;var path=canvas.Children.OfType<System.Windows.Shapes.Path>().Single();
   Check(canvas.ActualWidth==20&&canvas.ActualHeight==20&&!canvas.IsHitTestVisible&&canvas.Background is null,name+" compact transparent non-hit-testable canvas");
   Check(path.StrokeThickness==1.35&&path.StrokeStartLineCap==PenLineCap.Round&&path.StrokeEndLineCap==PenLineCap.Round&&path.StrokeLineJoin==PenLineJoin.Round&&path.Fill is null&&path.Stroke is SolidColorBrush&&Equals(path.Stroke,button.Foreground),name+" rounded unfilled vector inherits theme foreground");
   Check(path.Data.Bounds.Left==2.5&&path.Data.Bounds.Top==2.5&&path.Data.Bounds.Right==17.5&&path.Data.Bounds.Bottom==17.5,name+" symmetric unclipped extent");
   var peer=new ButtonAutomationPeer(button);Check(!string.IsNullOrEmpty(peer.GetName())&&Equals(AutomationProperties.GetName(button),button.ToolTip),name+" tooltip and automation name");
   foreach(int dpi in new[]{96,144})
   {
    int size=20*dpi/96;var image=new RenderTargetBitmap(size,size,dpi,dpi,PixelFormats.Pbgra32);
    var visual=new DrawingVisual();using(var dc=visual.RenderOpen())dc.DrawRectangle(new VisualBrush(canvas){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,20,20),ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,20,20),Stretch=Stretch.None},null,new Rect(0,0,20,20));image.Render(visual);
    var raw=new byte[size*size*4];image.CopyPixels(raw,size*4,0);var alpha=Enumerable.Range(0,size*size).Select(i=>raw[4*i+3]).ToArray();
    File.AppendAllText(Path.Combine(directory,"mini-icon-alpha.txt"),$"{name} {dpi}: nonzero={alpha.Count(a=>a>0)} partial={alpha.Count(a=>a>0&&a<255)} corners={alpha[0]}/{alpha[^1]} stroke={path.Stroke} canvas={canvas.ActualWidth}/{canvas.ActualHeight} path={path.ActualWidth}/{path.ActualHeight} opacity={canvas.Opacity}/{path.Opacity}"+Environment.NewLine);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using var fs=File.Create(Path.Combine(directory,name+"-"+dpi+".png"));png.Save(fs);
    Check(alpha.Count(a=>a>0)>30&&alpha.Count(a=>a>0)<size*size*.55&&alpha.Any(a=>a>0&&a<255)&&alpha[0]==0&&alpha[^1]==0,name+" transparent background and antialiased visible stroke at "+dpi+" DPI");
   }
   return canvas;
  }
  try{
   w.Show();await Idle();await w.InitializeLibraryAsync([seed]);await w.StartTrackAsync(w.tracks[0],true);await Idle();w.SafeSeek(1.5);
   var main=Inspect(w.MiniButton,"main-to-mini",34);Check(w.FullscreenButton.Content is string&&w.MaximizeButton.Content is string&&w.MinimizeButton.Content is string,"fullscreen, maximize, minimize retain original separate glyphs");
   int starts=output!.Starts,stops=output.Stops;double position=player.Position;
   w.MiniButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();var mini=w.miniPlayer!;
   Check(mini.IsVisible&&!w.IsVisible&&player.IsPlaying&&output.Starts==starts&&output.Stops==stops&&decodes==1,"actual main button switches to mini without starting new playback");
   var other=Inspect(mini.ReturnButton,"mini-to-main",30,30);Check(((System.Windows.Shapes.Path)main.Children[0]).Data.ToString()==((System.Windows.Shapes.Path)other.Children[0]).Data.ToString(),"same symbol identifies presentation toggle in both windows");
   mini.ReturnButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();
   Check(w.miniPlayer is null&&w.IsVisible&&player.IsPlaying&&decodes==1&&output.Starts==starts&&output.Stops==stops&&player.Position==position,"actual mini return restores main without reopening or seeking");
   File.WriteAllLines(Path.Combine(directory,"mini-switch-icon.txt"),checks);
  }finally{if(w.miniPlayer is not null)w.ReturnFromMini();w.Close();w.DisposePlayer();}
 }
}