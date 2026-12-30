using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace DAIRPro;

// A single clipped text visual: no polling, duplicated glyphs or layout on every frame.
public class MarqueeText:Control
{
 public static readonly DependencyProperty TextProperty=DependencyProperty.Register(nameof(Text),typeof(string),typeof(MarqueeText),new FrameworkPropertyMetadata("",FrameworkPropertyMetadataOptions.AffectsMeasure,Changed));
 public static readonly DependencyProperty ActiveProperty=DependencyProperty.Register(nameof(Active),typeof(bool),typeof(MarqueeText),new PropertyMetadata(false,Changed));
 public string Text{get=>(string)GetValue(TextProperty);set=>SetValue(TextProperty,value);}
 public bool Active{get=>(bool)GetValue(ActiveProperty);set=>SetValue(ActiveProperty,value);}
 TextBlock? label;readonly TranslateTransform offset=new();bool queued;
 internal bool IsScrolling{get;private set;}internal double ScrollOffset=>offset.X;
 public MarqueeText()
 {
  Focusable=false;ClipToBounds=true;SetResourceReference(ForegroundProperty,"Ink");
  var border=new FrameworkElementFactory(this is InspectorMarquee?typeof(InspectorMarqueeViewport):typeof(Border));border.SetValue(ClipToBoundsProperty,true);
  var text=new FrameworkElementFactory(typeof(TextBlock));text.Name="MarqueeLabel";
  foreach(var (property,name) in new[]{(TextBlock.TextProperty,nameof(Text)),(TextBlock.ForegroundProperty,nameof(Foreground)),(TextBlock.FontFamilyProperty,nameof(FontFamily)),(TextBlock.FontSizeProperty,nameof(FontSize)),(TextBlock.FontWeightProperty,nameof(FontWeight)),(TextBlock.FontStyleProperty,nameof(FontStyle)),(TextBlock.FontStretchProperty,nameof(FontStretch))})text.SetBinding(property,new Binding(name){RelativeSource=new(RelativeSourceMode.TemplatedParent)});
  text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.NoWrap);text.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);border.AppendChild(text);
  Template=new ControlTemplate(typeof(MarqueeText)){VisualTree=border};
  Loaded+=(_,_)=>Refresh();Unloaded+=(_,_)=>Stop();SizeChanged+=(_,_)=>QueueRefresh();IsVisibleChanged+=(_,_)=>Refresh();
 }
 public override void OnApplyTemplate(){base.OnApplyTemplate();label=GetTemplateChild("MarqueeLabel") as TextBlock;if(label is not null)label.RenderTransform=offset;QueueRefresh();}
 static void Changed(DependencyObject d,DependencyPropertyChangedEventArgs e){var text=(MarqueeText)d;text.Stop();text.QueueRefresh();}
 protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e){base.OnPropertyChanged(e);if(e.Property==FontSizeProperty || e.Property==FontFamilyProperty || e.Property==FontWeightProperty || e.Property==FontStyleProperty || e.Property==FontStretchProperty)QueueRefresh();}
 void QueueRefresh(){if(queued || Dispatcher.HasShutdownStarted)return;queued=true;Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,()=>{queued=false;Refresh();});}
 void Stop(){offset.BeginAnimation(TranslateTransform.XProperty,null);offset.X=0;IsScrolling=false;}
 internal void RefreshActivity()=>Refresh();
 void Refresh()
 {
  Stop();if(label is null)return;label.Width=double.NaN;label.HorizontalAlignment=HorizontalAlignment.Stretch;label.TextTrimming=TextTrimming.CharacterEllipsis;
  if(!IsLoaded || !IsVisible || VisualActivity.Suspended(this) || (!Active && this is not InspectorMarquee) || !SystemParameters.ClientAreaAnimation || ActualWidth<=1 || string.IsNullOrEmpty(Text))return;
  var formatted=new FormattedText(Text,System.Globalization.CultureInfo.CurrentUICulture,FlowDirection,new Typeface(FontFamily,FontStyle,FontWeight,FontStretch),FontSize,Foreground??Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
  double natural=formatted.WidthIncludingTrailingWhitespace+2;if(this is InspectorMarquee){label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));natural=Math.Ceiling(label.DesiredSize.Width)+2;}double travel=natural-ActualWidth;if(travel<=2)return;
  label.Width=natural;label.HorizontalAlignment=HorizontalAlignment.Left;label.TextTrimming=TextTrimming.None;
  double finish=1.6+travel/28,cycle=finish+1.8;
  var animation=new DoubleAnimationUsingKeyFrames{RepeatBehavior=RepeatBehavior.Forever};
  animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.Zero)));
  animation.KeyFrames.Add(new LinearDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.6))));
  animation.KeyFrames.Add(new LinearDoubleKeyFrame(-travel,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(finish))));
  animation.KeyFrames.Add(new LinearDoubleKeyFrame(-travel,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(cycle-.01))));
  animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(cycle))));
  IsScrolling=true;offset.BeginAnimation(TranslateTransform.XProperty,animation);
 }
}

public sealed class InspectorMarquee:MarqueeText {}
// The viewport clips the moving title; the label itself must never get a layout clip.
public sealed class InspectorMarqueeViewport:Decorator
{
 protected override Size MeasureOverride(Size available){
  if(Child is null)return default;
  Child.Measure(new Size(double.PositiveInfinity,available.Height));
  return new Size(Math.Min(available.Width,Child.DesiredSize.Width),Child.DesiredSize.Height);
 }
 protected override Size ArrangeOverride(Size final){
  if(Child is {} child)child.Arrange(new Rect(0,0,Math.Max(final.Width,child.DesiredSize.Width),final.Height));
  return final;
 }
}
