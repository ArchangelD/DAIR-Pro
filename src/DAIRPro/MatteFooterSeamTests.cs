using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DAIRPro;

public partial class MainWindow
{
 async Task VerifyMatteFooterSeamAsync(string directory)
 {
  async Task Idle()
  {
   await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);UpdateLayout();await Task.Delay(150);
  }
  void Save(BitmapSource frame,string name)
  {
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(frame));
   using var stream=File.Create(Path.Combine(directory,name+".png"));png.Save(stream);
  }
  BitmapSource Native(string file)
  {
   var image=ThemeScreenCapture.CaptureTestHwnd(this)??throw new Exception("Test native HWND unavailable");
   Save(image,file);return image;
  }
  void Raster(string file,double dpi)
  {
   var bitmap=new RenderTargetBitmap((int)Math.Floor(RootSurface.ActualWidth*dpi),(int)Math.Floor(RootSurface.ActualHeight*dpi),96*dpi,96*dpi,PixelFormats.Pbgra32);
   bitmap.Render(RootSurface);Save(bitmap,file);
  }
  var dpi=VisualTreeHelper.GetDpi(this);
  Color Pixel(BitmapSource bitmap,Point p)
  {
   var raw=new byte[4];bitmap.CopyPixels(new Int32Rect((int)Math.Round(p.X*dpi.DpiScaleX),(int)Math.Round(p.Y*dpi.DpiScaleY),1,1),raw,4,0);
   return Color.FromRgb(raw[2],raw[1],raw[0]);
  }
  int Delta(Color a,Color b)=>Math.Max(Math.Abs(a.R-b.R),Math.Max(Math.Abs(a.G-b.G),Math.Abs(a.B-b.B)));
  preferences.Theme="glass";preferences.FooterTransparency=.35;ApplyTheme();await Idle();
  if(neutralBody?.OpacityMask is null||FooterTint.Background!=Brushes.Transparent)throw new Exception("Matte layer not engaged");
  var origin=FooterSurface.TranslatePoint(new Point(42,0),this);
  int Seam(BitmapSource bitmap)
  {
   var above=Pixel(bitmap,new Point(origin.X,origin.Y-10));int peak=0;
   for(int y=0;y<=36;y++)peak=Math.Max(peak,Delta(above,Pixel(bitmap,new Point(origin.X,origin.Y+y))));
   return peak;
  }
  // Capture the same realized HWND with the previous fill recipe, without
  // rebuilding layout, changing desktop wallpaper, or touching live data.
  neutralBody.OpacityMask=null;FooterBlur.UseInheritedBackdrop(false);FooterFrostLayer.OpacityMask=defaultFooterMask;
  FooterTint.Background=new SolidColorBrush(Color.FromArgb(166,footerArtworkTint.R,footerArtworkTint.G,footerArtworkTint.B));await Idle();
  var previous=Seam(Native("matte-before"));
  neutralBodyEdge=double.NaN;UpdateNeutralFooterFade();ApplyFooterGlass();await Idle();
  bool nativeGlass=Background==Brushes.Transparent;var fixedSeam=Seam(Native("matte-after"));Raster("matte-after-100",1);Raster("matte-after-150",1.5);
  if(fixedSeam>3 || (previous>4&&fixedSeam>=previous*.5))throw new Exception($"Matte empty seam: {previous}→{fixedSeam}");
  var marker=new Border{Background=Brushes.Lime,Width=125,Height=68,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(25,FooterSurface.TranslatePoint(new Point(),BodyGrid).Y+42,0,0)};
  Grid.SetColumn(marker,1);Panel.SetZIndex(marker,999);BodyGrid.Children.Add(marker);await Idle();
  var edge=marker.TranslatePoint(new Point(marker.Width,30),this);
  var blurred=Native("matte-edge-blurred");int spread=Pixel(blurred,new Point(edge.X+4,edge.Y)).G-Pixel(blurred,new Point(edge.X+16,edge.Y)).G;
  int hardStep=Delta(Pixel(blurred,new Point(edge.X-1,edge.Y)),Pixel(blurred,new Point(edge.X+1,edge.Y)));
  if(spread<3||hardStep>45)throw new Exception($"Matte cover edge not frosted: spread {spread}, edge step {hardStep}");
  if(!SeekBar.IsHitTestVisible||FooterBlur.IsHitTestVisible)throw new Exception("Footer hit-testing changed");
  preferences.FooterTransparency=0;ApplyFooterGlass();await Idle();
  var noBlur=Native("matte-edge-zero");int zeroDifference=Delta(Pixel(noBlur,new Point(edge.X-15,edge.Y)),Pixel(noBlur,new Point(edge.X+16,edge.Y)));
  if(zeroDifference>3)throw new Exception("Zero transparency exposes sharp cover");
  BodyGrid.Children.Remove(marker);
  var neutralChecks=new List<object>();
  foreach(string theme in new[]{"graphite","breath"})
  {
   preferences.Theme=theme;preferences.FooterTransparency=.35;ApplyTheme();await Idle();
   if(FooterTint.Background!=Brushes.Transparent||neutralBody.OpacityMask is null)throw new Exception(theme+" has an independent footer color");
   footerArtworkTint=Colors.Crimson;ApplyFooterGlass();await Idle();var warm=Native(theme+"-neutral-warm");
   footerArtworkTint=Colors.Blue;ApplyFooterGlass();await Idle();var cool=Native(theme+"-neutral-cool");
   var region=new Point(origin.X,origin.Y+68);
   int pictureDelta=Delta(Pixel(warm,region),Pixel(cool,region));int neutralSeam=Seam(cool);
   if(pictureDelta!=0||neutralSeam>3)throw new Exception($"{theme}: footer follows album {pictureDelta} or seam {neutralSeam}");
   neutralChecks.Add(new{theme,pictureDelta,neutralSeam});
  }
  preferences.Theme="album";preferences.FooterTransparency=.35;ApplyTheme();await Idle();
  if(neutralBody.OpacityMask is null||FooterFrostLayer.OpacityMask!=defaultFooterMask)throw new Exception("Album theme inherits matte mask");
  File.WriteAllText(Path.Combine(directory,"matte-seam.json"),JsonSerializer.Serialize(new{previous,fixedSeam,spread,hardStep,zeroDifference,dpi=dpi.PixelsPerInchX,nativeGlass,neutralChecks,passed=true}));
 }
}
