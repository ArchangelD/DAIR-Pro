using System.Runtime.InteropServices;
using System.Windows.Media;
namespace DAIRPro;
public partial class MainWindow
{
 [StructLayout(LayoutKind.Sequential)]struct NativePoint {public int X,Y;}
 [StructLayout(LayoutKind.Sequential)]struct NativeRect {public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)]struct MonitorInfo {public int Size;public NativeRect Monitor,Work;public int Flags;}
 [StructLayout(LayoutKind.Sequential)]struct MinMaxInfo {public NativePoint Reserved,MaxSize,MaxPosition,MinTrackSize,MaxTrackSize;}
 [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
 [DllImport("user32.dll",CharSet=CharSet.Auto)]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
 static void ApplyWorkArea(ref MinMaxInfo size,NativeRect monitor,NativeRect work)
 {
  // Native rectangles are physical pixels, including monitors with negative origins.
  size.MaxPosition=new(){X=work.Left-monitor.Left,Y=work.Top-monitor.Top};
  size.MaxSize=new(){X=work.Right-work.Left,Y=work.Bottom-work.Top};
 }
 static void ApplyNativeMinimum(ref MinMaxInfo size,double width,double height,double dpiX,double dpiY)
 {
  // WM_GETMINMAXINFO uses physical pixels; WPF MinWidth/MinHeight use DIPs.
  if(double.IsFinite(width) && width>0 && double.IsFinite(dpiX) && dpiX>0)size.MinTrackSize.X=Math.Max(size.MinTrackSize.X,(int)Math.Ceiling(width*dpiX));
  if(double.IsFinite(height) && height>0 && double.IsFinite(dpiY) && dpiY>0)size.MinTrackSize.Y=Math.Max(size.MinTrackSize.Y,(int)Math.Ceiling(height*dpiY));
 }
 IntPtr WindowBoundsHook(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam,ref bool handled)
 {
  // Re-announce fullscreen after activation; Explorer controls the taskbar's
  // stacking when the user switches away, rather than a permanent Topmost flag.
  if(message==0x001C && fullscreen)FullscreenActivation(wparam!=IntPtr.Zero);
  if(fullscreen && message is 0x007E or 0x02E0)QueueFullscreenBounds();
  if(message==0x0218){if(wparam.ToInt32()==4)HandleSystemSleep();else if(wparam.ToInt32() is 7 or 18)HandleSystemWake();}
  if(message==0x0024 && lparam!=IntPtr.Zero)
  {
   var monitor=MonitorFromWindow(hwnd,2);var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
   if(monitor!=IntPtr.Zero && GetMonitorInfo(monitor,ref info))
   {
    var size=Marshal.PtrToStructure<MinMaxInfo>(lparam);ApplyMonitorBounds(ref size,info.Monitor,info.Work,fullscreen);
    if(!fullscreen){var dpi=VisualTreeHelper.GetDpi(this);ApplyNativeMinimum(ref size,MinWidth,MinHeight,dpi.DpiScaleX,dpi.DpiScaleY);}
    Marshal.StructureToPtr(size,lparam,false);handled=true;
   }
  }
  return IntPtr.Zero;
 }
 async void HandleSystemSleep()
 {
  if(!await EnsureAudioControlAsync())return;
  if(closing || (!audio.HasTrack && !openingTrack))return;
  CaptureListeningPosition();playCancellation?.Cancel();openingTrack=false;pendingSeek=null;PlayButton.IsEnabled=true;audio.CancelPreparedNext();
  try{audio.SuspendForDeviceLoss();}catch(Exception ex){App.Log(ex);}
  SetPausedTileTrack(audio.IsPaused&&audio.HasTrack?current:null);if(current is not null)current.IsPlaying=false;StatusText.Text=Localizer.T("Сон компьютера · воспроизведение на паузе");SetPlayIcon();
 }
 void HandleSystemWake()
 {
  if(closing)return;selectedOutputKey="";
  if(librarySession){libraryChanges.Audit();ScheduleLibraryRefresh(1500);}
  if(audio.HasTrack){UpdateOutputLabels();SetPlayIcon();StatusText.Text=Localizer.T("Компьютер вышел из сна · нажми Play для продолжения");}
 }
}
