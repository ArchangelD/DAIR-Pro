using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
namespace DAIRPro;

// Only realize the viewport plus one adjacent row. Scrolling uses logical pixels.
public sealed partial class AlbumVirtualPanel:VirtualizingPanel,IScrollInfo
{
 public static readonly DependencyProperty TileSizeProperty=DependencyProperty.Register(nameof(TileSize),typeof(double),typeof(AlbumVirtualPanel),new FrameworkPropertyMetadata(112d,FrameworkPropertyMetadataOptions.AffectsMeasure));
 public double TileSize {get=>(double)GetValue(TileSizeProperty);set=>SetValue(TileSizeProperty,value);}
 public static readonly DependencyProperty CaptionHeightProperty=DependencyProperty.Register(nameof(CaptionHeight),typeof(double),typeof(AlbumVirtualPanel),new FrameworkPropertyMetadata(68d,FrameworkPropertyMetadataOptions.AffectsMeasure));
 public double CaptionHeight{get=>(double)GetValue(CaptionHeightProperty);set=>SetValue(CaptionHeightProperty,value);}
 public static readonly DependencyProperty SlotGapProperty=DependencyProperty.Register(nameof(SlotGap),typeof(double),typeof(AlbumVirtualPanel),new FrameworkPropertyMetadata(17d,FrameworkPropertyMetadataOptions.AffectsMeasure));
 public double SlotGap {get=>(double)GetValue(SlotGapProperty);set=>SetValue(SlotGapProperty,value);}
 internal double FooterInset {get;set;}
 static long coverBatch;
 void PrioritizeCovers(ItemsControl owner)
 {
  if(owner.Items.Count==0||viewport.Height<=0)return;
  int first=(int)(offset/slotHeight)*columns,last=Math.Min(owner.Items.Count,(int)Math.Ceiling((offset+viewport.Height)/slotHeight)*columns);
  int ahead=Math.Min(owner.Items.Count,last+2*columns);
  long batch=Interlocked.Add(ref coverBatch,2);
  for(int i=first;i<ahead;i++)
  {
   var track=owner.Items[i] switch {AlbumCard a=>a.Artwork,Track t=>t,_=>null};
   if(track is null)continue;
   Volatile.Write(ref track.ThumbnailPriority,i<last?batch:batch-1);
   _=track.EnsureThumbnailAsync();
  }
 }
 double slotWidth=>Math.Max(80,TileSize)+SlotGap;double slotHeight=>Math.Max(80,TileSize)+Math.Max(0,CaptionHeight);int columns=1;Size extent,viewport;double offset;
 internal string LayoutDiagnostic=>$"columns={columns},slot={slotHeight},measured={measuredSlotHeight},range={realizedFirst}-{realizedLast},items={ItemsControl.GetItemsOwner(this)?.Items.Count},bookmark={viewportBookmark?.Index}"; internal int RealizedCount=>InternalChildren.Count;int realizedFirst=-1,realizedLast=-1;
 (int First,int Last) Range(double position,int count)=>(Math.Max(0,((int)(position/slotHeight)-1)*columns),Math.Min(count-1,((int)Math.Ceiling((position+viewport.Height)/slotHeight)+1)*columns-1));
 protected override Size MeasureOverride(Size available)
 {
  var owner=ItemsControl.GetItemsOwner(this);if(owner is null)return new();
  double width=double.IsFinite(available.Width)?available.Width:800,height=double.IsFinite(available.Height)?available.Height:600;
  int nextColumns=Math.Max(1,(int)Math.Floor(width/slotWidth));
  if(pendingBringIndex<0 && viewportBookmark is null && measuredSlotHeight>0 && (nextColumns!=columns || Math.Abs(slotHeight-measuredSlotHeight)>.001 || Math.Abs(height-viewport.Height)>.001))RetainViewportDuringLayout();
  columns=nextColumns;viewport=new(Math.Max(0,width),Math.Max(0,height));extent=new(viewport.Width,Math.Ceiling(owner.Items.Count/(double)columns)*slotHeight+FooterInset);ApplyViewportBookmark(owner);if(pendingBringIndex>=0){offset=pendingBringIndex/columns*slotHeight;pendingBringIndex=-1;}offset=Math.Clamp(offset,0,Math.Max(0,extent.Height-viewport.Height));measuredSlotHeight=slotHeight;measuredItemsEpoch=itemsEpoch;ScrollOwner?.InvalidateScrollInfo();
  // Accessing InternalChildren initializes the panel's generator on its first measure.
  var children=InternalChildren;
  PrioritizeCovers(owner);var (first,last)=Range(offset,owner.Items.Count);realizedFirst=first;realizedLast=last;var generator=ItemContainerGenerator;
  for(int i=InternalChildren.Count-1;i>=0;i--){var pos=new GeneratorPosition(i,0);int index=generator.IndexFromGeneratorPosition(pos);if(index<first || index>last){if(generator is IRecyclingItemContainerGenerator recycling)recycling.Recycle(pos,1);else generator.Remove(pos,1);RemoveInternalChildRange(i,1);}}
  if(last>=first)
  {
   var pos=generator.GeneratorPositionFromIndex(first);int childIndex=pos.Offset==0?pos.Index:pos.Index+1;
   using(generator.StartAt(pos,GeneratorDirection.Forward,true))
   for(int index=first;index<=last;index++,childIndex++)
   {
    var child=(UIElement)generator.GenerateNext(out bool created);
    // A recycled container can already be mapped by the generator while its
    // visual is detached. Reconcile both lists after a distant jump or resize.
    int visualIndex=InternalChildren.IndexOf(child);
    if(visualIndex!=childIndex){if(visualIndex>=0)RemoveInternalChildRange(visualIndex,1);if(childIndex>=InternalChildren.Count)AddInternalChild(child);else InsertInternalChild(childIndex,child);}
    if(created || visualIndex<0)generator.PrepareItemContainer(child);
    child.Measure(new Size(slotWidth,slotHeight));
   }
  }
  return viewport;
 }
 protected override Size ArrangeOverride(Size finalSize)
 {
  for(int i=0;i<InternalChildren.Count;i++){int index=ItemContainerGenerator.IndexFromGeneratorPosition(new(i,0));if(index>=0)InternalChildren[i].Arrange(new Rect(index%columns*slotWidth,index/columns*slotHeight-offset,slotWidth,slotHeight));}return finalSize;
 }
 protected override void OnItemsChanged(object sender,ItemsChangedEventArgs args)
 {
  itemsEpoch++;geometryBookmark=null;pendingBringIndex=-1;realizedFirst=realizedLast=-1;var children=InternalChildren;ItemContainerGenerator?.RemoveAll();RemoveInternalChildRange(0,children.Count);InvalidateMeasure();
 }
 int pendingBringIndex=-1;
 protected override void BringIndexIntoView(int index){if(index<0)return;geometryBookmark=viewportBookmark=null;pendingBringIndex=index;InvalidateMeasure();}
 public Rect MakeVisible(Visual visual,Rect rectangle)
 {
  var child=visual as DependencyObject;while(child is not null && VisualTreeHelper.GetParent(child)!=this)child=VisualTreeHelper.GetParent(child);
  if(child is UIElement element){int index=InternalChildren.IndexOf(element);if(index>=0){int item=ItemContainerGenerator.IndexFromGeneratorPosition(new(index,0));double top=item/columns*slotHeight;if(top<offset)SetVerticalOffset(top);else if(top+slotHeight>offset+viewport.Height-FooterInset)SetVerticalOffset(top+slotHeight-viewport.Height+FooterInset);}}
  return rectangle;
 }
 public bool CanHorizontallyScroll {get;set;}public bool CanVerticallyScroll {get;set;}=true;
 public double ExtentWidth=>extent.Width;public double ExtentHeight=>extent.Height;public double ViewportWidth=>viewport.Width;public double ViewportHeight=>viewport.Height;public double HorizontalOffset=>0;public double VerticalOffset=>offset;public ScrollViewer? ScrollOwner {get;set;}
 public void SetHorizontalOffset(double value){}
 public void SetVerticalOffset(double value){if(double.IsNaN(value))return;value=Math.Clamp(value,0,Math.Max(0,extent.Height-viewport.Height));if(Math.Abs(value-offset)<.001)return;geometryBookmark=null;offset=value;var range=Range(value,ItemsControl.GetItemsOwner(this)?.Items.Count??0);if(range.First==realizedFirst && range.Last==realizedLast)InvalidateArrange();else InvalidateMeasure();ScrollOwner?.InvalidateScrollInfo();}
 public void LineUp()=>SetVerticalOffset(offset-36);public void LineDown()=>SetVerticalOffset(offset+36);public void MouseWheelUp()=>SetVerticalOffset(offset-108);public void MouseWheelDown()=>SetVerticalOffset(offset+108);public void PageUp()=>SetVerticalOffset(offset-viewport.Height);public void PageDown()=>SetVerticalOffset(offset+viewport.Height);public void LineLeft(){}public void LineRight(){}public void MouseWheelLeft(){}public void MouseWheelRight(){}public void PageLeft(){}public void PageRight(){}
}
