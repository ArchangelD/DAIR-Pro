using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyMainContrastAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  string path=Path.Combine(directory,"contrast.wav");var format=new WaveFormat(48000,16,2);using(var writer=new WaveFileWriter(path,format))writer.Write(new byte[format.AverageBytesPerSecond*10],0,format.AverageBytesPerSecond*10);
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Theme="album",Gapless=false});int decodes=0;CollectionOutput? output=null;
  var audio=new AudioPlayer((file,_)=>{decodes++;return Task.FromResult(new DecodedTrack(new WaveFileReader(file)));},source=>output=new(source));
  var window=new MainWindow(audio,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();
  BitmapSource Picture(Color top,Color bottom)
  {
   const int size=128;var pixels=new byte[size*size*4];for(int y=0;y<size;y++)for(int x=0;x<size;x++){double t=y/(double)(size-1);int i=(y*size+x)*4;pixels[i]=(byte)(top.B*(1-t)+bottom.B*t);pixels[i+1]=(byte)(top.G*(1-t)+bottom.G*t);pixels[i+2]=(byte)(top.R*(1-t)+bottom.R*t);pixels[i+3]=255;}
   var image=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4);image.Freeze();return image;
  }
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();window.mainContrast!.UpdateNow();}
  async Task Backdrop(Color top,Color bottom){window.backdropResize.Stop();window.AlbumBackground.Source=Picture(top,bottom);window.DialogAppearanceChanged?.Invoke();await Idle();}
  Color Ink(DependencyObject item,DependencyProperty? property=null)=>((SolidColorBrush)item.GetValue(property??TextBlock.ForegroundProperty)).Color;
  TextBlock ButtonLabel(Button button)=>FindScaleVisual<TextBlock>(button)!;
  void Capture(string name)
  {
   var bitmap=new RenderTargetBitmap((int)window.RootSurface.ActualWidth,(int)window.RootSurface.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(window.RootSurface);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(Path.Combine(directory,name));png.Save(file);
  }
  try
  {
   window.Show();var rows=Enumerable.Range(0,400).Select(i=>new Track{Path=path,Title="Track "+i,Artist="Artist",Album="Album "+i/4,Format="WAV",Bits=16,SampleRate=48000,Channels=2,DurationSeconds=10}).ToArray();window.tracks.AddRange(rows);window.UpdateCounts();
   await window.StartTrackAsync(rows[0],true);await window.NextTrackReady;await window.InspectorReady;await window.BackdropReady;await Idle();
   var renderer=output!;renderer.Source.Read(new byte[4096],0,4096);double position=audio.Position;int starts=renderer.Starts,decoded=decodes;var queue=window.queue.ToArray();
   await Backdrop(Colors.White,Colors.White);
   Check(Ink(window.ViewTitle).R==0 && Ink(window.InspectorTitle,Control.ForegroundProperty).R==0 && Ink(window.InspectorArtist).R<70,"white cover regions use dark headings and secondary inspector information");
   Check(Ink(window.MainBrandName,Control.ForegroundProperty).R==0,"brand text and the masked vector logo both adapt on a bright title bar");
   Check(BackdropInk.Contrast(Ink(window.SearchBox,Control.ForegroundProperty),Color.FromRgb(27,27,27))>=4.5 && BackdropInk.Contrast(Ink(ButtonLabel(window.AddButton)),Color.FromRgb(41,41,41))>=4.5,"search input and solid dark Add button retain readable light text on a white cover");
   Check(Ink(ButtonLabel(window.AlbumsButton)).R==0 && Ink(ButtonLabel(window.AllButton)).R>150,"transparent tabs adapt while the selected tab's dark background retains light text");
   rows[0].IsFavorite=true;window.SetPlayIcon();await Idle();
   Check(BackdropInk.Contrast(Ink(window.FavoriteHeart,System.Windows.Shapes.Shape.FillProperty),BackdropInk.Over(Colors.White,((SolidColorBrush)window.FooterTint.Background).Color))>=4.5 && window.FavoriteHeart.Fill!=Brushes.Transparent,"filled favorite icon remains visible after transport refresh on bright artwork");
   Check(window.VolumeSlider.Resources["Accent"] is SolidColorBrush slider && slider.Color.R<70,"slider track/thumb ink adapts locally without changing the shared accent resource");
   var activeRow=(DataGridRow)window.TrackGrid.ItemContainerGenerator.ContainerFromItem(rows[0]);var rowWave=FindScaleVisual<TrackActivity>(activeRow)!;
   Check(BackdropInk.Contrast(Ink(rowWave,TrackActivity.WaveBrushProperty),BackdropInk.Over(Colors.White,((SolidColorBrush)activeRow.Background).Color))>=4.5,"playing-row wave remains visible on bright artwork without changing the cover overlay");
   Capture("main-white.png");
   await Backdrop(Colors.Black,Colors.Black);
   Check(Ink(window.ViewTitle).R>200 && Ink(window.InspectorTitle,Control.ForegroundProperty).R>200,"switching an open main window to a black cover restores light text");
   Check(Ink(window.MainBrandName,Control.ForegroundProperty).R>200 && ((SolidColorBrush)Application.Current.FindResource("Ink")).Color.R==233,"dark-cover adaptation restores the logo and never changes global dialog ink");
   Capture("main-black.png");
   await Backdrop(Colors.White,Colors.Black);
   Check(Ink(window.ViewTitle).R==0 && Ink(window.FooterFormat).R>=150,"a single gradient uses dark text near its light top and light text near its dark footer");
   Capture("main-gradient.png");
   int maps=window.mainContrast!.MapsBuilt;var viewer=SmoothScrolling.Viewer(window.TrackGrid)!;
   for(int i=0;i<12;i++){viewer.ScrollToVerticalOffset(i*125);await Idle();}
   Check(window.mainContrast.MapsBuilt==maps && window.mainContrast.LastVisited<5000,"scrolling reuses the tiny cached luminance field and visits only the realized visible tree");
   window.Albums_Click(window,new());await Idle();
   Check(FindScaleVisual<AlbumVirtualPanel>(window.AlbumList) is {RealizedCount:<100},"adaptive album captions preserve gallery virtualization");
   await Backdrop(Colors.White,Colors.White);Capture("albums-white.png");
   var card=(FrameworkElement)window.AlbumList.ItemContainerGenerator.ContainerFromIndex(0);var wave=FindScaleVisual<TrackActivity>(card);
   if(wave is not null)Check(Ink(wave,TrackActivity.WaveBrushProperty)==Color.FromRgb(245,245,245),"wave overlay ink on darkened artwork is excluded from backdrop recoloring");
   window.All_Click(window,new());await Idle();await Task.Delay(300);int mouseStart=window.mainContrast!.MouseQueues;
   for(int i=0;i<10;i++)window.mainContrast.TrackMouseSource(window.RootSurface);
   int repeatedMouseUpdates=window.mainContrast.MouseQueues-mouseStart;await Task.Delay(150);Check(repeatedMouseUpdates<=2,"repeated movement over one element does not repeatedly recolor the window");
   File.WriteAllText(Path.Combine(directory,"mouse-updates.json"),JsonSerializer.Serialize(new{repeatedMouseUpdates,events=10,visited=window.mainContrast.LastVisited}));
   int beforeTargetChange=window.mainContrast.MouseQueues;
   window.mainContrast.TrackMouseSource(window.AddButton);
   Check(window.mainContrast.MouseQueues>beforeTargetChange,"hover target change requests a contrast update");
   await Idle();int idle=window.mainContrast.Updates;await Task.Delay(350);
   Check(window.mainContrast.Updates-idle<=3,"foreground updates settle without a permanent idle animation or timer loop");
   Check(audio.IsPlaying && ReferenceEquals(renderer,audio.OutputIdentity) && renderer.Starts==starts && renderer.Stops==0 && audio.Position==position && decodes==decoded && window.queue.SequenceEqual(queue),"all background changes, scrolling and tab switches preserve output, exact position, queue and decoder count");
   window.preferences.Theme="graphite";window.ApplyTheme();await window.BackdropReady;await Idle();Check(Ink(window.ViewTitle).R>200,"neutral theme returns to its original readable light ink");
   File.WriteAllText(Path.Combine(directory,"main-contrast.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,mapsBuilt=window.mainContrast.MapsBuilt,visited=window.mainContrast.LastVisited,longestUpdateMs=window.mainContrast.LongestUpdateMs,soundPlayed=false,scope="Real WPF main window on white/black/gradient backgrounds, opaque field/button surfaces, captions, logo, favorite, sliders, recycled rows/gallery, cached maps, idle settling and unchanged in-memory playback. No extended load/soak or physical monitor FPS claim."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{window.Close();}
 }
}





