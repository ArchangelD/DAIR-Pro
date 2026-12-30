using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
namespace DAIRPro;

// Keep native Track drag/value calculations, including its own minimum-thumb allocation.
public sealed class ScrollGripTrack: System.Windows.Controls.Primitives.Track
{
 protected override Size ArrangeOverride(Size size)
 {
  bool vertical=Orientation==Orientation.Vertical;
  double length=vertical?size.Height:size.Width;
  // Leave travel room in small popups/viewports instead of hiding a thumb longer than its track.
  double minimum=Math.Min(64,Math.Max(0,length)/2);
  var key=vertical?SystemParameters.VerticalScrollBarButtonHeightKey:SystemParameters.HorizontalScrollBarButtonWidthKey;
  double resource=minimum*2; // WPF Track uses half the scroll-button metric as its minimum.
  if(Resources[key] is not double previous || previous!=resource)Resources[key]=resource;
  return base.ArrangeOverride(size);
 }
}
