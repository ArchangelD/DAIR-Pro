using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;

namespace DAIRPro;

internal sealed class SeekFeedback
{
 readonly Slider slider;readonly Preferences preferences;
 readonly ToolTip tip=new(){Placement=PlacementMode.Top,StaysOpen=true,IsHitTestVisible=false};
 bool dragging;Thumb? thumb;ScaleTransform? scale;internal bool IsOpen=>tip.IsOpen;internal object? Label=>tip.Content;
 internal SeekFeedback(Slider slider,Preferences preferences)
 {
  this.slider=slider;this.preferences=preferences;
  slider.ValueChanged+=(_,_)=>{if(tip.IsOpen && dragging)tip.Content=Library.Time(slider.Value);};
  slider.MouseMove+=(_,e)=>
  {
   if(dragging)return;
   if(slider.Template.FindName("PART_Track",slider) is not System.Windows.Controls.Primitives.Track track)return;
   double value=track.ValueFromPoint(e.GetPosition(track));if(!double.IsFinite(value))return;
   tip.Placement=PlacementMode.Relative;tip.PlacementTarget=slider;tip.HorizontalOffset=Math.Clamp(e.GetPosition(slider).X,0,slider.ActualWidth);tip.VerticalOffset=-28;
   tip.Content=Library.Time(Math.Clamp(value,slider.Minimum,slider.Maximum));tip.IsOpen=true;
  };
  slider.MouseLeave+=(_,_)=>{if(!dragging)tip.IsOpen=false;};
  slider.Unloaded+=(_,_)=>SetActive(false);
 }
 internal void SetActive(bool active)
 {
  dragging=active;
  if(active)
  {
   slider.ApplyTemplate();thumb=(slider.Template.FindName("PART_Track",slider) as System.Windows.Controls.Primitives.Track)?.Thumb;
   if(thumb is null)return;
   tip.Placement=PlacementMode.Top;tip.HorizontalOffset=tip.VerticalOffset=0;tip.PlacementTarget=thumb;tip.Content=Library.Time(slider.Value);tip.IsOpen=true;
   if(!InterfaceMotion.Enabled(preferences))return;
   scale=new ScaleTransform(1,1);thumb.RenderTransformOrigin=new Point(.5,.5);thumb.RenderTransform=scale;
   scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(1,1.4,InterfaceMotion.Time(preferences,120)));
   scale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(1,1.3,InterfaceMotion.Time(preferences,120)));
  }
  else
  {
   tip.IsOpen=false;
   if(scale is not null)
   {
    var oldThumb=thumb;var oldScale=scale;scale=null;thumb=null;
    if(!InterfaceMotion.Enabled(preferences)){oldThumb?.ClearValue(UIElement.RenderTransformProperty);return;}
    var x=new DoubleAnimation(oldScale.ScaleX,1,InterfaceMotion.Time(preferences,120));x.Completed+=(_,_)=>{if(oldThumb is not null && ReferenceEquals(oldThumb.RenderTransform,oldScale))oldThumb.ClearValue(UIElement.RenderTransformProperty);};
    oldScale.BeginAnimation(ScaleTransform.ScaleXProperty,x);oldScale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(oldScale.ScaleY,1,InterfaceMotion.Time(preferences,120)));
   }
  }
 }
}




