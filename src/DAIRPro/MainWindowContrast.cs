using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;

internal sealed class MainWindowContrast:IDisposable
{
 readonly MainWindow owner;readonly FrameworkElement surface;readonly DispatcherTimer pending;
 readonly ConditionalWeakTable<DependencyObject,Dictionary<DependencyProperty,InkState>> states=new();
 sealed class InkState{internal SolidColorBrush? Source,Applied;}
 object? lastMouseSource;BitmapSource? image;BackdropInk ink=new(Color.FromRgb(21,21,21));bool disposed,updating;
 internal int MouseQueues{get;private set;}internal int Updates{get;private set;}internal int MapsBuilt{get;private set;}internal int LastVisited{get;private set;}internal double LongestUpdateMs{get;private set;}
 internal MainWindowContrast(MainWindow owner,FrameworkElement surface)
 {
  this.owner=owner;this.surface=surface;pending=new(DispatcherPriority.Background,owner.Dispatcher){Interval=TimeSpan.FromMilliseconds(50)};
  pending.Tick+=Tick;surface.LayoutUpdated+=Layout;surface.PreviewMouseMove+=MouseMoved;surface.GotKeyboardFocus+=FocusChanged;surface.LostKeyboardFocus+=FocusChanged;
  owner.DialogAppearanceChanged+=BackdropChanged;owner.Closed+=Closed;SystemParameters.StaticPropertyChanged+=SystemChanged;BackdropChanged();
 }
 void Tick(object? sender,EventArgs e){pending.Stop();UpdateNow();}
 void Layout(object? sender,EventArgs e)=>Queue();
 void MouseMoved(object sender,System.Windows.Input.MouseEventArgs e)=>TrackMouseSource(e.OriginalSource);
 internal void TrackMouseSource(object? source){if(!ReferenceEquals(lastMouseSource,source)){lastMouseSource=source;MouseQueues++;Queue();}}
 void FocusChanged(object sender,System.Windows.Input.KeyboardFocusChangedEventArgs e)=>Queue();
 void SystemChanged(object? sender,System.ComponentModel.PropertyChangedEventArgs e){if(e.PropertyName==nameof(SystemParameters.HighContrast))BackdropChanged();}
 void Closed(object? sender,EventArgs e)=>Dispose();
 void Queue(){if(!disposed && !updating && !pending.IsEnabled && surface.IsVisible)pending.Start();}
 void BackdropChanged()
 {
  var next=owner.DialogBackdrop;
  HaloSurface.ApplyPopups(SystemParameters.HighContrast?HaloSurface.Neutral:owner.HaloPaletteTint??HaloSurface.Tint(next),owner.DialogGlassEnabled,owner.DialogGlassOpacity,owner.DialogWindowTransparency);
  if(!ReferenceEquals(next,image)){image=next;ink=next is null?new(Color.FromRgb(21,21,21)):new(next);if(next is not null)MapsBuilt++;}
  UpdateNow();Queue();
 }
 internal void UpdateNow()
 {
  if(disposed || updating || !surface.IsVisible || surface.ActualWidth<1 || surface.ActualHeight<1)return;
  updating=true;var clock=Stopwatch.StartNew();LastVisited=0;
  try{Walk(surface,new Rect(surface.RenderSize),[],false);Updates++;}
  finally{updating=false;LongestUpdateMs=Math.Max(LongestUpdateMs,clock.Elapsed.TotalMilliseconds);}
 }
 void Walk(DependencyObject node,Rect clip,List<Color> layers,bool cover)
 {
  LastVisited++;
  if(node is FrameworkElement item)
  {
   if(!item.IsVisible || item.ActualWidth<=0 || item.ActualHeight<=0)return;
   Rect bounds;try{bounds=item.TransformToAncestor(surface).TransformBounds(new Rect(item.RenderSize));}catch(InvalidOperationException){return;}
   var region=Rect.Intersect(bounds,clip);if(region.IsEmpty || region.Width<=0 || region.Height<=0)return;
   if(item.ClipToBounds || item is ScrollContentPresenter)clip=region;
   if(item is Grid grid && grid.Children.OfType<Image>().Any())cover=true;
   int saved=layers.Count;
   var paint=item switch{Border b when !ReferenceEquals(item,surface)=>b.Background,Panel p=>p.Background,_=>null};
   if(paint is SolidColorBrush layer && layer.Color.A>0)layers.Add(layer.Color);
   if(!cover)
   {
    var area=new Rect(region.X/surface.ActualWidth,region.Y/surface.ActualHeight,region.Width/surface.ActualWidth,region.Height/surface.ActualHeight);
    if(item is TextBlock text)
    {
     Apply(text,TextBlock.ForegroundProperty,area,layers);
     foreach(var run in text.Inlines.OfType<Run>())if(run.ReadLocalValue(TextElement.ForegroundProperty)!=DependencyProperty.UnsetValue)Apply(run,TextElement.ForegroundProperty,area,layers);
    }
    else if(item is MarqueeText title)Apply(title,Control.ForegroundProperty,area,layers);
    else if(item is Button || item is TextBox)
    {
     int extra=layers.Count;
     if(VisualTreeHelper.GetChildrenCount(item)>0 && VisualTreeHelper.GetChild(item,0) is Border fill && fill.Background is SolidColorBrush buttonFill && buttonFill.Color.A>0)layers.Add(buttonFill.Color);
     Apply(item,Control.ForegroundProperty,area,layers);if(item is TextBox box)Apply(box,TextBox.CaretBrushProperty,area,layers);
     if(layers.Count>extra)layers.RemoveRange(extra,layers.Count-extra);
    }
    else if(item is TrackActivity activity){Apply(activity,TrackActivity.ForegroundProperty,area,layers);Apply(activity,TrackActivity.WaveBrushProperty,area,layers);}
    else if(item is System.Windows.Shapes.Shape shape)
    {
     if(shape.Fill is SolidColorBrush fill && fill.Color.A>0)Apply(shape,System.Windows.Shapes.Shape.FillProperty,area,layers);
     if(shape.Stroke is SolidColorBrush stroke && stroke.Color.A>0)Apply(shape,System.Windows.Shapes.Shape.StrokeProperty,area,layers);
    }
    if(item is DairProWordmark mark)Apply(mark,Control.ForegroundProperty,area,layers);
    if(item is Slider slider && Application.Current.FindResource("Accent") is SolidColorBrush accent)
    {
     var chosen=ink.ChooseOnLayers(area,layers,accent,false);
     if(slider.Resources["Accent"] is not SolidColorBrush current || current.Color!=chosen.Color)slider.Resources["Accent"]=chosen;     if(ReferenceEquals(slider,owner.SeekBar) && owner.Resources["SeekAccent"] is SolidColorBrush waveInk)
     {
      var readable=ink.ChooseOnLayers(area,layers,waveInk,false);
      if(slider.Resources["SeekAccent"] is not SolidColorBrush previous || previous.Color!=readable.Color)slider.Resources["SeekAccent"]=readable;
     }
    }
   }
   if(item is not MarqueeText)for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)Walk(VisualTreeHelper.GetChild(node,i),clip,layers,cover);
   if(layers.Count>saved)layers.RemoveRange(saved,layers.Count-saved);return;
  }
  // Non-framework visuals (wave bars, glyph drawings) have no UI text to inspect.
 }
 void Apply(DependencyObject item,DependencyProperty property,Rect area,List<Color> layers)
 {
  if(item.GetValue(property) is not SolidColorBrush current)return;
  var entries=states.GetOrCreateValue(item);if(!entries.TryGetValue(property,out var state))entries[property]=state=new();
  if(!ReferenceEquals(current,state.Applied))state.Source=current;
  var source=state.Source??current;bool secondary=Math.Max(source.Color.R,Math.Max(source.Color.G,source.Color.B))<205;
  var chosen=ink.ChooseOnLayers(area,layers,source,secondary);state.Applied=chosen;
  if(!ReferenceEquals(current,chosen))item.SetCurrentValue(property,chosen);
 }
 public void Dispose()
 {
  if(disposed)return;disposed=true;pending.Stop();pending.Tick-=Tick;surface.LayoutUpdated-=Layout;surface.PreviewMouseMove-=MouseMoved;surface.GotKeyboardFocus-=FocusChanged;surface.LostKeyboardFocus-=FocusChanged;
  owner.DialogAppearanceChanged-=BackdropChanged;owner.Closed-=Closed;SystemParameters.StaticPropertyChanged-=SystemChanged;
 }
}

public partial class MainWindow
{
 internal MainWindowContrast? mainContrast;
 void InitializeMainContrast()=>mainContrast=new(this,RootSurface);
}




