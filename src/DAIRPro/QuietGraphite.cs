using System.Windows.Controls;
namespace DAIRPro;
public partial class MainWindow
{
 WaveformPresenter? seekWave;
 void SetWaveMotion(bool playing)
 {
  SeekBar.ApplyTemplate();seekWave??=SeekBar.Template.FindName("WaveVisual",SeekBar) as WaveformPresenter;
  seekWave?.ApplyPlaybackMotion(playing,preferences);
 }
}
