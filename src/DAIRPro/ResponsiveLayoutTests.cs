using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal async Task VerifyResponsiveLayoutAsync(string directory,IEnumerable<string> fixtures)
 {
  ShowInTaskbar=false;ShowActivated=false;Opacity=0;Show();timer.Stop();await InitializeLibraryAsync(fixtures);var rows=new List<object>();
  // Long real-world metadata must be trimmed rather than enlarging grid columns.
  if(tracks.Count==0)tracks.Add(new(){Path=Path.Combine(directory,"layout-fixture.flac"),Title="Очень длинное название композиции — Extended Studio Version",Artist="Исполнитель с длинным именем",Album="Название альбома",Format="FLAC",Bits=24,SampleRate=192000,DurationSeconds=207});
  Renumber();UpdateCounts();TrackGrid.SelectedItem=tracks[0];
  StatusText.Text="WASAPI Shared · 24 бит / 192 кГц · 2 кан.\nГромкость 81% · EQ включён · Стерео 113%\nОбработка Windows возможна";FooterDevice.Text="Наушники (Focal Bathys)";
  SourceText.Text="24 бит / 192 кГц · 2 кан.\nРазмер файла: 128,5 МБ";ProcessingText.Text="Громкость 81% · EQ включён · Стерео 110%";
  OutputNameText.Text="Наушники (Focal Bathys)";OutputFormatText.Text="WASAPI Shared · 24 бит / 192 кГц · 2 кан.";
  void Assert(bool condition,string message){if(!condition)throw new Exception(message);}
  void Inside(FrameworkElement element,FrameworkElement parent,string label)
  {
   if(element.Visibility!=Visibility.Visible)return;
   var point=element.TranslatePoint(new Point(),parent);
   Assert(point.X>=-.5 && point.Y>=-.5 && point.X+element.ActualWidth<=parent.ActualWidth+.5 && point.Y+element.ActualHeight<=parent.ActualHeight+.5,label+" is clipped: "+point+" / "+element.ActualWidth+","+element.ActualHeight+" within "+parent.ActualWidth+","+parent.ActualHeight);
  }
  ProfileButton.Content="Профиль устройства с очень длинным названием ▾";
  foreach(var (width,height) in new[]{(850,540),(860,650),(900,700),(930,650),(1000,700),(1140,790),(1600,900),(2560,1440),(850,540),(1140,790)})
  {
   Width=width;Height=height;
   await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);UpdateLayout();
   await WaitVisibleThumbnailsAsync();UpdateLayout();
   foreach(var element in new FrameworkElement[]{ThemeButton,FullscreenButton,ProfileButton,MuteButton,MiniButton,VolumeSlider,VolumeText,MinimizeButton,MaximizeButton,CloseButton,LibraryPanel,TrackGrid,NowPlayingPanel,TransportPanel,FooterActions})Inside(element,RootSurface,element.Name);
   foreach(var control in new FrameworkElement[]{FullscreenButton,HomeNetworkButton,ThemeButton,ProfileButton,MuteButton,VolumeSlider,VolumeText,MiniButton,MinimizeButton,MaximizeButton,CloseButton})
   {Inside(control,TitleBar,control.Name+" title bar");Assert(control.ActualWidth>0 && control.IsEnabled,"Title control unavailable: "+control.Name);}
   var edge=CloseButton.TranslatePoint(new Point(CloseButton.ActualWidth,0),TitleBar).X;Assert(edge<=TitleBar.ActualWidth+.5,"Close button must stay within title bar");
   foreach(var element in new FrameworkElement[]{SearchSurface,AllButton,HiResButton,FavButton,LibraryButton,ExplorerButton,AddButton})Inside(element,LibraryPanel,element.Name);
   foreach(var element in new FrameworkElement[]{PlayButton,SeekBar,PositionText,DurationText,StatusText})Inside(element,FooterSurface,element.Name);
   // The transport can extend into the footer padding; its clipping surface is
   // FooterSurface, not the inner layout grid. Verify that the seek area works.
   var seekTarget=SeekBar.TranslatePoint(new Point(SeekBar.ActualWidth/2,SeekBar.ActualHeight-1),RootSurface);
   Assert(RootSurface.InputHitTest(seekTarget) is DependencyObject seekHit && (seekHit==SeekBar || SeekBar.IsAncestorOf(seekHit)),"bottom of seek area is not hit-testable at "+width+"x"+height);
   Assert(SeekBar.ActualWidth>=190,"Seek hit area too narrow");
   double center=TransportPanel.TranslatePoint(new Point(TransportPanel.ActualWidth/2,0),RootSurface).X;
   Assert(Math.Abs(center-RootSurface.ActualWidth/2)<1,"Transport is not centered in the whole window");
   var visible=TrackGrid.Columns.Where(c=>c.Visibility==Visibility.Visible).Sum(c=>c.ActualWidth);
   Assert(visible<=TrackGrid.ActualWidth+1,"Track columns overflow their viewport");
   Assert(CoverFrame.ActualWidth<=InspectorColumn.ActualWidth && CoverFrame.ActualWidth>150,"Cover did not adapt");
   Assert(Grid.GetRow(TransportPanel)==(width<1000?1:0) && Grid.GetRow(SearchSurface)==(LibraryPanel.ActualWidth<550?1:0),"Reflow did not match width");
   var controls=new FrameworkElement[]{NowPlayingPanel,TransportPanel,FooterActions};
   for(int i=0;i<controls.Length;i++)for(int j=i+1;j<controls.Length;j++)
   {var a=new Rect(controls[i].TranslatePoint(new Point(),PlayerPanel),controls[i].RenderSize);var b=new Rect(controls[j].TranslatePoint(new Point(),PlayerPanel),controls[j].RenderSize);a.Intersect(b);Assert(a.IsEmpty || a.Width<1 || a.Height<1,"Player controls overlap");}
   rows.Add(new{width,height,seekWidth=SeekBar.ActualWidth,coverWidth=CoverFrame.ActualWidth,trackWidth=TrackGrid.ActualWidth,columnsWidth=visible,compact=width<1000});
  }
  bool opened=false;
  _ = Dispatcher.BeginInvoke(new Action(()=>{
   var dialog=OwnedWindows.OfType<StudioDialog>().FirstOrDefault(w=>w.Title==Localizer.Phrase("Домашняя сеть","Home network"));
   if(dialog!=null){opened=dialog.IsVisible && homeNetwork.Info==null;dialog.Close();}
  }),DispatcherPriority.ApplicationIdle);
  HomeNetworkButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Assert(opened,"Home network button did not open its panel without enabling sharing");
  File.WriteAllText(Path.Combine(directory,"responsive-layout.json"),JsonSerializer.Serialize(new{passed=true,sizes=rows,noClippedControls=true,noOverlappingTransport=true,widthRestoration=true,soundPlayed=false,scope="Actual WPF layout and rendered previews in logical pixels, including repeated compact/wide transitions."},new JsonSerializerOptions{WriteIndented=true}));DisposePlayer();Close();
 }
}
