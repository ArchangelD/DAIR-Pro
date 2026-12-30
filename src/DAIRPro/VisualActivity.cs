using System.Windows;
namespace DAIRPro;
internal static class VisualActivity
{
 internal static readonly DependencyProperty SuspendedProperty=DependencyProperty.RegisterAttached("Suspended",typeof(bool),typeof(VisualActivity),new FrameworkPropertyMetadata(false,FrameworkPropertyMetadataOptions.Inherits,Changed));
 internal static bool Suspended(DependencyObject value)=>(bool)value.GetValue(SuspendedProperty);
 static void Changed(DependencyObject value,DependencyPropertyChangedEventArgs e){if(value is TrackActivity wave)wave.RefreshActivity();if(value is MarqueeText text)text.RefreshActivity();SmoothScrolling.Suspend(value);}
}
public partial class MainWindow
{
 void InitializeVisualActivity()
 {
  void Update()=>SetValue(VisualActivity.SuspendedProperty,!IsVisible || WindowState==WindowState.Minimized);
  StateChanged+=(_,_)=>Update();IsVisibleChanged+=(_,_)=>Update();
 }
}
