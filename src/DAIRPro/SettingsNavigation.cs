using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;
namespace DAIRPro;

// Native WPF navigation and cards; no external UI implementation or assets.
internal sealed class SettingsNavigation
{
 readonly StackPanel root,nav=new(){Margin=new(8,10,8,10)};
 readonly ScrollViewer scroll;
 readonly ColumnDefinition side=new(){Width=new(186)};
 readonly List<(RadioButton button,TextBlock heading)> sections=[];
 readonly List<StackPanel> pages=[];
 internal int Count=>pages.Count;
 internal int SelectedIndex {get;private set;}
 internal ScrollViewer Details=>scroll;
 readonly Grid grid=new();
 internal Grid Surface=>grid;
 static Brush ColorBrush(byte a,byte r,byte g,byte b){var v=new SolidColorBrush(Color.FromArgb(a,r,g,b));v.Freeze();return v;}
 internal SettingsNavigation(Window owner,StackPanel root)
 {
  this.root=root;root.Margin=new(18,16,18,18);
  grid.ColumnDefinitions.Add(side);grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
  var sidebar=new Border{Background=SystemParameters.HighContrast?SystemColors.WindowBrush:Brushes.Transparent,BorderBrush=SystemParameters.HighContrast?SystemColors.WindowTextBrush:ColorBrush(45,180,200,215),BorderThickness=new(0,0,1,0)};
  var dock=new DockPanel();sidebar.Child=dock;
  var brand=new Image{Source=HeaderWordmarks.Get("ice"),Height=25,Margin=new(14,16,14,12),Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left};
  DockPanel.SetDock(brand,Dock.Top);dock.Children.Add(brand);
  dock.Children.Add(new ScrollViewer{Content=nav,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  grid.Children.Add(sidebar);
  scroll=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};Grid.SetColumn(scroll,1);grid.Children.Add(scroll);
  grid.SizeChanged+=(_,e)=>side.Width=new GridLength(e.NewSize.Width<620?128:186);
 }
 internal void Section(string title,string icon)
 {
  var heading=new TextBlock{Text=title,FontSize=23,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new(0,sections.Count==0?0:22,0,12)};root.Children.Add(heading);
  var b=new RadioButton{Content=NavLabel(title,icon),GroupName="settings-scroll",Style=SystemParameters.HighContrast?null:(Style)Application.Current.FindResource("SettingsNavRadio")};
  AutomationProperties.SetName(b,title);nav.Children.Add(b);sections.Add((b,heading));
  int index=sections.Count-1;b.Checked+=(_,_)=>Select(index);
  if(sections.Count==1)b.IsChecked=true;
 }
 internal void Finish()
 {
  var content=root.Children.Cast<UIElement>().ToArray();root.Children.Clear();
  StackPanel? page=null;foreach(var element in content){if(sections.Any(x=>ReferenceEquals(x.heading,element))){page=new StackPanel();pages.Add(page);root.Children.Add(page);}page?.Children.Add(element);}
  foreach(var p in pages)Cardify(p);Select(0);
 }
 internal void Select(int index){if(index<0||index>=pages.Count)return;SelectedIndex=index;for(int i=0;i<pages.Count;i++)pages[i].Visibility=i==index?Visibility.Visible:Visibility.Collapsed;if(!sections[index].button.IsChecked.GetValueOrDefault())sections[index].button.IsChecked=true;scroll.ScrollToTop();}
 internal void SelectFor(FrameworkElement element){for(int i=0;i<pages.Count;i++){DependencyObject? node=element;while(node!=null){if(ReferenceEquals(node,pages[i])){Select(i);return;}node=VisualTreeHelper.GetParent(node);}}}

 static Grid NavLabel(string title,string icon)
 {
  var panel=new Grid();panel.ColumnDefinitions.Add(new(){Width=new(23)});panel.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
  panel.Children.Add(new TextBlock{Text=icon,FontFamily=new("Segoe MDL2 Assets"),FontSize=15,VerticalAlignment=VerticalAlignment.Center});var label=new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(label,1);panel.Children.Add(label);return panel;
 }
 internal static void ApplyTabs(TabControl tabs)
 {
  if(SystemParameters.HighContrast)return;
  tabs.Style=(Style)Application.Current.FindResource("SettingsSidebarTabs");tabs.ItemContainerStyle=(Style)Application.Current.FindResource("SettingsSidebarTab");
  string[] glyphs=["\uE7F5","\uE9D9","\uE895","\uE8D2","\uE916","\uE8C1","\uE774","\uE777"];
  void Decorate(){int i=0;foreach(var item in tabs.Items.OfType<TabItem>()){if(item.Header is string title&&item.HeaderTemplate==null){
   AutomationProperties.SetName(item,title);
   var panel=new FrameworkElementFactory(typeof(DockPanel));var icon=new FrameworkElementFactory(typeof(TextBlock));icon.SetValue(TextBlock.TextProperty,glyphs[Math.Min(i,glyphs.Length-1)]);icon.SetValue(TextBlock.FontFamilyProperty,new FontFamily("Segoe MDL2 Assets"));icon.SetValue(FrameworkElement.WidthProperty,24d);icon.SetValue(DockPanel.DockProperty,Dock.Left);panel.AppendChild(icon);
   var label=new FrameworkElementFactory(typeof(TextBlock));label.SetValue(TextBlock.TextProperty,new System.Windows.Data.Binding());label.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);panel.AppendChild(label);item.HeaderTemplate=new DataTemplate(){VisualTree=panel};
  }i++;}}
  tabs.Loaded+=(_,_)=>{Decorate();tabs.Dispatcher.BeginInvoke(new Action(Decorate));};
  tabs.SelectionChanged+=(_,_)=>{Decorate();};
 }
 internal static void CardifyTabs(TabControl tabs)
 {
  void Apply(){foreach(var tab in tabs.Items.OfType<TabItem>()){if(tab.Content is ScrollViewer {Content:StackPanel panel})Cardify(panel);else if(tab.Content is StackPanel p){Cardify(p);tab.Content=null;tab.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};}}}
  Apply();tabs.Loaded+=(_,_)=>tabs.Dispatcher.BeginInvoke(new Action(Apply));
 }
 internal static void ApplyList(ListBox list)
 {
  if(SystemParameters.HighContrast)return;list.ItemContainerStyle=(Style)Application.Current.FindResource("SettingsProfileItem");
 }
 internal static void Cardify(StackPanel panel)
 {
  if(SystemParameters.HighContrast)return;
  foreach(var grid in panel.Children.OfType<Grid>().ToArray())foreach(var child in grid.Children.OfType<StackPanel>().ToArray())Cardify(child);
  var children=panel.Children.Cast<UIElement>().ToArray();
  for(int i=0;i<children.Length;i++)
  {
   var item=children[i];if(item is not (ComboBox or Slider or CheckBox or TextBox)||item.Visibility==Visibility.Collapsed)continue;
   if(!panel.Children.Contains(item))continue;
   // Put a field and its preceding caption together, without replacing the existing control or handlers.
   TextBlock? label=item is not CheckBox&&i>0&&children[i-1] is TextBlock t&&t.FontSize<=16&&panel.Children.Contains(t)?t:null;
   int index=panel.Children.IndexOf(label is null?item:label);
   if(label!=null)panel.Children.Remove(label);panel.Children.Remove(item);
   var row=new Grid();var card=new Border{Padding=new(11,7,11,7),Margin=new(0,3,0,4),Child=row};
   if(label==null){row.Children.Add(item);}else{
    label.TextWrapping=TextWrapping.Wrap;label.VerticalAlignment=VerticalAlignment.Center;label.Margin=new(0,0,7,0);
    row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
    row.RowDefinitions.Add(new(){Height=GridLength.Auto});row.RowDefinitions.Add(new(){Height=GridLength.Auto});
    row.Children.Add(label);row.Children.Add(item);Grid.SetColumn(item,1);
    row.SizeChanged+=(_,e)=>{bool narrow=e.NewSize.Width<345;Grid.SetColumn(item,narrow?0:1);Grid.SetRow(item,narrow?1:0);row.ColumnDefinitions[1].Width=narrow?new(0):new(1,GridUnitType.Star);};
   }
   if(item is FrameworkElement f){f.Margin=new(0,2,0,2);f.MinWidth=0;}
   panel.Children.Insert(index,card);
  }
 }
}
