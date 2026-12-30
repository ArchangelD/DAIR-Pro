using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
namespace DAIRPro;
public partial class MainWindow
{
 double artworkNeutrality;
 internal double DialogWindowRounding=>preferences.WindowRounding;
 internal double DialogWindowTransparency=>Appearance.EffectiveWindowTransparency(preferences);
 void UpdateMainFrame()
 {
  if(WindowState==WindowState.Minimized)return;
  bool normal=!fullscreen && WindowState==WindowState.Normal;
  double radius=normal?WindowCorners.Radius(preferences.WindowRounding,24):0;
  RootSurface.BorderThickness=new Thickness(0);RootSurface.Padding=new Thickness(normal?1:0);RootSurface.CornerRadius=new CornerRadius(radius);
  MainOutline.BorderThickness=new Thickness(0);MainOutline.CornerRadius=RootSurface.CornerRadius;MainOutline.Visibility=Visibility.Collapsed;MainOutline.Margin=new Thickness(normal?-1:0);
  // WPF WindowChrome passes this value as the GDI ellipse *diameter*.
  // Keep the actual native radius equal to the painted Border radius, allowing its antialiased stroke to remain visible.
  mainRendererBackdrop?.Radius(radius);
  UpdateMainClip();var hwnd=new WindowInteropHelper(this).Handle;if(hwnd==IntPtr.Zero)return;
  try
  {
   int dark=1,round=1,noBorder=unchecked((int)0xFFFFFFFE);
   DwmSetWindowAttribute(hwnd,20,ref dark,sizeof(int));DwmSetWindowAttribute(hwnd,33,ref round,sizeof(int));
   // The client draws one consistent light rim; avoid a second native outline.
   DwmSetWindowAttribute(hwnd,34,ref noBorder,sizeof(int));
  }catch(Exception ex){App.Log(ex);}
 }
 void UpdateMainClip()
 {
  // Clip only the inset content. Clipping the Border itself antialiases its
  // stroke twice and cuts away the corner rim. DWM adds no second rounding.
  RootSurface.Clip=null;
  MainContents.Clip=!fullscreen && WindowState==WindowState.Normal && MainContents.ActualWidth>0 && MainContents.ActualHeight>0
   && preferences.WindowRounding>0?new RectangleGeometry(new Rect(MainContents.RenderSize),Math.Max(0,RootSurface.CornerRadius.TopLeft-.5),Math.Max(0,RootSurface.CornerRadius.TopLeft-.5)):null;
 }
 void UpdateInspectorSeparator()
 {
  // The separator follows its position in the scrolling card, but is drawn
  // outside the padded viewport so it reaches both panel edges/scrollbar lane.
  double y=InspectorDividerAnchor.TranslatePoint(new Point(),InspectorSurface).Y;
  bool visible=InspectorDividerAnchor.IsVisible && double.IsFinite(y) && y>=0 && y+1<=InspectorSurface.ActualHeight;
  InspectorSeparator.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
  if(visible && InspectorSeparator.RenderTransform is TranslateTransform offset && offset.Y!=y)offset.Y=y;
 }
 void UpdateMainDividers()
 {
  // Keep structural widths and hit targets; normal themes no longer draw separator rules.
  var rule=SystemParameters.HighContrast?SystemColors.WindowTextBrush:Brushes.Transparent;
  if(!ReferenceEquals(Resources["MainDivider"],rule))Resources["MainDivider"]=rule;
 }
}
