using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;
public partial class MainWindow
{
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out NativeRect rect);
 public async Task VerifyWindowBoundsAsync(string directory,IEnumerable<string>? fixtures=null)
 {
  timer.Stop();await InitializeLibraryAsync(fixtures??[]);if(tracks.Count>0)TrackGrid.SelectedItem=tracks[0];SetAlbumView(false,false);
  var cases=new List<object>();
  void Check(NativeRect monitor,NativeRect work,int x,int y,int width,int height)
  {
   var bounds=new MinMaxInfo();ApplyWorkArea(ref bounds,monitor,work);
   if(bounds.MaxPosition.X!=x || bounds.MaxPosition.Y!=y || bounds.MaxSize.X!=width || bounds.MaxSize.Y!=height)throw new Exception("Monitor work-area bounds failed");
   cases.Add(new{x,y,width,height});
  }
  Check(new(){Right=2560,Bottom=1440},new(){Right=2560,Bottom=1380},0,0,2560,1380);
  Check(new(){Left=-1920,Right=0,Bottom=1080},new(){Left=-1872,Right=0,Bottom=1080},48,0,1872,1080);
  Check(new(){Top=-1440,Right=2560,Bottom=0},new(){Top=-1400,Right=2560,Bottom=0},0,40,2560,1400);
  ShowInTaskbar=false;ShowActivated=false;Opacity=0;Left=100;Top=100;
  try
  {
   Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   var hwnd=new WindowInteropHelper(this).Handle;var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
   if(!GetMonitorInfo(MonitorFromWindow(hwnd,2),ref info))throw new Exception("Cannot read monitor work area");
   var nativeInfo=new MinMaxInfo();IntPtr nativeData=Marshal.AllocHGlobal(Marshal.SizeOf<MinMaxInfo>());
   try
   {
    Marshal.StructureToPtr(nativeInfo,nativeData,false);bool handled=false;WindowBoundsHook(hwnd,0x0024,IntPtr.Zero,nativeData,ref handled);
    nativeInfo=Marshal.PtrToStructure<MinMaxInfo>(nativeData);var dpi=VisualTreeHelper.GetDpi(this);
    if(!handled || nativeInfo.MinTrackSize.X<(int)Math.Ceiling(MinWidth*dpi.DpiScaleX) || nativeInfo.MinTrackSize.Y<(int)Math.Ceiling(MinHeight*dpi.DpiScaleY))throw new Exception("Native resize does not enforce the WPF minimum at monitor DPI");
    var existing=new MinMaxInfo{MinTrackSize=new NativePoint{X=2000,Y=1500}};ApplyNativeMinimum(ref existing,850,540,1,1);
    if(existing.MinTrackSize.X!=2000 || existing.MinTrackSize.Y!=1500)throw new Exception("Native minimum weakened a stricter system constraint");
    var scaled=new MinMaxInfo();ApplyNativeMinimum(ref scaled,850,540,1.5,1.5);
    if(scaled.MinTrackSize.X!=1275 || scaled.MinTrackSize.Y!=810)throw new Exception("High-DPI minimum is incorrect");
   }
   finally{Marshal.FreeHGlobal(nativeData);}
   Maximize_Click(this,new());await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);UpdateLayout();
   FitTrackColumns();UpdateLayout();await WaitVisibleThumbnailsAsync();
   if(WindowState!=WindowState.Maximized || !GetWindowRect(hwnd,out var rect))throw new Exception("Native maximization failed");
   var seekBottom=SeekBar.PointToScreen(new Point(SeekBar.ActualWidth/2,SeekBar.ActualHeight));
   var contentBottom=RootSurface.PointToScreen(new Point(RootSurface.ActualWidth/2,RootSurface.ActualHeight));
   if(rect.Bottom>info.Work.Bottom+1 || rect.Right>info.Work.Right+1 || rect.Left<info.Work.Left-1 || rect.Top<info.Work.Top-1 || seekBottom.Y>info.Work.Bottom || contentBottom.Y>info.Work.Bottom+1)throw new Exception($"Maximized player overlaps taskbar: windowBottom={rect.Bottom}, contentBottom={contentBottom.Y}, workBottom={info.Work.Bottom}, seekBottom={seekBottom.Y}");
   double fullWidth=RootSurface.ActualWidth,coverWidth=CoverFrame.ActualWidth,normalInspector=Math.Clamp(fullWidth*.28,280,520);
   double formatLeft=TrackGrid.Columns.Take(3).Sum(c=>c.ActualWidth),timeLeft=formatLeft+TrackGrid.Columns[3].ActualWidth;
   double oldFormatLeft=TrackGrid.ActualWidth-119-54-18;
   if(fullWidth>=1000 && Math.Abs(InspectorColumn.ActualWidth-normalInspector)>1)throw new Exception("Maximized cover did not return to its original size");
   if(Math.Abs(CoverFrame.ActualWidth-CoverFrame.ActualHeight)>1 || CoverFrame.ActualWidth>=InspectorColumn.ActualWidth)throw new Exception("Cover is not contained and square");
   if(TrackGrid.ActualWidth>=700 && (Math.Abs(oldFormatLeft-formatLeft-119)>1 || Math.Abs(timeLeft-oldFormatLeft-96)>1))throw new Exception("Format was moved or Time did not move right to its requested maximized position");
   if(fullWidth>=1000 && !preferences.ShowHeaderLogo && Math.Abs(CoverFrame.TranslatePoint(new Point(),MainContents).Y-27)>1)throw new Exception("Maximized cover moved away from its target top after native resize");
   var bitmap=new RenderTargetBitmap((int)Math.Ceiling(fullWidth),(int)Math.Ceiling(RootSurface.ActualHeight),96,96,PixelFormats.Pbgra32);bitmap.Render(RootSurface);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(directory,"maximized-layout.png")))png.Save(file);
   Maximize_Click(this,new());await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   UpdateLayout();FitTrackColumns();UpdateLayout();
   if(WindowState!=WindowState.Normal)throw new Exception("Restore from maximized failed");
   bool wideLogoHidden=RootSurface.ActualWidth>=1000 && !preferences.ShowHeaderLogo;
   double restoreWidth=RootSurface.ActualWidth<1000?Math.Clamp(RootSurface.ActualWidth*.29,205,520):Math.Clamp(RootSurface.ActualWidth*(wideLogoHidden?.415:.28),280,wideLogoHidden?760:520);
   if(Math.Abs(InspectorColumn.ActualWidth-restoreWidth)>1 || Math.Abs(TrackGrid.Columns.Sum(c=>c.ActualWidth)-(TrackGrid.ActualWidth-18))>1)throw new Exception("Normal window retained maximized layout changes");
   File.WriteAllText(Path.Combine(directory,"window-bounds.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,syntheticMonitors=cases,actualMonitor=new{info.Work.Left,info.Work.Top,info.Work.Right,info.Work.Bottom},maximizedWindow=new{rect.Left,rect.Top,rect.Right,rect.Bottom},maximizedLayout=new{width=fullWidth,coverWidth,formatLeft,timeLeft,oldFormatLeft},seekBottomY=seekBottom.Y,contentBottomY=contentBottom.Y,restore=true,normalLayoutPreserved=true,nativeMinimum=true,scope="Actual native maximization, original square cover size, preserved maximized Format/Time positions and restoration to unchanged normal layout. Transparent diagnostic window; no desktop capture or sound."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{DisposePlayer();Close();}
 }
}
