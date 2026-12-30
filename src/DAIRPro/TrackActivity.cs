using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace DAIRPro;

// A single property contract shared by tracks, exact album cards and the active
// listening session. Publish the entire state first; pause/resume never toggles
// Active false in between, so the existing waveform can keep its exact phase.
internal struct PlaybackIndicatorState
{
 internal bool IsPlaying{get;private set;}
 internal bool IsPausedTile{get;private set;}
 internal bool IsActiveTile=>IsPlaying||IsPausedTile;
 internal void Set(bool playing,bool paused,Action<string> changed)
 {
  bool active=IsActiveTile,playChanged=playing!=IsPlaying,pauseChanged=paused!=IsPausedTile;
  if(!playChanged&&!pauseChanged)return;IsPlaying=playing;IsPausedTile=paused;
  if(pauseChanged)changed(nameof(IsPausedTile));if(active!=IsActiveTile)changed(nameof(IsActiveTile));if(playChanged)changed(nameof(IsPlaying));
 }
}
// Playback activity, not an audio level meter. Animation runs in composition;
// inactive/recycled/hidden rows retain no clocks and never read the audio file.
public sealed class TrackActivity:FrameworkElement
{
 public static readonly DependencyProperty PausedProperty=DependencyProperty.Register(nameof(Paused),typeof(bool),typeof(TrackActivity),new PropertyMetadata(false,Changed));
 public bool Paused{get=>(bool)GetValue(PausedProperty);set=>SetValue(PausedProperty,value);}
 public static readonly DependencyProperty MotionAllowedProperty=DependencyProperty.Register(nameof(MotionAllowed),typeof(bool),typeof(TrackActivity),new PropertyMetadata(true,Changed));
 public bool MotionAllowed{get=>(bool)GetValue(MotionAllowedProperty);set=>SetValue(MotionAllowedProperty,value);}
 public static readonly DependencyProperty WaveScaleProperty=DependencyProperty.Register(nameof(WaveScale),typeof(double),typeof(TrackActivity),new FrameworkPropertyMetadata(1d,FrameworkPropertyMetadataOptions.AffectsMeasure,Changed),value=>value is double number && double.IsFinite(number) && number>0 && number<=10);
 public double WaveScale{get=>(double)GetValue(WaveScaleProperty);set=>SetValue(WaveScaleProperty,value);}
 public static readonly DependencyProperty NumberProperty=DependencyProperty.Register(nameof(Number),typeof(string),typeof(TrackActivity),new FrameworkPropertyMetadata("",FrameworkPropertyMetadataOptions.AffectsRender));
 public static readonly DependencyProperty ActiveProperty=DependencyProperty.Register(nameof(Active),typeof(bool),typeof(TrackActivity),new PropertyMetadata(false,Changed));
 public static readonly DependencyProperty WaveBrushProperty=DependencyProperty.Register(nameof(WaveBrush),typeof(Brush),typeof(TrackActivity),new PropertyMetadata(Brushes.White,InkChanged));
 public static readonly DependencyProperty ForegroundProperty=TextElement.ForegroundProperty.AddOwner(typeof(TrackActivity),new FrameworkPropertyMetadata(Brushes.Gray,FrameworkPropertyMetadataOptions.Inherits|FrameworkPropertyMetadataOptions.AffectsRender));
 public static readonly DependencyProperty FontSizeProperty=TextElement.FontSizeProperty.AddOwner(typeof(TrackActivity),new FrameworkPropertyMetadata(10d,FrameworkPropertyMetadataOptions.Inherits|FrameworkPropertyMetadataOptions.AffectsRender));
 public static readonly DependencyProperty FontFamilyProperty=TextElement.FontFamilyProperty.AddOwner(typeof(TrackActivity),new FrameworkPropertyMetadata(new FontFamily("Segoe UI"),FrameworkPropertyMetadataOptions.Inherits|FrameworkPropertyMetadataOptions.AffectsRender));
 public Brush Foreground{get=>(Brush)GetValue(ForegroundProperty);set=>SetValue(ForegroundProperty,value);}
 public double FontSize{get=>(double)GetValue(FontSizeProperty);set=>SetValue(FontSizeProperty,value);}
 public FontFamily FontFamily{get=>(FontFamily)GetValue(FontFamilyProperty);set=>SetValue(FontFamilyProperty,value);}
 public string Number{get=>(string)GetValue(NumberProperty);set=>SetValue(NumberProperty,value);}
 public bool Active{get=>(bool)GetValue(ActiveProperty);set=>SetValue(ActiveProperty,value);}
 public Brush WaveBrush{get=>(Brush)GetValue(WaveBrushProperty);set=>SetValue(WaveBrushProperty,value);}
 readonly VisualCollection bars;readonly List<ScaleTransform> scales=[];readonly List<AnimationClock> clocks=[];readonly List<TimeSpan> phases=[];
 internal int LiveClockCount=>clocks.Count;
 internal int AnimationGeneration{get;private set;}
 internal double[] WavePositions=>scales.Select(scale=>scale.ScaleY).ToArray();
 internal bool IsAnimating{get;private set;}
 internal double WavePosition=>scales.Count>0?scales[3].ScaleY:0;
 internal int BarCount=>bars.Count;
 public TrackActivity()
 {
  bars=new(this);Focusable=false;IsHitTestVisible=false;ClipToBounds=true;
  Loaded+=(_,_)=>{SystemParameters.StaticPropertyChanged+=SystemChanged;Refresh();};
  Unloaded+=(_,_)=>{SystemParameters.StaticPropertyChanged-=SystemChanged;Clear();};
  IsVisibleChanged+=(_,_)=>Refresh();SizeChanged+=(_,_)=>Refresh();
 }
 void SystemChanged(object? sender,PropertyChangedEventArgs e){if(e.PropertyName==nameof(SystemParameters.ClientAreaAnimation))Refresh();}
 static void InkChanged(DependencyObject d,DependencyPropertyChangedEventArgs e)=>((TrackActivity)d).PaintBars();
 static void Changed(DependencyObject d,DependencyPropertyChangedEventArgs e)=>((TrackActivity)d).Refresh();
 protected override int VisualChildrenCount=>bars.Count;
 protected override Visual GetVisualChild(int index)=>bars[index];
 protected override Size MeasureOverride(Size available)=>new(18*WaveScale,18*WaveScale);
 protected override void OnRender(DrawingContext draw)
 {
  if(Active || string.IsNullOrEmpty(Number))return;
  var text=new FormattedText(Number,CultureInfo.CurrentUICulture,FlowDirection,new Typeface(FontFamily,TextElement.GetFontStyle(this),TextElement.GetFontWeight(this),TextElement.GetFontStretch(this)),FontSize,Foreground??Brushes.Gray,VisualTreeHelper.GetDpi(this).PixelsPerDip);
  draw.DrawText(text,new Point(0,Math.Max(0,(ActualHeight-text.Height)/2)));
 }
 void Clear(){foreach(var scale in scales)scale.ApplyAnimationClock(ScaleTransform.ScaleYProperty,null);foreach(var clock in clocks)clock.Controller?.Remove();clocks.Clear();phases.Clear();scales.Clear();bars.Clear();IsAnimating=false;}
 internal void RefreshActivity()=>Refresh();
 void SuspendClocks()
 {
  // Capture the value already painted, and the exact local time of each loop.
  // Removing the clocks means paused rows have no ticking animation objects.
  if(clocks.Count==0)return;
  for(int i=0;i<scales.Count;i++){
   double value=scales[i].ScaleY;phases[i]=clocks[i].CurrentTime??TimeSpan.Zero;
   scales[i].ApplyAnimationClock(ScaleTransform.ScaleYProperty,null);scales[i].ScaleY=value;
  }
  foreach(var clock in clocks)clock.Controller?.Remove();clocks.Clear();IsAnimating=false;
 }
 void StartClocks()
 {
  if(clocks.Count!=0)return;
  for(int i=0;i<scales.Count;i++){
   var clock=CreateWaveAnimation(i).CreateClock(true) as AnimationClock??throw new InvalidOperationException("Wave animation clock");
   clocks.Add(clock);scales[i].ApplyAnimationClock(ScaleTransform.ScaleYProperty,clock);
   // Seek synchronously to the preserved phase before the next compositor frame.
   clock.Controller!.SeekAlignedToLastTick(phases[i],TimeSeekOrigin.BeginTime);
  }
  IsAnimating=true;
 }
 void Refresh()
 {
  InvalidateVisual();if(!Active || !IsLoaded || !IsVisible || VisualActivity.Suspended(this) || ActualWidth<2 || ActualHeight<2){Clear();return;}
  const int count=9;double center=ActualHeight/2;
  if(scales.Count==0){double[] resting=[.22,.46,.7,.92,.62,1,.74,.42,.2];AnimationGeneration++;
   for(int i=0;i<count;i++){var scale=new ScaleTransform(1,resting[i],0,center);scales.Add(scale);phases.Add(TimeSpan.Zero);bars.Add(new DrawingVisual{Transform=scale});}
  }
  else foreach(var scale in scales)scale.CenterY=center;
  if(!Paused&&MotionAllowed&&SystemParameters.ClientAreaAnimation)StartClocks();else SuspendClocks();
  PaintBars();
 }
 void PaintBars()
 {
  if(bars.Count==0)return;
  double width=Math.Min(18*WaveScale,ActualWidth),pitch=width/bars.Count,height=Math.Min(15*WaveScale,ActualHeight),center=ActualHeight/2,left=(ActualWidth-width)/2;
  for(int i=0;i<bars.Count;i++)
  {
   using var draw=((DrawingVisual)bars[i]).RenderOpen();
   draw.DrawRoundedRectangle(WaveBrush,null,new Rect(left+i*pitch,center-height/2,Math.Min(1.3*WaveScale,pitch*.72),height),.5*WaveScale,.5*WaveScale);
  }
 }
 internal static DoubleAnimationUsingKeyFrames CreateWaveAnimation(int index)
 {
  // Closed loops: equal end values and slopes, differing periods/phases.
  // No initial delay, AutoReverse turnaround, hold keyframes or cycle reset.
  var duration=TimeSpan.FromSeconds(1.23+index*.113);
  var animation=new DoubleAnimationUsingKeyFrames{Duration=duration,RepeatBehavior=RepeatBehavior.Forever};
  double phase=index*1.17,envelope=.7+.3*Math.Sin((index+1)*Math.PI/10);
  double Height(double t)=>envelope*(.51+.25*Math.Sin(t+phase)+.12*Math.Sin(2*t+phase*.7));
  double first=Height(0);
  for(int frame=0;frame<=64;frame++)animation.KeyFrames.Add(new LinearDoubleKeyFrame(frame==64?first:Height(2*Math.PI*frame/64),KeyTime.FromTimeSpan(TimeSpan.FromTicks(duration.Ticks*frame/64))));
  animation.Freeze();return animation;
 }
}
