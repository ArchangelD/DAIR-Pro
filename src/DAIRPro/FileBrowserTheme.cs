using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DAIRPro;

// Only static artwork surfaces are shared. Animated themes keep the cover tint without a moving gradient.
internal sealed partial class FileBrowserWindow
{
 readonly VisualBrush observedTheme=new(){AutoLayoutContent=false,Stretch=Stretch.Fill};
 readonly Border themeVeil=new(){IsHitTestVisible=false};
 internal Visual? BrowserStyleVisual=>observedTheme.Visual;
 void ClearBrowserAppearance()=>observedTheme.Visual=null;
}

public partial class MainWindow
{
 internal Visual? BrowserStyleLayer()=>preferences.Theme switch
 {
  "album" when AlbumBackground.Source!=null=>AlbumBackground,
  "deep" when DeepSurface.Background!=null=>DeepSurface,
  _=>null
 };
}