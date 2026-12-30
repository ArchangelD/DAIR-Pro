using System.Globalization;
using System.Windows;
using System.Windows.Media;
namespace DAIRPro;
public sealed class CompactLyricVisual:FrameworkElement
{
 LyricRow? row;double now,end;FormattedText? layout;int last=-1;Rect box;double dpi;
 protected override Size MeasureOverride(Size available)=>new(double.IsFinite(available.Width)?available.Width:64,20);
 public string Text{get;private set;}="";
 internal int Word=>row?.Cues is {Length:>0} cues?MainWindow.KaraokeWordIndex(cues,now,end):-1;
 internal double Shift{get;private set;}
 internal void SetRow(LyricRow? r,string text,double until){row=r;Text=text;end=until;last=-1;layout=null;InvalidateVisual();}
 internal void CopyFrom(CompactLyricVisual src){SetRow(src.row,src.Text,src.end);SetTime(src.now);}
 internal void SetTime(double time){if(now==time)return;now=time;InvalidateVisual();}
 static LinearGradientBrush Fade(double from,double to,Color left,Color right)=>new(left,right,new Point(from,0),new Point(to,0)){MappingMode=BrushMappingMode.Absolute};
 protected override void OnRender(DrawingContext d){
  double w=ActualWidth,h=ActualHeight;if(w<1||h<1||Text.Length==0)return;
  double scale=VisualTreeHelper.GetDpi(this).PixelsPerDip;
  var dir=FlowDirection;
  if(layout==null||dpi!=scale){dpi=scale;last=-1;layout=new FormattedText(Text,CultureInfo.CurrentUICulture,dir,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Medium,FontStretches.Normal),14,Brushes.White,dpi);}
  double tw=layout.WidthIncludingTrailingWhitespace,over=Math.Max(0,tw-w),fraction=row==null?0:Math.Clamp((now-row.At)/Math.Max(.01,end-row.At),0,1);
  bool rtl=dir==FlowDirection.RightToLeft;double x=0;
  if(row?.Cues is {Length:>0} cues){
   double cursor=0;
   foreach(var c in cues){if(now<c.At)break;int index=Array.IndexOf(cues,c);double to=index+1<cues.Length?cues[index+1].At:end;
    double phase=Math.Clamp((now-c.At)/Math.Max(.001,(c.End??to)-c.At),0,1);cursor=c.Offset+phase*(c.Length??((index+1<cues.Length?cues[index+1].Offset:Text.Length)-c.Offset));}
   int k=Math.Clamp((int)cursor,0,Text.Length-1);if(k!=last){last=k;box=layout.BuildHighlightGeometry(new Point(),k,1)?.Bounds??Rect.Empty;}
   if(!box.IsEmpty)x=rtl?box.Right-box.Width*(cursor-k):box.Left+box.Width*Math.Clamp(cursor-k,0,1);
  }
  double travel=Math.Clamp((fraction-.07)/.84,0,1);
  Shift=row?.Cues is {Length:>0}?Math.Clamp(x-w*(rtl?.4:.6),0,over):over*(rtl?1-travel*travel*(3-2*travel):travel*travel*(3-2*travel));
  var ink=(TryFindResource("Ink") as SolidColorBrush)?.Color??Colors.White;var bright=new SolidColorBrush(ink);var dim=new SolidColorBrush(ink){Opacity=.44};
  d.PushClip(new RectangleGeometry(new Rect(0,0,w,h)));
  var edge=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(w,0),MappingMode=BrushMappingMode.Absolute};
  double band=Math.Min(12,w/3);double l=Math.Min(Shift,band),r=Math.Min(over-Shift,band);
  edge.GradientStops.Add(new(l>0?Colors.Transparent:Colors.White,0));edge.GradientStops.Add(new(Colors.White,l/w));edge.GradientStops.Add(new(Colors.White,1-r/w));edge.GradientStops.Add(new(r>0?Colors.Transparent:Colors.White,1));d.PushOpacityMask(edge);
  // Fix opacity mask bounds to the viewport even when only part of the text is on screen.
  d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));
  d.PushTransform(new TranslateTransform(Math.Max(0,(w-tw)/2)-Shift,(h-layout.Height)/2));
  layout.SetForegroundBrush(row!=null&&(now>=end||row.Cues is {Length:>0})?dim:bright);d.DrawText(layout,new Point());
  if(row?.Cues is {Length:>0}&&Word>=0&&now<end){layout.SetForegroundBrush(Fade(x-8,x+8,rtl?Colors.Transparent:ink,rtl?ink:Colors.Transparent));d.DrawText(layout,new Point());}
  d.Pop();d.Pop();d.Pop();
 }
}
