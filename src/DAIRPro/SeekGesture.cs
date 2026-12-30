using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DAIRPro;
// Commit Slider's move-to-point value on the press, rather than waiting for release.
// Playback refreshes never seek; release does not repeat a completed request.
internal sealed class SeekGesture
{
 readonly Slider slider;readonly Action<double> commit;readonly Action<bool> state;
 double last;
 internal bool Active {get;private set;}
 internal SeekGesture(Slider slider,Action<double> commit,Action<bool> state)
 {
  this.slider=slider;this.commit=commit;this.state=state;
  slider.ValueChanged+=(_,e)=>{if(Active && e.NewValue!=last){last=e.NewValue;commit(last);}};
  // A Slider class handler sets its value before instance handlers run. Listen
  // on its parent in the preview tunnel, before move-to-point changes the value.
  var pressRoot=slider.Parent as UIElement??slider;
  pressRoot.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((_,e)=>
  {
   if(e.ChangedButton!=MouseButton.Left)return;
   for(var node=e.OriginalSource as DependencyObject;node is not null;node=node is Visual or System.Windows.Media.Media3D.Visual3D?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node))
    if(ReferenceEquals(node,slider)){Begin();break;}
  }),true);
  slider.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent,new MouseButtonEventHandler((_,_)=>{if(!Active)Begin();}),true);
  slider.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent,new MouseButtonEventHandler((_,_)=>End()),true);
  slider.AddHandler(Mouse.LostMouseCaptureEvent,new MouseEventHandler((_,_)=>{if(Mouse.LeftButton==MouseButtonState.Released)End();}),true);
 }
 internal void Begin(){last=slider.Value;Active=true;state(true);}
 internal void End(){if(!Active)return;Active=false;state(false);}
}
