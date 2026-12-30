using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;

// Contiguous numbered steps read down each column, then continue in the next.
internal sealed class AudioPathPanel:Panel
{
 const double Gap=22,RowGap=14,MinimumColumnWidth=260;
 double viewportHeight=double.PositiveInfinity,columnWidth;
 int[] breaks=[];
 internal int Columns=>breaks.Length;
 internal void SetViewportHeight(double height)
 {
  if(height<=0 || Math.Abs(viewportHeight-height)<.5)return;
  viewportHeight=height;InvalidateMeasure();
 }
 protected override Size MeasureOverride(Size available)
 {
  double width=double.IsFinite(available.Width)?Math.Max(0,available.Width):900;
  int count=InternalChildren.Count;if(count==0){breaks=[];return new(width,0);}
  int maximum=Math.Min(count,Math.Clamp((int)((width+Gap)/(MinimumColumnWidth+Gap)),1,3));
  double best=double.PositiveInfinity;int[] chosen=[];double chosenWidth=width;
  for(int columns=1;columns<=maximum;columns++)
  {
   double part=Math.Max(0,(width-Gap*(columns-1))/columns);var sums=new double[count+1];
   for(int i=0;i<count;i++){InternalChildren[i].Measure(new Size(part,double.PositiveInfinity));sums[i+1]=sums[i]+InternalChildren[i].DesiredSize.Height+RowGap;}
   // Minimize the tallest column without reordering or splitting any step's text.
   var heights=new double[columns+1,count+1];var previous=new int[columns+1,count+1];
   for(int c=0;c<=columns;c++)for(int n=0;n<=count;n++)heights[c,n]=double.PositiveInfinity;
   heights[0,0]=0;
   for(int c=1;c<=columns;c++)for(int n=c;n<=count;n++)for(int start=c-1;start<n;start++)
   {
    double height=Math.Max(heights[c-1,start],sums[n]-sums[start]-RowGap);
    if(height<heights[c,n]){heights[c,n]=height;previous[c,n]=start;}
   }
   double result=heights[columns,count];
   if(result<best){best=result;chosen=new int[columns];chosenWidth=part;int end=count;for(int c=columns;c>0;c--){chosen[c-1]=end;end=previous[c,end];}}
   if(result<=viewportHeight+.5)break;
  }
  breaks=chosen;columnWidth=chosenWidth;
  // The last candidate may not be the chosen layout; restore its measured widths.
  foreach(UIElement child in InternalChildren)child.Measure(new Size(columnWidth,double.PositiveInfinity));
  return new(width,best);
 }
 protected override Size ArrangeOverride(Size size)
 {
  int start=0;
  for(int column=0;column<breaks.Length;column++)
  {
   double y=0;for(int i=start;i<breaks[column];i++){var child=InternalChildren[i];child.Arrange(new Rect(column*(columnWidth+Gap),y,columnWidth,child.DesiredSize.Height));y+=child.DesiredSize.Height+RowGap;}
   start=breaks[column];
  }
  return size;
 }
}
