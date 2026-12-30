using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;

public sealed partial class AlbumVirtualPanel
{
 internal sealed record ViewportCandidate(AlbumCard Card,string Key,string TrackId,int Index);
 internal sealed record ViewportBookmark(List<ViewportCandidate> Candidates,int Index,double Fraction,int Columns);
 ViewportBookmark? viewportBookmark,geometryBookmark;bool geometryReleaseQueued;double measuredSlotHeight;int itemsEpoch,measuredItemsEpoch=-1;
 void RetainViewportDuringLayout()
 {
  geometryBookmark??=CaptureViewport();viewportBookmark=geometryBookmark;
  if(geometryReleaseQueued)return;geometryReleaseQueued=true;
  // A single native resize can cause several measures with transient widths
  // and heights. Do not recapture an intermediate bottom-clamped row.
  Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,()=>{geometryBookmark=null;geometryReleaseQueued=false;});
 }
 internal ViewportBookmark? CaptureViewport()
 {
  if(viewportBookmark is not null)return viewportBookmark;
  if(!IsVisible || measuredSlotHeight<=0 || itemsEpoch!=measuredItemsEpoch || ItemsControl.GetItemsOwner(this) is not {} owner || owner.Items.Count==0)return null;
  int index=Math.Clamp((int)(offset/measuredSlotHeight)*columns,0,owner.Items.Count-1);
  var candidates=new List<ViewportCandidate>();
  // Surviving neighbours keep the view near its old place when the top album
  // itself is removed or renamed by a filesystem update.
  foreach(int i in Enumerable.Range(index,Math.Min(columns*2,owner.Items.Count-index)).Concat(Enumerable.Range(Math.Max(0,index-columns),Math.Min(columns,index))))
   if(owner.Items[i] is AlbumCard card)candidates.Add(new(card,card.Key,card.Artwork.Identity,i));
  return new(candidates,index,offset/measuredSlotHeight-Math.Floor(offset/measuredSlotHeight),columns);
 }
 internal void RestoreViewport(ViewportBookmark? bookmark){if(bookmark is null)return;geometryBookmark=null;viewportBookmark=bookmark;InvalidateMeasure();}
 void ApplyViewportBookmark(ItemsControl owner)
 {
  var saved=viewportBookmark;viewportBookmark=null;if(saved is null || owner.Items.Count==0)return;
  int index=-1;
  foreach(var candidate in saved.Candidates)
  {
   index=owner.Items.IndexOf(candidate.Card);
   if(index<0){for(int i=0;i<owner.Items.Count;i++)if(owner.Items[i] is AlbumCard card && card.Key.Equals(candidate.Key,StringComparison.OrdinalIgnoreCase)){index=i;break;}}
   if(index>=0)break;
  }
  if(index<0)
  {
   var ids=saved.Candidates.Select(c=>c.TrackId).ToHashSet(StringComparer.OrdinalIgnoreCase);
   for(int i=0;i<owner.Items.Count;i++)if(owner.Items[i] is AlbumCard card && card.Versions.SelectMany(v=>v.Tracks).Concat(card.Tracks).Any(t=>ids.Contains(t.Identity))){index=i;break;}
  }
  if(index<0)index=Math.Min(saved.Index,owner.Items.Count-1);
  offset=(index/columns+saved.Fraction)*slotHeight;
 }
}

public partial class MainWindow
{
 sealed record RowViewport(ItemsControl Owner,List<(string Id,object Item)> Candidates,double Top,int Index,long InputVersion);
 sealed class BrowsingViewport(MainWindow window,AlbumVirtualPanel? gallery,AlbumVirtualPanel.ViewportBookmark? album,RowViewport? row,string context,int generation)
 {
  internal void Prime(){if(gallery is not null)gallery.RestoreViewport(album);}
  internal void Restore()
  {
   if(window.closing || window.browseRestoreGeneration!=generation || window.BrowseContext()!=context)return;
   if(gallery is not null){gallery.RestoreViewport(album);return;}
   if(row is null || !row.Owner.IsVisible || (SmoothScrolling.For(row.Owner)?.UserInteractionVersion??0)!=row.InputVersion)return;
   object? target=null;
   foreach(var saved in row.Candidates){target=row.Owner.Items.Cast<object>().FirstOrDefault(item=>ReferenceEquals(item,saved.Item) || BrowseIdentity(item)==saved.Id);if(target is not null)break;}
   if(target is null && row.Owner.Items.Count>0)target=row.Owner.Items[Math.Min(row.Index,row.Owner.Items.Count-1)];if(target is null)return;
   SmoothScrolling.For(row.Owner)?.Cancel();
   if(row.Owner is DataGrid grid)grid.ScrollIntoView(target);else if(row.Owner is ListBox list)list.ScrollIntoView(target);
   // Reconcile only at this infrequent list reset, not on every animation frame.
   window.RootSurface.UpdateLayout();
   var container=row.Owner.ItemContainerGenerator.ContainerFromItem(target) as FrameworkElement;var scroll=SmoothScrolling.Viewer(row.Owner);if(container is null || scroll is null)return;
   var surface=FindVisual<ScrollContentPresenter>(scroll) as FrameworkElement??scroll;
   double top=container.TranslatePoint(new Point(),surface).Y;scroll.ScrollToVerticalOffset(scroll.VerticalOffset+top-row.Top);window.RootSurface.UpdateLayout();
  }
 }
 int browseRestoreGeneration;
 AlbumVirtualPanel.ViewportBookmark? albumReturnBookmark;
 string? albumReturnContext;
 string AlbumReturnContext()=>string.Join("\0",librarySession?"library":"collection",displayedLibraryFolder,category,selectedFolder,SearchBox.Text,preferences.CollectionSort);
 void RememberAlbumReturn()
 {
  albumReturnBookmark=FindVisual<AlbumVirtualPanel>(AlbumList)?.CaptureViewport();
  albumReturnContext=albumReturnBookmark is null?null:AlbumReturnContext();
 }
 bool RestoreAlbumReturn()
 {
  var saved=albumReturnBookmark;var context=albumReturnContext;ForgetAlbumReturn();
  if(saved is null || context!=AlbumReturnContext() || FindVisual<AlbumVirtualPanel>(AlbumList) is not {} panel)return false;
  CancelPendingPlayingReveal();panel.RestoreViewport(saved);return true;
 }
 void ForgetAlbumReturn(){albumReturnBookmark=null;albumReturnContext=null;}

 string BrowseContext()=>displayedLibraryFolder+"|"+category+"|"+SearchBox.Text+"|"+preferences.CollectionSort+"|"+preferences.AlbumView+"|"+compactAlbumTracks+"|"+historyVisible+"|"+CardsPreferred(TrackCardsCategory);
 static string BrowseIdentity(object item)=>item switch{Track track=>track.Identity,HistoryRow history=>history.Entry.Id,_=>""};
 BrowsingViewport CaptureBrowsingViewport()
 {
  int generation=++browseRestoreGeneration;AlbumVirtualPanel? panel=null;AlbumVirtualPanel.ViewportBookmark? bookmark=null;RowViewport? rows=null;
  if(AlbumList.IsVisible){panel=FindVisual<AlbumVirtualPanel>(AlbumList);bookmark=panel?.CaptureViewport();}
  else
  {
   ItemsControl? owner=TrackCards.IsVisible?TrackCards:TrackGrid.IsVisible?TrackGrid:AlbumTracks.IsVisible?AlbumTracks:HistoryGrid.IsVisible?HistoryGrid:null;
   if(owner is not null && SmoothScrolling.Viewer(owner) is {} scroll)
   {
    var surface=FindVisual<ScrollContentPresenter>(scroll) as FrameworkElement??scroll;var containers=new List<(FrameworkElement Element,double Top,int Index)>();
    void Collect(DependencyObject parent)
    {
     for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
     {
      var child=VisualTreeHelper.GetChild(parent,i);
      if(child is FrameworkElement element && ItemsControl.ItemsControlFromItemContainer(element)==owner)
      {double top=element.TranslatePoint(new Point(),surface).Y;if(top+element.ActualHeight>0 && top<surface.ActualHeight)containers.Add((element,top,owner.ItemContainerGenerator.IndexFromContainer(element)));}
      else Collect(child);
     }
    }
    Collect(surface);var first=containers.OrderBy(c=>c.Top).FirstOrDefault();
    if(first.Element is not null && first.Index>=0)
    {
     var candidates=Enumerable.Range(first.Index,Math.Min(6,owner.Items.Count-first.Index)).Select(i=>owner.Items[i]).Select(item=>(BrowseIdentity(item),item)).ToList();
     rows=new(owner,candidates,first.Top,first.Index,SmoothScrolling.For(owner)?.UserInteractionVersion??0);
    }
   }
  }
  return new(this,panel,bookmark,rows,BrowseContext(),generation);
 }
}
