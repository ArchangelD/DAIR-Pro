using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Data;
using System.Globalization;
namespace DAIRPro;
internal static class CompactSettings{
 internal static void Apply(FrameworkElement scope){
  if(SystemParameters.HighContrast)return;
  scope.Resources[typeof(ComboBox)]=scope.FindResource("HiFiSettingsCombo");
  scope.Resources[typeof(CheckBox)]=scope.FindResource("HiFiSettingsToggle");
 }
 internal static void Slider(Slider slider,string title,bool integralPercent=false,Func<double,string>? format=null){
  if(!SystemParameters.HighContrast)slider.Style=(Style)slider.FindResource("HiFiSettingsSlider");
  if(integralPercent){slider.SmallChange=1;slider.LargeChange=5;}
  System.Windows.Automation.AutomationProperties.SetName(slider,title);
  var tip=new ToolTip{PlacementTarget=slider,Placement=PlacementMode.Top};
  void Update()=>tip.Content=format?.Invoke(slider.Value)??(integralPercent?$"{slider.Value:0}%":$"{slider.Value:P0}");
  Update();slider.ToolTip=tip;ToolTipService.SetInitialShowDelay(slider,200);ToolTipService.SetShowDuration(slider,60000);
  slider.ValueChanged+=(_,_)=>Update();
  slider.AddHandler(Thumb.DragStartedEvent,new DragStartedEventHandler((_,_)=>{Update();tip.IsOpen=true;}));
  slider.AddHandler(Thumb.DragCompletedEvent,new DragCompletedEventHandler((_,_)=>tip.IsOpen=false));
  slider.Unloaded+=(_,_)=>tip.IsOpen=false;
 }
 internal static TextBlock Label(string title)=>new(){Text=title,TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,1)};
 internal static void Heading(Panel target,string title)=>target.Children.Add(new TextBlock{Text=title.ToUpper(CultureInfo.CurrentUICulture),FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=(Brush)Application.Current.FindResource("Muted"),Margin=new Thickness(0,2,0,9),TextWrapping=TextWrapping.Wrap});
 internal static void Divider(Panel panel)=>panel.Children.Add(new Border{Height=1,Background=(Brush)Application.Current.FindResource("Line"),Opacity=.9,Margin=new(0,10,0,10)});
 internal static (StackPanel Left,StackPanel Right) Columns(Panel target,double breakpoint=580){
  var grid=new Grid();var left=new StackPanel();var right=new StackPanel();var line=new Border{Width=1,HorizontalAlignment=HorizontalAlignment.Center,Background=(Brush)Application.Current.FindResource("Line"),Opacity=.9};
  grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new(){Width=new(30)});grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
  grid.RowDefinitions.Add(new(){Height=GridLength.Auto});grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
  grid.Children.Add(left);grid.Children.Add(line);grid.Children.Add(right);Grid.SetColumn(line,1);Grid.SetColumn(right,2);
  bool? stacked=null;void Arrange(double width){bool narrow=width>0&&width<breakpoint;if(stacked==narrow)return;stacked=narrow;
   grid.ColumnDefinitions[1].Width=new(narrow?0:30);grid.ColumnDefinitions[2].Width=narrow?new(0):new(1,GridUnitType.Star);
   Grid.SetColumn(right,narrow?0:2);Grid.SetRow(right,narrow?1:0);right.Margin=narrow?new(0,14,0,0):new(0);line.Visibility=narrow?Visibility.Collapsed:Visibility.Visible;
  }
  grid.SizeChanged+=(_,e)=>Arrange(e.NewSize.Width);target.Children.Add(grid);return(left,right);
 }
}
