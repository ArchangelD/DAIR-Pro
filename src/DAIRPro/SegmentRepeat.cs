using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;
public partial class MainWindow
{
 static string SegmentTime(double value)
 {double rounded=Math.Round(Math.Max(0,value),2),whole=Math.Floor(rounded);int fraction=(int)Math.Round((rounded-whole)*100);return Library.Time(whole)+(fraction>0?"."+fraction.ToString("00"):"");}
 string? segmentTrack;double? segmentStart,segmentEnd;
 public static readonly DependencyProperty SegmentStartProperty=DependencyProperty.Register(nameof(SegmentStart),typeof(double),typeof(MainWindow),new PropertyMetadata(double.NaN));
 public static readonly DependencyProperty SegmentEndProperty=DependencyProperty.Register(nameof(SegmentEnd),typeof(double),typeof(MainWindow),new PropertyMetadata(double.NaN));
 public double SegmentStart{get=>(double)GetValue(SegmentStartProperty);set=>SetValue(SegmentStartProperty,value);}
 public double SegmentEnd{get=>(double)GetValue(SegmentEndProperty);set=>SetValue(SegmentEndProperty,value);}
 void ClearSegmentSelection()
 {segmentTrack=null;segmentStart=segmentEnd=null;audio.SetSegment(null);UpdateSegmentMarkers();}
 void UpdateSegmentMarkers()
 {
  SegmentStart=audio.Segment?.Start??double.NaN;SegmentEnd=audio.Segment?.End??double.NaN;
  if(miniPlayer is not null){miniPlayer.SegmentStart=SegmentStart;miniPlayer.SegmentEnd=SegmentEnd;}
 }
 void MarkSegment(double seconds,bool start)
 {
  if(current is null || openingTrack || !audio.HasTrack || !double.IsFinite(seconds))return;
  if(segmentTrack!=current.Identity)ClearSegmentSelection();segmentTrack=current.Identity;
  seconds=Math.Clamp(seconds,0,audio.Duration);
  if(start){segmentStart=seconds;segmentEnd=null;audio.SetSegment(null);PrepareFollowingTrack();}
  else if(segmentStart is double beginning && seconds-beginning>=.05){segmentEnd=seconds;audio.SetSegment((beginning,seconds));}
  UpdateSegmentMarkers();UpdateOutputLabels();StatusText.Text=start?"Начало фрагмента · "+SegmentTime(seconds):SegmentStatus();SyncMiniPlayer();
 }
 string SegmentStatus()=>audio.Segment is {} range?$"Повтор фрагмента · {SegmentTime(range.Start)}–{SegmentTime(range.End)}":"";
 void AddSegmentMenu(ContextMenu menu,double requested)
 {
  if(segmentTrack!=current?.Identity)ClearSegmentSelection();
  menu.Items.Add(new Separator());
  var start=new MenuItem{Header=Localizer.T("Начало фрагмента здесь · ")+SegmentTime(requested),IsEnabled=!openingTrack && audio.HasTrack && requested<audio.Duration-.05};start.Click+=(_,_)=>MarkSegment(requested,true);menu.Items.Add(start);
  var end=new MenuItem{Header=Localizer.T("Конец фрагмента здесь · ")+SegmentTime(requested),IsEnabled=!openingTrack && audio.HasTrack && segmentStart is double a && requested>=a+.05 && requested<=audio.Duration};end.Click+=(_,_)=>MarkSegment(requested,false);menu.Items.Add(end);
  var repeat=new MenuItem{Header=segmentStart is double from && segmentEnd is double to?$"Повторять фрагмент {SegmentTime(from)}–{SegmentTime(to)}":"Повторять фрагмент",IsCheckable=true,IsChecked=audio.Segment is not null,IsEnabled=!openingTrack && audio.HasTrack && segmentStart is not null && segmentEnd is not null};
  repeat.Click+=(_,_)=>{audio.SetSegment(audio.Segment is null?(segmentStart!.Value,segmentEnd!.Value):null);UpdateSegmentMarkers();PrepareFollowingTrack();UpdateOutputLabels();SyncMiniPlayer();};menu.Items.Add(repeat);
  var clear=new MenuItem{Header=Localizer.T("Убрать границы фрагмента"),IsEnabled=segmentStart is not null};clear.Click+=(_,_)=>{ClearSegmentSelection();PrepareFollowingTrack();UpdateOutputLabels();SyncMiniPlayer();};menu.Items.Add(clear);
 }
}
