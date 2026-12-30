using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DAIRPro;

// Sample only the footer strip. Both sources are siblings, never ancestors of
// this visual: there is no recursive brush and no per-frame bitmap capture.
public sealed class FooterBackdrop : FrameworkElement
{
 readonly VisualBrush content=new(){ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};
 readonly VisualBrush artwork=new(){ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};
 readonly VisualBrush palette=new(){ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};
 readonly VisualBrush directPalette=new(){ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill,AutoLayoutContent=false};
 Border? directLayer;
 FrameworkElement? contentSource;bool fastMode;
 internal bool FastMode=>fastMode;
 internal void SetFastMode(bool enabled){
  if(fastMode==enabled)return;
  fastMode=enabled;content.Visual=enabled?null:contentSource;
  CacheMode=enabled?null:new BitmapCache(.5);UpdateRegion();InvalidateVisual();
 }
 bool requestedFastMode,transitioning;
 int transitionRevision;
 internal double ContentOpacity=>content.Opacity;
 // Fade just the sampled UI; the panel tint, edge mask and controls stay unchanged.
 // Detach the expensive VisualBrush after the one-shot fade, not on every frame.
 internal void SetRenderQuality(bool enabled,double blur,bool animate){
  animate=animate&&IsVisible&&ActualWidth>0&&ActualHeight>0&&contentSource!=null&&blur>0;
  if(enabled==requestedFastMode&&(!transitioning||animate)){
   if(!transitioning)SetBlur(fastMode?0:blur);
   return;
  }
  requestedFastMode=enabled;int revision=++transitionRevision;
  double from=fastMode?0:content.Opacity;
  content.BeginAnimation(Brush.OpacityProperty,null);
  if(!animate){
   transitioning=false;content.Opacity=1;SetFastMode(enabled);SetBlur(enabled?0:blur);return;
  }
  if(!enabled){SetFastMode(false);SetBlur(blur);}
  transitioning=true;content.Opacity=from;
  var fade=new DoubleAnimation(from,enabled?0:1,TimeSpan.FromMilliseconds(280)){FillBehavior=FillBehavior.HoldEnd,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut}};
  fade.Completed+=(_,_)=>{
   if(revision!=transitionRevision)return;
   transitioning=false;
   if(enabled){SetFastMode(true);SetBlur(0);}
   content.BeginAnimation(Brush.OpacityProperty,null);content.Opacity=1;
  };
  content.BeginAnimation(Brush.OpacityProperty,fade);
 }
 internal void AttachUnblurredLayer(Grid host){
  directLayer=new Border{IsHitTestVisible=false,Background=directPalette};
  directLayer.SetBinding(VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=this});
  host.Children.Insert(host.Children.IndexOf(this),directLayer);
 }
 double paletteTransparency;
 double samplePadding=50;
 internal double BlurRadius=>Effect is BlurEffect blur?blur.Radius:0;
 internal void SetBlur(double amount){double radius=48*Math.Clamp(amount,0,1);if(Math.Abs(BlurRadius-radius)<.001)return;Effect=radius<=.01?null:new BlurEffect{Radius=radius,RenderingBias=RenderingBias.Performance};samplePadding=Math.Ceiling(radius)+2;UpdateRegion();InvalidateVisual();}
 bool inheritBackdrop;
 internal void UseInheritedBackdrop(bool enabled)
 {
  if(inheritBackdrop==enabled)return;
  inheritBackdrop=enabled;InvalidateVisual();
 }
 internal void SetPaletteGlass(FrameworkElement? source,double transparency,bool direct=false)
 {
  if(ReferenceEquals(direct?directPalette.Visual:palette.Visual,source)&&paletteTransparency==transparency&&(directPalette.Visual!=null)==direct)return;
  palette.Visual=direct?null:source;directPalette.Visual=direct?source:null;if(directLayer!=null)directLayer.Background=direct?directPalette:null;paletteTransparency=transparency;UpdateRegion();InvalidateVisual();
 }
 internal void Initialize(FrameworkElement body,FrameworkElement background)
 {
  contentSource=body;content.Visual=fastMode?null:body;artwork.Visual=background;CacheMode=fastMode?null:new BitmapCache(.5);
  SetBlur(1);
  LayoutUpdated+=(_,_)=>UpdateRegion();
 }
 void UpdateRegion()
 {
  if(ActualWidth<=0 || ActualHeight<=0 || !IsVisible)return;
  UpdateBrush(content);UpdateBrush(artwork);if(palette.Visual is not null)UpdateBrush(palette);
  if(directPalette.Visual is FrameworkElement src){var box=new Rect(TranslatePoint(new Point(),src),RenderSize);if(directPalette.Viewbox!=box)directPalette.Viewbox=box;}
 }
 void UpdateBrush(VisualBrush brush)
 {
  if(brush.Visual is FrameworkElement source)
  {
   var next=new Rect(TranslatePoint(new Point(-samplePadding,-samplePadding),source),new Size(ActualWidth+2*samplePadding,ActualHeight+2*samplePadding));
   if(next!=brush.Viewbox){brush.Viewbox=next;InvalidateVisual();}
  }
 }
 protected override void OnRender(DrawingContext dc)
 {
  var area=new Rect(-samplePadding,-samplePadding,ActualWidth+2*samplePadding,ActualHeight+2*samplePadding);
  // Animated/dithered background is drawn once, without the adjustable low-pass filter.
  // This layer only frosts real scrolling items. The two visuals share the original edge mask.
  if(directPalette.Visual!=null){if(!fastMode&&paletteTransparency>0){dc.PushOpacity(paletteTransparency);dc.DrawRectangle(content,null,area);dc.Pop();}return;}
  if(palette.Visual is not null){dc.DrawRectangle(palette,null,area);if(!fastMode&&paletteTransparency>0){dc.PushOpacity(paletteTransparency);dc.DrawRectangle(content,null,area);dc.Pop();}return;}
  // The owner already supplies the neutral background under the entire
  // window. Frost the UI over it, without introducing a second dark plate.
  if(inheritBackdrop){if(!fastMode&&paletteTransparency>0){dc.PushOpacity(paletteTransparency);dc.DrawRectangle(content,null,area);dc.Pop();}return;}
  dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(21,21,21)),null,area);
  if(artwork.Visual is UIElement {IsVisible:true})dc.DrawRectangle(artwork,null,area);
  if(!fastMode)dc.DrawRectangle(content,null,area);
 }
}

// Reserve scrollable space after the final row, rather than shrinking the
// viewport: rows can pass behind the glass and the final row remains reachable.
internal sealed class FooterScrollSpace
{
 readonly ItemsControl owner;readonly FrameworkElement footer;
 FrameworkElement? last;Thickness savedMargin;bool pending;
 internal FooterScrollSpace(ItemsControl owner,FrameworkElement footer)
 {
  this.owner=owner;this.footer=footer;
   // The final container carries the footer inset. Recycling it while the
   // user scrolls away shrinks the extent, then immediately grows it again.
   // Keep only that one container until the collection or layout changes.
   VirtualizingStackPanel.AddCleanUpVirtualizedItemHandler(owner,(_,e)=>
   {
    if(ReferenceEquals(e.UIElement,last) && owner.Items.Count>0 &&
       ReferenceEquals(owner.ItemContainerGenerator.ContainerFromIndex(owner.Items.Count-1),last))e.Cancel=true;
   });
  owner.Loaded+=(_,_)=>Queue();owner.SizeChanged+=(_,_)=>Queue();
  owner.ItemContainerGenerator.StatusChanged+=(_,_)=>Queue();
  ((INotifyCollectionChanged)owner.Items).CollectionChanged+=(_,_)=>Queue();
  footer.SizeChanged+=(_,_)=>Queue();
  owner.AddHandler(FrameworkElement.RequestBringIntoViewEvent,new RequestBringIntoViewEventHandler(BringIntoView),true);
 }
 void Queue()
 {
  if(pending)return;pending=true;
  owner.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{pending=false;Update();});
 }
 double Inset=>Math.Max(0,owner.TranslatePoint(new Point(0,owner.ActualHeight),footer).Y)+12;
 void Update()
 {
  if(!owner.IsVisible)return;
  double inset=Inset;
  var panel=MainWindow.FindFooterVisual<AlbumVirtualPanel>(owner);
  var next=panel is null && owner.Items.Count>0?owner.ItemContainerGenerator.ContainerFromIndex(owner.Items.Count-1) as FrameworkElement:null;
  if(last!=next){if(last is not null)last.Margin=savedMargin;last=next;if(last is not null)savedMargin=last.Margin;}
  if(last is not null)last.Margin=new Thickness(savedMargin.Left,savedMargin.Top,savedMargin.Right,savedMargin.Bottom+inset);
  if(panel is not null && Math.Abs(panel.FooterInset-inset)>.1){panel.FooterInset=inset;panel.InvalidateMeasure();}
  if(SmoothScrolling.Viewer(owner) is {} viewer && viewer.Template.FindName("PART_VerticalScrollBar",viewer) is ScrollBar bar)
   bar.Margin=new Thickness(0,0,0,inset);
 }
 void BringIntoView(object sender,RequestBringIntoViewEventArgs e)
 {
  if(!owner.IsVisible || e.TargetObject is not DependencyObject requested ||
     ItemsControl.ContainerFromElement(owner,requested) is not FrameworkElement target)return;
  var item=owner.ItemContainerGenerator.ItemFromContainer(target);
  owner.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>
  {
   if(!target.IsVisible || !owner.IsAncestorOf(target) || !ReferenceEquals(item,owner.ItemContainerGenerator.ItemFromContainer(target)) || SmoothScrolling.Viewer(owner) is not {} scroll)return;
   double bottom=target.TranslatePoint(new Point(0,target.ActualHeight),footer).Y;
   if(bottom>0)scroll.ScrollToVerticalOffset(scroll.VerticalOffset+bottom+8);
  });
 }
}

public partial class MainWindow
{
 internal static T? FindFooterVisual<T>(DependencyObject root) where T:DependencyObject
 {
  if(root is T match)return match;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)if(FindFooterVisual<T>(VisualTreeHelper.GetChild(root,i)) is {} child)return child;
  return null;
 }
 const double NeutralFooterFeather=34,MaxFooterFeather=72;
 Brush? defaultFooterMask,neutralFooterMask,customFooterMask;
 double? priorFooterEdge;
 Border? neutralBody;
 double neutralBodyEdge=double.NaN;
 bool neutralFooter;
 bool footerFadeEnabled;
 void InitializeFooterGlass()
 {
  // Put the sharp UI's fade on the parent, not the sampled visual: the
  // footer brush must still be able to blur the complete row or cover.
  if(BodyGrid.Parent is Grid root)
  {
   int at=root.Children.IndexOf(BodyGrid);root.Children.RemoveAt(at);
   neutralBody=new Border{Child=BodyGrid};
   Grid.SetRow(neutralBody,Grid.GetRow(BodyGrid));Grid.SetRowSpan(neutralBody,Grid.GetRowSpan(BodyGrid));
   root.Children.Insert(at,neutralBody);
  }
  defaultFooterMask=FooterFrostLayer.OpacityMask;
  neutralFooterMask=NeutralFade(0,reverse:false);
  FooterBlur.AttachUnblurredLayer(FooterFrostLayer);FooterBlur.Initialize(BodyGrid,AlbumBackground);
  FooterSurface.LayoutUpdated+=(_,_)=>UpdateNeutralFooterFade();
  CoverFrame.SizeChanged+=(_,_)=>ApplyCoverRounding();
  foreach(var owner in new ItemsControl[]{TrackGrid,TrackCards,AlbumList,AlbumTracks})_ = new FooterScrollSpace(owner,FooterSurface);
  FooterSurface.SizeChanged+=(_,_)=>UpdateFooterInsets();
  Loaded+=(_,_)=>UpdateFooterInsets();
  SystemParameters.StaticPropertyChanged+=FooterSystemChanged;
  Closed+=(_,_)=>SystemParameters.StaticPropertyChanged-=FooterSystemChanged;
  InitializeFooterRenderQuality();ApplyFooterGlass();
 }
 void FooterSystemChanged(object? sender,System.ComponentModel.PropertyChangedEventArgs e)
 {if(e.PropertyName==nameof(SystemParameters.HighContrast))ApplyFooterGlass();if(e.PropertyName is nameof(SystemParameters.HighContrast) or nameof(SystemParameters.ClientAreaAnimation))ResetTrackHovers();}
 void UpdateFooterInsets()
 {
  double height=FooterSurface.ActualHeight;
  InspectorPanel.Margin=new Thickness(0,InspectorPanel.Margin.Top,0,height);
  // History and Wave have fixed action buttons beneath their lists.
  HistorySurface.Margin=WaveSurface.Margin=new Thickness(0,0,0,height);
  FitAlbumDetailHeight();
 }
 static LinearGradientBrush NeutralFade(double from,bool reverse,double feather=NeutralFooterFeather)
 {
  var brush=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,StartPoint=new Point(0,from),EndPoint=new Point(0,from+Math.Max(.01,feather))};
  var stops=new[]{(0d,0),(.25,40),(.75,215),(1d,255)};
  foreach(var (offset,alpha) in stops)brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(reverse?255-alpha:alpha),255,255,255),offset));
  brush.Freeze();return brush;
 }
 void UpdateNeutralFooterFade()
 {
  if(!footerFadeEnabled || neutralBody is null || neutralBody.ActualHeight<=0 || FooterSurface.ActualHeight<=0)return;
  double y=FooterSurface.TranslatePoint(new Point(),neutralBody).Y;
  if(Math.Abs(neutralBodyEdge-y)<.25)return;
  neutralBodyEdge=y;
  if(priorFooterEdge.HasValue)neutralBody.OpacityMask=NeutralFade(y,reverse:true,priorFooterEdge.Value*MaxFooterFeather);
  else if(neutralFooter)neutralBody.OpacityMask=NeutralFade(y,reverse:true);
  else {var fade=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,StartPoint=new Point(0,y),EndPoint=new Point(0,y+18)};
   fade.GradientStops.Add(new GradientStop(Colors.White,0));fade.GradientStops.Add(new GradientStop(Colors.Transparent,1));fade.Freeze();neutralBody.OpacityMask=fade;
  }
 }
 void ApplyCoverRounding()=>RoundedArtwork.SetRadius(CoverFrame,Math.Min(CoverFrame.ActualWidth,CoverFrame.ActualHeight)*.12*preferences.MainCoverRounding);
 Color footerArtworkTint=Color.FromRgb(27,27,27);
 void ApplyFooterGlass()
 {
  if(FooterTint is null)return;
  ApplyCoverRounding();
  var paletteSource=SystemParameters.HighContrast?null:preferences.Theme switch {"deep"=>(FrameworkElement)DeepSurface,"live" or "live-pulse"=>LiveField,"aurora" or "cinema" or "cinema-pulse"=>AmbientField,_=>null};
  
  double transparency=SystemParameters.HighContrast?0:Math.Clamp(preferences.FooterTransparency,0,.4);
  bool neutral=!SystemParameters.HighContrast&&preferences.Theme is ("glass" or "graphite" or "breath");
  bool fadeEnabled=!SystemParameters.HighContrast;
  double? requestedEdge=fadeEnabled?preferences.FooterEdgeSoftness:null;
  if(priorFooterEdge!=requestedEdge){priorFooterEdge=requestedEdge;customFooterMask=requestedEdge is double v?v==0?Brushes.White:NeutralFade(0,reverse:false,v*MaxFooterFeather):null;neutralBodyEdge=double.NaN;}
  if(neutralFooter!=neutral||footerFadeEnabled!=fadeEnabled)
  {
   neutralFooter=neutral;footerFadeEnabled=fadeEnabled;neutralBodyEdge=double.NaN;
   if(fadeEnabled)UpdateNeutralFooterFade();else if(neutralBody is not null)neutralBody.OpacityMask=null;
  }
  if(fadeEnabled)UpdateNeutralFooterFade();
  bool fast=EffectiveFooterFastMode;FooterBlur.SetRenderQuality(fast,preferences.FooterBlurAmount,preferences.FooterRenderQuality==0&&SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast);
  FooterBlur.UseInheritedBackdrop(neutral);
  // Clip the padded blur to the panel first, then apply one edge mask to the whole composite.
  // Masking the blur visual itself lets effect padding shift the absolute gradient and expose a hard horizontal seam.
  FooterFrostLayer.OpacityMask=customFooterMask??(neutral?neutralFooterMask:defaultFooterMask);
   // The frosted content, palette and tint now share the single post-effect mask. Controls remain outside it.
  FooterBlur.SetPaletteGlass(paletteSource,paletteSource is null&&!neutral?0:transparency,paletteSource is not null&&paletteSource!=DeepSurface);
  if(neutral){FooterTint.Background=Brushes.Transparent;FooterBlur.Visibility=transparency==0?Visibility.Collapsed:Visibility.Visible;return;}
  if(paletteSource is not null){FooterTint.Background=Brushes.Transparent;FooterBlur.Visibility=Visibility.Visible;return;}
  FooterTint.Background=SystemParameters.HighContrast?SystemColors.WindowBrush:new SolidColorBrush(Color.FromArgb((byte)Math.Round((1-transparency)*255),footerArtworkTint.R,footerArtworkTint.G,footerArtworkTint.B));
  FooterBlur.Visibility=transparency==0?Visibility.Collapsed:Visibility.Visible;
 }
}
