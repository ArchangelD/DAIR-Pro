using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;
internal static class HeaderWordmarks
{
 static readonly Lazy<DrawingImage> Ice=new(()=>Load("Ice")),Pearl=new(()=>Load("Pearl"));
 static DrawingImage Load(string style){
  var b=new BitmapImage();b.BeginInit();b.UriSource=new Uri("pack://application:,,,/Assets/DAIRProHeader-"+style+".png");b.CacheOption=BitmapCacheOption.OnLoad;b.EndInit();b.Freeze();
  var d=new DrawingImage(new ImageDrawing(b,new Rect(0,0,b.PixelWidth,b.PixelHeight)));d.Freeze();return d;
 }
 internal static DrawingImage Get(string style)=>style=="pearl"?Pearl.Value:Ice.Value;
 internal static void Resize(Grid host,bool compact){host.Height=compact?30:34;host.Width=host.Height*839.0/210.0;}
}
