using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace DAIRPro;

internal sealed partial class FileBrowserWindow
{
 internal readonly Grid browserCaption=new(){Height=36,Background=Brushes.Transparent};
 internal readonly Button FullscreenControl=new(),MaximizeControl=new();
 bool BrowserFullscreen;bool browserDocked;
 protected override bool ForceSquareWindowCorners=>BrowserFullscreen||browserDocked;
 bool browserMoving;
 BrowserRect? pendingSnap;
 BrowserSnapPreview? snapPreview;
 internal volatile bool SnapPreviewVisible;
 BrowserRect fullscreenRestoreRect;
 WindowState fullscreenRestoreState;
 bool fullscreenRestoreDocked;

 [StructLayout(LayoutKind.Sequential)]internal struct BrowserRect{public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)]internal struct BrowserPoint{public int X,Y;}
 [StructLayout(LayoutKind.Sequential)]internal struct BrowserMonitor{public int Size;public BrowserRect Monitor,Work;public int Flags;}
 [DllImport("user32.dll")]internal static extern bool GetWindowRect(IntPtr hwnd,out BrowserRect rect);
 [DllImport("user32.dll")]internal static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
 [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(BrowserPoint point,uint flags);
 [DllImport("user32.dll",CharSet=CharSet.Auto)]internal static extern bool GetMonitorInfo(IntPtr monitor,ref BrowserMonitor info);
 [DllImport("user32.dll")]internal static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
 [DllImport("user32.dll")]static extern bool GetCursorPos(out BrowserPoint point);
 [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
 [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out BrowserRect value,int size);
 delegate bool MonitorCallback(IntPtr monitor,IntPtr hdc,IntPtr rect,IntPtr data);
 [DllImport("user32.dll")]static extern bool EnumDisplayMonitors(IntPtr hdc,IntPtr clip,MonitorCallback callback,IntPtr data);
 internal static List<BrowserMonitor> ReadMonitors()
 {
  var monitors=new List<BrowserMonitor>();MonitorCallback callback=(monitor,_,_,_)=>{var info=new BrowserMonitor{Size=Marshal.SizeOf<BrowserMonitor>()};if(GetMonitorInfo(monitor,ref info))monitors.Add(info);return true;};
  EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,callback,IntPtr.Zero);return monitors;
 }

 void InitializeBrowserChrome()
 {
  WindowStyle=WindowStyle.None;
  WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=36,ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
  browserCaption.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});browserCaption.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  browserCaption.Children.Add(new TextBlock{Text=Title,FontSize=12,Margin=new Thickness(14,0,8,0),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
  var buttons=new StackPanel{Orientation=Orientation.Horizontal};Grid.SetColumn(buttons,1);browserCaption.Children.Add(buttons);
  var minimize=new Button();var close=new Button();
  foreach(var (button,glyph,ru,en) in new[]{(FullscreenControl,"\uE740","Полный экран (F11)","Fullscreen (F11)"),(minimize,"\uE921","Свернуть","Minimize"),(MaximizeControl,"\uE922","Развернуть","Maximize"),(close,"\uE8BB","Закрыть","Close")})
  {
   button.Content=glyph;button.FontFamily=new FontFamily("Segoe MDL2 Assets");button.FontSize=10;button.Width=40;button.Height=36;button.Padding=new Thickness(0);button.HorizontalContentAlignment=HorizontalAlignment.Center;button.ToolTip=Tr(ru,en);
   System.Windows.Automation.AutomationProperties.SetName(button,Tr(ru,en));WindowChrome.SetIsHitTestVisibleInChrome(button,true);buttons.Children.Add(button);
  }
  FullscreenControl.Click+=(_,_)=>ToggleBrowserFullscreen();minimize.Click+=(_,_)=>SystemCommands.MinimizeWindow(this);
  MaximizeControl.Click+=(_,_)=>{if(BrowserFullscreen)ToggleBrowserFullscreen();else WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;};close.Click+=(_,_)=>Close();
  StateChanged+=(_,_)=>{bool max=WindowState==WindowState.Maximized;MaximizeControl.Content=max?"\uE923":"\uE922";MaximizeControl.ToolTip=max?Tr("Восстановить","Restore"):Tr("Развернуть","Maximize");};
  Activated+=(_,_)=>{if(BrowserFullscreen)ShellFullscreen.Mark(new WindowInteropHelper(this).Handle,true);};
  SourceInitialized+=(_,_)=>HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(BrowserWindowHook);
  Closed+=(_,_)=>{snapPreview?.Close();snapPreview=null;SnapPreviewVisible=false;if(BrowserFullscreen)ShellFullscreen.Mark(new WindowInteropHelper(this).Handle,false);};
 }
 internal void ToggleBrowserFullscreen()
 {
  var hwnd=new WindowInteropHelper(this).Handle;if(hwnd==IntPtr.Zero)return;
  var chrome=WindowChrome.GetWindowChrome(this);
  if(!BrowserFullscreen)
  {
   var info=new BrowserMonitor{Size=Marshal.SizeOf<BrowserMonitor>()};
   if(!GetWindowRect(hwnd,out fullscreenRestoreRect) || !GetMonitorInfo(MonitorFromWindow(hwnd,2),ref info))return;
   fullscreenRestoreState=WindowState;var visible=VisibleBounds(hwnd,fullscreenRestoreRect);
   int tolerance=(int)Math.Ceiling(12*Math.Max(1,GetDpiForWindow(hwnd)/96d));int side=fullscreenRestoreState==WindowState.Normal?HalfSide(info.Work,visible,tolerance):0;
   fullscreenRestoreDocked=side!=0;WindowState=WindowState.Normal;BrowserFullscreen=true;chrome.CaptionHeight=0;chrome.ResizeBorderThickness=new Thickness(0);SetDockedAppearance(true);
   if(side==0)MoveNative(hwnd,info.Monitor);else MoveVisible(hwnd,HalfMonitor(info.Monitor,side));ShellFullscreen.Mark(hwnd,true);
  }
  else
  {
   BrowserFullscreen=false;ShellFullscreen.Mark(hwnd,false);WindowState=WindowState.Normal;chrome.CaptionHeight=36;chrome.ResizeBorderThickness=new Thickness(6);SetDockedAppearance(fullscreenRestoreDocked);
   MoveNative(hwnd,fullscreenRestoreRect);if(fullscreenRestoreState==WindowState.Maximized)WindowState=WindowState.Maximized;
  }
  FullscreenControl.Content=BrowserFullscreen?"\uE73F":"\uE740";FullscreenControl.ToolTip=BrowserFullscreen?Tr("Выйти из полного экрана (Esc)","Exit fullscreen (Esc)"):Tr("Полный экран (F11)","Fullscreen (F11)");
 }
 static bool MoveNative(IntPtr hwnd,BrowserRect rect)=>SetWindowPos(hwnd,IntPtr.Zero,rect.Left,rect.Top,rect.Right-rect.Left,rect.Bottom-rect.Top,0x0014);
 internal static BrowserRect VisibleBounds(IntPtr hwnd,BrowserRect fallback)
 {
  if(DwmGetWindowAttribute(hwnd,9,out var visible,Marshal.SizeOf<BrowserRect>())!=0 || visible.Right<=visible.Left || visible.Bottom<=visible.Top)return fallback;
  return visible;
 }
 internal static BrowserRect HalfMonitor(BrowserRect monitor,int side)
 {
  int mid=monitor.Left+(monitor.Right-monitor.Left)/2;
  return new BrowserRect{Left=side<0?monitor.Left:mid,Top=monitor.Top,Right=side<0?mid:monitor.Right,Bottom=monitor.Bottom};
 }
 internal static int HalfSide(BrowserRect work,BrowserRect rect,int tolerance)
 {
  bool Near(int a,int b)=>Math.Abs((long)a-b)<=tolerance;
  int mid=work.Left+(work.Right-work.Left)/2;
  if(!Near(rect.Top,work.Top) || !Near(rect.Bottom,work.Bottom))return 0;
  if(Near(rect.Left,work.Left) && Near(rect.Right,mid))return -1;
  if(Near(rect.Left,mid) && Near(rect.Right,work.Right))return 1;
  return 0;
 }
 internal static bool MoveVisible(IntPtr hwnd,BrowserRect target)
 {
  if(!MoveNative(hwnd,target))return false;
  if(!GetWindowRect(hwnd,out var raw))return true;
  var frame=VisibleBounds(hwnd,raw);
  var adjusted=new BrowserRect{Left=target.Left+(raw.Left-frame.Left),Top=target.Top+(raw.Top-frame.Top),Right=target.Right+(raw.Right-frame.Right),Bottom=target.Bottom+(raw.Bottom-frame.Bottom)};
  return adjusted.Left==raw.Left && adjusted.Top==raw.Top && adjusted.Right==raw.Right && adjusted.Bottom==raw.Bottom || MoveNative(hwnd,adjusted);
 }
 void SetDockedAppearance(bool docked){browserDocked=docked;RefreshWindowCorners();}
 internal static BrowserRect? SnapBounds(BrowserRect monitor,BrowserRect work,BrowserRect window,BrowserPoint cursor,int margin)
 {
  if(cursor.Y<monitor.Top+margin || cursor.Y>=monitor.Bottom || cursor.X<monitor.Left || cursor.X>=monitor.Right)return null;
  int mid=work.Left+(work.Right-work.Left)/2;
  bool left=window.Left<=monitor.Left+margin,right=window.Right>=monitor.Right-margin;
  if(left && (!right || cursor.X<monitor.Left+(monitor.Right-monitor.Left)/2))return new BrowserRect{Left=work.Left,Top=work.Top,Right=mid,Bottom=work.Bottom};
  if(right)return new BrowserRect{Left=mid,Top=work.Top,Right=work.Right,Bottom=work.Bottom};
  return null;
 }
 void UpdateSnapPreview(BrowserRect? bounds)
 {
  pendingSnap=bounds;
  if(bounds is not {} rect){snapPreview?.Hide();SnapPreviewVisible=false;return;}
  snapPreview??=new BrowserSnapPreview();snapPreview.ShowBounds(rect);SnapPreviewVisible=true;
 }
 IntPtr BrowserWindowHook(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam,ref bool handled)
 {
  if(message==0x0231){browserMoving=false;UpdateSnapPreview(null);SetDockedAppearance(false);}
  else if(message==0x0216 && !BrowserFullscreen && lparam!=IntPtr.Zero)
  {
   browserMoving=true;var info=new BrowserMonitor{Size=Marshal.SizeOf<BrowserMonitor>()};
   if(GetCursorPos(out var cursor) && GetMonitorInfo(MonitorFromPoint(cursor,2),ref info))
   {
    int margin=(int)Math.Ceiling(16*Math.Max(1,GetDpiForWindow(hwnd)/96d));
    UpdateSnapPreview(SnapBounds(info.Monitor,info.Work,Marshal.PtrToStructure<BrowserRect>(lparam),cursor,margin));
   }
   else UpdateSnapPreview(null);
  }
  else if(message==0x0232 && browserMoving && !BrowserFullscreen && WindowState==WindowState.Normal)
  {
   browserMoving=false;var bounds=pendingSnap;UpdateSnapPreview(null);
   if(bounds is { } snap)Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{if(IsVisible && !BrowserFullscreen && WindowState==WindowState.Normal){SetDockedAppearance(true);MoveVisible(hwnd,snap);}}));
  }
  else if(message==0x0232){browserMoving=false;UpdateSnapPreview(null);}
  return IntPtr.Zero;
 }
}

internal sealed class BrowserSnapPreview:Window
{
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetWindowLong(IntPtr hwnd,int index);
 [DllImport("user32.dll",EntryPoint="SetWindowLongW")]static extern int SetWindowLong(IntPtr hwnd,int index,int value);
 internal BrowserSnapPreview()
 {
  WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=false;ShowActivated=false;IsHitTestVisible=false;Topmost=true;ResizeMode=ResizeMode.NoResize;
  Left=-10000;Top=-10000;Width=100;Height=100;
  Content=new Border{CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(2),BorderBrush=new SolidColorBrush(Color.FromArgb(160,205,215,225)),Background=new SolidColorBrush(Color.FromArgb(62,160,180,200)),Margin=new Thickness(3)};
  SourceInitialized+=(_,_)=>{var hwnd=new WindowInteropHelper(this).Handle;SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x08000020);};
 }
 internal void ShowBounds(FileBrowserWindow.BrowserRect bounds)
 {
  if(!IsVisible)Show();var hwnd=new WindowInteropHelper(this).Handle;
  FileBrowserWindow.SetWindowPos(hwnd,IntPtr.Zero,bounds.Left,bounds.Top,bounds.Right-bounds.Left,bounds.Bottom-bounds.Top,0x0014);
 }
}
