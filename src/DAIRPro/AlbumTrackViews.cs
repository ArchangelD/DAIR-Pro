using System.Windows;

using System.Windows.Controls;

using System.Windows.Input;

using System.Windows.Markup;

using System.Windows.Media;

using System.Windows.Threading;



namespace DAIRPro;



public partial class MainWindow

{

 public static readonly DependencyProperty AlbumRowMotionProperty=DependencyProperty.Register(nameof(AlbumRowMotion),typeof(bool),typeof(MainWindow),new PropertyMetadata(true));

 public bool AlbumRowMotion{get=>(bool)GetValue(AlbumRowMotionProperty);set=>SetValue(AlbumRowMotionProperty,value);}

 public static readonly DependencyProperty TrackTileCaptionHeightProperty=DependencyProperty.Register(nameof(TrackTileCaptionHeight),typeof(double),typeof(MainWindow),new PropertyMetadata(56d));

 public double TrackTileCaptionHeight {get=>(double)GetValue(TrackTileCaptionHeightProperty);set=>SetValue(TrackTileCaptionHeightProperty,value);}

 DataTemplate? albumTrackListTemplate,albumTrackTileTemplate;

 ItemsPanelTemplate? albumTrackListPanel,albumTrackTilePanel;

 Style? albumTrackListStyle,albumTrackTileStyle;

 internal Button albumTrackViewButton=null!;

 int albumTrackViewGeneration;

 void InitializeAlbumTrackViews()

 {

  albumTrackListTemplate=AlbumTracks.ItemTemplate;albumTrackListPanel=AlbumTracks.ItemsPanel;albumTrackListStyle=AlbumTracks.ItemContainerStyle;

  albumTrackTileTemplate=(DataTemplate)XamlReader.Parse("""

  <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:local="clr-namespace:DAIRPro;assembly=DAIRPro">

   <StackPanel Tag="TrackHoverGallery" Width="136"><Grid Width="136" Height="136"><Grid.ColumnDefinitions><ColumnDefinition Width="{Binding GalleryInset,RelativeSource={RelativeSource AncestorType=local:MainWindow}}"/><ColumnDefinition Width="10*"/><ColumnDefinition Width="{Binding GalleryInset,RelativeSource={RelativeSource AncestorType=local:MainWindow}}"/></Grid.ColumnDefinitions><Grid.RowDefinitions><RowDefinition Height="{Binding GalleryInset,RelativeSource={RelativeSource AncestorType=local:MainWindow}}"/><RowDefinition Height="10*"/><RowDefinition Height="{Binding GalleryInset,RelativeSource={RelativeSource AncestorType=local:MainWindow}}"/></Grid.RowDefinitions><Grid x:Name="GalleryImageBounds" Tag="TrackHoverArtwork" Grid.Row="1" Grid.Column="1" local:RoundedArtwork.Radius="7"><local:IdleArtwork/><Image Source="{Binding Thumbnail}" Stretch="UniformToFill" RenderOptions.BitmapScalingMode="HighQuality"/><Grid IsHitTestVisible="False"><Grid.Style><Style TargetType="Grid"><Setter Property="Visibility" Value="Collapsed"/><Style.Triggers><DataTrigger Binding="{Binding IsActiveTile}" Value="True"><Setter Property="Visibility" Value="Visible"/></DataTrigger></Style.Triggers></Style></Grid.Style><Border Background="#99000000"/><local:TrackActivity Active="{Binding IsActiveTile}" Paused="{Binding IsPausedTile}" WaveScale="2.4" Width="54" Height="46" WaveBrush="#F5F5F5" HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Grid></Grid><StackPanel x:Name="GalleryCaptionBounds" HorizontalAlignment="Center" Width="{Binding ActualWidth,ElementName=GalleryImageBounds}"><Grid Height="22" ClipToBounds="True" Margin="0,2,0,1"><TextBlock x:Name="AlbumTrackTileTitle" Tag="TrackHoverTitle" Text="{Binding Title}" FontSize="13" VerticalAlignment="Center" TextTrimming="CharacterEllipsis" ToolTip="{Binding Title}"/></Grid></StackPanel></StackPanel>

  </DataTemplate>

  """);

  albumTrackTileStyle=(Style)XamlReader.Parse("""

  <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:local="clr-namespace:DAIRPro;assembly=DAIRPro" TargetType="{x:Type ListBoxItem}"><Setter Property="ToolTip" Value="{Binding Title}"/><Setter Property="AutomationProperties.Name" Value="{Binding Title}"/><Setter Property="HorizontalContentAlignment" Value="Left"/><Setter Property="Padding" Value="{Binding GalleryPad,RelativeSource={RelativeSource AncestorType=local:MainWindow}}"/><Setter Property="FocusVisualStyle"><Setter.Value><Style TargetType="Control"><Setter Property="Template"><Setter.Value><ControlTemplate><Rectangle Margin="2" Stroke="{DynamicResource FocusInk}" StrokeThickness="1" StrokeDashArray="2 2" RadiusX="5" RadiusY="5" IsHitTestVisible="False"/></ControlTemplate></Setter.Value></Setter></Style></Setter.Value></Setter><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="{x:Type ListBoxItem}"><Border x:Name="TileSurface" Background="Transparent" BorderBrush="Transparent" BorderThickness="1" CornerRadius="7" Padding="{TemplateBinding Padding}"><ContentPresenter/></Border></ControlTemplate></Setter.Value></Setter></Style>

  """);

  albumTrackTileStyle.Setters.Add(new EventSetter(MouseEnterEvent,new MouseEventHandler(TrackHover_Enter)));

  albumTrackTileStyle.Setters.Add(new EventSetter(MouseLeaveEvent,new MouseEventHandler(TrackHover_Leave)));

  albumTrackTileStyle.Setters.Add(new EventSetter(UnloadedEvent,new RoutedEventHandler(TrackHover_Unloaded)));

  var factory=new FrameworkElementFactory(typeof(AlbumVirtualPanel));factory.SetValue(AlbumVirtualPanel.TileSizeProperty,136d);factory.SetBinding(AlbumVirtualPanel.CaptionHeightProperty,new System.Windows.Data.Binding(nameof(TrackTileCaptionHeight)){Source=this});factory.SetBinding(AlbumVirtualPanel.SlotGapProperty,new System.Windows.Data.Binding(nameof(GallerySlot)){Source=this});albumTrackTilePanel=new ItemsPanelTemplate(factory);

  var parent=(StackPanel)AlbumTracksHeader.Parent;int index=parent.Children.IndexOf(AlbumTracksHeader);parent.Children.Remove(AlbumTracksHeader);

  var toolbar=new Grid();toolbar.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});toolbar.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});Grid.SetRow(AlbumTracksHeader,1);toolbar.Children.Add(AlbumTracksHeader);

  albumTrackViewButton=new Button{Style=(Style)FindResource("IconButton"),Width=24,Height=23,Padding=new Thickness(0),Margin=new Thickness(0,-5,-4,1),HorizontalAlignment=HorizontalAlignment.Right};toolbar.Children.Add(albumTrackViewButton);parent.Children.Insert(index,toolbar);

  var host=(Grid)AlbumTracks.Parent;

  foreach(FrameworkElement el in new FrameworkElement[]{toolbar,AlbumTracks}){

   el.HorizontalAlignment=HorizontalAlignment.Left;el.SetBinding(WidthProperty,new System.Windows.Data.Binding("ActualWidth"){Source=host});

  }

  void Align(){if(!AlbumTracks.IsVisible||SmoothScrolling.Viewer(AlbumTracks) is not {} viewer)return;

   var bar=viewer.Template.FindName("PART_VerticalScrollBar",viewer) as System.Windows.Controls.Primitives.ScrollBar;

   var surface=FindVisual<ScrollContentPresenter>(viewer);if(surface==null||surface.ActualWidth<=0)return;

   double right=surface.TranslatePoint(new Point(surface.ActualWidth,0),toolbar).X;

   double inset=Math.Max(0,toolbar.ActualWidth-right+AlbumTracks.Padding.Right+6);

   if(Math.Abs(AlbumTracksHeader.Margin.Right-inset)>.1)AlbumTracksHeader.Margin=new Thickness(6,0,inset,3);

   double center=bar?.IsVisible==true?bar.TranslatePoint(new Point(bar.ActualWidth/2,0),toolbar).X:toolbar.ActualWidth-8;

   double offset=toolbar.ActualWidth-center-albumTrackViewButton.Width/2;

   if(Math.Abs(albumTrackViewButton.Margin.Right-offset)>.1)albumTrackViewButton.Margin=new Thickness(0,-5,offset,1);

  }

  AlbumTracks.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((_,e)=>{if(e.ViewportWidthChange!=0||e.ExtentHeightChange!=0)Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(Align));}));

  AlbumTracks.SizeChanged+=(_,_)=>Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(Align));

  AlbumTracks.IsVisibleChanged+=(_,_)=>Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(Align));

  InitializeAlbumModes(host);albumTrackViewButton.Click+=(_,_)=>ShowAlbumModes();

  AlbumTracks.PreviewKeyDown+=async(_,e)=>{if(e.Key==Key.Enter && AlbumTracks.SelectedItem is Track track && selectedAlbum is not null){e.Handled=true;queue=selectedAlbum.Tracks.ToList();QueueList.ItemsSource=queue;await StartTrackAsync(track,false);}};

  VirtualizingPanel.SetIsVirtualizing(AlbumTracks,true);VirtualizingPanel.SetVirtualizationMode(AlbumTracks,VirtualizationMode.Recycling);ScrollViewer.SetCanContentScroll(AlbumTracks,true);

  SetAlbumMode(preferences.AlbumTrackLayout??(preferences.AlbumTrackTileView?"tiles":"list"),false);

 }

 object? FirstVisibleAlbumTrack()

 {

  if(!AlbumTracks.IsVisible || SmoothScrolling.Viewer(AlbumTracks) is not {} scroll)return null;

  var surface=FindVisual<ScrollContentPresenter>(scroll) as FrameworkElement??scroll;

  var found=new List<(double Y,int Index,object Item)>();

  void Collect(DependencyObject parent)

  {

   for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)

   {

    var child=VisualTreeHelper.GetChild(parent,i);

    if(child is FrameworkElement element && ItemsControl.ItemsControlFromItemContainer(element)==AlbumTracks)

    {

     double top=element.TranslatePoint(new Point(),surface).Y;int index=AlbumTracks.ItemContainerGenerator.IndexFromContainer(element);

     if(index>=0 && top+element.ActualHeight>0 && top<surface.ActualHeight)found.Add((top,index,AlbumTracks.Items[index]));

    }

    else Collect(child);

   }

  }

  Collect(surface);return found.OrderBy(x=>x.Y).ThenBy(x=>x.Index).Select(x=>x.Item).FirstOrDefault();

 }

 internal void SetAlbumTrackView(bool tiles,bool save)=>SetAlbumMode(tiles?"tiles":"list",save);

 void SetAlbumMode(string mode,bool save)

 {

  if(!AlbumModes.Any(x=>x.id==mode))mode="list";bool tiles=mode=="tiles",compact=mode is "columns" or "groups";preferences.AlbumTrackLayout=mode;

  object? top=save?FirstVisibleAlbumTrack():null;var selected=AlbumTracks.SelectedItem;int generation=++albumTrackViewGeneration;

  SmoothScrolling.For(AlbumTracks)?.Cancel();preferences.AlbumTrackTileView=tiles;

  AlbumTracks.ItemTemplate=tiles?albumTrackTileTemplate:albumTrackListTemplate;AlbumTracks.ItemContainerStyle=tiles?albumTrackTileStyle:albumTrackListStyle;AlbumTracks.ItemsPanel=tiles?albumTrackTilePanel:albumTrackListPanel;

  if(compact){AlbumTracks.ItemTemplate=plainAlbumTemplate;AlbumTracks.ItemsPanel=mode=="groups"?groupsPanel:columnsPanel;}

  // The actual width and optional artwork split are owned by RefreshAlbumModeSize.

  AlbumTracks.HorizontalContentAlignment=tiles?HorizontalAlignment.Left:HorizontalAlignment.Stretch;

  var glyph=new Canvas{Width=15,Height=15,IsHitTestVisible=false};for(int y=0;y<(tiles?3:2);y++)for(int x=0;x<2;x++){var rect=new System.Windows.Shapes.Rectangle{Width=tiles?(x==0?2.5:9):5.5,Height=tiles?2.5:5.5,RadiusX=1.25,RadiusY=1.25};rect.SetBinding(System.Windows.Shapes.Shape.FillProperty,new System.Windows.Data.Binding("Foreground"){Source=albumTrackViewButton});Canvas.SetLeft(rect,tiles?(x==0?.5:5):x*7.5+.75);Canvas.SetTop(rect,tiles?y*4.5+1.5:y*7.5+.75);glyph.Children.Add(rect);}albumTrackViewButton.Content=glyph;albumTrackViewButton.Tag=tiles?"list":"tiles";albumTrackViewButton.ToolTip=tiles?Localizer.Phrase("Показать списком","Show as list"):Localizer.Phrase("Показать плиткой","Show as tiles");System.Windows.Automation.AutomationProperties.SetName(albumTrackViewButton,(string)albumTrackViewButton.ToolTip);

  RefreshAlbumModeSize();albumTrackViewButton.ToolTip="��� ������: "+AlbumModes.First(x=>x.id==mode).label;System.Windows.Automation.AutomationProperties.SetName(albumTrackViewButton,(string)albumTrackViewButton.ToolTip);

  FitAlbumDetailHeight();

  if(save)

  {

   SavePreferences();

   Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{if(closing || generation!=albumTrackViewGeneration || preferences.AlbumTrackTileView!=tiles)return;var target=top??selected;if(target is not null && AlbumTracks.Items.Contains(target))AlbumTracks.ScrollIntoView(target);}));

  }

 }

}





