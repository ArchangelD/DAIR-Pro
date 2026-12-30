using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyCoverViewerAsync(string directory,Track track)
 {
  void Check(bool value,string message){if(!value)throw new Exception(message);}
  var cover=Library.Cover(track,0)!;
  Check(cover is {IsFrozen:true,PixelWidth:1200,PixelHeight:800},"Full cover was resized to the inspector thumbnail");
  using(var file=File.Open(track.Path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))Check(file.Length>0,"Cover decoder retained the audio file lock");
  var owner=new MainWindow(new AudioPlayer());owner.timer.Stop();
  try
  {
   owner.UpdateInspector(track);Check(owner.SourceText.Text.Contains(Library.FileSizeLabel(track)),"Inspector did not show file size");
   owner.RenderPreview(Path.Combine(directory,"inspector-size.png"));
  }
  finally{owner.DisposePlayer();}
  var sizeFile=Path.Combine(directory,"size.bin");using(var file=File.Create(sizeFile))file.SetLength(12_345_678);
  Check(Library.FileSizeLabel(new Track{Path=sizeFile})=="Размер файла: "+12.3.ToString("0.0",CultureInfo.CurrentCulture)+" МБ","File size is not decimal megabytes");
  Check(Library.FileSizeLabel(new Track{Path=sizeFile,CuePath="album.cue"}).StartsWith("Исходный файл:"),"CUE size incorrectly describes an individual segment");
  Check(Library.FileSizeLabel(new Track{Path=Path.Combine(directory,"missing.flac")})=="Размер файла: —","Missing size caused an error");
  var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};Check(GetMonitorInfo(MonitorFromWindow(IntPtr.Zero,2),ref info),"Cannot query test monitor");
  var bounds=new Rect(info.Monitor.Left,info.Monitor.Top,info.Monitor.Right-info.Monitor.Left,info.Monitor.Bottom-info.Monitor.Top);
  var previousShutdown=Application.Current.ShutdownMode;Application.Current.ShutdownMode=ShutdownMode.OnExplicitShutdown;
  try
  {
   var viewer=new CoverViewer(cover,bounds){Opacity=0,Topmost=false,ShowActivated=false};bool closed=false;viewer.Closed+=(_,_)=>closed=true;
   try
   {
    viewer.Show();await viewer.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
    Check(GetWindowRect(new WindowInteropHelper(viewer).Handle,out var actual) && actual.Left==info.Monitor.Left && actual.Top==info.Monitor.Top && actual.Right==info.Monitor.Right && actual.Bottom==info.Monitor.Bottom,"Viewer did not cover the chosen monitor");
    var inputSource=PresentationSource.FromVisual(viewer)!;viewer.Hide();
    viewer.Width=1000;viewer.Height=700;viewer.UpdateLayout();
    viewer.Surface.Measure(new Size(1000,700));viewer.Surface.Arrange(new Rect(0,0,1000,700));viewer.Surface.UpdateLayout();
    var image=new RenderTargetBitmap(1000,700,96,96,PixelFormats.Pbgra32);image.Render(viewer.Surface);
    var pixels=new byte[1000*700*4];image.CopyPixels(pixels,4000,0);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using(var file=File.Create(Path.Combine(directory,"cover-viewer.png")))png.Save(file);
    Check(pixels[3]==220 && pixels[0]==0,"Surrounding area is not dimmed with transparency");
    int middle=(350*1000+500)*4;Check(pixels[middle+3]==255 && pixels[middle+2]>100,"Cover is not visible at the center");
    // For a 3:2 cover fitted into 936x636, its complete image is 936x624.
    Check(pixels[(30*1000+500)*4+3]==220 && pixels[(40*1000+500)*4+3]==255 && pixels[(670*1000+500)*4+3]==220,"Cover was cropped, distorted or not centered: "+pixels[(30*1000+500)*4+3]+","+pixels[(40*1000+500)*4+3]+","+pixels[(670*1000+500)*4+3]+" surface="+viewer.Surface.RenderSize+" artwork="+viewer.Artwork.RenderSize+" position="+viewer.Artwork.TranslatePoint(new Point(),viewer.Surface));
    var key=new KeyEventArgs(Keyboard.PrimaryDevice,inputSource,0,Key.Escape){RoutedEvent=PreviewKeyDownEvent};viewer.RaiseEvent(key);
    Check(closed && key.Handled,"Esc did not close the viewer");
   }
   finally{if(!closed)viewer.Close();}
   var reopened=new CoverViewer(cover,bounds);bool clickedClosed=false;reopened.Closed+=(_,_)=>clickedClosed=true;
   var click=new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=MouseLeftButtonDownEvent};reopened.RaiseEvent(click);
   Check(clickedClosed && click.Handled,"Single click did not dismiss the reopened cover");
  }
  finally{Application.Current.ShutdownMode=previousShutdown;}
 }
}
