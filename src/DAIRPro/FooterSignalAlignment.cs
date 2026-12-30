using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;
public partial class MainWindow
{
 // The left lane has its own space on wide windows, but in the compact layout
 // transport spans all columns. Render-only offsets track the existing seek
 // center without changing the transport, footer height, measure or click area.
 void FooterSignal_LayoutUpdated(object? sender,EventArgs e)
 {
  if(FooterSignalShift is null||FooterFavoriteShift is null||NowPlayingPanel is null||FavoriteButton is null||StatusText is null||SeekBar is null||FooterSurface is null)return;
  void SetOffset(System.Windows.Media.TranslateTransform transform,double y){if(Math.Abs(transform.Y-y)>.1)transform.Y=y;}
  if(Grid.GetRow(TransportPanel)!=0){SetOffset(FooterSignalShift,0);SetOffset(FooterFavoriteShift,0);return;}
  double height=FooterSurface.ActualHeight,panelHeight=NowPlayingPanel.ActualHeight,heartHeight=FavoriteButton.ActualHeight;
  if(height<=0||panelHeight<=0||heartHeight<=0||SeekBar.ActualHeight<=0)return;
  double oldShift=FooterSignalShift.Y,oldHeartShift=FooterFavoriteShift.Y;
  double top=NowPlayingPanel.TranslatePoint(new Point(),FooterSurface).Y-oldShift;
  double textCenter=StatusText.TranslatePoint(new Point(0,StatusText.ActualHeight/2),FooterSurface).Y-oldShift;
  double heartCenter=FavoriteButton.TranslatePoint(new Point(0,heartHeight/2),FooterSurface).Y-oldShift-oldHeartShift;
  double target=SeekBar.TranslatePoint(new Point(0,SeekBar.ActualHeight/2),FooterSurface).Y;
  if(!double.IsFinite(top)||!double.IsFinite(textCenter)||!double.IsFinite(heartCenter)||!double.IsFinite(target))return;
  // Keep the entire multiline button inside the footer even when labels wrap.
  const double inset=3;
  double min=inset-top,max=Math.Max(min,height-inset-panelHeight-top);
  double move=Math.Clamp(target-textCenter,min,max);
  double half=heartHeight/2,heartTarget=Math.Clamp(target,Math.Min(half+inset,height/2),Math.Max(height-half-inset,height/2));
  SetOffset(FooterSignalShift,move);SetOffset(FooterFavoriteShift,heartTarget-heartCenter-move);
 }
}