using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
namespace DAIRPro;

public partial class MainWindow
{
 internal static async Task VerifyMinimalAudioPathAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  foreach(byte level in new byte[]{0,24,64,100,118,128,160,220,255})
  {
   var color=Color.FromRgb(level,level,level);var sample=new BackdropInk(color);
   foreach(bool secondary in new[]{false,true})Check(BackdropInk.Contrast(sample.Choose(new Rect(0,0,1,1),secondary).Color,color)>=4.5,"readable "+(secondary?"secondary":"primary")+" text on uniform backdrop "+level);
  }
  BitmapSource Picture(Color top,Color bottom)
  {
   const int size=128;var pixels=new byte[size*size*4];
   for(int y=0;y<size;y++)for(int x=0;x<size;x++){double t=y/(double)(size-1);int i=(y*size+x)*4;pixels[i]=(byte)(top.B*(1-t)+bottom.B*t);pixels[i+1]=(byte)(top.G*(1-t)+bottom.G*t);pixels[i+2]=(byte)(top.R*(1-t)+bottom.R*t);pixels[i+3]=255;}
   var image=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4);image.Freeze();return image;
  }
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Theme="album"});
  var player=new AudioPlayer((_,_)=>throw new Exception("Appearance must not decode music"),source=>new CollectionOutput(source));
  var main=new MainWindow(player,_=>[new("fixture","Fixture")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};main.timer.Stop();
  AudioPathWindow? window=null;
  async Task Idle(){await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);main.UpdateLayout();window?.UpdateLayout();window?.UpdateContrast();}
  IEnumerable<TextBlock> Names()=>window!.Chain.Children.OfType<StackPanel>().Select(row=>(TextBlock)row.Children[0]);
  bool Visible(TextBlock text){var point=text.TranslatePoint(new Point(),window!.Scroller);return point.Y>=0 && point.Y+text.ActualHeight<=window.Scroller.ActualHeight;}
  bool FullyVisible(FrameworkElement text){var bounds=text.TransformToAncestor(window!.Scroller).TransformBounds(new Rect(text.RenderSize));return bounds.Left>=-.5 && bounds.Top>=-.5 && bounds.Right<=window.Scroller.ViewportWidth+.5 && bounds.Bottom<=window.Scroller.ViewportHeight+.5;}
  void Backdrop(BitmapSource picture){main.backdropResize.Stop();main.AlbumBackground.Source=picture;main.DialogAppearanceChanged?.Invoke();}
  var snapshot=new AudioPathSnapshot("Summer In December","Воспроизведение",Enumerable.Range(1,12).Select(i=>new AudioPathStep("Этап "+i,"16 бит PCM / 44,1 кГц · 2 кан.\nПодробности сигнала и обработки")).ToArray());
  try
  {
   main.Show();await Idle();await main.BackdropReady;Backdrop(Picture(Color.FromRgb(235,235,235),Color.FromRgb(235,235,235)));
   window=new AudioPathWindow(()=>snapshot){Owner=main,Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.Show();await Idle();
   Check(window.Chain.Children.OfType<StackPanel>().Count()==12 && !window.Chain.Children.OfType<Border>().Any(),"audio-path steps are plain text with no boxed backgrounds or borders");
   Check(window.Chain.Columns>=2 && window.Scroller.ScrollableHeight<.5 && window.Chain.Children.OfType<StackPanel>().All(FullyVisible),"all twelve complete steps fit in the normal window without scrolling or shrinking the text");
   Check(window.Height<650 && window.Scroller.ActualHeight-window.Chain.DesiredSize.Height<12,"initial window height hugs the complete path instead of leaving the old empty lower area");
   Check(window.Content is Grid root && root.Children.Contains(window.Rim) && window.Rim.Child==window.Surface && window.Rim.BorderThickness==new Thickness(0),"no duplicate perimeter rim on bright artwork");
   Check(window.Caption.Background is SolidColorBrush caption && caption.Color.A==0 && window.Background==Brushes.Transparent && ReferenceEquals(window.AppearanceOwner?.DialogBackdrop,main.DialogBackdrop),"caption and content share one continuous artwork backdrop");
   var chrome=WindowChrome.GetWindowChrome(window);Check(chrome is {CaptionHeight:36} && chrome.ResizeBorderThickness.Left>=5 && WindowChrome.GetIsHitTestVisibleInChrome(window.CloseControl),"custom artwork caption retains a native move/resize region and clickable controls");
   Check(((SolidColorBrush)window.TrackTitle.Foreground).Color==Colors.Black && Names().Where(Visible).All(text=>((SolidColorBrush)text.Foreground).Color==Colors.Black),"bright artwork uses dark headings without a card fill");
   Check(new[]{window.MinimizeControl,window.MaximizeControl,window.CloseControl}.All(button=>button.Content is TextBlock glyph && ((SolidColorBrush)glyph.Foreground).Color==Colors.Black),"actual caption glyphs also become dark on bright artwork");
   window.RenderPreview(Path.Combine(directory,"audio-path-light.png"));var row=window.Chain.Children.OfType<StackPanel>().First();
   Backdrop(Picture(Color.FromRgb(16,16,16),Color.FromRgb(16,16,16)));await Idle();
   Check(((SolidColorBrush)window.TrackTitle.Foreground).Color==Colors.White && Names().Where(Visible).All(text=>((SolidColorBrush)text.Foreground).Color==Colors.White) && ReferenceEquals(row,window.Chain.Children.OfType<StackPanel>().First()),"an open path changes to light text on dark artwork without rebuilding its steps");
   Check(window.Rim.BorderThickness==new Thickness(0),"no duplicate rim on dark artwork");
   window.RenderPreview(Path.Combine(directory,"audio-path-dark.png"));
   var ordinary=snapshot;
   snapshot=new("Длинное название композиции — проверка полного аудиотракта без сокращения информации","Воспроизведение",[
    new("Файл","FLAC · 24 бит / 192 кГц · 2 кан.\nCUE · 12:31 — 18:45"),new("Декодированный сигнал","24 бит PCM / 192 кГц · 2 кан."),
    new("Контейнер обработки","32 бит PCM / 192 кГц · 2 кан.\nРасширение контейнера не добавляет детализации записи."),
    new("Эквалайзер","Графический · 17 фильтров\nПресет: Объём · Q350 — подробное название пресета\nПредусиление 0,0 дБ · автозапас −5,7 дБ"),new("Стерео","Ширина 113 %"),
    new("Уровень","ReplayGain · альбом −4,2 дБ\nГромкость плеера 7 % · выравнивание A/B −1,3 дБ\nБаланс: По центру\nТаймер · после трека"),
    new("Округление PCM","TPDF-dither при целочисленной квантизации после DSP. Точный ноль сохраняется."),new("Переходы воспроизведения","Короткие огибающие при перемотке; в Shared также при старте, паузе и смене трека. Они изменяют только переходные участки."),
    new("Аудиовыход","ASIO · ASIO 2.0 — ESI Juli@\n32 бит PCM / 192 кГц · 2 кан.\nКаналы ASIO 1–2"),new("Состояние ASIO","Проверяются запросы драйвера на чтение звука, частота и запрос переинициализации.\nПоследнее событие: выход восстановлен после запроса драйвера."),
    new("Частота","Исходная частота сохранена на входе аудиовыхода."),new("Windows и устройство","Выбран прямой режим вывода. Дальнейшая обработка в драйвере, ЦАП и устройстве этим плеером не измеряется.")]);window.Refresh();await Idle();
   foreach(var (width,height) in new[]{(1000d,740d),(940d,610d),(1200d,640d)})
   {
    window.Width=Math.Min(width,window.MaxWidth);window.Height=Math.Min(height,window.MaxHeight);await Idle();
    Check(window.Scroller.ScrollableHeight<.5 && window.Chain.Children.OfType<StackPanel>().All(FullyVisible),"complete CUE, EQ, ReplayGain and ASIO details fit without scrolling at "+width+" × "+height);
    Check(window.Chain.Children.OfType<StackPanel>().Select((item,i)=>((TextBlock)item.Children[0]).Text.StartsWith($"{i+1:00} · ") && ((TextBlock)item.Children[1]).Text==snapshot.Steps[i].Detail).All(value=>value),"numbered column layout preserves every stage and its complete detail text · "+width);
    window.RenderPreview(Path.Combine(directory,$"audio-path-complete-{width}.png"));
   }
   snapshot=ordinary;window.Refresh();window.Width=420;window.Height=470;await Idle();
   Check(window.Chain.Columns==1 && window.Scroller.ScrollableHeight>100,"a deliberately narrowed window keeps all text accessible through scrolling");
   Backdrop(Picture(Colors.White,Colors.Black));await Idle();var moving=Names().Last(text=>Visible(text) && ((SolidColorBrush)text.Foreground).Color==Colors.White);double relativeTop=moving.TranslatePoint(new Point(),window.Scroller).Y;
   window.Scroller.ScrollToVerticalOffset(window.Scroller.VerticalOffset+Math.Max(0,relativeTop-15));await Idle();
   Check(((SolidColorBrush)moving.Foreground).Color==Colors.Black,"text moving from the dark lower area to the light upper area adapts after scrolling");
   window.RenderPreview(Path.Combine(directory,"audio-path-gradient-scrolled.png"));
   var bar=(ScrollBar)window.Scroller.Template.FindName("PART_VerticalScrollBar",window.Scroller);var rail=(Border)bar.Template.FindName("Rail",bar);
   Check(rail.BorderThickness==new Thickness(0) && rail.Background is SolidColorBrush railFill && railFill.Color.A==0,"scrolling uses a thumb on a transparent rail with no perimeter outline");
   Check(((System.Windows.Controls.Primitives.Track)bar.Template.FindName("PART_Track",bar)).Thumb.ActualHeight>=28,"minimal scrollbar preserves a usable draggable thumb");
   foreach(var (width,height) in new[]{(360d,360d),(420d,470d),(850d,760d)})
   {
    window.Width=width;window.Height=height;await Idle();var bounds=window.CloseControl.TransformToAncestor(window.Surface).TransformBounds(new Rect(window.CloseControl.RenderSize));
    Check(bounds.Left>=0 && bounds.Top>=0 && bounds.Right<=window.Surface.ActualWidth+.5 && bounds.Bottom<=window.Surface.ActualHeight+.5 && window.Scroller.ActualHeight>35,"caption controls and text scrolling fit "+width+" × "+height);
   }
   window.Width=420;window.Height=470;snapshot=snapshot with{Title="Другой трек",State="Пауза"};window.Refresh();await Idle();window.RenderPreview(Path.Combine(directory,"audio-path-small.png"),1.5);
   Check(window.TrackTitle.Text=="Другой трек" && window.IsVisible && !player.HasTrack && !player.HasOutput,"live path refresh and styling neither create audio output nor decode music");
   window.MinimizeControl.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(window.WindowState==WindowState.Minimized,"custom caption minimizes its window");window.WindowState=WindowState.Normal;await Idle();
   window.MaximizeControl.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(window.WindowState==WindowState.Maximized,"custom caption maximizes its window");window.MaximizeControl.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle();Check(window.WindowState==WindowState.Normal,"custom caption restores its previous window size");
   window.CloseControl.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(!window.IsVisible && window.AppearanceOwner is null,"custom close control detaches the artwork subscription");
   File.WriteAllText(Path.Combine(directory,"audio-path-minimal.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Plain audio-path typography, local light/dark contrast, scrolling over a synthetic gradient, live backdrop and snapshot changes, transparent chrome/scroll rail, small layouts and actual minimize/maximize/restore/close actions. No music decoded or played."},new JsonSerializerOptions{WriteIndented=true}));
  }
  finally{if(window?.IsVisible==true)window.Close();main.Close();}
 }
}
