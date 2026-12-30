using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
namespace DAIRPro;

// Layout for a single opened album only. Items remain original ListBoxItems with normal selection,
// keyboard navigation, scroll-into-view and playback bindings. No reordering of the underlying queue.
public sealed class AlbumTextPanel:Panel{
 public static readonly DependencyProperty GroupedProperty=DependencyProperty.Register(nameof(Grouped),typeof(bool),typeof(AlbumTextPanel),new FrameworkPropertyMetadata(false,FrameworkPropertyMetadataOptions.AffectsMeasure));
 public bool Grouped{get=>(bool)GetValue(GroupedProperty);set=>SetValue(GroupedProperty,value);}
 public static readonly DependencyProperty GroupLabelProperty=DependencyProperty.RegisterAttached("GroupLabel",typeof(string),typeof(AlbumTextPanel),new PropertyMetadata(""));
 public static void SetGroupLabel(DependencyObject o,string v)=>o.SetValue(GroupLabelProperty,v);public static string GetGroupLabel(DependencyObject o)=>(string)o.GetValue(GroupLabelProperty);
 Rect[] slots=[];readonly List<(double y,string text)> headings=[];
 protected override void OnRender(DrawingContext dc){base.OnRender(dc);var brush=TryFindResource("Muted") as Brush??Brushes.Silver;foreach(var (y,text) in headings){var label=new FormattedText(text,System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),13,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);dc.DrawText(label,new Point(9,y+3));}}

 protected override Size MeasureOverride(Size a){double w=double.IsFinite(a.Width)?a.Width:640;int n=InternalChildren.Count;
  int cols=Math.Clamp((int)(w/(Grouped?240:290)),1,Grouped?3:2);double cell=w/cols;slots=new Rect[n];headings.Clear();double top=0;const double row=36,head=28;
  if(!Grouped){int rows=(n+cols-1)/cols;for(int i=0;i<n;i++){SetGroupLabel(InternalChildren[i],"");slots[i]=new Rect(i/rows*cell,i%rows*row,cell,row);}top=rows*row;}
  else{int Disc(int i)=>(InternalChildren[i] as ListBoxItem)?.DataContext is Track t?t.DiscNumber:0;
   bool byDisc=n>0&&Enumerable.Range(0,n).All(i=>Disc(i)>0)&&Enumerable.Range(0,n).Select(Disc).Distinct().Count()>1;
   int size=n<=12?Math.Max(1,(n+1)/2):6;
   for(int start=0;start<n;){int end=start+1;if(byDisc){while(end<n&&Disc(end)==Disc(start))end++;}else end=Math.Min(n,start+size);
    string heading=byDisc?$"Диск {Disc(start)}":$"Треки {start+1}–{end}";headings.Add((top,heading));
    for(int i=start;i<end;i++){int j=i-start;bool first=j==0;SetGroupLabel(InternalChildren[i],first?(byDisc?$"Диск {Disc(i)}":$"Треки {start+1}–{end}"):"");System.Windows.Automation.AutomationProperties.SetHelpText(InternalChildren[i],heading);slots[i]=new Rect(j%cols*cell,top+head+j/cols*row,cell,row);}
    top+=head+((end-start+cols-1)/cols)*row+10;start=end;
   }
  }for(int i=0;i<n;i++)InternalChildren[i].Measure(slots[i].Size);InvalidateVisual();return new Size(w,top);
 }
 protected override Size ArrangeOverride(Size s){for(int i=0;i<Math.Min(slots.Length,InternalChildren.Count);i++)InternalChildren[i].Arrange(slots[i]);return s;}
}
public partial class MainWindow{
 internal static readonly (string id,string label)[] AlbumModes=[("list","Список"),("tiles","Плитки"),("columns","Две колонки"),("groups","Группы"),("art","Обложка и треки")];
 DataTemplate plainAlbumTemplate=null!;ItemsPanelTemplate columnsPanel=null!,groupsPanel=null!;Grid albumArtField=null!;Image albumVista=null!;
 void InitializeAlbumModes(Grid host){
  plainAlbumTemplate=(DataTemplate)XamlReader.Parse("""
  <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:l="clr-namespace:DAIRPro;assembly=DAIRPro"><DockPanel LastChildFill="True" Margin="0,0,9,0"><Grid><Grid.ColumnDefinitions><ColumnDefinition Width="27"/><ColumnDefinition Width="*"/><ColumnDefinition Width="44"/></Grid.ColumnDefinitions><l:TrackActivity x:Name="CompactTrackActivity" VerticalAlignment="Center" Active="{Binding IsActiveTile}" Paused="{Binding IsPausedTile}" MotionAllowed="{Binding AlbumRowMotion,RelativeSource={RelativeSource AncestorType=l:MainWindow}}" Number="{Binding (ItemsControl.AlternationIndex),RelativeSource={RelativeSource AncestorType=ListBoxItem},Converter={x:Static l:AlbumTrackNumberConverter.Instance}}" WaveBrush="{DynamicResource PlayingRowMarker}"/><Grid Grid.Column="1" ClipToBounds="True"><TextBlock Tag="TrackHoverCompactTitle" VerticalAlignment="Center" Text="{Binding Title}" TextTrimming="CharacterEllipsis" ToolTip="{Binding Title}"><TextBlock.Style><Style TargetType="TextBlock"><Style.Triggers><DataTrigger Binding="{Binding IsPlaying}" Value="True"><Setter Property="FontWeight" Value="Bold"/></DataTrigger></Style.Triggers></Style></TextBlock.Style></TextBlock></Grid><TextBlock Grid.Column="2" HorizontalAlignment="Right" VerticalAlignment="Center" Text="{Binding Duration}" Foreground="{DynamicResource Muted}"/></Grid></DockPanel></DataTemplate>
  """);
  ItemsPanelTemplate PanelFor(bool grouped){var f=new FrameworkElementFactory(typeof(AlbumTextPanel));f.SetValue(AlbumTextPanel.GroupedProperty,grouped);return new ItemsPanelTemplate(f);}
  columnsPanel=PanelFor(false);groupsPanel=PanelFor(true);
  albumArtField=new Grid{IsHitTestVisible=false,ClipToBounds=true,HorizontalAlignment=HorizontalAlignment.Right};Grid.SetRow(albumArtField,3);host.Children.Insert(host.Children.IndexOf(AlbumTracks),albumArtField);
  albumVista=new Image{Stretch=Stretch.UniformToFill,Opacity=.35};albumVista.SetBinding(Image.SourceProperty,new Binding("Source"){Source=AlbumHeaderCover});albumArtField.Children.Add(albumVista);
  LinearGradientBrush Fade(Point a,Point b,params (double pos,byte alpha)[] stops){var g=new LinearGradientBrush{StartPoint=a,EndPoint=b};foreach(var (pos,alpha) in stops)g.GradientStops.Add(new GradientStop(Color.FromArgb(alpha,255,255,255),pos));g.Freeze();return g;}
  albumArtField.OpacityMask=Fade(new(0,0),new(1,0),(0,0),(.20,30),(.48,185),(.74,235),(1,100));albumVista.OpacityMask=Fade(new(0,0),new(0,1),(0,0),(.20,145),(.46,255),(.72,220),(1,0));
  host.SizeChanged+=(_,_)=>RefreshAlbumModeSize();albumVista.TargetUpdated+=(_,_)=>RefreshAlbumModeSize();System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Image.SourceProperty,typeof(Image)).AddValueChanged(albumVista,(_,_)=>RefreshAlbumModeSize());
 }
 void RefreshAlbumModeSize(){if(albumArtField==null||albumTrackViewButton.Parent is not Grid toolbar)return;double w=((Grid)AlbumTracks.Parent).ActualWidth;var m=preferences.AlbumTrackLayout;bool art=m=="art"&&w>=540&&albumVista.Source!=null;
  albumArtField.Visibility=art?Visibility.Visible:Visibility.Collapsed;double cap=art?Math.Clamp(w*.54,305,730):double.PositiveInfinity;
  toolbar.MaxWidth=AlbumTracks.MaxWidth=cap;AlbumFormatWidth=(m is "list" or "art") && Math.Min(w,cap)>=620?174:0;if(art)albumArtField.Width=Math.Max(0,w-cap+24);
 }
 void ShowAlbumModes(){var menu=new ContextMenu{PlacementTarget=albumTrackViewButton,Placement=PlacementMode.Bottom};foreach(var (id,label) in AlbumModes){var item=new MenuItem{Header=label,Tag=id,IsCheckable=true,IsChecked=preferences.AlbumTrackLayout==id};item.Click+=(_,_)=>SetAlbumMode(id,true);menu.Items.Add(item);}albumTrackViewButton.ContextMenu=menu;menu.IsOpen=true;}
 void ChooseAlbumModeForTest(string mode){var menu=albumTrackViewButton.ContextMenu!;((MenuItem)menu.Items.Cast<MenuItem>().Single(i=>Equals(i.Tag,mode))).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));menu.IsOpen=false;}
}