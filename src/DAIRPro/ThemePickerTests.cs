using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;

namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyThemePickerAsync(string directory)
 {
  var checks=new List<string>();
  void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);checks.Add(label);}
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Theme="graphite",InterfaceAnimations=false});
  var audio=new AudioPlayer((file,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(file))),source=>new CollectionOutput(source));
  var window=new MainWindow(audio,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();
  async Task Idle()=>await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  Button Tile(string id)=>Children<Button>(window.themePicker!.Child).Single(b=>Equals(b.Tag,id));
  string Selected()=>Localizer.Phrase("Выбрана","Selected");
  IEnumerable<DrawingGroup> Groups(DrawingGroup group)=>new[]{group}.Concat(group.Children.OfType<DrawingGroup>().SelectMany(Groups));
  ImageSource Artwork(DrawingImage picture)=>Groups((DrawingGroup)picture.Drawing).Single(group=>group.ClipGeometry?.Bounds==ThemePreview.MainArtworkRect).Children.OfType<GeometryDrawing>().Select(g=>((ImageBrush)g.Brush).ImageSource).Single();
  bool SameArtwork(ImageSource preview,ImageSource? actual)=>ReferenceEquals(preview,actual)||preview is TransformedBitmap scaled&&ReferenceEquals(scaled.Source,actual);
  try
  {
   window.Show();await window.InitializeLibraryAsync([],false);await Idle(); window.ThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(window.preferences.Theme=="album" && window.themePicker is null,"left click advances theme without opening picker");window.ChangeTheme("graphite");await Idle(); var rightClick=new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Right){RoutedEvent=UIElement.PreviewMouseRightButtonUpEvent};window.ThemeButton.RaiseEvent(rightClick);await Idle();Check(window.themePicker?.IsOpen==true && rightClick.Handled && window.preferences.Theme=="graphite","right click opens picker without changing theme");window.themePicker!.IsOpen=false;window.themePicker=null;
   window.ShowThemePicker(window.ThemeButton);await Idle();
   var picker=window.themePicker!;
   Check(picker.IsOpen && ReferenceEquals(picker.PlacementTarget,window.ThemeButton) && window.preferences.Theme=="graphite","theme picker opens without changing theme");
   var tiles=Children<Button>(picker.Child).Where(b=>b.Tag is string).ToArray();
   Check(tiles.Length==9 && Equals(tiles[0].Tag,"glass") && Equals(tiles[1].Tag,"aurora") && tiles.Select(t=>(string)t.Tag).SequenceEqual(Appearance.Themes.Select(t=>t.Id)),"all nine mode IDs follow the configured order");
   Check(Children<UniformGrid>(picker.Child).Single().Columns==3 && Children<ScrollViewer>(picker.Child).Single().ScrollableHeight<1,"nine themes fit three rows without scrolling");
   var pictures=tiles.Select(t=>Children<Image>(t).Single().Source).Cast<DrawingImage>().ToArray();
   Check(pictures.All(i=>i.IsFrozen && i.Drawing.IsFrozen),"previews are static frozen WPF drawings");
   Check(pictures.All(i=>Groups((DrawingGroup)i.Drawing).Any(g=>g.ClipGeometry is RectangleGeometry {RadiusX:8,RadiusY:8} clip && clip.Rect.Width==ThemePreview.Width && clip.Rect.Height==ThemePreview.Height)),"all nine previews use the larger 8-DIP rounded outer clip");
   Check(pictures.Select(Artwork).Distinct().Count()==1 && Artwork(pictures[0]) is DrawingImage,"the no-art screen uses one fallback consistently");
   Check(((FrameworkElement)picker.Child).ActualWidth<=510 && tiles[0].ActualHeight>=145,"palette is narrower with full-height cards");
   Check(tiles.Count(t=>AutomationProperties.GetItemStatus(t)==Selected())==1 && AutomationProperties.GetItemStatus(Tile("graphite"))==Selected(),"the selected theme is represented by one accessible selected card");
   Check(tiles.All(t=>t.Content is Border {BorderBrush:SolidColorBrush b} && b.Color.A==0),"theme preview rims are transparent on every selected and inactive tile");
   void Capture(string name)
   {
    var surface=(FrameworkElement)window.themePicker!.Child;surface.UpdateLayout();var size=surface.RenderSize;
    var bitmap=new RenderTargetBitmap((int)Math.Ceiling(size.Width),(int)Math.Ceiling(size.Height),96,96,PixelFormats.Pbgra32);
    bitmap.Render(surface);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(Path.Combine(directory,name));png.Save(file);
   }
   Capture("dairpro-theme-picker.png");
   BitmapSource GlassPicture()=> (BitmapSource)Groups((DrawingGroup)((DrawingImage)Children<Image>(Tile("glass")).Single().Source).Drawing).SelectMany(g=>g.Children.OfType<ImageDrawing>()).First().ImageSource;
   byte[] GlassPixel(BitmapSource bitmap,double x,double y){var q=new byte[4];bitmap.CopyPixels(new Int32Rect((int)(bitmap.PixelWidth*x),(int)(bitmap.PixelHeight*y),1,1),q,4,0);return q;}
   double DiffGlass(BitmapSource a,BitmapSource b)=>new[]{(.10,.12),(.25,.34),(.65,.75),(.90,.82)}.SelectMany(pt=>GlassPixel(a,pt.Item1,pt.Item2).Zip(GlassPixel(b,pt.Item1,pt.Item2),(l,r)=>Math.Abs(l-r))).Average();
   var blankGlass=GlassPicture();
   if(!SystemParameters.HighContrast){
    var samples=new[]{(.10,.12),(.25,.34),(.65,.75),(.90,.82)}.Select(pt=>GlassPixel(blankGlass,pt.Item1,pt.Item2)).ToArray();
    Check(samples.Max(q=>q.Take(3).Max()-q.Take(3).Min())>=6&&samples.Select(q=>q.Take(3).Average(v=>(double)v)).Max()-samples.Select(q=>q.Take(3).Average(v=>(double)v)).Min()>=5,"empty frosted glass preview has diffuse color and light variation");
    Check(blankGlass.IsFrozen,"frosted backdrop frozen");
   }
   var viewer=Children<ScrollViewer>(picker.Child).Single();viewer.ScrollToBottom();await Idle();Check(viewer.VerticalOffset<1,"no scrolling with normal-size picker");var surface150=(FrameworkElement)picker.Child;var size150=surface150.RenderSize;var bitmap150=new RenderTargetBitmap((int)Math.Ceiling(size150.Width*1.5),(int)Math.Ceiling(size150.Height*1.5),144,144,PixelFormats.Pbgra32);bitmap150.Render(surface150);var png150=new PngBitmapEncoder();png150.Frames.Add(BitmapFrame.Create(bitmap150));using(var fs150=File.Create(Path.Combine(directory,"theme-picker-150.png")))png150.Save(fs150);
   viewer.MaxHeight=300;await Idle();viewer.ScrollToBottom();await Idle();Check(viewer.VerticalOffset>0,"small screen still reaches bottom row");Capture("theme-picker-small.png");viewer.MaxHeight=520;viewer.ScrollToTop();await Idle();
   foreach(var theme in Appearance.Themes.Reverse())
   {
    var closing=window.themePicker!;var closingTile=Tile(theme.Id);closingTile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(!closing.IsOpen && ((FrameworkElement)closing.Child).Visibility==Visibility.Hidden,"picker hidden synchronously before theme capture "+theme.Id);await Idle();
    Check(window.themePicker is null&&window.preferences.Theme==theme.Id,"choosing a real thumbnail applies exact mode "+theme.Id);
    window.ShowThemePicker(window.ThemeButton);await Idle();
    Check(AutomationProperties.GetItemStatus(Tile(theme.Id))==Selected(),"reopening highlights "+theme.Id);
   }
   var settings=Children<Button>(window.themePicker!.Child).Single(b=>b.Tag is null);
   settings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();
   Check(window.themePicker is null && window.appearanceWindow?.IsVisible==true,"appearance settings still open from the picker");
   window.appearanceWindow!.Close();
   Track MakeTrack(string name,byte blue,byte green,byte red,int toneHz=0)
   {
    var path=Path.Combine(directory,name+".wav");
    var format=new WaveFormat(48000,16,2);
    using(var writer=new WaveFileWriter(path,format))
    {
     const int rate=48000;
     for(int i=0;i<rate*4;i++)
     {
      float sample=(i/rate)%2==1?(float)(.65*Math.Sin(2*Math.PI*toneHz*i/rate)):0;
      writer.WriteSample(sample);writer.WriteSample(sample);
     }
    }
    if(blue+green+red>0)
    {
     byte[] pixels=Enumerable.Range(0,32*32).SelectMany(_=>new[]{blue,green,red}).ToArray();
     var picture=BitmapSource.Create(32,32,96,96,PixelFormats.Bgr24,null,pixels,96);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(picture));using var bytes=new MemoryStream();png.Save(bytes);
     using var tags=TagLib.File.Create(path);tags.Tag.Title=name;tags.Tag.Album=name;tags.Tag.Performers=["Theme fixture"];tags.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(bytes.ToArray())){Type=TagLib.PictureType.FrontCover,MimeType="image/png"}];tags.Save();
    }
    return Library.ReadTrack(path);
   }
   var fixture=MakeTrack("Track Red",25,30,205,60);
   var other=MakeTrack("Track Blue",213,55,37,3500);
   var third=MakeTrack("Track Green",32,180,51);
   window.tracks.AddRange([fixture,other,third]);window.UpdateCounts();window.SetAlbumView(false,false);
   await Task.WhenAll(fixture.EnsureThumbnailAsync(),other.EnsureThumbnailAsync(),third.EnsureThumbnailAsync());await Idle();
   window.CoverImage.Source=null;
   var onScreen=window.VisibleThemeArtwork(window.ThemeButton);
   Check(onScreen.Length>=2,"real rendered track rows supply visible covers when there is no playing cover");
   window.ShowThemePicker(window.ThemeButton);await Idle();
   var firstPreview=(DrawingImage)Children<Image>(Tile("graphite")).Single().Source;
   Check(Artwork(firstPreview) is BitmapSource,"visible list artwork is used without a selected cover");
   Capture("dairpro-visible-library.png");
   window.themePicker!.IsOpen=false;
   await window.StartTrackAsync(fixture,true);await window.NextTrackReady;await Idle();audio.Pause();
   async Task WaitFor(Func<bool> ready){for(int i=0;i<30&&!ready();i++)await Task.Delay(60);}
   await WaitFor(()=>window.CoverImage.Source is BitmapSource);
   var displayed=window.CoverImage.Source;
   Check(displayed is BitmapSource && ReferenceEquals(window.VisibleThemeArtwork(window.ThemeButton)[0],displayed),"paused playing track's displayed cover is the primary candidate");
   window.ShowThemePicker(window.ThemeButton);await Idle();
   foreach(var t in Children<Button>(window.themePicker!.Child).Where(b=>b.Tag is string))
    Check(SameArtwork(Artwork((DrawingImage)Children<Image>(t).Single().Source),displayed),"uses paused track's exact on-screen cover for "+t.Tag);
   Capture("dairpro-visible-current.png");
   var redGlass=GlassPicture();if(!SystemParameters.HighContrast)Check(DiffGlass(blankGlass,redGlass)>2,"frosted background responds to real red cover");
   BitmapSource Backdrop(string id)
   {
    var image=(DrawingImage)Children<Image>(Tile(id)).Single().Source;
    return (BitmapSource)Groups((DrawingGroup)image.Drawing).SelectMany(g=>g.Children.OfType<ImageDrawing>()).First().ImageSource;
   }
   void CapturePair(string name,BitmapSource preview,BitmapSource applied)
   {
    var drawing=new DrawingVisual();
    using(var dc=drawing.RenderOpen()){
     dc.DrawImage(preview,new Rect(0,0,336,192));
     dc.DrawImage(applied,new Rect(344,0,336,192));
    }
    var bitmap=new RenderTargetBitmap(680,192,96,96,PixelFormats.Pbgra32);bitmap.Render(drawing);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
    using var file=File.Create(Path.Combine(directory,name));png.Save(file);
   }
   int[] Sample(BitmapSource input,double x,double y)
   {
    if(input.Format!=PixelFormats.Bgra32 && input.Format!=PixelFormats.Pbgra32)input=new FormatConvertedBitmap(input,PixelFormats.Bgra32,null,0);
    int sx=(int)(input.PixelWidth*x),sy=(int)(input.PixelHeight*y);var bytes=new byte[4];input.CopyPixels(new Int32Rect(sx,sy,1,1),bytes,4,0);
    return [bytes[0],bytes[1],bytes[2]];
   }
   async Task<BitmapSource> VerifyBackdropPair(string id,string name)
   {
    var preview=Backdrop(id);
    Tile(id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    await WaitFor(()=>window.preferences.Theme==id&&!window.themeTransitionPendingApply);await window.BackdropReady;await Idle();
    BitmapSource applied;
    if(id=="album") applied=(BitmapSource)window.AlbumBackground.Source;
    else
    {
     var field=window.AmbientField;var dpi=VisualTreeHelper.GetDpi(field);
     var bitmap=new RenderTargetBitmap((int)(field.ActualWidth*dpi.DpiScaleX),(int)(field.ActualHeight*dpi.DpiScaleY),96*dpi.DpiScaleX,96*dpi.DpiScaleY,PixelFormats.Pbgra32);bitmap.Render(field);
     applied=bitmap;
    }
    var errors=new List<int>();
    foreach(double x in new[]{.07,.19,.38,.62,.81,.94})
    foreach(double y in new[]{.06,.22,.47,.74,.92})
     errors.AddRange(Sample(preview,x,y).Zip(Sample(applied,x,y),(a,b)=>Math.Abs(a-b)));
    CapturePair(name+"-backdrop-comparison.png",preview,applied);
    Check(errors.Average()<=3.0 && errors.Max()<=13,$"{id}: rendered preview matches applied production layer: Δavg {errors.Average():F2}, Δmax {errors.Max()} across 90 channel samples on "+name);
    window.ShowThemePicker(window.ThemeButton);await Idle();return preview;
   }
   BitmapSource? firstAurora=null;
   if(!SystemParameters.HighContrast)
   {
    firstAurora=await VerifyBackdropPair("aurora","aurora-red");
    await VerifyBackdropPair("album","cover-red");
   }
   await window.StartTrackAsync(other,true);await window.NextTrackReady;
   await WaitFor(()=>window.CoverImage.Source is BitmapSource changed && !ReferenceEquals(changed,displayed) && SameArtwork(Artwork((DrawingImage)Children<Image>(Tile("graphite")).Single().Source),changed));
   Check(window.CoverImage.Source is BitmapSource fresh && !ReferenceEquals(fresh,displayed) && SameArtwork(Artwork((DrawingImage)Children<Image>(Tile("graphite")).Single().Source),fresh),"while the palette stays open it follows the actual next track cover");
   if(!SystemParameters.HighContrast)
   {
    var blueGlass=GlassPicture();Check(DiffGlass(redGlass,blueGlass)>4,"frosted glass adapts to blue instead of red artwork");Capture("frosted-blue-picker.png");
    var secondAurora=await VerifyBackdropPair("aurora","aurora-blue");
    Check(Sample(firstAurora!,.2,.06).Zip(Sample(secondAurora,.2,.06),(x,y)=>Math.Abs(x-y)).Max()>=9,"the Aurora thumbnail genuinely changes with contrasting artwork colors");
    await VerifyBackdropPair("album","cover-blue");
   }
   Tile("graphite").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   await WaitFor(()=>!window.themeTransitionPendingApply);await Idle();
   window.SearchBox.Text="title:NotVisible";window.ApplySearch();
   window.CoverImage.Source=null;await Idle();
   Check(window.VisibleThemeArtwork(window.ThemeButton).Length==0,"filtered-out cached artwork is never substituted for visible rows");
   window.ShowThemePicker(window.ThemeButton);await Idle();
   Check(Artwork((DrawingImage)Children<Image>(Tile("graphite")).Single().Source) is DrawingImage,"no-art screen returns to the fallback");
   Check(window.themeMotionTimer?.IsEnabled==false,"reduced animation setting keeps the palette timer stopped");
   window.themePicker!.IsOpen=false;
   window.SearchBox.Clear();window.ApplySearch();
   await window.StartTrackAsync(fixture,true);await window.NextTrackReady;await WaitFor(()=>window.CoverImage.Source is BitmapSource);
   await Idle();window.preferences.InterfaceAnimations=true;
   if(InterfaceMotion.Enabled(window.preferences))
   {
    window.ShowThemePicker(window.ThemeButton);await Idle();
    var movingPopup=window.themePicker!;
    var movingScroll=Children<ScrollViewer>(movingPopup.Child).Single();
    Image Preview(string id)=>Children<Image>(Tile(id)).Single();
    bool Diff(BitmapSource a,BitmapSource b)
    {
     foreach(double x in new[]{.08,.22,.52,.73,.92})
     foreach(double y in new[]{.05,.14,.36,.63,.88})
      if(Sample(a,x,y).Zip(Sample(b,x,y),(l,r)=>Math.Abs(l-r)).Max()>2)return true;
     return false;
    }
    var movingIds=new[]{"aurora","live","live-pulse","breath","cinema-pulse"};
    Check(Appearance.Themes.Where(t=>IsAnimatedThemePreview(t.Id)).Select(t=>t.Id).SequenceEqual(movingIds),"only DAIRPro's real animated modes use animation");
    movingScroll.ScrollToBottom();await Idle();
    foreach(string id in movingIds.Where(id=>id!="breath"))
    {
     Preview(id).BringIntoView();await Idle();
     var before=Backdrop(id);
     await WaitFor(()=>Diff(before,Backdrop(id)));
     Check(Diff(before,Backdrop(id)),"visible "+id+" thumbnail changes real rendered pixels over time");
    }
    Preview("breath").BringIntoView();await Idle();
    audio.Seek(.55,window.preferences);
    await Task.Delay(350);
    var quiet=Backdrop("breath");
    await Task.Delay(430);
    Check(ReferenceEquals(quiet,Backdrop("breath")) && window.ReadCoverBreathingEnergy(false)==0,"there is no demo pulse while the playing stream is silent");
    var art=ThemePreview.MainArtworkRect;var center=ThemePreview.ArtworkCenter;var halo=ThemePreview.BreathingGlowRect((int)ThemePreview.Width,(int)ThemePreview.Height,.32);
    Check(halo.Contains(art)&&Math.Abs((halo.Left+halo.Right)/2-center.X)<.001&&Math.Abs((halo.Top+halo.Bottom)/2-center.Y)<.001&&new Rect(0,0,ThemePreview.Width,ThemePreview.Height).Contains(halo),"the glow surrounds the same artwork center with no thumbnail-edge clipping");
    Capture("breath-silence.png");
    audio.Seek(1.55,window.preferences);
    await WaitFor(()=>window.ReadCoverBreathingEnergy(false)>.7 && Diff(quiet,Backdrop("breath")));
    var bass=Backdrop("breath");
    Check(window.ReadCoverBreathingEnergy(false)>.7&&Diff(quiet,bass),"seeking into actual 60 Hz audio triggers the same bass envelope and produces a brighter halo");
    double cx=center.X/ThemePreview.Width,cy=center.Y/ThemePreview.Height,dx=art.Width*.59/ThemePreview.Width;
    var left=Sample(bass,cx-dx,cy);var right=Sample(bass,cx+dx,cy);
    Check(left.Zip(right,(l,r)=>Math.Abs(l-r)).Max()<=4 && left[2]>Sample(quiet,cx-dx,cy)[2]+5,"rendered light falls symmetrically at both sides of the actual cover, not in the corner");
    var drawing=(DrawingImage)Preview("breath").Source;
    var scale=Groups((DrawingGroup)drawing.Drawing).Select(g=>g.Transform).OfType<ScaleTransform>().Single();
    Check(scale.CenterX==center.X&&scale.CenterY==center.Y&&scale.ScaleX==scale.ScaleY&&scale.ScaleX>1,"the cover grows uniformly around the glow center");
    Capture("breath-playing-bass.png");
    audio.Seek(2.55,window.preferences);
    await WaitFor(()=>ReferenceEquals(quiet,Backdrop("breath")));
    Check(ReferenceEquals(quiet,Backdrop("breath")),"seeking back into silence settles to the quiet frame immediately");
    audio.Seek(3.55,window.preferences);
    await WaitFor(()=>Diff(quiet,Backdrop("breath")));
    audio.Pause();
    await WaitFor(()=>ReferenceEquals(quiet,Backdrop("breath")));
    Check(ReferenceEquals(quiet,Backdrop("breath")) && window.ReadCoverBreathingEnergy(false)==0,"pausing in the middle of a bass passage settles the preview");
    await window.StartTrackAsync(other,true);await window.NextTrackReady;await Idle();
    await WaitFor(()=>window.VisibleThemeArtwork(window.ThemeButton).FirstOrDefault() is BitmapSource now&&!ReferenceEquals(now,displayed));
    audio.Seek(1.55,window.preferences);
    await Task.Delay(420);
    Check(window.ReadCoverBreathingEnergy(false)==0,"changing to the treble-only track does not carry over the previous track's bass");
    string unsupported=Path.Combine(directory,"No decoded analysis.flac");
    File.WriteAllText(unsupported,"fixture intentionally has no available audio");
    Check(await WaveformAnalyzer.GetExistingBassAsync(new Track{Path=unsupported},null,CancellationToken.None) is null,"no preexisting waveform or PCM source: preview stays idle without starting a decoder");
    movingScroll.MaxHeight=142;movingScroll.ScrollToBottom();await Idle();
    await Task.Delay(350);
    var offscreen=Backdrop("aurora");var staticArt=Backdrop("album");var staticGraphite=Backdrop("graphite");
    await Task.Delay(430);
    Check(ReferenceEquals(offscreen,Backdrop("aurora")),"a clipped/offscreen animated thumbnail stops receiving frames");
    Check(ReferenceEquals(staticArt,Backdrop("album")) && ReferenceEquals(staticGraphite,Backdrop("graphite")),"static thumbs are never replaced during playback of preview animations");
    Preview("aurora").BringIntoView();await Idle();
    await WaitFor(()=>Diff(offscreen,Backdrop("aurora")));
    Check(Diff(offscreen,Backdrop("aurora")),"scrolling the animated card back into view resumes rendering");
    var formerSource=Preview("aurora");var clock=window.themeMotionTimer!;
    movingPopup.IsOpen=false;var closed=formerSource.Source;
    await Task.Delay(350);
    Check(window.themeMotionTimer is null && !clock.IsEnabled && ReferenceEquals(formerSource.Source,closed),"closing the palette stops its timer and all frame updates");
   }

   window.SavePreferences();Check(Library.Load().Theme=="graphite","the last chosen theme is persisted by the existing settings");
  }
  finally{if(window.themePicker is not null)window.themePicker.IsOpen=false;window.Close();}
  File.WriteAllText(Path.Combine(directory,"theme-picker.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks},new JsonSerializerOptions{WriteIndented=true}));
 }
}