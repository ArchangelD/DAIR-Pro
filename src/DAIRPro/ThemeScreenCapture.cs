using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DAIRPro;

// A glass window contains transparent pixels: a WPF-only capture cannot include
// the compositor's blurred desktop. Copy the already-composed foreground frame
// to memory so the old theme stays visually intact while DWM changes modes.
internal static class ThemeScreenCapture
{
 [StructLayout(LayoutKind.Sequential)]struct BitmapInfoHeader
 {public uint Size;public int Width,Height;public ushort Planes,BitCount;public uint Compression,SizeImage;public int XPelsPerMeter,YPelsPerMeter;public uint ClrUsed,ClrImportant;}
 [StructLayout(LayoutKind.Sequential)]struct BitmapInfo{public BitmapInfoHeader Header;public uint Colors;}
 [DllImport("dwmapi.dll")]static extern int DwmFlush();
 internal static void FlushComposition(){try{DwmFlush();}catch(DllNotFoundException){}}
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr hwnd);
 [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
 [DllImport("user32.dll")]static extern int GetSystemMetrics(int index);
 [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleBitmap(IntPtr dc,int width,int height);
 [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
 [DllImport("gdi32.dll")]static extern bool BitBlt(IntPtr dest,int x,int y,int width,int height,IntPtr src,int sx,int sy,uint operation);
 [DllImport("gdi32.dll")]static extern int GetDIBits(IntPtr dc,IntPtr bitmap,uint first,uint count,byte[] bits,ref BitmapInfo info,uint usage);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
 [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);

 internal static BitmapSource? Capture(Window window,FrameworkElement surface,int width,int height,DpiScale dpi,bool verifiedSyntheticTopmostFixture=false)
 {
  var hwnd=new WindowInteropHelper(window).Handle;
  if(hwnd==IntPtr.Zero || (!verifiedSyntheticTopmostFixture&&GetForegroundWindow()!=hwnd) || window.Opacity<.999)return null;
  FlushComposition();
  var point=surface.PointToScreen(new Point());int x=(int)Math.Round(point.X),y=(int)Math.Round(point.Y);
  int vx=GetSystemMetrics(76),vy=GetSystemMetrics(77),vw=GetSystemMetrics(78),vh=GetSystemMetrics(79);
  if(x<vx || y<vy || (long)x+width>vx+vw || (long)y+height>vy+vh)return null;
  IntPtr screen=IntPtr.Zero,memory=IntPtr.Zero,bitmap=IntPtr.Zero,old=IntPtr.Zero;
  try
  {
   screen=GetDC(IntPtr.Zero);if(screen==IntPtr.Zero)return null;
   memory=CreateCompatibleDC(screen);bitmap=CreateCompatibleBitmap(screen,width,height);if(memory==IntPtr.Zero || bitmap==IntPtr.Zero)return null;
   old=SelectObject(memory,bitmap);
   if(old==IntPtr.Zero || !BitBlt(memory,0,0,width,height,screen,x,y,0x40CC0020))return null;
   SelectObject(memory,old);old=IntPtr.Zero;
   var info=new BitmapInfo{Header=new BitmapInfoHeader{Size=(uint)Marshal.SizeOf<BitmapInfoHeader>(),Width=width,Height=-height,Planes=1,BitCount=32}};
   var pixels=new byte[checked(width*height*4)];
   if(GetDIBits(memory,bitmap,0,(uint)height,pixels,ref info,0)!=height)return null;
   for(int i=3;i<pixels.Length;i+=4)pixels[i]=255;
   var result=BitmapSource.Create(width,height,96*dpi.DpiScaleX,96*dpi.DpiScaleY,PixelFormats.Bgra32,null,pixels,width*4);result.Freeze();return result;
  }
  finally{if(old!=IntPtr.Zero && memory!=IntPtr.Zero)SelectObject(memory,old);if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);if(memory!=IntPtr.Zero)DeleteDC(memory);if(screen!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screen);}
 }
 [StructLayout(LayoutKind.Sequential)]struct TestRect{public int left,top,right,bottom;}
 [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr hwnd,IntPtr target,uint flags);
 [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr hwnd,out TestRect rect);
 internal static BitmapSource? CaptureTestHwnd(Window window)
 {
  var hwnd=new WindowInteropHelper(window).Handle;
  if(hwnd==IntPtr.Zero || !GetClientRect(hwnd,out var rect))return null;int width=rect.right,height=rect.bottom;var dpi=VisualTreeHelper.GetDpi(window);
  IntPtr screen=IntPtr.Zero,memory=IntPtr.Zero,bitmap=IntPtr.Zero,old=IntPtr.Zero;
  try
  {
   screen=GetDC(hwnd);if(screen==IntPtr.Zero)return null;
   memory=CreateCompatibleDC(screen);bitmap=CreateCompatibleBitmap(screen,width,height);if(memory==IntPtr.Zero || bitmap==IntPtr.Zero)return null;
   old=SelectObject(memory,bitmap);
   if(old==IntPtr.Zero || !PrintWindow(hwnd,memory,3))return null;
   SelectObject(memory,old);old=IntPtr.Zero;
   var info=new BitmapInfo{Header=new BitmapInfoHeader{Size=(uint)Marshal.SizeOf<BitmapInfoHeader>(),Width=width,Height=-height,Planes=1,BitCount=32}};
   var pixels=new byte[checked(width*height*4)];
   if(GetDIBits(memory,bitmap,0,(uint)height,pixels,ref info,0)!=height)return null;
   for(int i=3;i<pixels.Length;i+=4)pixels[i]=255;
   var result=BitmapSource.Create(width,height,96*dpi.DpiScaleX,96*dpi.DpiScaleY,PixelFormats.Bgra32,null,pixels,width*4);result.Freeze();return result;
  }
  finally{if(old!=IntPtr.Zero && memory!=IntPtr.Zero)SelectObject(memory,old);if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);if(memory!=IntPtr.Zero)DeleteDC(memory);if(screen!=IntPtr.Zero)ReleaseDC(hwnd,screen);}
 }
}
