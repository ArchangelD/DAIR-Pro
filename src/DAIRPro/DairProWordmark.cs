using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace DAIRPro;
// Compatibility placeholder for the intentionally retired vinyl animation. The visible
// header is DairProLogoHost (Airy, glass, plain). There is no third-party art or decoder.
public sealed class DairProWordmark : ContentControl
{
 static DairProWordmark(){ForegroundProperty.OverrideMetadata(typeof(DairProWordmark),new FrameworkPropertyMetadata(Brushes.White,FrameworkPropertyMetadataOptions.AffectsRender|FrameworkPropertyMetadataOptions.Inherits));}
 public DairProWordmark(){IsHitTestVisible=false;Focusable=false;Visibility=Visibility.Collapsed;Opacity=0;}
 internal bool IsPlaying=>false;
 internal bool IsAnimationVisible=>false;
 internal void Configure(int selection,bool animations){Visibility=Visibility.Collapsed;Opacity=0;}
}
