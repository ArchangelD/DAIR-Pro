using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DAIRPro;

internal static partial class InterfaceMotion
{
 internal static bool Enabled(Preferences p)=>p.InterfaceAnimations && !p.EconomicalMotion && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
 internal static double Speed(Preferences p)=>Math.Clamp(double.IsFinite(p.InterfaceAnimationSpeed)?p.InterfaceAnimationSpeed:1,.5,1.5);
 internal static Duration Time(Preferences p,double ms)=>new(TimeSpan.FromMilliseconds(ms/Speed(p)));
 internal static void Fade(UIElement element,Preferences p,double from=.72,double ms=200)
 {
  element.BeginAnimation(UIElement.OpacityProperty,null);
  if(!Enabled(p) || !element.IsVisible)return;
  element.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(from,1,Time(p,ms)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
 }
 internal static void Slide(UIElement element,Preferences p,double distance=10,double ms=220)
 {
  if(!Enabled(p) || !element.IsVisible)return;
  // Each motion is a transient render transform and never changes layout.
  var t=new TranslateTransform(0,distance);element.RenderTransform=t;
  t.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(distance,0,Time(p,ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
  Fade(element,p,.76,ms);
 }
 internal static void Pulse(UIElement element,Preferences p,double scale=1.18)
 {
  if(!Enabled(p) || !element.IsVisible)return;
  var t=new ScaleTransform(1,1);element.RenderTransformOrigin=new Point(.5,.5);element.RenderTransform=t;
  var a=new DoubleAnimation(1,scale,Time(p,120)){AutoReverse=true,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
  t.BeginAnimation(ScaleTransform.ScaleXProperty,a);t.BeginAnimation(ScaleTransform.ScaleYProperty,a.Clone());
 }
 internal static void Favorite(UIElement element,Preferences p)
 {
  if(!Enabled(p) || !element.IsVisible)return;
  var t=new ScaleTransform(1,1);element.RenderTransformOrigin=new Point(.5,.5);element.RenderTransform=t;
  var animation=new DoubleAnimationUsingKeyFrames();
  animation.KeyFrames.Add(new EasingDoubleKeyFrame(.88,KeyTime.FromTimeSpan(TimeSpan.Zero)));
  animation.KeyFrames.Add(new EasingDoubleKeyFrame(1.16,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(115/Speed(p))),new CubicEase{EasingMode=EasingMode.EaseOut}));
  animation.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260/Speed(p))),new SineEase{EasingMode=EasingMode.EaseOut}));
  t.BeginAnimation(ScaleTransform.ScaleXProperty,animation);t.BeginAnimation(ScaleTransform.ScaleYProperty,animation.Clone());
 }
 internal static void QueueEntrance(UIElement element,Preferences p)
 {
  if(!Enabled(p) || !element.IsVisible)return;
  var t=new TranslateTransform(10,0);element.RenderTransform=t;
  t.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(10,0,Time(p,230)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
  Fade(element,p,.68,230);
 } internal static void RevealRows(ItemsControl items,Preferences p)
 {
  if(!Enabled(p) || !p.AnimateNavigation)return;
  items.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
   for(int i=0;i<Math.Min(items.Items.Count,12);i++)
   {
    if(items.ItemContainerGenerator.ContainerFromIndex(i) is not UIElement row || !row.IsVisible)continue;
    var animation=new DoubleAnimation(.62,1,Time(p,220)){BeginTime=TimeSpan.FromMilliseconds((i/3)*45/Speed(p)),EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
    row.BeginAnimation(UIElement.OpacityProperty,animation);
   }
  }));
 }
}

public partial class MainWindow
{
 int albumMotionGeneration;
 Canvas? albumMotionLayer;
 readonly record struct AlbumMotionFrame(ImageSource Image,Rect Bounds);
 static Image? FindCoverImage(DependencyObject root)
 {
  if(root is Image image && image.Source is not null)return image;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
   if(FindCoverImage(VisualTreeHelper.GetChild(root,i)) is {} found)return found;
  return null;
 }
 AlbumMotionFrame? CaptureAlbumMotion(FrameworkElement? element)
 {
  if(!InterfaceMotion.Enabled(preferences) || !preferences.AnimateArtwork || element is null || !element.IsVisible || element.ActualWidth<=0 || element.ActualHeight<=0)return null;
  try
  {
   var image=element as Image??FindCoverImage(element);if(image?.Source is null || image.ActualWidth<=0 || image.ActualHeight<=0)return null;
   return new(image.Source,image.TransformToVisual(MainContents).TransformBounds(new Rect(image.RenderSize)));
  }
  catch(InvalidOperationException){return null;}
 }
 void AnimateAlbumCover(AlbumMotionFrame? before,bool opening)
 {
  int generation=++albumMotionGeneration;
  if(albumMotionLayer is not null){MainContents.Children.Remove(albumMotionLayer);albumMotionLayer=null;}
  if(before is not {} start || !InterfaceMotion.Enabled(preferences))return;
  Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
   if(closing || generation!=albumMotionGeneration || compactAlbumTracks!=opening)return;
   var end=CaptureAlbumMotion(opening?AlbumHeaderArtwork:AlbumList.ItemContainerGenerator.ContainerFromItem(selectedAlbum) as FrameworkElement);
   if(end is not {} finish || start.Bounds.Width<=0 || start.Bounds.Height<=0)return;
   var layer=new Canvas{IsHitTestVisible=false,ClipToBounds=true};Grid.SetRowSpan(layer,4);Panel.SetZIndex(layer,10000);MainContents.Children.Add(layer);albumMotionLayer=layer;
   var cover=new Image{Source=start.Image,Width=start.Bounds.Width,Height=start.Bounds.Height,Stretch=Stretch.UniformToFill};
   Canvas.SetLeft(cover,start.Bounds.Left);Canvas.SetTop(cover,start.Bounds.Top);layer.Children.Add(cover);cover.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.86,1,InterfaceMotion.Time(preferences,180)));
   var scale=new ScaleTransform();var move=new TranslateTransform();var transforms=new TransformGroup();transforms.Children.Add(scale);transforms.Children.Add(move);cover.RenderTransform=transforms;
   DoubleAnimation Anim(double from,double to)=>new(from,to,InterfaceMotion.Time(preferences,300)){EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
   scale.BeginAnimation(ScaleTransform.ScaleXProperty,Anim(1,finish.Bounds.Width/start.Bounds.Width));scale.BeginAnimation(ScaleTransform.ScaleYProperty,Anim(1,finish.Bounds.Height/start.Bounds.Height));
   move.BeginAnimation(TranslateTransform.XProperty,Anim(0,finish.Bounds.X-start.Bounds.X));
   var vertical=Anim(0,finish.Bounds.Y-start.Bounds.Y);vertical.Completed+=(_,_)=>{if(ReferenceEquals(albumMotionLayer,layer)){MainContents.Children.Remove(layer);albumMotionLayer=null;}};move.BeginAnimation(TranslateTransform.YProperty,vertical);
  }));
 }
 ListBoxItem? queueMotionRow;
 bool queueMotionAfter;
 readonly Dictionary<ListBoxItem,Transform> queueMotionOriginals=[];
 void ClearQueueMotion()
 {
  foreach(var pair in queueMotionOriginals)pair.Key.RenderTransform=pair.Value;
  queueMotionOriginals.Clear();queueMotionRow=null;
 }
 void MoveQueuePreview(ListBoxItem? row,DragEventArgs e)
 {
  if(!InterfaceMotion.Enabled(preferences)){ClearQueueMotion();return;}
  bool after=row is not null && e.GetPosition(row).Y>row.ActualHeight/2;
  if(ReferenceEquals(row,queueMotionRow) && after==queueMotionAfter)return;
  ClearQueueMotion();if(row is null)return;
  queueMotionRow=row;queueMotionAfter=after;
  int index=QueueList.ItemContainerGenerator.IndexFromContainer(row);
  var neighbour=QueueList.ItemContainerGenerator.ContainerFromIndex(index+(after?1:-1)) as ListBoxItem;
  void Shift(ListBoxItem item,double amount)
  {
   queueMotionOriginals[item]=item.RenderTransform;var transform=new TranslateTransform();item.RenderTransform=transform;
   transform.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,amount,InterfaceMotion.Time(preferences,150)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
  }
  Shift(row,after?-8:8);if(neighbour is not null)Shift(neighbour,after?8:-8);
 }
 internal Preferences MotionPreferences=>preferences;
 void InitializeInterfaceMotion()
 {
  InitializeInteractionMotion();
  QueuePopup.Opened+=(_,_)=>{if(QueuePopup.Child is UIElement child)InterfaceMotion.QueueEntrance(child,preferences);};
  MainContents.SizeChanged+=(_,_)=>CancelAlbumFlight();
 }
 void CancelAlbumFlight()
 {
  albumMotionGeneration++;
  if(albumMotionLayer is not null){MainContents.Children.Remove(albumMotionLayer);albumMotionLayer=null;}
 }
 void AnimateSection(UIElement surface){if(controlsReady && preferences.AnimateNavigation)InterfaceMotion.Slide(surface,preferences,2,90);}
 void AnimateTrackText()
 {
  if(!controlsReady)return;
  InterfaceMotion.Slide(InspectorTitle,preferences,5,210);InterfaceMotion.Fade(InspectorArtist,preferences,.65,210);InterfaceMotion.Fade(InspectorAlbum,preferences,.65,210);
 }
}

