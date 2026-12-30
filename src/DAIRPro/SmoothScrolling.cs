using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
namespace DAIRPro;

// Exact critically damped motion: elapsed seconds, never pixels per frame.
// Splitting the same interval into 60, 165 or 240 steps gives the same position.
internal sealed class ScrollMotion
{
 const double Frequency=28;
 internal double Position{get;private set;}internal double Target{get;private set;}internal double Velocity{get;private set;}
 internal bool Moving=>Math.Abs(Target-Position)>.08 || Math.Abs(Velocity)>.8;
 internal void Reset(double position){Position=Target=position;Velocity=0;}
 internal void MoveBy(double delta,double maximum)
 {
  if(!double.IsFinite(delta) || !double.IsFinite(maximum))return;
  // A reversal responds immediately instead of spending another frame moving
  // in the old direction or unwinding a queue of wheel animations.
  if(delta*(Target-Position)<0){Target=Position;Velocity=0;}
  Target=Math.Clamp(Target+delta,0,Math.Max(0,maximum));
 }
 internal double Advance(double seconds)
 {
  if(!double.IsFinite(seconds) || seconds<=0)return Position;
  double displacement=Position-Target,coefficient=Velocity+Frequency*displacement,decay=Math.Exp(-Frequency*seconds);
  Position=Target+(displacement+coefficient*seconds)*decay;Velocity=(Velocity-Frequency*coefficient*seconds)*decay;
  if(!Moving){Position=Target;Velocity=0;}return Position;
 }
}
internal static class SmoothScrolling
{
 static readonly ConditionalWeakTable<FrameworkElement,Controller> controllers=new();
 internal static void Enable(params FrameworkElement[] owners){foreach(var owner in owners)controllers.GetValue(owner,element=>new Controller(element));}
 internal static Controller? For(FrameworkElement owner)=>controllers.TryGetValue(owner,out var value)?value:null;
 internal static void Suspend(DependencyObject owner){if(owner is FrameworkElement element && controllers.TryGetValue(element,out var controller) && VisualActivity.Suspended(owner))controller.Cancel();}
 internal static ScrollViewer? Viewer(DependencyObject owner)
 {
  if(owner is ScrollViewer viewer)return viewer;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(owner);i++){var found=Viewer(VisualTreeHelper.GetChild(owner,i));if(found is not null)return found;}return null;
 }
 internal static DependencyObject? Parent(DependencyObject value)=>value is Visual or Visual3D?VisualTreeHelper.GetParent(value):value is FrameworkContentElement content?content.Parent:LogicalTreeHelper.GetParent(value);
 internal sealed class Controller
 {
  readonly FrameworkElement owner;readonly ScrollMotion motion=new();ScrollViewer? viewer;
  long lastTick;TimeSpan lastFrame=TimeSpan.MinValue;double? requested;bool subscribed,loaded;
  internal bool Animating=>subscribed;internal double Destination=>motion.Target;internal int RenderUpdates{get;private set;}internal int UserInteractionVersion{get;private set;}
  internal ScrollViewer? Scroller
  {
   get{if(viewer is null && Viewer(owner) is {} found){viewer=found;if(loaded)viewer.ScrollChanged+=Changed;}return viewer;}
  }
  internal Controller(FrameworkElement owner)
  {
   this.owner=owner;owner.Loaded+=Loaded;owner.Unloaded+=Unloaded;owner.IsVisibleChanged+=(_,_)=>{if(!owner.IsVisible)Cancel();};
   owner.PreviewMouseWheel+=Wheel;owner.PreviewMouseDown+=(_,_)=>{UserInteractionVersion++;Cancel();};owner.PreviewKeyDown+=(_,_)=>{UserInteractionVersion++;Cancel();};
   if(owner is ItemsControl && owner is not ListBox {Name:"AlbumList"})
   {
    // Pixel scrolling retains recycling and bounded item generation. Turning
    // CanContentScroll off here would silently disable virtualization.
    VirtualizingPanel.SetScrollUnit(owner,ScrollUnit.Pixel);VirtualizingPanel.SetIsVirtualizing(owner,true);VirtualizingPanel.SetVirtualizationMode(owner,VirtualizationMode.Recycling);ScrollViewer.SetCanContentScroll(owner,true);
   }
   if(owner.IsLoaded)Loaded(owner,new());
  }
  void Loaded(object sender,RoutedEventArgs e)
  {
   if(loaded)return;loaded=true;if(viewer is not null)viewer.ScrollChanged+=Changed;else _=Scroller;SystemParameters.StaticPropertyChanged+=SystemChanged;
  }
  void Unloaded(object sender,RoutedEventArgs e){Cancel();if(viewer is not null)viewer.ScrollChanged-=Changed;viewer=null;if(loaded)SystemParameters.StaticPropertyChanged-=SystemChanged;loaded=false;}
  void SystemChanged(object? sender,PropertyChangedEventArgs e){if(e.PropertyName==nameof(SystemParameters.ClientAreaAnimation) && !SystemParameters.ClientAreaAnimation)Cancel();}
  void Wheel(object sender,MouseWheelEventArgs e)
  {
   if(e.Handled || Keyboard.Modifiers!=ModifierKeys.None || Scroller is not {} scroll)return;
   // Leave nested text boxes/comboboxes/scrolling regions to their own viewer.
   for(var source=e.OriginalSource as DependencyObject;source is not null && source!=owner;source=Parent(source))if(source is ScrollViewer nested && nested!=scroll)return;
   int lines=SystemParameters.WheelScrollLines;if(lines==0)return;
   double step=lines<0?scroll.ViewportHeight*.9:36d*lines;
   if(ScrollBy(-e.Delta/120d*step)){UserInteractionVersion++;e.Handled=true;}
  }
  internal bool ScrollBy(double delta,bool? animate=null)
  {
   if(Scroller is not {} scroll || !owner.IsVisible || VisualActivity.Suspended(owner) || !double.IsFinite(delta) || delta==0 || scroll.ScrollableHeight<=.01)return false;
   bool active=Animating;if(!active)motion.Reset(scroll.VerticalOffset);
   motion.MoveBy(delta,scroll.ScrollableHeight);
   if(!motion.Moving)return false;
   if(!(animate??SystemParameters.ClientAreaAnimation)){Apply(motion.Target);Cancel();return true;}
   if(!subscribed){lastTick=Stopwatch.GetTimestamp();lastFrame=TimeSpan.MinValue;subscribed=true;CompositionTarget.Rendering+=Render;}
   return true;
  }
  void Apply(double offset){requested=offset;viewer!.ScrollToVerticalOffset(offset);}
  void Render(object? sender,EventArgs e)
  {
   if(e is not RenderingEventArgs frame || frame.RenderingTime==lastFrame)return;lastFrame=frame.RenderingTime;
   if(viewer is null || !owner.IsVisible || VisualActivity.Suspended(owner)){Cancel();return;}
   long now=Stopwatch.GetTimestamp();double elapsed=Stopwatch.GetElapsedTime(lastTick,now).TotalSeconds;lastTick=now;
   Apply(motion.Advance(elapsed));RenderUpdates++;if(owner is ListBox && owner.Name is ("AlbumList" or "TrackCards") && Window.GetWindow(owner) is MainWindow main)main.ObserveFooterCadence(owner,elapsed);if(!motion.Moving)StopClock();
  }
  void Changed(object sender,ScrollChangedEventArgs e)
  {
   if(!subscribed || e.OriginalSource!=viewer)return;
   // Search, ScrollIntoView, resized viewport and direct thumb movement win
   // over an in-flight wheel motion; a stale target must never pull them back.
   if(e.ExtentHeightChange!=0 || e.ViewportHeightChange!=0 || e.ViewportWidthChange!=0 || Math.Abs(e.VerticalChange)>.001 && (requested is null || Math.Abs(e.VerticalOffset-requested.Value)>.75))Cancel();
  }
  void StopClock(){if(!subscribed)return;CompositionTarget.Rendering-=Render;subscribed=false;}
  internal void Cancel(){StopClock();requested=null;motion.Reset(viewer?.VerticalOffset??0);}
 }
}
public partial class MainWindow
{
 void InitializeSmoothScrolling()=>SmoothScrolling.Enable(AlbumList,TrackGrid,TrackCards,AlbumTracks,HistoryGrid,InspectorScroll,QueueList);
}
