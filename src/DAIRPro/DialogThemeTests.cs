using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyDialogThemesAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  var items=new List<Track>();
  foreach(var (name,color) in new[]{("Warm",Color.FromRgb(230,83,18)),("Cool",Color.FromRgb(22,90,225)),("No artwork",Colors.Transparent)})
  {
   string path=Path.Combine(directory,name+".wav");using(var writer=new WaveFileWriter(path,new WaveFormat(48000,24,2))){var bytes=new byte[48000*6*3];writer.Write(bytes,0,bytes.Length);}
   using(var file=TagLib.File.Create(path))
   {
    file.Tag.Title=name;file.Tag.Performers=["Dialog themes"];file.Tag.Album="Live artwork";
    if(color.A>0)
    {
     var picture=new DrawingVisual();using(var draw=picture.RenderOpen())draw.DrawRectangle(new LinearGradientBrush(color,Color.Multiply(color,.2f),45),null,new Rect(0,0,160,160));
     var bitmap=new RenderTargetBitmap(160,160,96,96,PixelFormats.Pbgra32);bitmap.Render(picture);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var stream=new MemoryStream();encoder.Save(stream);
     file.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(stream.ToArray())){Type=TagLib.PictureType.FrontCover}];
    }
    file.Save();
   }
   items.Add(Library.ReadTrack(path));
  }
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="test",Theme="album",Gapless=false,Volume=.2});
  CollectionOutput? output=null;int decodes=0;var player=new AudioPlayer((path,_)=>{decodes++;return Task.FromResult(new DecodedTrack(new WaveFileReader(path)));},source=>output=new(source));
  bool Follows(StudioDialog d,BitmapSource? expected)=>d.SettingsStudio?ReferenceEquals(d.AppearanceOwner?.DialogBackdrop,expected)&&d.Background==Brushes.Transparent&&d.StudioTintBrush is LinearGradientBrush&&d.CompositionHost?.Active==true:d is AudioPathWindow?ReferenceEquals(d.AppearanceOwner?.DialogBackdrop,expected)&&d.Background==Brushes.Transparent:d.Background is ImageBrush fill&&ReferenceEquals(fill.ImageSource,expected);
  var main=new MainWindow(player){Opacity=0,ShowActivated=false,ShowInTaskbar=false};main.timer.Stop();var dialogs=new List<StudioDialog>();
  try
  {
   main.Show();main.tracks.AddRange(items);main.UpdateCounts();await main.StartTrackAsync(items[0],true);await main.InspectorReady;await main.BackdropReady;await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   var pathWindow=new AudioPathWindow(main.CaptureAudioPath);
   var eq=main.CreateEqualizerWindow();
   dialogs.AddRange([pathWindow,eq,new OutputSettings(main.preferences),new DeviceProfilesWindow(main.preferences,()=>{},()=>{},_=>[]),new EqComparisonWindow(main.preferences,()=>{},()=> (items[0],0)),new AppearanceWindow(main.preferences,main.AppearanceChanged),new TrackPassportWindow("Файл 24/48 → выход 24/48\nПаспорт трека"),new DuplicateWindow(()=>[],(_,_)=>true),new FlacCheckWindow([]),new DeviceDisconnectedWindow(main.preferences,(_,_)=>Task.FromResult(false)),new ArtworkWindow(items[0],false,(_,_,_)=>Task.CompletedTask,automatic:false),new TagEditorWindow([items[0]],(_,_,_)=>Task.FromResult(new TagSaveResult(0,[])),false),new StudioDialog{Title="Utility",Width=400,Height=300,Content=new TextBlock{Text="Закладки",Margin=new(24)}}]);
   foreach(var dialog in dialogs)
   {
    dialog.Owner=main;dialog.Opacity=0;dialog.ShowInTaskbar=false;dialog.ShowActivated=false;dialog.Show();
    Check(Follows(dialog,main.DialogBackdrop),dialog.GetType().Name+" opens with the shared current artwork");
   }
   foreach(var dialog in dialogs.Where(d=>d is not AudioPathWindow))
   {
    Check(dialog.WindowStyle==WindowStyle.None && dialog.UnifiedCaption?.Background==Brushes.Transparent,dialog.GetType().Name+" has a transparent caption on the shared window backdrop");
    var chrome=System.Windows.Shell.WindowChrome.GetWindowChrome(dialog);
    Check(chrome is {CaptionHeight:36,UseAeroCaptionButtons:false} && chrome.ResizeBorderThickness.Left>=5,dialog.GetType().Name+" retains native move and resize chrome");
    Check(dialog.CaptionClose is {IsEnabled:true} && System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(dialog.CaptionClose),dialog.GetType().Name+" has an accessible clickable close button");
   }
   Check(pathWindow.UnifiedCaption is null,"existing audio-path chrome is not duplicated");
   var catalog=new PresetCatalogWindow(main.preferences,(_,_)=>{},()=>{}){Owner=eq,Opacity=0,ShowActivated=false,ShowInTaskbar=false};dialogs.Add(catalog);catalog.Show();
   Check(catalog.AppearanceOwner==main && Follows(catalog,main.DialogBackdrop),"nested catalog resolves main appearance through its EQ owner");
   pathWindow.RenderPreview(Path.Combine(directory,"audio-path-warm.png"));eq.RenderPreview(Path.Combine(directory,"equalizer-warm.png"));dialogs[3].RenderPreview(Path.Combine(directory,"profiles-warm.png"));
   var material=dialogs.OfType<AppearanceWindow>().Single();var frame=(System.Windows.Controls.Grid)material.Content;if(material.StudioTintBrush is not LinearGradientBrush layered||layered.GradientStops[1].Color.A>=250)throw new Exception("Expected translucent HALO settings layer");if(dialogs.OfType<ArtworkWindow>().First().StudioTintBrush is not LinearGradientBrush dense||dense.GradientStops[1].Color.A<=layered.GradientStops[1].Color.A)throw new Exception("Artwork editor must be denser");material.RenderPreview(Path.Combine(directory,"halo-album-settings.png"));await main.VerifySharedPopupSurfacesAsync(directory,material,Check);
   async Task CaptionCheck(string label)
   {
    material.RenderPreview(Path.Combine(directory,"caption-"+label+".png"));
    using var file=File.OpenRead(Path.Combine(directory,"caption-"+label+".png"));
    var bitmap=new PngBitmapDecoder(file,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
    var pixels=new byte[bitmap.PixelWidth*bitmap.PixelHeight*4];new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0).CopyPixels(pixels,bitmap.PixelWidth*4,0);
    int x=bitmap.PixelWidth/2;int delta=Enumerable.Range(0,3).Max(c=>Math.Abs(pixels[(34*bitmap.PixelWidth+x)*4+c]-pixels[(38*bitmap.PixelWidth+x)*4+c]));
    Check(delta<10,label+": caption and content have no color seam");
    await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   }
   await CaptionCheck("warm");
   material.CaptionMinimize!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(material.WindowState==WindowState.Minimized,"shared caption minimizes its window");material.WindowState=WindowState.Normal;await Task.Delay(150);
   material.CaptionMaximize!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(material.WindowState==WindowState.Maximized,"shared caption maximizes its window");material.CaptionMaximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(material.WindowState==WindowState.Normal,"shared caption restores its window");
   foreach(double width in new[]{430d,490d,900d}){material.Width=width;material.UpdateLayout();var close=material.CaptionClose!;Check(close.TranslatePoint(new Point(close.ActualWidth,0),material.UnifiedCaption).X<=material.UnifiedCaption!.ActualWidth+.5,"caption controls fit width "+width);}material.Width=490;
   var panel=(SolidColorBrush)pathWindow.FindResource("Panel");var warm=panel.Color;var initialImage=main.DialogBackdrop;
   Check(warm.R>warm.B && !panel.IsFrozen,"cards have a warm, live brush");
   await main.StartTrackAsync(items[1],true);await main.InspectorReady;await main.BackdropReady;await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);pathWindow.Refresh();
   foreach(var dialog in dialogs)Check(Follows(dialog,main.DialogBackdrop) && !ReferenceEquals(main.DialogBackdrop,initialImage),dialog.GetType().Name+" updates while already open on track change");
   Check(ReferenceEquals(panel,pathWindow.FindResource("Panel")) && panel.Color.B>panel.Color.R && panel.Color!=warm,"existing card brush changes to blue without replacing controls");
   pathWindow.RenderPreview(Path.Combine(directory,"audio-path-cool.png"));eq.RenderPreview(Path.Combine(directory,"equalizer-cool.png"));catalog.RenderPreview(Path.Combine(directory,"catalog-cool.png"));dialogs[11].RenderPreview(Path.Combine(directory,"tags-cool.png"));
   main.preferences.Theme="graphite";main.ApplyTheme();await main.BackdropReady;await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);material.RenderPreview(Path.Combine(directory,"halo-graphite-settings.png"));var selector=Children<System.Windows.Controls.ComboBox>(material).First();if(!selector.Focusable||!selector.IsEnabled)throw new Exception("Theme control focus");selector.IsDropDownOpen=true;if(!selector.IsDropDownOpen)throw new Exception("Appearance combo blocked");selector.IsDropDownOpen=false;main.preferences.Theme="album";main.ApplyTheme();await main.BackdropReady;
   await CaptionCheck("cool");
   var decoderCount=decodes;var activeOutput=output;int starts=output!.Starts,stops=output.Stops;double volume=main.preferences.Volume;
   var chain=pathWindow.Chain;var row=chain.Children.OfType<StackPanel>().First();var beforeBrightness=main.DialogBackdrop;var cool=panel.Color;
   main.preferences.BackgroundBrightness=.4;main.ApplyTheme();await main.BackdropReady;Check(!ReferenceEquals(main.DialogBackdrop,beforeBrightness) && pathWindow.AppearanceOwner?.DialogBackdrop==main.DialogBackdrop && panel.Color.B<cool.B,"brightness updates open dialogs from the main shared bitmap");
   Check(ReferenceEquals(chain.Children.OfType<StackPanel>().First(),row) && !chain.Children.OfType<Border>().Any(),"appearance changes retain the plain audio-path text without cards or a chain rebuild");
   foreach(string theme in new[]{"graphite","glass"})
   {
    main.preferences.Theme=theme;main.ApplyTheme();await main.BackdropReady;
    Check(dialogs.All(d=>d.Background is SolidColorBrush b && (b.Color.A==0&&(theme=="glass"||d.SettingsStudio||d is AudioPathWindow)||Math.Max(b.Color.R,Math.Max(b.Color.G,b.Color.B))<48&&Math.Abs(b.Color.R-b.Color.B)<10)),theme+" keeps auxiliary windows neutral");
    await CaptionCheck(theme);
    Check(panel.Color.A>128&&Math.Abs(panel.Color.R-panel.Color.B)<5,theme+" restores neutral cards");
   }
   main.preferences.Theme="album";main.ApplyTheme();await main.BackdropReady;Check(dialogs.All(d=>Follows(d,main.DialogBackdrop)),"returning to album theme restores live cover colors");
   pathWindow.Width=420;pathWindow.Height=470;pathWindow.RenderPreview(Path.Combine(directory,"audio-path-small.png"),1.5);Check(ReferenceEquals(pathWindow.AppearanceOwner?.DialogBackdrop,main.DialogBackdrop),"resizing a dialog scales the shared smooth image without another blur or decode");
   Check(decodes==decoderCount && ReferenceEquals(output,activeOutput) && output.Starts==starts && output.Stops==stops && main.preferences.Volume==volume && player.IsPlaying,"theme, brightness and dialog layout do not reopen or interrupt audio");
   var closed=dialogs[3];closed.CaptionClose!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(closed.AppearanceOwner is null,"closing a dialog detaches it from the theme publisher");
   main.EnterMiniPlayer();var mini=main.miniPlayer!;Check(mini.AppearanceOwner is null && mini.Background is not ImageBrush,"mini-player retains its independent rounded appearance");
   var fromMini=new TrackPassportWindow("Opened from mini-player"){Owner=mini,Opacity=0,ShowInTaskbar=false,ShowActivated=false};dialogs.Add(fromMini);fromMini.Show();Check(fromMini.AppearanceOwner==main && Follows(fromMini,main.DialogBackdrop),"a utility opened from the mini-player follows the main artwork");fromMini.Close();main.ReturnFromMini();
   await main.StartTrackAsync(items[2],false);await main.InspectorReady;await main.BackdropReady;Check(dialogs.Where(d=>d.AppearanceOwner is not null).All(d=>d.Background is SolidColorBrush),"a track without artwork clears the previous cover from every open dialog");
   var neutral=new TrackPassportWindow("No artwork"){Owner=main,Opacity=0,ShowInTaskbar=false};dialogs.Add(neutral);neutral.Show();Check(neutral.Background is SolidColorBrush,"new dialogs after an artwork-less track also start neutral");
   File.WriteAllText(Path.Combine(directory,"dialog-themes.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real WPF auxiliary windows, nested and mini owners, warm/cool artwork, live cards, no artwork, theme/brightness fallback, resize/DPI, close lifecycle, and uninterrupted in-memory playback."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{foreach(var dialog in dialogs.Where(d=>d.AppearanceOwner is not null).Reverse())dialog.Close();main.Close();}
 }
}
