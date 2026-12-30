using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;
public partial class MainWindow
{
 bool stoppedByUser;
 void Stop_Click(object sender,RoutedEventArgs e)=>StopPlayback();
 void StopPlayback()
 {
  if(committingArtwork)return;
  if(transportSettling)return;if(audio.SourceReadDelayed){_ = StopAfterReadAsync();return;}
  sessionResumePosition=null;CaptureListeningPosition();
  playCancellation?.Cancel();openingTrack=false;pendingSeek=null;seeking=false;stoppedByUser=current is not null;
  audio.Stop();if(sleep.Fading){sleep.ClearFade();ConfigureSleep("off");}
  foreach(var track in tracks.Concat(queue).Concat(new[]{current}.OfType<Track>()).Distinct())track.IsPlaying=false;
  ClearSegmentSelection();PlayButton.IsEnabled=true;SeekBar.Maximum=Math.Max(1,current?.DurationSeconds??0);SeekBar.Value=0;PositionText.Text="0:00";DurationText.Text=Library.Time(current?.DurationSeconds??0);
  StatusText.Text=current is null?Localizer.T("Добавь музыку, чтобы начать"):Localizer.Phrase("Остановлено · Плей — с начала трека","Stopped · Play starts from the beginning");UpdateOutputLabels();SetPlayIcon();SyncWindowsMedia(true);
 }
 void UpdatePlayingPalette(BitmapSource? cover)
 {
  footerArtworkTint=Color.FromRgb(27,27,27);Resources["SeekAccent"]=new SolidColorBrush(Color.FromRgb(202,212,228));ApplyFooterGlass();
  if(SystemParameters.HighContrast){artworkNeutrality=0;UpdateMainDividers();Resources["PlayingRowMarker"]=SystemColors.WindowTextBrush;return;}
  if(cover is null){artworkNeutrality=0;UpdateMainDividers();Resources["PlayingRowMarker"]=new SolidColorBrush(Color.FromRgb(204,209,215));return;}
  var sample=new AlbumBackdrop(cover).Render(128,16,1.3);var bytes=new byte[128*16*4];sample.CopyPixels(bytes,128*4,0);double r=0,g=0,b=0,chroma=0;
  for(int i=0;i<bytes.Length;i+=4){b+=bytes[i];g+=bytes[i+1];r+=bytes[i+2];chroma+=Math.Max(bytes[i],Math.Max(bytes[i+1],bytes[i+2]))-Math.Min(bytes[i],Math.Min(bytes[i+1],bytes[i+2]));}

  artworkNeutrality=Math.Clamp(1-chroma/(128*16*22d),0,1);UpdateMainDividers();
  double count=128*16,max=Math.Max(r,Math.Max(g,b))/count;
  // Reuse the existing artwork sample; keep the tint dark enough for pale controls.
  byte Tint(double sum)=>(byte)Math.Clamp(Math.Round(18+sum/count*.32),18,100);
  footerArtworkTint=Color.FromRgb(Tint(r),Tint(g),Tint(b));ApplyFooterGlass();
  byte Light(double sum)=>(byte)Math.Clamp(Math.Round(135+(max>0?sum/count/max:1)*90),135,225);
  var marker=new SolidColorBrush(Color.FromRgb(Light(r),Light(g),Light(b)));marker.Freeze();Resources["PlayingRowMarker"]=marker;
  Resources["SeekAccent"]=marker;
 }
}
