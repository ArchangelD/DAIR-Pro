using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DAIRPro;

public partial class MainWindow
{
 async Task VerifySharedPopupSurfacesAsync(string directory,AppearanceWindow appearance,Action<bool,string> check)
 {
  async Task Idle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  void Capture(FrameworkElement element,string name,double scale)
  {
   element.UpdateLayout();var size=element.RenderSize;
   if(size.Width<1||size.Height<1)throw new Exception(name+" has no realized popup visual");
   var bitmap=new RenderTargetBitmap((int)Math.Ceiling(size.Width*scale),(int)Math.Ceiling(size.Height*scale),96*scale,96*scale,PixelFormats.Pbgra32);
   bitmap.Render(element);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
   using var stream=File.Create(Path.Combine(directory,name+"-"+(int)(100*scale)+".png"));png.Save(stream);
  }
  Border SharedBorder(DependencyObject node)=>node is Border b&&b.Style==FindResource("HaloPopupSurface")?b:
   Children<Border>(node).Single(b=>b.Style==FindResource("HaloPopupSurface"));
  var warm=(Brush)Application.Current.FindResource("HaloPopupFill");var currentTheme=preferences.Theme;
  void CheckBorder(Border border,string name)=>check((ReferenceEquals(border.Background,warm)||border.Background is SolidColorBrush clear&&clear.Color.A==1)&&border.CornerRadius.TopLeft==12&&border.BorderThickness.Left==0,name+" uses the same rounded, tinted surface");
  ShowThemePicker(ThemeButton);var menu=themePicker!;
  try
  {
   await Idle();var card=SharedBorder(menu.Child);CheckBorder(card,"Palette picker");
   var selected=Children<Button>(menu.Child).Single(i=>Equals(i.Tag,currentTheme));
   check(System.Windows.Automation.AutomationProperties.GetName(selected)==Appearance.Label(currentTheme)&&selected.IsEnabled,"Palette picker retains the current theme and selectable items");
   foreach(double scale in new[]{1d,1.5})Capture(card,"unified-palette",scale);
  }
  finally{menu.IsOpen=false;}
  ShowListeningHistory();HistoryFiltersButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  try
  {
   await Idle();var card=SharedBorder(HistoryFiltersPopup.Child);
   check(HistoryFiltersPopup.IsOpen&&HistoryArtistFilter.IsEnabled&&HistoryDateFilter.IsEnabled,"History filter opens from its button, with usable fields");
   CheckBorder(card,"History filter");
   foreach(double scale in new[]{1d,1.5})Capture(card,"unified-history-filter",scale);
   HistoryDateFilter.IsDropDownOpen=true;
   try
   {
    await Idle();var date=(Popup)HistoryDateFilter.Template.FindName("PART_Popup",HistoryDateFilter);
    CheckBorder(SharedBorder(date.Child),"History period picker");
   }
   finally{HistoryDateFilter.IsDropDownOpen=false;}
  }
  finally{HistoryFiltersPopup.IsOpen=false;HideHistory();}
  var selector=Children<ComboBox>(appearance).First();selector.IsDropDownOpen=true;
  try
  {
   await Idle();var drop=(Popup)selector.Template.FindName("PART_Popup",selector);
   var card=SharedBorder(drop.Child);CheckBorder(card,"Appearance-window theme dropdown");
   foreach(double scale in new[]{1d,1.5})Capture(card,"unified-appearance-picker",scale);
  }
  finally{selector.IsDropDownOpen=false;}
  if(SystemParameters.HighContrast)
   check(warm==SystemColors.WindowBrush,"High contrast uses the Windows popup colors");
 }
}
