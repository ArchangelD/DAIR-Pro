using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace DAIRPro;
public partial class MainWindow
{
 sealed record HoverVisual(FrameworkElement Target,Transform Original,Point Origin,TransformGroup Group,ScaleTransform Scale);
 sealed record TrackHoverState(int Z,List<HoverVisual> Visuals){internal int Generation;internal ScaleTransform Scale=>Visuals[0].Scale;}
 readonly Dictionary<FrameworkElement,TrackHoverState> trackHovers=[];
 readonly HashSet<FrameworkElement> galleryHoverRows=[]; FrameworkElement? galleryHoverFocus;
 static IEnumerable<FrameworkElement> HoverTargets(DependencyObject root)
 {
  if(root is FrameworkElement {Tag:string tag} target && tag.StartsWith("TrackHover")){yield return target;yield break;}
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)foreach(var child in HoverTargets(VisualTreeHelper.GetChild(root,i)))yield return child;
 }
 void TrackHover_Enter(object sender,MouseEventArgs e)
 {
  if(!preferences.AnimateArtwork)return;
  if(sender is ListBoxItem album && ItemsControl.ItemsControlFromItemContainer(album)==AlbumList && preferences.GalleryHoverAnimation==1){CoverflowEnter(sender,e);return;}
  if(sender is not FrameworkElement row || !InterfaceMotion.Enabled(preferences) || !row.IsVisible)return;
  if(VisualTreeHelper.GetParent(row) is AlbumVirtualPanel gallery && GalleryTarget(row)!=null){SetGalleryHover(row,gallery);return;}
  if(GetTrackHoverState(row) is {} state){Panel.SetZIndex(row,2);AnimateTrackHover(row,state,preferences.InterfaceMotionStyle==0?1.06:1.2,190,false);}
 }
 TrackHoverState? GetTrackHoverState(FrameworkElement row,Point? galleryOrigin=null)
 {
  if(trackHovers.TryGetValue(row,out var existing))return existing;
  var visuals=new List<HoverVisual>();
  foreach(var target in HoverTargets(row))
  {
   var scale=new ScaleTransform();var group=new TransformGroup();group.Children.Add(target.RenderTransform);group.Children.Add(scale);
   visuals.Add(new(target,target.RenderTransform,target.RenderTransformOrigin,group,scale));
   target.RenderTransformOrigin=galleryOrigin??((target.Tag is "TrackHoverTitle" or "TrackHoverCompactTitle")?new Point(0,.5):new Point(.5,.5));
   target.RenderTransform=group;
  }
  if(visuals.Count==0)return null;
  var state=new TrackHoverState(Panel.GetZIndex(row),visuals);trackHovers[row]=state;row.DataContextChanged+=TrackHover_DataChanged;
  return state;
 }
 static FrameworkElement? GalleryTarget(FrameworkElement row)=>HoverTargets(row).FirstOrDefault(t=>Equals(t.Tag,"TrackHoverGallery"));
 // Layout offsets deliberately ignore the running hover transform, so moving
 // between cards never accumulates scaling or changes their grid positions.
 static Rect GalleryBounds(FrameworkElement target,AlbumVirtualPanel panel)
 {
  Vector position=new();
  for(DependencyObject? node=target;node!=null&&!ReferenceEquals(node,panel);node=VisualTreeHelper.GetParent(node)){
   if(node is Visual visual)position+=VisualTreeHelper.GetOffset(visual);
  }
  return new Rect(new Point(position.X,position.Y),target.RenderSize);
 }
 static Point GalleryOrigin(Rect bounds,AlbumVirtualPanel panel)
 {
  double x=bounds.Width*.025+2,y=bounds.Height*.025+2;
  return new Point(bounds.Left<x?0:bounds.Right>panel.ActualWidth-x?1:.5,bounds.Top<y?0:bounds.Bottom>panel.ActualHeight-y?1:.5);
 }
 static Rect ScaleGalleryRect(Rect r,Point o,double scale)=>new(r.X+r.Width*o.X*(1-scale),r.Y+r.Height*o.Y*(1-scale),r.Width*scale,r.Height*scale);
 static double GalleryNeighborLimit(Rect focus,Rect neighbor,Point origin)
 {
  double cx=neighbor.X+neighbor.Width*origin.X,cy=neighbor.Y+neighbor.Height*origin.Y;
  static double Axis(double distance,double arm)=>arm<.001?(distance>=0?double.PositiveInfinity:double.NegativeInfinity):distance/arm;
  double x=neighbor.X+neighbor.Width/2>=focus.X+focus.Width/2?Axis(cx-focus.Right-1,neighbor.Width*origin.X):Axis(focus.Left-cx-1,neighbor.Width*(1-origin.X));
  double y=neighbor.Y+neighbor.Height/2>=focus.Y+focus.Height/2?Axis(cy-focus.Bottom-1,neighbor.Height*origin.Y):Axis(focus.Top-cy-1,neighbor.Height*(1-origin.Y));
  return Math.Max(x,y); // Separation on either axis prevents rectangular overlap.
 }
 void SetGalleryHover(FrameworkElement? row,AlbumVirtualPanel? panel=null)
 {
  if(!InterfaceMotion.Enabled(preferences)||!preferences.AnimateArtwork){galleryHoverFocus=null;foreach(var entry in galleryHoverRows.ToArray())if(trackHovers.TryGetValue(entry,out var pose))ResetTrackHover(entry,pose);return;}
  galleryHoverFocus=row;
  var targets=new Dictionary<FrameworkElement,(Point Origin,double Scale)>();
  if(row!=null && panel!=null && GalleryTarget(row) is {} artwork)
  {
   var bounds=GalleryBounds(artwork,panel);var origin=GalleryOrigin(bounds,panel);
   var rowOffset=VisualTreeHelper.GetOffset(row);
   double slotW=Math.Max(80,panel.TileSize)+panel.SlotGap,slotH=Math.Max(80,panel.TileSize)+panel.CaptionHeight;
   var neighbors=panel.Children.OfType<FrameworkElement>().Where(child=>child!=row&&child.IsLoaded&&child.IsVisible)
    .Select(child=>(Row:child,Target:GalleryTarget(child),Offset:VisualTreeHelper.GetOffset(child)))
    .Where(v=>v.Target!=null&&v.Target.ActualWidth>0&&v.Target.ActualHeight>0&&Math.Abs(v.Offset.X-rowOffset.X)<slotW*1.5&&Math.Abs(v.Offset.Y-rowOffset.Y)<slotH*1.5)
    .Select(v=>(v.Row,Bounds:GalleryBounds(v.Target!,panel),Diagonal:Math.Abs(v.Offset.X-rowOffset.X)>slotW*.5&&Math.Abs(v.Offset.Y-rowOffset.Y)>slotH*.5))
    .Select(v=>(v.Row,v.Bounds,v.Diagonal,Origin:GalleryOrigin(v.Bounds,panel))).ToArray();
   double scale=preferences.InterfaceMotionStyle==0?1.02:1.035;
   // At the viewport edge a one-sided zoom may need more room. Cap it before
   // demanding an exaggerated shrink from the adjacent card.
   while(scale>1.005 && neighbors.Any(v=>GalleryNeighborLimit(ScaleGalleryRect(bounds,origin,scale),v.Bounds,v.Origin)<.965))scale-=.005;
   var expanded=ScaleGalleryRect(bounds,origin,scale);
   targets[row]=(origin,scale);
   foreach(var v in neighbors)
   {
    double desired=v.Diagonal?.99:.98;
    targets[v.Row]=(v.Origin,Math.Clamp(Math.Min(desired,GalleryNeighborLimit(expanded,v.Bounds,v.Origin)),.965,1));
   }
  }
  // Start all animations together using the same easing/duration. The grid
  // is never re-measured and the outgoing card yields its stacking position.
  foreach(var previous in galleryHoverRows.Where(v=>!targets.ContainsKey(v)).ToArray())
   if(trackHovers.TryGetValue(previous,out var previousState)){Panel.SetZIndex(previous,previousState.Z);AnimateTrackHover(previous,previousState,1,160,true,true);}
  foreach(var (target,pose) in targets)
   if(GetTrackHoverState(target,pose.Origin) is {} state)
   {
    galleryHoverRows.Add(target);Panel.SetZIndex(target,ReferenceEquals(row,target)?3:state.Z);
    AnimateTrackHover(target,state,pose.Scale,160,false,true);
   }
 }
 void TrackHover_Leave(object sender,MouseEventArgs e)
 {
  CoverflowLeave(sender,e);
  if(sender is FrameworkElement row && trackHovers.TryGetValue(row,out var state))
  {
   if(galleryHoverRows.Contains(row)){if(ReferenceEquals(row,galleryHoverFocus))SetGalleryHover(null);return;}
   if(!InterfaceMotion.Enabled(preferences)){ResetTrackHover(row,state);return;}
   AnimateTrackHover(row,state,1,150,true);
  }
 }
 void AnimateTrackHover(FrameworkElement row,TrackHoverState state,double target,double ms,bool restore,bool gallery=false)
 {
  int generation=++state.Generation;
  DoubleAnimation Animation(double from)=>new(from,target,InterfaceMotion.Time(preferences,ms)){EasingFunction=restore||gallery ? new CubicEase{EasingMode=EasingMode.EaseOut} : InterfaceMotion.HoverEase(preferences)};
  foreach(var visual in state.Visuals)
  {
   var x=Animation(visual.Scale.ScaleX);var y=Animation(visual.Scale.ScaleY);
   if(restore && ReferenceEquals(visual,state.Visuals[0]))y.Completed+=(_,_)=>{if(generation==state.Generation)ResetTrackHover(row,state);};
   visual.Scale.BeginAnimation(ScaleTransform.ScaleXProperty,x);visual.Scale.BeginAnimation(ScaleTransform.ScaleYProperty,y);
  }
 }
 void TrackHover_Unloaded(object sender,RoutedEventArgs e){CoverflowUnloaded(sender,e);if(sender is FrameworkElement row)ResetHoverContainer(row);}
 void TrackHover_DataChanged(object sender,DependencyPropertyChangedEventArgs e){if(sender is FrameworkElement row)ResetHoverContainer(row);}
 void ResetHoverContainer(FrameworkElement row){if(ReferenceEquals(row,galleryHoverFocus)){galleryHoverFocus=null;foreach(var entry in galleryHoverRows.ToArray())if(trackHovers.TryGetValue(entry,out var pose))ResetTrackHover(entry,pose);}else if(trackHovers.TryGetValue(row,out var state))ResetTrackHover(row,state);}
 void ResetTrackHover(FrameworkElement row,TrackHoverState state)
 {
  if(!trackHovers.TryGetValue(row,out var active) || !ReferenceEquals(active,state))return;
  state.Generation++;
  foreach(var visual in state.Visuals)
  {
   visual.Scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);visual.Scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
   if(ReferenceEquals(visual.Target.RenderTransform,visual.Group)){visual.Target.RenderTransform=visual.Original;visual.Target.RenderTransformOrigin=visual.Origin;}
  }
  Panel.SetZIndex(row,state.Z);row.DataContextChanged-=TrackHover_DataChanged;trackHovers.Remove(row);galleryHoverRows.Remove(row);
 }
 void ResetTrackHovers(){galleryHoverFocus=null;coverFocus=null;foreach(var row in coverPoses.Keys.ToArray())RemoveCoverPose(row);foreach(var pair in trackHovers.ToArray())ResetTrackHover(pair.Key,pair.Value);}
}


