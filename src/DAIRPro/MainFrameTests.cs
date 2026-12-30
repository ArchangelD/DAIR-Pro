using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
namespace DAIRPro;
public partial class MainWindow
{
 [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr value);
 [DllImport("gdi32.dll")]static extern bool PtInRegion(IntPtr region,int x,int y);
 [DllImport("user32.dll")]static extern int GetWindowRgn(IntPtr hwnd,IntPtr region);
 void VerifyInspectorSeparator(List<string> checks)
 {
  void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);}
  double y=InspectorDividerAnchor.TranslatePoint(new Point(),InspectorSurface).Y;
  bool visible=y>=0 && y+1<=InspectorSurface.ActualHeight;
  Check((InspectorSeparator.Visibility==Visibility.Visible)==visible,"inspector divider visibility follows its anchor inside the scroll viewport");
  if(!visible)return;
  var start=InspectorSeparator.TranslatePoint(new Point(),InspectorPanel);
  Check(Math.Abs(start.X)<.01 && Math.Abs(start.X+InspectorSeparator.ActualWidth-(InspectorPanel.ActualWidth-InspectorPanel.BorderThickness.Right))<.01,"inspector line reaches from the outer left edge to the vertical panel divider");
  Check(Math.Abs(InspectorSeparator.TranslatePoint(new Point(),InspectorSurface).Y-y)<.01,"full-width inspector line stays at its original metadata/processing boundary while scrolling");
  Check(!InspectorSeparator.IsHitTestVisible && ReferenceEquals(InspectorSeparator.Background,Resources["MainDivider"]),"extended separator keeps the live cover contrast and never intercepts input");
 }
 void VerifyFrameCorners(string directory,List<string> checks)
 {
  void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);}
  Check(AllowsTransparency&&MainOutline.Visibility==Visibility.Collapsed&&RootSurface.BorderThickness==new Thickness(0),"no native or duplicate main rim");
  var old=MainContents.Background;
  try{
   MainContents.Background=Brushes.DarkRed;
   foreach(int percent in new[]{100,125,150,175,200,250}){
    double scale=percent/100d;
    var image=new RenderTargetBitmap((int)Math.Round(RootSurface.ActualWidth*scale),(int)Math.Round(RootSurface.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
    image.Render(RootSurface);var p=new byte[image.PixelWidth*image.PixelHeight*4];image.CopyPixels(p,image.PixelWidth*4,0);
    int edge=(int)Math.Ceiling(RootSurface.CornerRadius.TopLeft*scale);
    if(edge>=5)for(int c=0;c<4;c++){
     int intermediate=0;
     for(int y=0;y<edge;y++)for(int x=0;x<edge;x++){
      int px=c%2==0?x:image.PixelWidth-1-x,py=c<2?y:image.PixelHeight-1-y,a=p[(py*image.PixelWidth+px)*4+3];
      if(x==0&&y==0)Check(a<48,"transparent outside corner at "+percent+"%");if(a>5&&a<250)intermediate++;
     }
     Check(intermediate>1,"antialiased edge at "+percent+"%");
    }
   }
  }finally{MainContents.Background=old;}
 }
}
