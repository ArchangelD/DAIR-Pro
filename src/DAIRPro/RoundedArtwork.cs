using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace DAIRPro;
// A visual clip only: artwork files and cached thumbnails remain unchanged.
public static class RoundedArtwork
{
 public static readonly DependencyProperty RadiusProperty=DependencyProperty.RegisterAttached("Radius",typeof(double),typeof(RoundedArtwork),new FrameworkPropertyMetadata(0d,Changed));
 static readonly DependencyPropertyDescriptor? ImageSource=DependencyPropertyDescriptor.FromProperty(Image.SourceProperty,typeof(Image));
 public static double GetRadius(DependencyObject element)=>(double)element.GetValue(RadiusProperty);
 public static void SetRadius(DependencyObject element,double radius)=>element.SetValue(RadiusProperty,radius);
 static void Changed(DependencyObject d,DependencyPropertyChangedEventArgs e)
 {
  if(d is not FrameworkElement element)return;
  element.SizeChanged-=Resized;element.Loaded-=Loaded;element.Unloaded-=Unloaded;
  if(element is Image oldImage)ImageSource?.RemoveValueChanged(oldImage,SourceChanged);
  if((double)e.NewValue<=0){element.Clip=null;return;}
  element.SizeChanged+=Resized;element.Loaded+=Loaded;element.Unloaded+=Unloaded;
  if(element is Image image && element.IsLoaded)ImageSource?.AddValueChanged(image,SourceChanged);
  Update(element);
 }
 static void Loaded(object sender,RoutedEventArgs e){if(sender is Image image)ImageSource?.AddValueChanged(image,SourceChanged);Update((FrameworkElement)sender);}
 static void Unloaded(object sender,RoutedEventArgs e){if(sender is Image image)ImageSource?.RemoveValueChanged(image,SourceChanged);}
 static void SourceChanged(object? sender,EventArgs e){if(sender is FrameworkElement element)Update(element);}
 static void Resized(object sender,SizeChangedEventArgs e)=>Update((FrameworkElement)sender);
 internal static void Update(FrameworkElement element)
 {
  double width=element.ActualWidth,height=element.ActualHeight;if(width<=0 || height<=0){element.Clip=null;return;}
  Rect rect=new(0,0,width,height);
  if(element is Image {Stretch:Stretch.Uniform,Source:ImageSource source} && source.Width>0 && source.Height>0)
  {
   double scale=Math.Min(width/source.Width,height/source.Height),w=source.Width*scale,h=source.Height*scale;
   rect=new Rect((width-w)/2,(height-h)/2,w,h);
  }
  double radius=Math.Min(GetRadius(element),Math.Min(rect.Width,rect.Height)/2);
  element.Clip=new RectangleGeometry(rect,radius,radius);
 }
}
