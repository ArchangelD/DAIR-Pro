using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DAIRPro;

// A rendering-only accent over existing Slider tracks. Nothing here changes the
// template's hit targets, value, binding, commands, focus, thumb or layout.
public sealed class SliderComet : FrameworkElement
{
 public static readonly DependencyProperty AccentProperty=DependencyProperty.Register(nameof(Accent),typeof(Brush),typeof(SliderComet),new FrameworkPropertyMetadata(Brushes.Silver,FrameworkPropertyMetadataOptions.AffectsRender));
 public Brush Accent{get=>(Brush)GetValue(AccentProperty);set=>SetValue(AccentProperty,value);}
 public static readonly DependencyProperty PositionProperty=DependencyProperty.Register(nameof(Position),typeof(double),typeof(SliderComet),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
 public double Position{get=>(double)GetValue(PositionProperty);set=>SetValue(PositionProperty,value);}
 public static readonly DependencyProperty RangeMinProperty=DependencyProperty.Register(nameof(RangeMin),typeof(double),typeof(SliderComet),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
 public double RangeMin{get=>(double)GetValue(RangeMinProperty);set=>SetValue(RangeMinProperty,value);}
 public static readonly DependencyProperty RangeMaxProperty=DependencyProperty.Register(nameof(RangeMax),typeof(double),typeof(SliderComet),new FrameworkPropertyMetadata(1d,FrameworkPropertyMetadataOptions.AffectsRender));
 public double RangeMax{get=>(double)GetValue(RangeMaxProperty);set=>SetValue(RangeMaxProperty,value);}
 internal static readonly DependencyProperty LightProperty=DependencyProperty.Register("Light",typeof(double),typeof(SliderComet),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
 internal double Light=>(double)GetValue(LightProperty);
 static readonly ConditionalWeakTable<Slider,SliderComet> instances=new();
 Slider? slider;
 bool shortInput,thumbDrag,pressIntent;int inputGeneration,animationGeneration,direction=1;
 internal int Direction=>direction;
 internal Preferences? FixturePreferences{get;set;}
 static BitmapSource? mask;static Color maskColor;

 static SliderComet()
 {
  // Register at class level so custom instance handlers (e.g. volume wheel)
  // can change the value only after this real input intent has been recorded.
  EventManager.RegisterClassHandler(typeof(Slider),Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((s,e)=>{
   if(e.ChangedButton==MouseButton.Left && instances.TryGetValue((Slider)s,out var trail)){trail.pressIntent=true;trail.MarkInput();}
  }),true);
  EventManager.RegisterClassHandler(typeof(Slider),Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler((s,e)=>{
   if(e.ChangedButton==MouseButton.Left && instances.TryGetValue((Slider)s,out var trail))trail.pressIntent=false;
  }),true);
  EventManager.RegisterClassHandler(typeof(Slider),Mouse.PreviewMouseWheelEvent,new MouseWheelEventHandler((s,e)=>{
   if(instances.TryGetValue((Slider)s,out var trail))trail.MarkInput();
  }),true);
  EventManager.RegisterClassHandler(typeof(Slider),Keyboard.PreviewKeyDownEvent,new KeyEventHandler((s,e)=>{
   if(e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End
   && instances.TryGetValue((Slider)s,out var trail))trail.MarkInput();
  }),true);
  EventManager.RegisterClassHandler(typeof(Slider),Thumb.DragStartedEvent,new DragStartedEventHandler((s,e)=>{
   if(instances.TryGetValue((Slider)s,out var trail))trail.thumbDrag=true;
  }),true);
  EventManager.RegisterClassHandler(typeof(Slider),Thumb.DragCompletedEvent,new DragCompletedEventHandler((s,e)=>{
   if(instances.TryGetValue((Slider)s,out var trail)){trail.thumbDrag=false;trail.pressIntent=false;}
  }),true);
 }

 public SliderComet()
 {
  IsHitTestVisible=false;Focusable=false;ClipToBounds=true;
  Loaded+=(_,_)=>Attach();
  Unloaded+=(_,_)=>Detach();
  IsVisibleChanged+=(_,_)=>{if(!IsVisible)Stop();};
 }
 void Attach()
 {
  if(TemplatedParent is not Slider owner || ReferenceEquals(slider,owner))return;
  Detach();slider=owner;
  instances.Remove(owner);instances.Add(owner,this);
  owner.ValueChanged+=ValueChanged;
  owner.IsMouseCaptureWithinChanged+=CaptureChanged;
  owner.IsEnabledChanged+=EnabledChanged;InvalidateVisual();
 }
 void Detach()
 {
  if(slider is {} owner)
  {
   owner.ValueChanged-=ValueChanged;owner.IsMouseCaptureWithinChanged-=CaptureChanged;owner.IsEnabledChanged-=EnabledChanged;
   if(instances.TryGetValue(owner,out var trail)&&ReferenceEquals(trail,this))instances.Remove(owner);
   slider=null;
  }
  Stop();
 }
 void CaptureChanged(object sender,DependencyPropertyChangedEventArgs e)
 {
  if(e.NewValue is false){thumbDrag=false;pressIntent=false;}
 }
 void EnabledChanged(object sender,DependencyPropertyChangedEventArgs e){if(e.NewValue is false)Stop();InvalidateVisual();}
 void MarkInput()
 {
  shortInput=true;int stamp=++inputGeneration;
  Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{if(inputGeneration==stamp)shortInput=false;}));
 }
 void Stop()
 {
  animationGeneration++;inputGeneration++;shortInput=thumbDrag=pressIntent=false;
  BeginAnimation(LightProperty,null);SetValue(LightProperty,0d);
 }
 Preferences? PreferencesFor()
 {
  if(FixturePreferences is not null)return FixturePreferences;
  for(Window? w=Window.GetWindow(this);w is not null;w=w.Owner)
   if(w is MainWindow m)return m.MotionPreferences;
  return (Application.Current?.MainWindow as MainWindow)?.MotionPreferences;
 }
 bool Motion(Preferences? p)=>p is not null && p.AnimateControls && InterfaceMotion.Enabled(p);
 void ValueChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
 {
  if(slider is not {} owner || !owner.IsEnabled || !IsVisible || !owner.IsLoaded)return;
  bool active=shortInput || thumbDrag || (pressIntent && Mouse.LeftButton==MouseButtonState.Pressed && owner.IsMouseCaptureWithin);
  if(!active)return; // binding initialization, preset and programmatic restore stay still.
  double delta=e.NewValue-e.OldValue;
  if(!double.IsFinite(delta)||Math.Abs(delta)<1e-12)return;
  var p=PreferencesFor();
  if(!Motion(p)){Stop();return;}
  bool vertical=owner.Orientation==Orientation.Vertical;
  direction=Math.Sign(delta)*(owner.IsDirectionReversed?-1:1)*(vertical?-1:1);
  int stamp=++animationGeneration;double speed=InterfaceMotion.Speed(p!);
  BeginAnimation(LightProperty,null);SetValue(LightProperty,0d);
  var fade=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
  fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.Zero)));
  fade.KeyFrames.Add(new EasingDoubleKeyFrame(.88,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100/speed)),new SineEase{EasingMode=EasingMode.EaseInOut}));
  fade.KeyFrames.Add(new EasingDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(550/speed)),new QuadraticEase{EasingMode=EasingMode.EaseOut}));
  fade.Completed+=(_,_)=>{if(animationGeneration==stamp){BeginAnimation(LightProperty,null);SetValue(LightProperty,0d);}};
  BeginAnimation(LightProperty,fade,HandoffBehavior.SnapshotAndReplace);
 }

 static Color Brighten(Color c,double amount)
 {
  byte Mix(byte v)=>(byte)Math.Round(v+(255-v)*amount);
  return Color.FromRgb(Mix(c.R),Mix(c.G),Mix(c.B));
 }
 static BitmapSource Mask(Color c)
 {
  if(mask is not null && maskColor==c)return mask;
  const int w=192,h=48;var pixels=new byte[w*h*4];
  for(int x=0;x<w;x++){
   double along=(x+.5)/w,spread=.23+.77*(1-along),strength=Math.Pow(along,1.02);
   for(int y=0;y<h;y++){
    double d=Math.Clamp(Math.Abs((y+.5)*2/h-1)/spread,0,1);
    double cross=1-d*d*(3-2*d);int k=(y*w+x)*4;
    pixels[k]=c.B;pixels[k+1]=c.G;pixels[k+2]=c.R;pixels[k+3]=(byte)Math.Round(255*strength*cross);
   }
  }
  mask=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);mask.Freeze();maskColor=c;return mask;
 }
 protected override void OnRender(DrawingContext dc)
 {
  base.OnRender(dc);
  double light=Math.Clamp(Light,0,1);
  if((slider??TemplatedParent as Slider) is not {} owner)return;
  if(owner.Template.FindName("PART_Track",owner) is not System.Windows.Controls.Primitives.Track track || track.Thumb is not {} thumb)return;
  bool vertical=track.Orientation==Orientation.Vertical;
  double axis=vertical?track.ActualHeight:track.ActualWidth,box=vertical?track.ActualWidth:track.ActualHeight,handle=vertical?thumb.ActualHeight:thumb.ActualWidth;
  double span=axis-handle;
  if(span<=0 || box<2 || owner.Maximum<=owner.Minimum || ActualWidth<=0 || ActualHeight<=0)return;
  double fraction=Math.Clamp((owner.Value-owner.Minimum)/(owner.Maximum-owner.Minimum),0,1);
  if(owner.IsDirectionReversed)fraction=1-fraction;
  if(vertical)fraction=1-fraction;
  double along=handle/2+span*fraction;
  Point head;
  try{head=track.TranslatePoint(vertical?new Point(box/2,along):new Point(along,box/2),this);}
  catch(InvalidOperationException){return;}
  // Render the same continuous rounded progress line for every non-seek slider.
  // The actual WPF thumb remains transparent and fully interactive.
  Point minPoint,maxPoint;
  try{
   var start=track.TranslatePoint(vertical?new Point(box/2,handle/2):new Point(handle/2,box/2),this);
   var end=track.TranslatePoint(vertical?new Point(box/2,axis-handle/2):new Point(axis-handle/2,box/2),this);
   bool invert=vertical^owner.IsDirectionReversed;
   minPoint=invert?end:start;maxPoint=invert?start:end;
  }catch(InvalidOperationException){return;}
  double thickness=vertical?3:4.5;
  void DrawLine(Brush brush,Point from,Point to){dc.DrawLine(new Pen(brush,thickness){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},from,to);}
  if(!owner.IsEnabled)dc.PushOpacity(.5);
  DrawLine(SystemParameters.HighContrast?SystemColors.GrayTextBrush:Brushes.DimGray,minPoint,maxPoint);
  if(owner.Value>owner.Minimum)DrawLine(SystemParameters.HighContrast?SystemColors.HighlightBrush:Accent,minPoint,head);
  if(!owner.IsEnabled)dc.Pop();
  if(light<=.002||!owner.IsEnabled||!Motion(PreferencesFor())||SystemParameters.HighContrast)return;
  double behind=direction>0?along:axis-along;
  double tail=Math.Max(0,Math.Min(104,Math.Min(span*.8,behind)));
  double spread=Math.Min(13,box*.47);
  var ink=Accent is SolidColorBrush brush?brush.Color:Colors.Silver;
  var core=Brighten(ink,.55);
  dc.PushClip(new RectangleGeometry(new Rect(0,0,ActualWidth,ActualHeight)));
  dc.PushOpacity(light);
  var matrix=vertical?new Matrix(0,direction,-direction,0,head.X,head.Y):new Matrix(direction,0,0,1,head.X,head.Y);
  dc.PushTransform(new MatrixTransform(matrix));
  if(tail>=1){
   dc.DrawImage(Mask(Brighten(ink,.20)),new Rect(-tail,-spread,tail,2*spread));
   var streak=new LinearGradientBrush(Color.FromArgb(0,ink.R,ink.G,ink.B),core,0){StartPoint=new Point(-tail,0),EndPoint=new Point(0,0),MappingMode=BrushMappingMode.Absolute};
   dc.DrawLine(new Pen(streak,vertical?2.3:3){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},new Point(-tail,0),new Point(0,0));
  }
  double radius=Math.Min(9,spread);
  var halo=new RadialGradientBrush(Color.FromArgb(185,core.R,core.G,core.B),Color.FromArgb(0,ink.R,ink.G,ink.B));
  dc.DrawEllipse(halo,null,new Point(0,0),radius,radius);
  dc.Pop();dc.Pop();dc.Pop();
 }
}