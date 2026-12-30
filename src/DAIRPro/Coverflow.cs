using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace DAIRPro;

public partial class MainWindow
{
 sealed class CoverPose(Grid cover, Grid outer, int layer)
 {
  internal readonly Grid Cover=cover, Outer=outer;
  internal readonly Transform Original=cover.RenderTransform;
  internal readonly Point Origin=cover.RenderTransformOrigin;
  internal readonly int Layer=layer;
  internal readonly ScaleTransform Scale=new();
  internal readonly TranslateTransform Shift=new();
  internal Viewport3D? Scene;
  internal VinylFace? Vinyl;
  internal VinylAdornment? VinylAdorner;
  internal AdornerLayer? VinylLayer;
  internal TranslateTransform? VinylSlide;
  internal RotateTransform? VinylRoll;
  internal AxisAngleRotation3D? Turn;
  internal int Generation;
 }
 readonly Dictionary<ListBoxItem,CoverPose> coverPoses=[];
 ListBoxItem? coverFocus;
 static Grid? AlbumCover(DependencyObject node)
 {
  if(node is Grid {Name:"GalleryImageBounds"} grid)return grid;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)if(AlbumCover(VisualTreeHelper.GetChild(node,i)) is Grid hit)return hit;
  return null;
 }
 void CoverflowEnter(object sender,MouseEventArgs e)
 {
  if(sender is ListBoxItem item)SetCoverflow(item);
 }
 void CoverflowLeave(object sender,MouseEventArgs e)
 {
  if(sender is ListBoxItem item && ReferenceEquals(item,coverFocus))SetCoverflow(null);
 }
 void CoverflowUnloaded(object sender,RoutedEventArgs e)
 {
  if(sender is not ListBoxItem item)return;
  if(ReferenceEquals(item,coverFocus)){coverFocus=null;foreach(var row in coverPoses.Keys.ToArray())RemoveCoverPose(row);}
  else RemoveCoverPose(item);
 }
 void CoverflowRecycled(object sender,DependencyPropertyChangedEventArgs e)
 {
  if(sender is ListBoxItem item)CoverflowUnloaded(item,new RoutedEventArgs());
 }
 void SetCoverflow(ListBoxItem? focus)
 {
  if(preferences.GalleryHoverAnimation!=1||!preferences.AnimateArtwork||!InterfaceMotion.Enabled(preferences)||!AlbumList.IsVisible)focus=null;
  var targets=new Dictionary<ListBoxItem,int>();
  if(focus!=null && focus.IsLoaded && VisualTreeHelper.GetParent(focus) is AlbumVirtualPanel panel)
  {
   var origin=focus.TranslatePoint(new Point(),panel);
   var neighbors=panel.Children.OfType<ListBoxItem>().Where(row=>row!=focus&&row.IsLoaded)
     .Select(row=>(row,p:row.TranslatePoint(new Point(),panel)))
     .Where(entry=>Math.Abs(entry.p.Y-origin.Y)<2 && Math.Abs(entry.p.X-origin.X)<=Math.Max(focus.ActualWidth*1.50,AlbumTileSize+GallerySlot+3))
     .OrderBy(entry=>Math.Abs(entry.p.X-origin.X)).Take(2);
   targets[focus]=0;
   foreach(var (row,p) in neighbors)targets[row]=p.X<origin.X?1:-1;
  }
  coverFocus=focus;
  foreach(var row in coverPoses.Keys.Where(row=>!targets.ContainsKey(row)).ToArray())ReturnCover(row,coverPoses[row]);
  foreach(var (row,direction) in targets)PoseCover(row,direction);
 }
 void PoseCover(ListBoxItem row,int direction)
 {
  if(!coverPoses.TryGetValue(row,out var p))
  {
   if(AlbumCover(row) is not Grid cover||cover.Parent is not Grid outer)return;
   p=new CoverPose(cover,outer,Panel.GetZIndex(row));
   var transforms=new TransformGroup();transforms.Children.Add(p.Original);transforms.Children.Add(p.Scale);transforms.Children.Add(p.Shift);
   p.Cover.RenderTransformOrigin=new Point(.5,.5);p.Cover.RenderTransform=transforms;
   coverPoses[row]=p;row.DataContextChanged+=CoverflowRecycled;
  }
  ++p.Generation;
  if(direction==0)
  {
   DropCoverScene(p);
   var origin=p.Cover.TranslatePoint(new Point(),AlbumList);
   p.Cover.RenderTransformOrigin=new Point(origin.X<6?0:origin.X+p.Cover.ActualWidth>AlbumList.ActualWidth-6?1:.5,origin.Y<7?0:.5);
   Panel.SetZIndex(row,3);
   AnimateCover(p.Scale,ScaleTransform.ScaleXProperty,1.072,210);
   AnimateCover(p.Scale,ScaleTransform.ScaleYProperty,1.072,210);
   AnimateCover(p.Shift,TranslateTransform.YProperty,origin.Y<7?0:-4,210);
   RevealVinyl(p,origin.X+p.Cover.ActualWidth);
   return;
  }
  DropVinyl(p);
  Panel.SetZIndex(row,p.Layer);
  AnimateCover(p.Scale,ScaleTransform.ScaleXProperty,1,145);
  AnimateCover(p.Scale,ScaleTransform.ScaleYProperty,1,145);
  AnimateCover(p.Shift,TranslateTransform.YProperty,0,145);
  if(p.Turn is null && row.DataContext is AlbumCard {IsPlaying:false} && p.Cover.Children.OfType<Image>().FirstOrDefault()?.Source is ImageSource art)
  {
   p.Scene=CreateCoverScene(art,out var axis);
   p.Turn=axis;
   Grid.SetRow(p.Scene,Grid.GetRow(p.Cover));Grid.SetColumn(p.Scene,Grid.GetColumn(p.Cover));
   p.Outer.Children.Add(p.Scene);
   p.Cover.Opacity=0;
  }
  if(p.Turn!=null)AnimateCover(p.Turn,AxisAngleRotation3D.AngleProperty,17*direction,240);
 }
 static Viewport3D CreateCoverScene(ImageSource art,out AxisAngleRotation3D axis)
 {
  var clipGeometry=new RectangleGeometry(new Rect(0,0,2,2),.075,.075);
  var surface=new Grid{Width=2,Height=2,Clip=clipGeometry,Background=new ImageBrush(art){Stretch=Stretch.UniformToFill}};
  // A brush on a square textured quad keeps the original artwork proportions.
  var material=new EmissiveMaterial(new VisualBrush(surface){Stretch=Stretch.Fill});
  var mesh=new MeshGeometry3D{
   Positions=new Point3DCollection{new(-1,-1,0),new(1,-1,0),new(1,1,0),new(-1,1,0)},
   TextureCoordinates=new PointCollection{new(0,1),new(1,1),new(1,0),new(0,0)},
   TriangleIndices=new Int32Collection{0,1,2,0,2,3}};
  axis=new(new Vector3D(0,1,0),0);
  var model=new GeometryModel3D(mesh,material){Transform=new RotateTransform3D(axis)};
  var viewport=new Viewport3D{IsHitTestVisible=false,Focusable=false,ClipToBounds=false,
   Camera=new PerspectiveCamera(new Point3D(0,0,2.41421356),new Vector3D(0,0,-1),new Vector3D(0,1,0),45)};
  viewport.Children.Add(new ModelVisual3D{Content=model});return viewport;
 }
 void AnimateCover(Animatable target,DependencyProperty property,double end,double milliseconds,Action? finished=null)
 {
  double start=(double)target.GetValue(property);
  target.BeginAnimation(property,null);target.SetValue(property,end);
  var animation=new DoubleAnimation(start,end,InterfaceMotion.Time(preferences,milliseconds)){
   EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
  if(finished!=null)animation.Completed+=(_,_)=>finished();
  target.BeginAnimation(property,animation,HandoffBehavior.SnapshotAndReplace);
 }
 void ReturnCover(ListBoxItem row,CoverPose p)
 {
  if(!InterfaceMotion.Enabled(preferences)){RemoveCoverPose(row);return;}
  int generation=++p.Generation;
  void End(){if(p.Generation==generation)RemoveCoverPose(row);}
  AnimateCover(p.Scale,ScaleTransform.ScaleXProperty,1,170);
  AnimateCover(p.Scale,ScaleTransform.ScaleYProperty,1,170);
  AnimateCover(p.Shift,TranslateTransform.YProperty,0,170,p.Turn==null&&p.Vinyl==null?End:null);
  if(p.Turn!=null)AnimateCover(p.Turn,AxisAngleRotation3D.AngleProperty,0,170,End);
  if(p.Vinyl!=null){AnimateCover(p.VinylRoll!,RotateTransform.AngleProperty,0,220);AnimateCover(p.VinylSlide!,TranslateTransform.XProperty,0,220,End);}
 }
 static void DropCoverScene(CoverPose p)
 {
  if(p.Scene is null)return;
  p.Turn?.BeginAnimation(AxisAngleRotation3D.AngleProperty,null);
  p.Outer.Children.Remove(p.Scene);p.Scene=null;p.Turn=null;p.Cover.ClearValue(OpacityProperty);
 }
 void RemoveCoverPose(ListBoxItem row)
 {
  if(!coverPoses.Remove(row,out var p))return;
  ++p.Generation;DropVinyl(p);DropCoverScene(p);p.Cover.RenderTransform=p.Original;p.Cover.RenderTransformOrigin=p.Origin;
  Panel.SetZIndex(row,p.Layer);row.DataContextChanged-=CoverflowRecycled;
 }

 sealed class VinylFace(ImageSource? artwork):FrameworkElement
 {
  protected override void OnRender(DrawingContext dc)
  {
   double size=Math.Min(ActualWidth,ActualHeight);if(size<1)return;
   var c=new Point(ActualWidth/2,ActualHeight/2);double r=size*.458;
   static SolidColorBrush Ink(byte a,byte gray)=>new(Color.FromArgb(a,gray,gray,gray));
   var black=new SolidColorBrush(Color.FromRgb(14,15,18));
   var sheen=new LinearGradientBrush(new GradientStopCollection{
    new(Color.FromRgb(15,16,19),0),new(Color.FromRgb(55,57,65),.23),
    new(Color.FromRgb(19,20,24),.32),new(Color.FromRgb(20,21,25),.59),
    new(Color.FromRgb(48,50,59),.74),new(Color.FromRgb(12,13,16),1)},new Point(0,.12),new Point(1,.9));
   dc.DrawEllipse(Ink(85,0),null,new Point(c.X+1.6,c.Y+1.6),r+.7,r+.7);
   dc.DrawEllipse(black,new Pen(Ink(180,88),Math.Max(.8,r*.02)),c,r,r);
   dc.DrawEllipse(sheen,null,c,r*.985,r*.985);
   for(int i=0;i<17;i++){
    double ring=r*(.375+i*.0345);
    dc.DrawEllipse(null,new Pen(Ink(i%4==0?(byte)111:(byte)55,i%3==0?(byte)116:(byte)2),Math.Max(.48,r*.012)),c,ring,ring);
   }
   dc.DrawEllipse(null,new Pen(Ink(115,132),.65),c,r*.955,r*.955);
   var paper=new SolidColorBrush(Color.FromRgb(137,95,142));
   dc.DrawEllipse(paper,new Pen(Ink(200,20),1),c,r*.335,r*.335);
   if(artwork!=null){
    var label=new ImageBrush(artwork){Stretch=Stretch.UniformToFill,Opacity=.85};
    dc.DrawEllipse(label,null,c,r*.319,r*.319);
   }
   dc.DrawEllipse(null,new Pen(Ink(150,225),.65),c,r*.285,r*.285);
   dc.DrawEllipse(Ink(235,16),new Pen(Ink(140,193),.6),c,Math.Max(1.05,r*.032),Math.Max(1.05,r*.032));
  }
 }
 // The virtualizing grid clips overdraw per row. Draw the exposed part of the disc
 // in the adorner layer, with the original sleeve subtracted from the visible area.
 sealed class VinylAdornment:Adorner
 {
  readonly VinylFace face;
  internal VinylAdornment(FrameworkElement sleeve,VinylFace face):base(sleeve){this.face=face;IsHitTestVisible=false;AddVisualChild(face);}
  protected override int VisualChildrenCount=>1;
  protected override Visual GetVisualChild(int index)=>index==0?face:throw new ArgumentOutOfRangeException(nameof(index));
  protected override Size MeasureOverride(Size constraint){face.Measure(AdornedElement.RenderSize);return AdornedElement.RenderSize;}
  protected override Size ArrangeOverride(Size size){
   face.Arrange(new Rect(size));
   Clip=new CombinedGeometry(GeometryCombineMode.Exclude,
    new RectangleGeometry(new Rect(-size.Width*.63,0,size.Width*2.26,size.Height)),
    new RectangleGeometry(new Rect(size),8,8));
   return size;
  }
 }
 void RevealVinyl(CoverPose p,double rightEdge)
 {
  if(p.Vinyl==null){
   if(AdornerLayer.GetAdornerLayer(p.Cover) is not AdornerLayer layer)return;
   p.Vinyl=new VinylFace(p.Cover.Children.OfType<Image>().FirstOrDefault()?.Source){IsHitTestVisible=false,Focusable=false,Opacity=0,RenderTransformOrigin=new Point(.5,.5)};
   p.VinylRoll=new RotateTransform();
   p.VinylSlide=new TranslateTransform();
   var motion=new TransformGroup();motion.Children.Add(p.VinylRoll);motion.Children.Add(p.VinylSlide);
   p.Vinyl.RenderTransform=motion;
   p.VinylLayer=layer;p.VinylAdorner=new VinylAdornment(p.Cover,p.Vinyl);layer.Add(p.VinylAdorner);
  }
  double travel=p.Cover.ActualWidth*.53;
  double side=rightEdge+travel+3>AlbumList.ActualWidth?-1:1;
  p.Vinyl.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(p.Vinyl.Opacity,1,InterfaceMotion.Time(preferences,145)));
  AnimateCover(p.VinylSlide!,TranslateTransform.XProperty,travel*side,310);
  AnimateCover(p.VinylRoll!,RotateTransform.AngleProperty,24*side,310);
 }
 static void DropVinyl(CoverPose p)
 {
  if(p.Vinyl==null)return;
  p.Vinyl.BeginAnimation(UIElement.OpacityProperty,null);
  p.VinylSlide!.BeginAnimation(TranslateTransform.XProperty,null);
  p.VinylRoll!.BeginAnimation(RotateTransform.AngleProperty,null);
  if(p.VinylAdorner is not null)p.VinylLayer?.Remove(p.VinylAdorner);
  p.VinylAdorner=null;p.VinylLayer=null;
  p.Vinyl=null;p.VinylSlide=null;p.VinylRoll=null;
 }

 internal static async Task VerifyCoverflowAsync(string dir)
 {
  var w=new MainWindow(new AudioPlayer((_,_)=>throw new Exception("Test playback"),_=>throw new Exception("Test output")));
  try {
   w.timer.Stop();w.ShowActivated=false;w.ShowInTaskbar=false;w.preferences.InterfaceAnimations=true;w.preferences.GalleryHoverAnimation=1;w.Show();
   for(int i=0;i<10;i++)w.tracks.Add(new Track{Path=Path.Combine(dir,"demo-"+i+".wav"),Title="Demo "+i,Artist="DAIRPro Coverflow",Album="Demo album "+i});
   w.UpdateCounts();w.SetAlbumView(true,false);await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);w.RenderPreview(Path.Combine(dir,"01 - gallery.png"),1600,920);w.UpdateLayout();
   var rows=w.AlbumList.Items.Cast<AlbumCard>().Select(x=>w.AlbumList.ItemContainerGenerator.ContainerFromItem(x)).OfType<ListBoxItem>().ToArray();
   if(rows.Length<4)throw new Exception("Not enough realized album rows.");
   for(int i=0;i<rows.Length;i++)if(AlbumCover(rows[i])?.Children.OfType<Image>().FirstOrDefault() is Image img)
   {
    var drawing=new GeometryDrawing(new LinearGradientBrush(Color.FromRgb((byte)(75+i*12),65,156),Color.FromRgb(218,119,(byte)(70+i*11)),45),null,new RectangleGeometry(new Rect(0,0,256,256)));
    var group=new DrawingGroup();group.Children.Add(drawing);
    group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(175,245,222,189)),null,new EllipseGeometry(new Point(130,123),52,52)));
    group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(172,50,31,56)),null,new EllipseGeometry(new Point(137,118),29,29)));
    img.Source=new DrawingImage(group);
   }
   var start=rows[1].TranslatePoint(new Point(),w.AlbumList);
   w.SetCoverflow(rows[1]);await Task.Delay(350);
   if(!w.coverPoses.TryGetValue(rows[1],out var front)||front.Scale.ScaleX<1.06||w.coverPoses.Values.Count(p=>p.Scene!=null)!=2)throw new Exception("Expected lifted cover plus two adjacent 3D surfaces.");
   if(w.coverPoses.Values.Where(p=>p.Turn!=null).Sum(p=>Math.Sign(p.Turn!.Angle))!=0)throw new Exception("Neighbor directions disagree.");
   if(front.Vinyl is null||front.Vinyl.IsHitTestVisible||front.VinylSlide!.X<front.Cover.ActualWidth*.45||front.VinylAdorner?.Clip?.FillContains(new Point(front.Cover.ActualWidth/2,front.Cover.ActualHeight/2))!=false)throw new Exception("Vinyl did not slide behind sleeve without capturing the pointer.");
   if(start!=rows[1].TranslatePoint(new Point(),w.AlbumList))throw new Exception("Hover changed layout.");
   w.RenderPreview(Path.Combine(dir,"02 - coverflow.png"),1600,920);
   var lastInRow=rows.Last(row=>Math.Abs(row.TranslatePoint(new Point(),w.AlbumList).Y-start.Y)<2);
   w.SetCoverflow(lastInRow);await Task.Delay(360);
   if(!w.coverPoses.TryGetValue(lastInRow,out var edge)||edge.VinylSlide is null||edge.VinylSlide.X>=0)throw new Exception("Vinyl must slide inward at the right edge.");
   w.SetCoverflow(rows[2]);w.SetCoverflow(rows[3]);w.SetCoverflow(null);await Task.Delay(450);
   if(w.coverPoses.Count!=0 || w.current is not null || w.audio.IsPlaying)throw new Exception("Rapid pointer travel did not restore gallery.");
   if(new Preferences().GalleryHoverAnimation!=0)throw new Exception("Standard animation must remain the default.");
   w.OpenAppearance();await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   ComboBox? FindOption(DependencyObject node){
    if(node is ComboBox box && System.Windows.Automation.AutomationProperties.GetName(box)==Localizer.Phrase("Анимация обложек при наведении","Cover hover animation"))return box;
    for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)if(FindOption(VisualTreeHelper.GetChild(node,i)) is {} result)return result;
    return null;
   }
   var option=FindOption(w.appearanceWindow!)??throw new Exception("Missing accessible animation setting.");
   if(option.Items.Count!=2||option.SelectedIndex!=1)throw new Exception("Animation setting must expose two modes.");
   w.SetCoverflow(rows[1]);await Task.Delay(350);
   option.SelectedIndex=0;await Task.Delay(700);
   if(w.coverPoses.Count!=0||w.preferences.GalleryHoverAnimation!=0||Library.Load().GalleryHoverAnimation!=0)throw new Exception("Switching to standard must save the option and remove vinyl.");
   var mouse=new MouseEventArgs(Mouse.PrimaryDevice,0);
   w.TrackHover_Enter(rows[1],mouse);await Task.Delay(250);
   if(w.trackHovers.Count!=1||w.coverPoses.Count!=0)throw new Exception("Standard hover was not preserved.");
   w.ResetTrackHovers();option.SelectedIndex=1;await Task.Delay(700);
   if(Library.Load().GalleryHoverAnimation!=1)throw new Exception("Vinyl option did not survive preference reload.");
   w.appearanceWindow!.Close();
   w.TrackHover_Enter(rows[1],mouse);await Task.Delay(350);
   if(w.trackHovers.Count!=0||!w.coverPoses.TryGetValue(rows[1],out var selected)||selected.Vinyl is null)throw new Exception("Gallery event did not route to vinyl exclusively.");
   w.TrackHover_Unloaded(rows[1],new RoutedEventArgs());
   if(w.coverPoses.Count!=0)throw new Exception("Recycled gallery left vinyl adorners behind.");
   w.preferences.InterfaceAnimations=false;w.TrackHover_Enter(rows[1],mouse);await Task.Delay(250);
   if(w.coverPoses.Count!=0||w.trackHovers.Count!=0)throw new Exception("Disabled animations must disable vinyl too.");
   var invalid=new Preferences{GalleryHoverAnimation=99};Appearance.Normalize(invalid);
   if(invalid.GalleryHoverAnimation!=1)throw new Exception("Invalid animation option was not normalized.");
   File.WriteAllText(Path.Combine(dir,"coverflow-check.txt"),"PASS: real album containers, +7.2% active cover, two opposed 3D neighbors, stable layout, rapid reversal cleanup, behind-sleeve vinyl, right-edge direction, standard default, accessible two-mode setting, saved selection, exclusive event routing, cleanup on mode switch/recycle, disabled animations, no playback.");
  }finally{w.Close();}
 }
}
