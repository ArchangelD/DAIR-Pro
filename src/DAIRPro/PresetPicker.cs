using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Globalization;
namespace DAIRPro;

// Search has its own view: filtering never changes the currently applied EQ.
internal sealed class PresetPicker : UserControl
{
 readonly Button opener=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(10,7,10,7),MinHeight=34};
 internal readonly Popup popup=new(){Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true,PopupAnimation=PopupAnimation.None};
 internal readonly TextBox search=new(){Margin=new(10,10,10,6),Padding=new(9,7,9,7),MaxLength=200};
 internal readonly ComboBox category=new(){ItemsSource=new[]{"Все",PresetInventory.Own,SignaturePresets.HiFi,SignaturePresets.Atmosphere,SignaturePresets.Energy,PresetInventory.Bundled,PresetInventory.Imported},SelectedIndex=0,Margin=new(10,0,10,8),FontSize=11};
 internal readonly ListBox list=new(){BorderThickness=new(0),Background=Brushes.Transparent,HorizontalContentAlignment=HorizontalAlignment.Stretch};
 readonly TextBlock count=new(){Margin=new(10,7,10,4),FontSize=10};
 readonly Button undo=new(){Content=Localizer.T("Отменить удаление"),FontSize=10,Padding=new(7,5,7,5),IsEnabled=false};
 readonly Button restore=new(){Content=Localizer.T("Вернуть встроенные"),FontSize=10,Padding=new(7,5,7,5),Margin=new(6,0,0,0),IsEnabled=false};
 readonly Border surface;List<string> names=[];string? selected;
 internal Func<string,string> GroupFor{get;set;}=_=>PresetInventory.Bundled;
 internal Func<string,string> DisplayFor{get;set;}=name=>name;
 internal Func<string,string> SearchText{get;set;}=name=>name;
 internal Action<string>? DeleteRequested;internal Action? UndoRequested,RestoreRequested;
 internal event EventHandler? SelectionChanged;
 internal double MaxDropDownHeight{get;set;}=440;
 internal bool CanUndoDelete{set=>undo.IsEnabled=value;}
 internal bool CanRestore{set=>restore.IsEnabled=value;}
 internal IEnumerable<string> ItemsSource
 {get=>names;set{names=value.ToList();if(selected is not null && !names.Contains(selected))SelectedItem=null;Refresh();}}
 internal string? SelectedItem
 {
  get=>selected;
  set{value=value is not null && names.Contains(value)?value:null;if(selected==value)return;selected=value;UpdateLabel();SelectionChanged?.Invoke(this,EventArgs.Empty);}
 }
 internal int SelectedIndex{get=>selected is null?-1:names.IndexOf(selected);set=>SelectedItem=value>=0 && value<names.Count?names[value]:null;}
 internal PresetPicker()
 {
  Content=opener;Focusable=false;opener.Content=new TextBlock{Text=""};System.Windows.Automation.AutomationProperties.SetName(opener,"Выбрать пресет эквалайзера");opener.ToolTip=Localizer.T("Выбрать пресет · поиск, категории и удаление");
  popup.PlacementTarget=opener;var root=new DockPanel();surface=new Border{Style=(Style)FindResource("HaloPopupSurface"),Child=root};popup.Child=surface;FocusManager.SetIsFocusScope(surface,true);
  var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);var searchBox=new Grid();searchBox.Children.Add(search);var hint=new TextBlock{Text=Localizer.T("Поиск пресета…"),Margin=new(21,0,0,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};hint.SetResourceReference(TextBlock.ForegroundProperty,"Muted");searchBox.Children.Add(hint);top.Children.Add(searchBox);top.Children.Add(category);
  System.Windows.Automation.AutomationProperties.SetName(search,Localizer.Phrase("Поиск пресетов","Search presets"));System.Windows.Automation.AutomationProperties.SetName(category,Localizer.Phrase("Категория пресетов","Preset category"));
  var categoryText=new FrameworkElementFactory(typeof(TextBlock));categoryText.SetBinding(TextBlock.TextProperty,new Binding{Converter=new InterfaceTextConverter()});category.ItemTemplate=new DataTemplate{VisualTree=categoryText};
  var footer=new StackPanel{Margin=new(0,0,0,8)};DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);footer.Children.Add(count);var actions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new(8,0,8,0)};actions.Children.Add(undo);actions.Children.Add(restore);footer.Children.Add(actions);
  root.Children.Add(list);ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Auto);
  list.ItemContainerStyle=(Style)System.Windows.Markup.XamlReader.Parse("""
  <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ListBoxItem">
   <Setter Property="Padding" Value="6,2"/><Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Background" Value="Transparent"/><Setter Property="Foreground" Value="{DynamicResource Ink}"/><Setter Property="FocusVisualStyle" Value="{x:Null}" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"/>
   <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem"><Border Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}" CornerRadius="3"><ContentPresenter ContentSource="Content" HorizontalAlignment="Stretch"/></Border></ControlTemplate></Setter.Value></Setter>
   <Style.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter Property="Background" Value="#303030"/></Trigger><Trigger Property="IsSelected" Value="True"><Setter Property="Background" Value="#363636"/></Trigger></Style.Triggers>
  </Style>
  """);
  var row=new FrameworkElementFactory(typeof(DockPanel));row.SetValue(FrameworkElement.MarginProperty,new Thickness(5,2,3,2));
  var delete=new FrameworkElementFactory(typeof(Button));delete.SetValue(ContentControl.ContentProperty,"\uE74D");delete.SetValue(Control.FontFamilyProperty,new FontFamily("Segoe MDL2 Assets"));delete.SetValue(FrameworkElement.WidthProperty,29d);delete.SetValue(FrameworkElement.HeightProperty,28d);delete.SetValue(Control.FontSizeProperty,14d);delete.SetValue(Control.PaddingProperty,new Thickness(0));delete.SetValue(DockPanel.DockProperty,Dock.Right);delete.SetValue(FrameworkElement.ToolTipProperty,"Удалить пресет");delete.SetBinding(FrameworkElement.TagProperty,new Binding());delete.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty,new Binding{StringFormat="Удалить пресет {0}"});row.AppendChild(delete);
  var text=new FrameworkElementFactory(typeof(TextBlock));text.SetBinding(TextBlock.TextProperty,new Binding{Converter=new PresetNameConverter(name=>DisplayFor(name))});text.SetBinding(FrameworkElement.ToolTipProperty,new Binding{Converter=new PresetNameConverter(name=>DisplayFor(name))});text.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);text.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);text.SetValue(FrameworkElement.MarginProperty,new Thickness(4,0,6,0));row.AppendChild(text);list.ItemTemplate=new DataTemplate{VisualTree=row};
  var group=new FrameworkElementFactory(typeof(TextBlock));group.SetBinding(TextBlock.TextProperty,new Binding("Name"));group.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);group.SetValue(TextBlock.FontSizeProperty,11d);group.SetValue(FrameworkElement.MarginProperty,new Thickness(10,12,0,4));list.GroupStyle.Add(new GroupStyle{HeaderTemplate=new DataTemplate{VisualTree=group}});
  opener.Click+=(_,_)=>{if(popup.IsOpen)ClosePopup();else OpenPopup();};opener.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Down or Key.Enter or Key.Space){e.Handled=true;OpenPopup();}};
  search.TextChanged+=(_,_)=>{hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Refresh();};category.SelectionChanged+=(_,_)=>Refresh();
  list.PreviewMouseLeftButtonUp+=(_,e)=>{if(Ancestor<Button>(e.OriginalSource as DependencyObject) is not null)return;if(Ancestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is string name){SelectedItem=name;ClosePopup();e.Handled=true;}};
  list.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((_,e)=>{if(e.OriginalSource is Button{Tag:string name}){e.Handled=true;DeleteRequested?.Invoke(name);Refresh();}}));
  surface.PreviewKeyDown+=(_,e)=>
  {
   if(e.Key==Key.Escape){e.Handled=true;ClosePopup();return;}
   if(e.Key==Key.Enter){e.Handled=true;if(list.SelectedItem is string name){SelectedItem=name;ClosePopup();}return;}
   if(e.Key==Key.Down && e.OriginalSource==search){e.Handled=true;list.Focus();if(list.SelectedItem is not null)(list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) as ListBoxItem)?.Focus();}
   if(e.Key==Key.Delete && e.OriginalSource!=search && list.SelectedItem is string remove){e.Handled=true;DeleteRequested?.Invoke(remove);Refresh();}
  };
  undo.Click+=(_,_)=>UndoRequested?.Invoke();restore.Click+=(_,_)=>RestoreRequested?.Invoke();Unloaded+=(_,_)=>ClosePopup(false);
  popup.Opened+=(_,_)=>search.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,()=>{if(!popup.IsOpen)return;FocusManager.SetFocusedElement(surface,search);search.Focus();Keyboard.Focus(search);});
 }
 internal void OpenPopup(){surface.Width=Math.Max(340,ActualWidth);surface.MaxHeight=MaxDropDownHeight;search.Clear();Refresh();popup.IsOpen=true;search.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,()=>search.Focus());}
 internal void ClosePopup(bool focus=true){popup.IsOpen=false;if(focus && IsVisible)opener.Focus();}
 internal void Refresh()
 {
  if(surface is null)return;var availableGroups=new[]{"Все",PresetInventory.Own,SignaturePresets.HiFi,SignaturePresets.Atmosphere,SignaturePresets.Energy,PresetInventory.Bundled,PresetInventory.Imported}.Concat(names.Select(GroupFor)).Distinct().ToArray();if(!category.Items.Cast<string>().SequenceEqual(availableGroups)){var previousGroup=category.SelectedItem as string;category.ItemsSource=availableGroups;category.SelectedItem=availableGroups.Contains(previousGroup??"")?previousGroup:"Все";}string? previous=list.SelectedItem as string??selected;
  var found=names.Where(name=>(category.SelectedItem as string is null or "Все" || GroupFor(name)==category.SelectedItem as string) && PresetInventory.Search(SearchText(name),search.Text.Trim())).OrderBy(name=>GroupFor(name) switch{PresetInventory.Own=>0,PresetInventory.Bundled=>1,_=>2}).ThenBy(name=>name,StringComparer.CurrentCultureIgnoreCase).ToList();
  var view=new ListCollectionView(found);view.GroupDescriptions.Add(new PropertyGroupDescription("",new OriginConverter(name=>GroupFor(name))));list.ItemsSource=view;list.SelectedItem=found.Contains(previous??"")?previous:found.FirstOrDefault();if(list.SelectedItem is not null)list.ScrollIntoView(list.SelectedItem);count.Text=found.Count==0?Localizer.Phrase("Ничего не найдено","No presets found"):Localizer.Language=="en"?$"Presets: {found.Count}":$"Пресетов: {found.Count}";
 }
 void UpdateLabel(){var grid=new DockPanel();var arrow=new TextBlock{Text="⌄",Margin=new(10,0,0,0)};DockPanel.SetDock(arrow,Dock.Right);grid.Children.Add(arrow);grid.Children.Add(new TextBlock{Text=selected is null?"":DisplayFor(selected),TextTrimming=TextTrimming.CharacterEllipsis});opener.Content=grid;}
 static T? Ancestor<T>(DependencyObject? value)where T:DependencyObject{for(var current=value;current is not null;current=SmoothScrolling.Parent(current))if(current is T result)return result;return null;}
 sealed class OriginConverter(Func<string,string> origin):IValueConverter
 {public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>Localizer.T(origin(value as string??""));public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>throw new NotSupportedException();}
 sealed class PresetNameConverter(Func<string,string> display):IValueConverter
 {public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>value is string name?display(name):"";public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>Binding.DoNothing;}
}
