using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Globalization;
namespace DAIRPro;
public partial class MainWindow
{
 const string NavigationDragFormat="DAIRPro.NavigationTab";Button? navigationDrag;Point navigationOrigin;Point navigationGrab;
 readonly Dictionary<Button,(Transform Transform,Point Origin)> navigationAnimationState=new();
 readonly Dictionary<Button,TranslateTransform> navigationTranslations=new();
 readonly List<(Button Button,Rect Rect)> navigationSlots=new();
 Button? navigationMoving;NavigationDragAdorner? navigationAdorner;AdornerLayer? navigationAdornerLayer;double navigationOpacity;int navigationInsert=-1;
 void InitializeNavigationOrder()
 {
  ApplyNavigationOrder();NavigationPanel.AllowDrop=true;
  foreach(var button in NavigationPanel.Children.OfType<Button>())
  {
   button.ToolTip=(button.ToolTip?.ToString()??button.Content?.ToString()??button.Name)+" · перетащи для изменения порядка";
   button.PreviewMouseLeftButtonDown+=(_,e)=>{navigationDrag=button;navigationOrigin=e.GetPosition(NavigationPanel);navigationGrab=e.GetPosition(button);};
   button.PreviewMouseLeftButtonUp+=(_,_)=>navigationDrag=null;
   button.PreviewMouseMove+=(_,e)=>{if(e.LeftButton!=MouseButtonState.Pressed){navigationDrag=null;return;}if(!ReferenceEquals(navigationDrag,button))return;var p=e.GetPosition(NavigationPanel);if(Math.Abs(p.X-navigationOrigin.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y-navigationOrigin.Y)<SystemParameters.MinimumVerticalDragDistance)return;navigationDrag=null;button.ReleaseMouseCapture();e.Handled=true;StartNavigationDrag(button,p);if(!Mouse.Capture(NavigationPanel,CaptureMode.SubTree))StopNavigationDrag();};
  }
  NavigationPanel.PreviewMouseMove+=(_,e)=>{if(navigationMoving is null)return;if(e.LeftButton!=MouseButtonState.Pressed){StopNavigationDrag();Mouse.Capture(null);return;}UpdateNavigationDrag(e.GetPosition(NavigationPanel));e.Handled=true;};
  NavigationPanel.PreviewMouseLeftButtonUp+=(_,e)=>{if(navigationMoving is null)return;var point=e.GetPosition(NavigationPanel);var name=navigationMoving.Name;bool inside=point.X>=0 && point.Y>=0 && point.X<=NavigationPanel.ActualWidth && point.Y<=NavigationPanel.ActualHeight;try{if(inside){UpdateNavigationDrag(point);CommitNavigationDrag(name);}}finally{StopNavigationDrag();Mouse.Capture(null);}e.Handled=true;};
  NavigationPanel.LostMouseCapture+=(_,_)=>{if(navigationMoving is not null && !NavigationPanel.IsMouseCaptureWithin)StopNavigationDrag();};
  Deactivated+=(_,_)=>{if(navigationMoving is not null){StopNavigationDrag();Mouse.Capture(null);}};
 }
 internal void StartNavigationWiggle(Button dragged)
 {
  StopNavigationWiggle();
  int index=0;
  foreach(var button in NavigationPanel.Children.OfType<Button>())
  {
   if(ReferenceEquals(button,dragged))continue;
   navigationAnimationState[button]=(button.RenderTransform,button.RenderTransformOrigin);
   var rotate=new RotateTransform();var translate=new TranslateTransform();var group=new TransformGroup();group.Children.Add(rotate);group.Children.Add(translate);navigationTranslations[button]=translate;button.RenderTransformOrigin=new Point(.5,.5);button.RenderTransform=group;
   double angle=(index++ % 2==0)?1.1:-1.1;
   var animation=new DoubleAnimation(-angle,angle,TimeSpan.FromMilliseconds(145)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
   if(SystemParameters.ClientAreaAnimation)rotate.BeginAnimation(RotateTransform.AngleProperty,animation);
  }
 }
 internal void StopNavigationWiggle()
 {
  foreach(var (button,state) in navigationAnimationState)
  {
   if(button.RenderTransform is TransformGroup group && group.Children[0] is RotateTransform rotate)rotate.BeginAnimation(RotateTransform.AngleProperty,null);
   if(navigationTranslations.TryGetValue(button,out var translate)){translate.BeginAnimation(TranslateTransform.XProperty,null);translate.BeginAnimation(TranslateTransform.YProperty,null);}
   button.RenderTransform=state.Transform;button.RenderTransformOrigin=state.Origin;
  }
  navigationAnimationState.Clear();navigationTranslations.Clear();
 }
 internal void StartNavigationDrag(Button dragged,Point position)
 {
  StopNavigationDrag();navigationMoving=dragged;navigationOpacity=dragged.Opacity;
  foreach(var button in NavigationPanel.Children.OfType<Button>())
  {
   var origin=button.TranslatePoint(new Point(),NavigationPanel);
   navigationSlots.Add((button,new Rect(origin,new Size(button.ActualWidth,button.ActualHeight))));
  }
  navigationInsert=navigationSlots.FindIndex(slot=>ReferenceEquals(slot.Button,dragged));
  var layer=AdornerLayer.GetAdornerLayer(NavigationPanel);
  if(layer is not null && dragged.ActualWidth>0 && dragged.ActualHeight>0)
  {
   var bitmap=RenderNavigationLabel(dragged);
   navigationAdorner=new NavigationDragAdorner(NavigationPanel,bitmap,new Size(dragged.ActualWidth,dragged.ActualHeight),navigationGrab);
   navigationAdornerLayer=layer;layer.Add(navigationAdorner);navigationAdorner.Move(position);dragged.Opacity=.2;
  }
  StartNavigationWiggle(dragged);
 }
 internal static string NavigationLabel(Button button)=>button.Content switch
 {
  string text=>text,
  Panel panel=>string.Concat(panel.Children.OfType<TextBlock>().Select(t=>t.Text)),
  _=>button.Content?.ToString()??button.Name
 };
 internal static RenderTargetBitmap RenderNavigationLabel(Button button)
 {
  double dpi=VisualTreeHelper.GetDpi(button).PixelsPerDip;
  var text=new FormattedText(NavigationLabel(button),CultureInfo.CurrentUICulture,button.FlowDirection,new Typeface(button.FontFamily,button.FontStyle,button.FontWeight,button.FontStretch),button.FontSize,button.Foreground??Brushes.White,dpi);
  var visual=new DrawingVisual();using(var drawing=visual.RenderOpen())drawing.DrawText(text,new Point(Math.Max(0,(button.ActualWidth-text.Width)/2),Math.Max(0,(button.ActualHeight-text.Height)/2)));
  var bitmap=new RenderTargetBitmap(Math.Max(1,(int)Math.Ceiling(button.ActualWidth*dpi)),Math.Max(1,(int)Math.Ceiling(button.ActualHeight*dpi)),96*dpi,96*dpi,PixelFormats.Pbgra32);
  bitmap.Render(visual);bitmap.Freeze();return bitmap;
 }
 internal void UpdateNavigationDrag(Point position)
 {
  navigationAdorner?.Move(position);
  if(navigationMoving is null || navigationSlots.Count==0)return;
  int source=navigationSlots.FindIndex(s=>ReferenceEquals(s.Button,navigationMoving));
  int target=0;double distance=double.MaxValue;
  for(int i=0;i<navigationSlots.Count;i++)
  {
   var r=navigationSlots[i].Rect;double dx=Math.Max(0,Math.Max(r.Left-position.X,position.X-r.Right));double dy=Math.Max(0,Math.Max(r.Top-position.Y,position.Y-r.Bottom));double d=dx*dx+dy*dy;
   if(d<distance){distance=d;target=i;}
  }
  int insert=target+(position.X>navigationSlots[target].Rect.Left+navigationSlots[target].Rect.Width/2?1:0);
  if(insert>source)insert--;insert=Math.Clamp(insert,0,navigationSlots.Count-1);
  if(insert==navigationInsert)return;navigationInsert=insert;
  for(int i=0;i<navigationSlots.Count;i++)
  {
   var slot=navigationSlots[i];if(!navigationTranslations.TryGetValue(slot.Button,out var translate))continue;
   int dest=i;if(source<insert && i>source && i<=insert)dest=i-1;else if(source>insert && i>=insert && i<source)dest=i+1;
   var delta=navigationSlots[dest].Rect.TopLeft-slot.Rect.TopLeft;
   AnimateNavigationOffset(translate,TranslateTransform.XProperty,delta.X);AnimateNavigationOffset(translate,TranslateTransform.YProperty,delta.Y);
  }
 }
 static void AnimateNavigationOffset(TranslateTransform transform,DependencyProperty property,double value)
 {
  if(SystemParameters.ClientAreaAnimation)transform.BeginAnimation(property,new DoubleAnimation(value,TimeSpan.FromMilliseconds(140)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}},HandoffBehavior.SnapshotAndReplace);
  else{transform.BeginAnimation(property,null);transform.SetValue(property,value);}
 }
 internal bool CommitNavigationDrag(string name)
 {
  int source=navigationSlots.FindIndex(s=>s.Button.Name==name);
  if(source<0 || navigationInsert<0 || source==navigationInsert)return false;
  return DropNavigation(name,navigationSlots[navigationInsert].Button.Name,navigationInsert>source);
 }
 internal void StopNavigationDrag()
 {
  if(navigationAdorner is not null)navigationAdornerLayer?.Remove(navigationAdorner);
  navigationAdorner=null;navigationAdornerLayer=null;
  if(navigationMoving is not null)navigationMoving.Opacity=navigationOpacity;
  navigationMoving=null;navigationSlots.Clear();navigationInsert=-1;StopNavigationWiggle();
 }
 internal void ApplyNavigationOrder()
 {
  var controls=NavigationPanel.Children.OfType<Button>().ToDictionary(b=>b.Name,StringComparer.Ordinal);var requested=preferences.NavigationOrder??[];var ordered=new List<Button>();
  foreach(string name in requested)if(name is not null && controls.Remove(name,out var button))ordered.Add(button);
  foreach(var button in NavigationPanel.Children.OfType<Button>().ToArray())if(controls.Remove(button.Name))ordered.Add(button);
  NavigationPanel.Children.Clear();foreach(var button in ordered)NavigationPanel.Children.Add(button);preferences.NavigationOrder=ordered.Select(b=>b.Name).ToList();
 }
 internal bool DropNavigation(string source,string target,bool after)
 {
  var buttons=NavigationPanel.Children.OfType<Button>().ToList();var item=buttons.FirstOrDefault(b=>b.Name==source);var dest=buttons.FirstOrDefault(b=>b.Name==target);if(item is null || dest is null || ReferenceEquals(item,dest))return false;
  buttons.Remove(item);int at=buttons.IndexOf(dest)+(after?1:0);buttons.Insert(at,item);if(buttons.SequenceEqual(NavigationPanel.Children.OfType<Button>()))return false;
  NavigationPanel.Children.Clear();foreach(var button in buttons)NavigationPanel.Children.Add(button);preferences.NavigationOrder=buttons.Select(b=>b.Name).ToList();SavePreferences();return true;
 }
}

internal sealed class NavigationDragAdorner:Adorner
{
 readonly VisualCollection visuals;readonly Image image;readonly Point grab;Point position;
 public NavigationDragAdorner(UIElement adorned,ImageSource source,Size size,Point grab):base(adorned)
 {
  this.grab=grab;visuals=new VisualCollection(this);IsHitTestVisible=false;
  image=new Image{Source=source,Width=size.Width,Height=size.Height,RenderTransformOrigin=new Point(.5,.5)};
  var rotate=new RotateTransform();image.RenderTransform=rotate;
  if(SystemParameters.ClientAreaAnimation)rotate.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(-1.1,1.1,TimeSpan.FromMilliseconds(145)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
  visuals.Add(image);
 }
 public void Move(Point value){position=value;InvalidateArrange();}
 protected override int VisualChildrenCount=>visuals?.Count??0;
 protected override Visual GetVisualChild(int index)=>visuals[index];
 protected override Size MeasureOverride(Size constraint){image.Measure(new Size(image.Width,image.Height));return constraint;}
 protected override Size ArrangeOverride(Size finalSize){image.Arrange(new Rect(position.X-grab.X,position.Y-grab.Y,image.Width,image.Height));return finalSize;}
}
