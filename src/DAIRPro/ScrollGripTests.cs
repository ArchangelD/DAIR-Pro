using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;

public partial class MainWindow
{
 void VerifyScrollGrips(string directory,Action<bool,string> check)
 {
  if(!SystemParameters.HighContrast)
  {
   var priorTheme=preferences.Theme;var priorArt=CoverImage.Source;
   Color Ink()=>(Application.Current.Resources["ScrollThumb"] as SolidColorBrush)!.Color;
   BitmapSource Art(byte r,byte b)=>BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{b,24,r,255},4);
   try
   {
    preferences.Theme="album";CoverImage.Source=Art(215,20);RefreshScrollAccent();var warm=Ink();
    CoverImage.Source=Art(20,215);RefreshScrollAccent();var cool=Ink();
    check(warm.R>warm.B&&cool.B>cool.R,"theme accent follows the active cover without motion");
    preferences.Theme="graphite";RefreshScrollAccent();var graphite=Ink();
    CoverImage.Source=Art(215,20);RefreshScrollAccent();check(Ink()==graphite,"Graphite scroll accent does not track the cover");
   }
   finally{preferences.Theme=priorTheme;CoverImage.Source=priorArt;RefreshScrollAccent();}
  }
  foreach(var orientation in new[]{Orientation.Vertical,Orientation.Horizontal})
  foreach(double maximum in new[]{100d,1000000d})
  foreach(double extent in new[]{52d,240d})
  foreach(double fraction in new[]{0d,.5,1d})
  {
   var bar=new ScrollBar{Style=(Style)Application.Current.FindResource(typeof(ScrollBar)),Orientation=orientation,Minimum=0,Maximum=maximum,Value=maximum*fraction,ViewportSize=20};
   var size=orientation==Orientation.Vertical?new Size(16,extent):new Size(extent,16);
   bar.Width=size.Width;bar.Height=size.Height;bar.HorizontalAlignment=HorizontalAlignment.Left;bar.VerticalAlignment=VerticalAlignment.Top;
   var overlay=(Grid)RootSurface.Child;overlay.Children.Add(bar);
   try{
   RootSurface.UpdateLayout();bar.Measure(size);bar.ApplyTemplate();bar.Arrange(new Rect(size));bar.UpdateLayout();size=bar.RenderSize;
   var rail=(Border)bar.Template.FindName("Rail",bar);var track=(System.Windows.Controls.Primitives.Track)bar.Template.FindName("PART_Track",bar);var thumb=track.Thumb;thumb.ApplyTemplate();
   string label=$"{orientation} · length {extent} · range {maximum} · position {fraction}";
   check(rail.BorderThickness==new Thickness(0) && rail.Background is SolidColorBrush fill && fill.Color.A==0,"scrollbar keeps its transparent rail without an outline · "+label);
   var bounds=thumb.TransformToAncestor(bar).TransformBounds(new Rect(thumb.RenderSize));
   double length=orientation==Orientation.Vertical?bounds.Height:bounds.Width;
   File.AppendAllText(Path.Combine(directory,"scrollbar-diagnostics.jsonl"),System.Text.Json.JsonSerializer.Serialize(new{label,bar.IsVisible,trackVisibility=track.Visibility.ToString(),barSize=bar.RenderSize.ToString(),trackSize=track.RenderSize.ToString(),bounds=bounds.ToString(),length,minimum=track.Resources[orientation==Orientation.Vertical?SystemParameters.VerticalScrollBarButtonHeightKey:SystemParameters.HorizontalScrollBarButtonWidthKey],thumbMinimum=thumb.MinHeight})+Environment.NewLine);
   check(track.IsVisible && length>=Math.Floor(Math.Min(64,(extent-4)/2))-.1 && bounds.Left>=.5 && bounds.Top>=.5 && bounds.Right<=size.Width-.5 && bounds.Bottom<=size.Height-.5,"Track allocates a complete long grip without hiding it in a small viewport, at both endpoints · "+label);
   var grip=(Border)thumb.Template.FindName("Grip",thumb);var ink=grip.TransformToAncestor(thumb).TransformBounds(new Rect(grip.RenderSize));
   check(ink.Left>=0 && ink.Top>=0 && ink.Right<=thumb.ActualWidth+.1 && ink.Bottom<=thumb.ActualHeight+.1 && grip.CornerRadius.TopLeft>=Math.Min(grip.ActualWidth,grip.ActualHeight)/2,"both round caps fit inside the actual allocated thumb without clipping · "+label);
   var cross=orientation==Orientation.Vertical?ink.Width:ink.Height;
   check(cross>=2.4&&cross<=3.6 && (orientation==Orientation.Vertical?bounds.Width:bounds.Height)>=13.5,"thin artwork keeps the wide thumb hit area · "+label);
   var offInk=orientation==Orientation.Vertical?new Point(bounds.X+1,bounds.Y+bounds.Height/2):new Point(bounds.X+bounds.Width/2,bounds.Y+1);
   check(bar.InputHitTest(offInk) is not null,"outside the visible line the thumb remains hit-testable · "+label);
   if(fraction==.5)
   {
    thumb.RaiseEvent(new DragStartedEventArgs(0,0){RoutedEvent=Thumb.DragStartedEvent});
    thumb.RaiseEvent(new DragDeltaEventArgs(orientation==Orientation.Horizontal?8:0,orientation==Orientation.Vertical?8:0){RoutedEvent=Thumb.DragDeltaEvent});
    thumb.RaiseEvent(new DragCompletedEventArgs(0,0,false){RoutedEvent=Thumb.DragCompletedEvent});
    check(bar.Value>maximum*fraction && bar.Value<=maximum,"dragging the longer thumb still maps to the real scroll range · "+label);
   }
   if(maximum==1000000 && extent==240)
   foreach(double scale in new[]{1d,1.25,1.5,2d})
   {
    var bitmap=new RenderTargetBitmap((int)(size.Width*scale),(int)(size.Height*scale),96*scale,96*scale,PixelFormats.Pbgra32);bitmap.Render(bar);
    int stride=bitmap.PixelWidth*4;byte[] pixels=new byte[stride*bitmap.PixelHeight];bitmap.CopyPixels(pixels,stride,0);
    var rows=new Dictionary<int,int>();for(int y=0;y<bitmap.PixelHeight;y++)for(int x=0;x<bitmap.PixelWidth;x++)if(pixels[y*stride+x*4+3]>0){int along=orientation==Orientation.Vertical?y:x;rows[along]=rows.GetValueOrDefault(along)+pixels[y*stride+x*4+3];}
    int first=rows.Keys.Min(),last=rows.Keys.Max(),middle=(first+last)/2;
    check(rows[first]<=rows[middle]+2 && rows[last]<=rows[middle]+2 && rows[middle]>0 && last-first>=Math.Floor((length-4)*scale),"rendered three-DIP grip reaches both rounded ends at scale "+scale+" · "+label);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(Path.Combine(directory,$"scrollbar-{orientation}-{fraction}-{scale}.png"));png.Save(stream);
   }
   }finally{overlay.Children.Remove(bar);}
  }
 }
}
