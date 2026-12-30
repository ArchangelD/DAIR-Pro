using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;

namespace DAIRPro;

internal sealed record BrowserEntry(string Name,string Path,bool IsFolder,bool IsMusic,string Icon,string Type,string Size)
{
 Track? artwork;
 public Track? Artwork=>IsMusic?artwork??=new Track{Path=Path}:null;
 BrowserImagePreview? preview;
 public BrowserImagePreview? ImagePreview=>!IsFolder && BrowserImagePreview.Supports(Path)?preview??=new(Path):null;
}

internal sealed class BrowserImagePreview(string path):INotifyPropertyChanged
{
 static readonly HashSet<string> extensions=new(StringComparer.OrdinalIgnoreCase){".jpg",".jpeg",".png",".bmp",".gif",".tif",".tiff",".ico",".webp"};
 static readonly SemaphoreSlim workers=new(2);
 static readonly LinkedList<BrowserImagePreview> recent=new();
 static readonly Dictionary<BrowserImagePreview,LinkedListNode<BrowserImagePreview>> cache=new();
 BitmapImage? image;Task<BitmapImage?>? loading;
 public event PropertyChangedEventHandler? PropertyChanged;
 internal static bool Supports(string path)=>extensions.Contains(System.IO.Path.GetExtension(path));
 public BitmapImage? Thumbnail {get{if(image is not null)Touch();else _=EnsureAsync();return image;}}
 internal Task<BitmapImage?> EnsureAsync()=>loading??=LoadAsync();
 async Task<BitmapImage?> LoadAsync()
 {
  await workers.WaitAsync();BitmapImage? result;
  try{result=await Task.Run(()=>{try{using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.DecodePixelWidth=256;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();return bitmap;}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or FormatException or InvalidOperationException or COMException or System.Security.SecurityException){return null;}});}
  finally{workers.Release();}
  image=result;if(image is not null)Touch();PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(Thumbnail)));return image;
 }
 void Touch()
 {
  if(cache.TryGetValue(this,out var node))recent.Remove(node);else cache[this]=node=new(this);
  recent.AddFirst(node);
  while(cache.Count>128){var last=recent.Last!;recent.RemoveLast();cache.Remove(last.Value);last.Value.image=null;last.Value.loading=null;}
 }
}

internal sealed partial class FileBrowserWindow : StudioDialog
{
 readonly Func<string,Task<bool>> play;
 readonly Action<string> changedFolder;
 readonly Action<bool,double> changedView;
 readonly Func<IReadOnlyList<string>> getPinnedFolders;
 readonly Action<string,bool> changePinnedFolder;
 internal readonly StackPanel pinnedFolderList=new();
 internal readonly Button pinFolderButton=new(){HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(10,8,10,8),Background=Brushes.Transparent,Margin=new Thickness(0,5,0,4)};
 readonly Grid root=new(){Margin=new Thickness(22)};
 readonly Grid glassSurface=new();
 readonly Button viewButton=new(){Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,8,0)};
 readonly Slider coverSize=new(){Minimum=80,Maximum=220,Width=110,VerticalAlignment=VerticalAlignment.Center,SmallChange=10,LargeChange=20,IsMoveToPointEnabled=true};
 DataTemplate? listTemplate,coverTemplate;
 internal bool CoversVisible {get;private set;}
 internal bool GlassBackdropActive {get;private set;}
 readonly Grid browserMaterialRoot=new();
 internal Brush BrowserBaseFill=>browserMaterialRoot.Background;internal Brush BrowserGlassFill=>glassSurface.Background;
 readonly Stack<string> history=new();
 internal readonly ListBox entries=new(){Background=Brushes.Transparent,BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,SelectionMode=SelectionMode.Extended};
 readonly TextBox address=new(){MinWidth=80,VerticalContentAlignment=VerticalAlignment.Center};
 internal readonly TextBox browserSearch=new(){VerticalContentAlignment=VerticalAlignment.Center};
 internal readonly Button browserSearchButton=new(){Content="\uE721",FontFamily=new FontFamily("Segoe MDL2 Assets"),Width=38,Padding=new Thickness(0,7,0,7),Margin=new Thickness(8,0,0,0)};
 internal readonly Grid browserSearchPanel=new(){Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,14)};
 int searchRevision;bool suppressSearch;
 readonly TextBlock status=new(){FontSize=11,TextWrapping=TextWrapping.Wrap};
 readonly Button back=new(){Content="←",Width=38,Padding=new Thickness(0,7,0,7)};
 readonly Button up=new(){Content="↑",Width=38,Padding=new Thickness(0,7,0,7),Margin=new Thickness(5,0,0,0)};
 readonly Button open=new(){Content=Localizer.Phrase("Открыть","Open"),Padding=new Thickness(15,8,15,8),IsEnabled=false};
 internal readonly Button NewWindowButton=new(){Padding=new Thickness(12,7,12,7)};
 CancellationTokenSource? navigation;int generation;bool closed;
 internal string CurrentFolder {get;private set;}="";
 internal IReadOnlyList<BrowserEntry> CurrentEntries {get;private set;}=[];
 internal Task<bool> NavigationReady {get;private set;}=Task.FromResult(false);
 internal FileBrowserWindow(string initial,IEnumerable<string> roots,Func<string,Task<bool>> play,Action<string> changedFolder,Action<string> newWindow,bool showCovers,double initialCoverSize,Action<bool,double> changedView,Func<IReadOnlyList<string>>? getPinnedFolders=null,Action<string,bool>? changePinnedFolder=null)
 {
  this.play=play;this.changedFolder=changedFolder;this.changedView=changedView;
  this.getPinnedFolders=getPinnedFolders??(()=>Array.Empty<string>());this.changePinnedFolder=changePinnedFolder??((_,_)=>{});
  Title=Localizer.Phrase("Проводник — D’AIR Pro","File browser — D’AIR Pro");Width=1000;Height=680;MinWidth=360;MinHeight=360;WindowStartupLocation=WindowStartupLocation.CenterScreen;
  InitializeBrowserChrome();
  var frame=new DockPanel();DockPanel.SetDock(browserCaption,Dock.Top);frame.Children.Add(browserCaption);frame.Children.Add(root);glassSurface.Children.Add(themeVeil);glassSurface.Children.Add(frame);browserMaterialRoot.Children.Add(glassSurface);Content=browserMaterialRoot;
  SourceInitialized+=(_,_)=>RefreshWindowCorners();
  foreach(var h in new[]{GridLength.Auto,GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto})root.RowDefinitions.Add(new RowDefinition{Height=h});
  var header=new DockPanel{Margin=new Thickness(0,0,0,15)};
  NewWindowButton.Content=Localizer.Phrase("Новое окно","New window");NewWindowButton.ToolTip=Localizer.Phrase("Открыть ещё одно окно проводника (Ctrl+N)","Open another file browser window (Ctrl+N)");
  DockPanel.SetDock(NewWindowButton,Dock.Right);header.Children.Add(NewWindowButton);
  header.Children.Add(new TextBlock{Text=Localizer.Phrase("Проводник","File browser"),FontSize=23,VerticalAlignment=VerticalAlignment.Center});root.Children.Add(header);
  NewWindowButton.Click+=(_,_)=>newWindow(CurrentFolder);
  var toolbarGroup=new StackPanel();Grid.SetRow(toolbarGroup,1);root.Children.Add(toolbarGroup);
  var toolbar=new DockPanel{LastChildFill=true,Margin=new Thickness(0,0,0,14)};toolbarGroup.Children.Add(toolbar);
  var arrows=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,8,0)};arrows.Children.Add(back);arrows.Children.Add(up);DockPanel.SetDock(arrows,Dock.Left);toolbar.Children.Add(arrows);
  var refresh=new Button{Content="↻",Width=38,Padding=new Thickness(0,7,0,7),Margin=new Thickness(8,0,0,0),ToolTip=Localizer.Phrase("Обновить","Refresh")};DockPanel.SetDock(refresh,Dock.Right);toolbar.Children.Add(refresh);
  browserSearchButton.ToolTip=Tr("Поиск в открытой папке (Ctrl+F)","Search in the current folder (Ctrl+F)");DockPanel.SetDock(browserSearchButton,Dock.Right);toolbar.Children.Add(browserSearchButton);
  browserSearchPanel.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});browserSearchPanel.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
  browserSearch.ToolTip=Tr("Имя файла или папки в текущей папке","File or folder name in the current folder");browserSearchPanel.Children.Add(browserSearch);
  var closeSearch=new Button{Content="✕",Width=38,Margin=new Thickness(8,0,0,0),ToolTip=Tr("Закрыть поиск","Close search")};Grid.SetColumn(closeSearch,1);browserSearchPanel.Children.Add(closeSearch);toolbarGroup.Children.Add(browserSearchPanel);
  browserSearchButton.Click+=(_,_)=>{browserSearchPanel.Visibility=Visibility.Visible;toolbar.Margin=new Thickness(0,0,0,7);browserSearch.Focus();browserSearch.SelectAll();};
  closeSearch.Click+=(_,_)=>{browserSearch.Text="";browserSearchPanel.Visibility=Visibility.Collapsed;toolbar.Margin=new Thickness(0,0,0,14);};
  browserSearch.TextChanged+=(_,_)=>{if(suppressSearch)return;searchRevision++;ApplyBrowserSearch();};
  address.ToolTip=Localizer.Phrase("Введи путь к папке и нажми Enter","Enter a folder path and press Enter");address.Background=new SolidColorBrush(Color.FromArgb(32,0,0,0));address.SetResourceReference(Border.BorderBrushProperty,"BrowserOutline");toolbar.Children.Add(address);
  var body=new Grid();var sidebarColumn=new ColumnDefinition{Width=new GridLength(175)};body.ColumnDefinitions.Add(sidebarColumn);body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});Grid.SetRow(body,2);root.Children.Add(body);
  var sidebar=new StackPanel();var sidebarScroll=new ScrollViewer{Content=sidebar,Margin=new Thickness(0,0,14,0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};body.Children.Add(sidebarScroll);
  SizeChanged+=(_,_)=>{bool compact=ActualWidth<650;sidebarScroll.Visibility=compact?Visibility.Collapsed:Visibility.Visible;sidebarColumn.Width=new GridLength(compact?0:175);};
  void Shortcut(string label,string path){var button=new Button{Content=label,HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(10,8,10,8),Background=Brushes.Transparent,Margin=new Thickness(0,0,0,4),ToolTip=path};button.Click+=async(_,_)=>await NavigateAsync(path);sidebar.Children.Add(button);}
  Shortcut(Localizer.Phrase("Этот компьютер","This PC"),"");
  string music=Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
  if(!string.IsNullOrWhiteSpace(music))Shortcut(Localizer.Phrase("Музыка","Music"),music);
  if(!string.IsNullOrWhiteSpace(desktop))Shortcut(Localizer.Phrase("Рабочий стол","Desktop"),desktop);
  foreach(var folder in roots.Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).Take(5))Shortcut(Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar)) is {Length:>0} name?name:folder,folder);
  pinFolderButton.Content=Tr("＋ Закрепить папку","＋ Pin folder");pinFolderButton.ToolTip=Tr("Закрепить открытую папку в боковой панели","Pin the current folder to the sidebar");pinFolderButton.IsEnabled=false;
  pinFolderButton.Click+=(_,_)=>{if(CurrentFolder.Length>0)this.changePinnedFolder(CurrentFolder,true);};sidebar.Children.Add(pinFolderButton);
  sidebar.Children.Add(pinnedFolderList);RefreshPinnedFolders();
  entries.PreviewMouseRightButtonDown+=(_,e)=>{
   var row=ItemsControl.ContainerFromElement(entries,e.OriginalSource as DependencyObject) as ListBoxItem;
   if(row?.DataContext is not BrowserEntry {IsFolder:true} folder){entries.ContextMenu=null;return;}
   entries.ContextMenu=CreateFolderPinMenu(folder.Path);
  };
  var surface=new Border{BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(6)};surface.SetResourceReference(Border.BorderBrushProperty,"BrowserOutline");surface.Background=new SolidColorBrush(Color.FromArgb(30,0,0,0));Grid.SetColumn(surface,1);body.Children.Add(surface);surface.Child=entries;
  entries.ItemContainerStyle=(Style)XamlReader.Parse("""
  <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type ListBoxItem}">
   <Setter Property="Background" Value="Transparent"/><Setter Property="BorderBrush" Value="Transparent"/><Setter Property="BorderThickness" Value="1"/><Setter Property="Padding" Value="2"/><Setter Property="HorizontalContentAlignment" Value="{Binding HorizontalContentAlignment, RelativeSource={RelativeSource AncestorType=ListBox}}"/><Setter Property="FocusVisualStyle" Value="{x:Null}"/>
   <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="{x:Type ListBoxItem}">
    <Border x:Name="SelectionSurface" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}" CornerRadius="6"><ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/></Border>
    <ControlTemplate.Triggers>
     <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="SelectionSurface" Property="Background" Value="{DynamicResource BrowserRowHover}"/></Trigger>
     <Trigger Property="IsSelected" Value="True"><Setter TargetName="SelectionSurface" Property="Background" Value="{DynamicResource BrowserRowSelected}"/></Trigger>
     <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="SelectionSurface" Property="BorderBrush" Value="{DynamicResource BrowserRowFocus}"/></Trigger>
     <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.5"/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate></Setter.Value></Setter>
  </Style>
  """);
  listTemplate=(DataTemplate)XamlReader.Parse("""
  <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><Grid Margin="5,8"><Grid.ColumnDefinitions><ColumnDefinition Width="32"/><ColumnDefinition Width="*"/><ColumnDefinition Width="105"/><ColumnDefinition Width="80"/></Grid.ColumnDefinitions><TextBlock Text="{Binding Icon}" FontFamily="Segoe MDL2 Assets" FontSize="16" Foreground="{DynamicResource BrowserHintInk}" VerticalAlignment="Center"/><TextBlock Grid.Column="1" Text="{Binding Name}" TextTrimming="CharacterEllipsis" VerticalAlignment="Center"/><TextBlock Grid.Column="2" Text="{Binding Type}" Foreground="{DynamicResource BrowserHintInk}" FontSize="11" VerticalAlignment="Center"/><TextBlock Grid.Column="3" Text="{Binding Size}" Foreground="{DynamicResource BrowserHintInk}" FontSize="11" TextAlignment="Right" VerticalAlignment="Center"/></Grid></DataTemplate>
  """);
  coverTemplate=(DataTemplate)XamlReader.Parse("""
  <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:local="clr-namespace:DAIRPro;assembly=DAIRPro"><StackPanel Width="{Binding Tag,RelativeSource={RelativeSource AncestorType=ListBox}}" Margin="4,4,4,0"><Grid><Grid Width="{Binding Tag,RelativeSource={RelativeSource AncestorType=ListBox}}" Height="{Binding Tag,RelativeSource={RelativeSource AncestorType=ListBox}}" local:RoundedArtwork.Radius="6"><Border Background="{DynamicResource BrowserTile}" CornerRadius="6"/><TextBlock Text="{Binding Icon}" FontFamily="Segoe MDL2 Assets" FontSize="34" Foreground="{DynamicResource BrowserHintInk}" HorizontalAlignment="Center" VerticalAlignment="Center"><TextBlock.Style><Style TargetType="TextBlock"><Setter Property="Visibility" Value="Collapsed"/><Style.Triggers><MultiDataTrigger><MultiDataTrigger.Conditions><Condition Binding="{Binding Artwork.Thumbnail}" Value="{x:Null}"/><Condition Binding="{Binding ImagePreview.Thumbnail}" Value="{x:Null}"/></MultiDataTrigger.Conditions><Setter Property="Visibility" Value="Visible"/></MultiDataTrigger></Style.Triggers></Style></TextBlock.Style></TextBlock><local:IdleArtwork><local:IdleArtwork.Style><Style TargetType="local:IdleArtwork"><Setter Property="Visibility" Value="Collapsed"/><Style.Triggers><DataTrigger Binding="{Binding IsMusic}" Value="True"><Setter Property="Visibility" Value="Visible"/></DataTrigger></Style.Triggers></Style></local:IdleArtwork.Style></local:IdleArtwork><Image Source="{Binding Artwork.Thumbnail}" Stretch="UniformToFill" RenderOptions.BitmapScalingMode="HighQuality"/><Image Source="{Binding ImagePreview.Thumbnail}" Stretch="Uniform" RenderOptions.BitmapScalingMode="HighQuality"/></Grid></Grid><TextBlock Text="{Binding Name}" Margin="2,6,2,0" TextTrimming="CharacterEllipsis" ToolTip="{Binding Name}"/><TextBlock Text="{Binding Type}" Foreground="{DynamicResource BrowserHintInk}" FontSize="11" Margin="2,3,2,0"/></StackPanel></DataTemplate>
  """);
  VirtualizingPanel.SetIsVirtualizing(entries,true);VirtualizingPanel.SetVirtualizationMode(entries,VirtualizationMode.Recycling);ScrollViewer.SetCanContentScroll(entries,true);ScrollViewer.SetHorizontalScrollBarVisibility(entries,ScrollBarVisibility.Disabled);
  var footer=new DockPanel{Margin=new Thickness(0,14,0,0)};Grid.SetRow(footer,3);root.Children.Add(footer);DockPanel.SetDock(open,Dock.Right);footer.Children.Add(open);DockPanel.SetDock(coverSize,Dock.Right);footer.Children.Add(coverSize);DockPanel.SetDock(viewButton,Dock.Right);footer.Children.Add(viewButton);status.Foreground=(Brush)FindResource("Muted");footer.Children.Add(status);
  coverSize.ToolTip=Tr("Размер обложек","Cover size");coverSize.Value=double.IsFinite(initialCoverSize)?Math.Clamp(initialCoverSize,80,220):140;
  coverSize.ValueChanged+=(_,_)=>{entries.Tag=coverSize.Value;changedView(CoversVisible,coverSize.Value);};
  viewButton.Click+=(_,_)=>SetCoverView(!CoversVisible);
  SetCoverView(showCovers,false);
  back.Click+=async(_,_)=>await BackAsync();up.Click+=async(_,_)=>await UpAsync();refresh.Click+=async(_,_)=>await NavigateAsync(CurrentFolder,false);
  address.KeyDown+=async(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;await NavigateAsync(address.Text.Trim());}};
  entries.SelectionChanged+=(_,_)=>open.IsEnabled=entries.SelectedItem is BrowserEntry;
  InitializeBrowserFileDrag();
  entries.MouseDoubleClick+=async(_,e)=>{if(MainWindow.FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is not null){e.Handled=true;await OpenSelectedAsync();}};
  entries.KeyDown+=async(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;await OpenSelectedAsync();}};open.Click+=async(_,_)=>await OpenSelectedAsync();
  PreviewKeyDown+=async(_,e)=>{if(e.Key==Key.F11 && Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;ToggleBrowserFullscreen();}else if(e.Key==Key.Escape && BrowserFullscreen){e.Handled=true;ToggleBrowserFullscreen();}else if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;browserSearchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}else if(e.Key==Key.N && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;newWindow(CurrentFolder);}else if(e.Key==Key.L && Keyboard.Modifiers==ModifierKeys.Control){address.Focus();address.SelectAll();e.Handled=true;}else if(e.Key==Key.Left && Keyboard.Modifiers==ModifierKeys.Alt){e.Handled=true;await BackAsync();}else if(e.Key==Key.Up && Keyboard.Modifiers==ModifierKeys.Alt){e.Handled=true;await UpAsync();}};
  Loaded+=(_,_)=>{NavigationReady=NavigateAsync(initial,false);};Closed+=(_,_)=>{closed=true;navigation?.Cancel();ClearBrowserAppearance();};
 }
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
 protected override void OnBackdropAppearanceChanged(BitmapSource? image)
 {
  bool contrast=SystemParameters.HighContrast;
  var main=AppearanceOwner;bool glass=!contrast&&main?.DialogGlassEnabled==true;double amount=main?.DialogWindowTransparency??0;bool wantNative=glass||WindowBackdrop.Requested(amount);
    // Combine the neutral and theme tints in the native compositor instead of
  // darkening its already quantized blur in a second layered WPF surface.
  // Keep the same effective transparency as the main window.
  double glassAlpha=(main?.DialogGlassOpacity??.6)*(WindowBackdrop.Requested(amount)?WindowBackdrop.Factor(amount):1);
  Color? nativeTint=glass?Color.FromArgb((byte)Math.Round(Math.Clamp(glassAlpha,0,1)*255),16,16,16):null;
  if(new WindowInteropHelper(this).Handle!=IntPtr.Zero)GlassBackdropActive=ApplyRendererBackdrop(wantNative,ForceSquareWindowCorners?0:WindowCorners.Radius(main?.DialogWindowRounding??.5,32),()=>OnBackdropAppearanceChanged(AppearanceOwner?.DialogBackdrop),nativeTint);
  var neutral=(main?.Resources["MainBg"] as SolidColorBrush)?.Color??Color.FromRgb(23,25,29);
  Color? tint=contrast||glass?null:image is not null?HaloSurface.Tint(image):main?.HaloPaletteTint;
  var backdrop=tint is Color themed?MixBrowser(neutral,themed,.76):neutral;
  Foreground=contrast?SystemColors.WindowTextBrush:(Brush)Application.Current.FindResource("Ink");
  Background=Brushes.Transparent;browserMaterialRoot.Background=contrast?SystemColors.WindowBrush:glass?GlassBackdropActive?Brushes.Transparent:BrushOf(Color.FromRgb(56,56,56)):BrushOf(backdrop);
  var visual=contrast||glass?null:main?.BrowserStyleLayer();
  if(!ReferenceEquals(observedTheme.Visual,visual))observedTheme.Visual=visual;
  glassSurface.Background=visual is not null?observedTheme:glass&&GlassBackdropActive?BrushOf(Color.FromArgb(1,0,0,0)):Brushes.Transparent;
  themeVeil.Background=visual is null?Brushes.Transparent:BrushOf(Color.FromArgb(43,15,16,18));
  if(GlassBackdropActive&&WindowBackdrop.Requested(amount)){double factor=WindowBackdrop.Factor(amount);if(visual!=null){browserMaterialRoot.Background=WindowBackdrop.Attenuate(BrushOf(backdrop),.10);}else if(glass){browserMaterialRoot.Background=Brushes.Transparent;}else browserMaterialRoot.Background=WindowBackdrop.Attenuate(BrushOf(backdrop),factor);}
  var ink=Color.FromRgb(216,220,225);
  SetBrowserBrush("BrowserTile",contrast?SystemColors.WindowBrush:BrushOf(MixBrowser(backdrop,ink,.12)));
  SetBrowserBrush("BrowserOutline",contrast?SystemColors.WindowTextBrush:BrushOf(MixBrowser(backdrop,ink,.14)));
  SetBrowserBrush("BrowserRowHover",contrast?SystemColors.ControlBrush:BrushOf(MixBrowser(backdrop,ink,.13)));
  SetBrowserBrush("BrowserRowSelected",contrast?SystemColors.HighlightBrush:BrushOf(MixBrowser(backdrop,ink,.23)));
  SetBrowserBrush("BrowserRowFocus",contrast?SystemColors.WindowTextBrush:BrushOf(MixBrowser(backdrop,ink,.62)));
  SetBrowserBrush("BrowserHintInk",contrast?SystemColors.WindowTextBrush:BrushOf(MixBrowser(backdrop,ink,.80)));
 }
 static Color MixBrowser(Color background,Color color,double strength)
 {
  byte Mix(byte a,byte b)=>(byte)Math.Round(a+(b-a)*strength);
  return Color.FromRgb(Mix(background.R,color.R),Mix(background.G,color.G),Mix(background.B,color.B));
 }
 static SolidColorBrush BrushOf(Color color){var brush=new SolidColorBrush(color);brush.Freeze();return brush;}
 void SetBrowserBrush(string name,Brush brush)
 {
  if(Resources[name] is SolidColorBrush old&&brush is SolidColorBrush next&&old.Color==next.Color)return;
  Resources[name]=brush;
 }
 internal static string NormalizePinnedPath(string path)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
 internal bool IsPinnedFolder(string path)
 {
  try{path=NormalizePinnedPath(path);}catch(Exception ex) when(ex is ArgumentException or NotSupportedException or PathTooLongException){return false;}
  return getPinnedFolders().Any(p=>string.Equals(p,path,StringComparison.OrdinalIgnoreCase));
 }
 internal ContextMenu CreateFolderPinMenu(string path)
 {
  bool pinned=IsPinnedFolder(path);var menu=new ContextMenu();var action=new MenuItem{Header=pinned?Tr("Открепить папку","Unpin folder"):Tr("Закрепить папку","Pin folder")};
  action.Click+=(_,_)=>changePinnedFolder(path,!pinned);menu.Items.Add(action);return menu;
 }
 internal void RefreshPinButton()
 {
  bool pinned=CurrentFolder.Length>0 && IsPinnedFolder(CurrentFolder);pinFolderButton.IsEnabled=CurrentFolder.Length>0 && !pinned;
  pinFolderButton.Content=pinned?Tr("✓ Папка закреплена","✓ Folder pinned"):Tr("＋ Закрепить папку","＋ Pin folder");
 }
 internal void RefreshPinnedFolders()
 {
  pinnedFolderList.Children.Clear();var folders=getPinnedFolders();
  if(folders.Count>0){var heading=new TextBlock{Text=Tr("ЗАКРЕПЛЕНО","PINNED"),FontSize=10,Margin=new Thickness(10,12,0,5)};heading.SetResourceReference(TextBlock.ForegroundProperty,"Muted");pinnedFolderList.Children.Add(heading);}
  foreach(var path in folders)
  {
   string name=Path.GetFileName(path.TrimEnd('\\','/'));if(string.IsNullOrEmpty(name))name=path;
   var label=new TextBlock{Text=name,TextTrimming=TextTrimming.CharacterEllipsis};
   var button=new Button{Content=label,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10,8,10,8),Background=Brushes.Transparent,Margin=new Thickness(0,0,0,4),ToolTip=path,Tag=path};
   button.Click+=async(_,_)=>await NavigateAsync(path);
   var menu=new ContextMenu();var remove=new MenuItem{Header=Tr("Открепить папку","Unpin folder")};remove.Click+=(_,_)=>changePinnedFolder(path,false);menu.Items.Add(remove);button.ContextMenu=menu;pinnedFolderList.Children.Add(button);
  }
  RefreshPinButton();
 }
 internal void SetCoverView(bool show,bool save=true)
 {
  CoversVisible=show;entries.Tag=coverSize.Value;coverSize.Visibility=show?Visibility.Visible:Visibility.Collapsed;
  viewButton.Content=show?Tr("Список","List"):Tr("Обложки","Covers");viewButton.ToolTip=show?Tr("Показать список","Show list"):Tr("Показать обложки","Show covers");
  if(show){var factory=new FrameworkElementFactory(typeof(AlbumVirtualPanel));factory.SetBinding(AlbumVirtualPanel.TileSizeProperty,new Binding(nameof(Tag)){Source=entries});factory.SetValue(AlbumVirtualPanel.CaptionHeightProperty,60d);entries.ItemsPanel=new ItemsPanelTemplate(factory);entries.ItemTemplate=coverTemplate;entries.HorizontalContentAlignment=HorizontalAlignment.Left;}
  else {entries.ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));entries.ItemTemplate=listTemplate;entries.HorizontalContentAlignment=HorizontalAlignment.Stretch;}
  if(save)changedView(show,coverSize.Value);
  if(save && AppearanceOwner is {} owner)InterfaceMotion.Slide(entries,owner.MotionPreferences,7,200);
 }
 internal void SetCoverSize(double value)=>coverSize.Value=value;
 static string Tr(string ru,string en)=>Localizer.Phrase(ru,en);
 internal static BrowserEntry CreateDriveEntry(string root,Func<string?> readLabel)
 {
  string? label=null;
  try{label=readLabel()?.Trim();}
  catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or NotSupportedException){}
  string display=string.IsNullOrWhiteSpace(label)?root:$"{label} ({root.TrimEnd('\\','/')})";
  return new BrowserEntry(display,root,true,false,"\uEDA2",Tr("Диск","Drive"),"");
 }
 static BrowserEntry[] Enumerate(string folder,CancellationToken token)
 {
  if(folder.Length==0)return DriveInfo.GetDrives().OrderBy(d=>d.Name,StringComparer.CurrentCultureIgnoreCase).Select(d=>{token.ThrowIfCancellationRequested();return CreateDriveEntry(d.Name,()=>d.IsReady?d.VolumeLabel:null);}).ToArray();
  var options=new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.Hidden|FileAttributes.System,ReturnSpecialDirectories=false};
  var rows=new List<BrowserEntry>();
  foreach(var item in new DirectoryInfo(folder).EnumerateFileSystemInfos("*",options))
  {
   token.ThrowIfCancellationRequested();
   try
   {
    bool isDir=(item.Attributes&FileAttributes.Directory)!=0;bool isMusic=!isDir && Library.IsSupported(item.FullName);
    string type=isDir?Tr("Папка","Folder"):isMusic || BrowserImagePreview.Supports(item.Name)?Path.GetExtension(item.Name).TrimStart('.').ToUpperInvariant():Tr("Файл","File");
    string size=isDir?"":item is FileInfo file?SizeLabel(file.Length):"";
    rows.Add(new(item.Name,item.FullName,isDir,isMusic,isDir?"\uE8B7":isMusic?"\uE8D6":"\uE8A5",type,size));
   }
   catch(IOException){}catch(UnauthorizedAccessException){}
  }
  return rows.OrderByDescending(e=>e.IsFolder).ThenBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
 }
 static string SizeLabel(long bytes)=>bytes>=1_000_000?$"{bytes/1_000_000d:0.#} MB":$"{bytes/1000d:0.#} KB";
 internal void ApplyBrowserSearch(bool updateStatus=true)
 {
  string query=browserSearch.Text.Trim();
  var selected=entries.SelectedItems.OfType<BrowserEntry>().Select(x=>x.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
  var visible=query.Length==0?CurrentEntries:CurrentEntries.Where(x=>x.Name.Contains(query,StringComparison.CurrentCultureIgnoreCase)).ToArray();
  entries.ItemsSource=visible;
  foreach(var item in visible)if(selected.Contains(item.Path))entries.SelectedItems.Add(item);
  if(updateStatus)UpdateSearchStatus();
 }
 void UpdateSearchStatus()
 {
  status.Text=browserSearch.Text.Trim().Length==0?Tr("Двойной щелчок — открыть","Double-click to open"):$"{Tr("Найдено", "Found")}: {entries.Items.Count}";
 }
 internal async Task<bool> NavigateAsync(string path,bool remember=true)
 {
  navigation?.Cancel();navigation?.Dispose();navigation=new();var token=navigation.Token;int stamp=++generation;
  try
  {
   path=path.Trim();if(path.Length>0)path=Path.GetFullPath(path);
   status.Text=Tr("Открываю папку…","Opening folder…");
   var result=await Task.Run(()=>Enumerate(path,token),token);
   if(closed || token.IsCancellationRequested || stamp!=generation)return false;
   if(remember && !string.Equals(CurrentFolder,path,StringComparison.OrdinalIgnoreCase))history.Push(CurrentFolder);
   if(!string.Equals(CurrentFolder,path,StringComparison.OrdinalIgnoreCase)){suppressSearch=true;browserSearch.Text="";suppressSearch=false;searchRevision++;}
   CurrentFolder=path;CurrentEntries=result;ApplyBrowserSearch(false);address.Text=path;open.IsEnabled=false;
   if(AppearanceOwner is {} owner){InterfaceMotion.Slide(entries,owner.MotionPreferences,8,210);InterfaceMotion.RevealRows(entries,owner.MotionPreferences);}
   back.IsEnabled=history.Count>0;up.IsEnabled=path.Length>0;RefreshPinButton();
   status.Text=path.Length==0?Tr("Выбери диск или папку слева","Choose a drive or a folder on the left"):result.Length==0?Tr("Папка пуста","This folder is empty"):Tr("Двойной щелчок — открыть","Double-click to open");
   if(browserSearch.Text.Length>0)UpdateSearchStatus();
   if(path.Length>0)changedFolder(path);return true;
  }
  catch(OperationCanceledException){return false;}
  catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
  {if(!closed && stamp==generation)status.Text=Tr("Не удалось открыть папку: ","Could not open folder: ")+ex.Message;return false;}
 }
 internal async Task<bool> BackAsync(){if(history.Count==0)return false;string path=history.Pop();bool ok=await NavigateAsync(path,false);if(!ok && !closed)history.Push(path);back.IsEnabled=history.Count>0;return ok;}
 internal Task<bool> UpAsync(){if(CurrentFolder.Length==0)return Task.FromResult(false);try{return NavigateAsync(Directory.GetParent(CurrentFolder)?.FullName??"");}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){status.Text=ex.Message;return Task.FromResult(false);}}
 internal async Task OpenEntryAsync(BrowserEntry entry)
 {
  if(entry.IsFolder){await NavigateAsync(entry.Path);return;}
  if(entry.IsMusic){status.Text=Tr("Открываю трек…","Opening track…");try{bool played=await play(entry.Path);if(!closed)status.Text=played?Tr("Открыто в D’AIR Pro","Opened in D’AIR Pro"):Tr("Не удалось открыть трек. Проверь сообщение в плеере.","Could not open track. Check the player message.");}catch(Exception ex){App.Log(ex);if(!closed)status.Text=Tr("Не удалось открыть трек: ","Could not open track: ")+ex.Message;}return;}
  try{Process.Start(new ProcessStartInfo(entry.Path){UseShellExecute=true});}
  catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException){status.Text=Tr("Не удалось открыть файл: ","Could not open file: ")+ex.Message;}
 }
 internal Task OpenSelectedAsync()=>entries.SelectedItem is BrowserEntry entry?OpenEntryAsync(entry):Task.CompletedTask;
}

public partial class MainWindow
{
 readonly List<FileBrowserWindow> fileBrowsers=[];string fileBrowserLastFolder="";
 internal void SetBrowserPinnedFolder(string path,bool pinned)
 {
  string normalized;try{normalized=FileBrowserWindow.NormalizePinnedPath(path);}catch(Exception ex) when(ex is ArgumentException or NotSupportedException or PathTooLongException){return;}
  var pins=preferences.BrowserPinnedFolders??=[];int index=pins.FindIndex(x=>string.Equals(x,normalized,StringComparison.OrdinalIgnoreCase));
  if(pinned && index<0)pins.Add(normalized);else if(!pinned && index>=0)pins.RemoveAt(index);else return;
  foreach(var window in fileBrowsers.ToArray())window.RefreshPinnedFolders();saveTimer.Stop();saveTimer.Start();
 }
 void OpenFileBrowser_Click(object sender,RoutedEventArgs e)=>OpenFileBrowser();
 void OpenFileBrowser(string? initialFolder=null)
 {
  string initial=initialFolder??(fileBrowserLastFolder.Length>0?fileBrowserLastFolder:preferences.LibraryMusicFolder);
  if(initialFolder is null && string.IsNullOrWhiteSpace(initial))initial=Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
  var browser=new FileBrowserWindow(initial,ConfiguredLibraryRoots(),PlayBrowserFileAsync,path=>fileBrowserLastFolder=path,folder=>OpenFileBrowser(folder),preferences.BrowserShowCovers,preferences.BrowserCoverSize,(show,size)=>{preferences.BrowserShowCovers=show;preferences.BrowserCoverSize=size;saveTimer.Stop();saveTimer.Start();},()=>preferences.BrowserPinnedFolders??=[],SetBrowserPinnedFolder);
  var previous=fileBrowsers.LastOrDefault(w=>w.IsVisible && w.WindowState==WindowState.Normal);
  if(previous is not null){double offset=fileBrowsers.Count%5==0?-96:24;browser.WindowStartupLocation=WindowStartupLocation.Manual;browser.Left=previous.Left+offset;browser.Top=previous.Top+offset;}
  browser.Closed+=(_,_)=>fileBrowsers.Remove(browser);fileBrowsers.Add(browser);
  try{browser.Show();}catch{fileBrowsers.Remove(browser);throw;}
 }
 internal async Task<bool> PlayBrowserFileAsync(string path)
 {
  Task? play=null;Track? selected=null;List<Track>? previous=null;List<Track>? initial=null;ExplorerOpenPlan? openPlan=null;CancellationTokenSource? request=null;
  await shellOpenGate.WaitAsync();
  try
  {
   if(closing || !File.Exists(path) || !Library.IsSupported(path))return false;
   while(importing && importCompleted is not null)await importCompleted.Task;
   if(closing)return false;
   var plan=openPlan=await ReadExplorerPlanAsync([Path.GetFullPath(path)]);if(closing)return false;
   selected=plan.First.FirstOrDefault(t=>string.Equals(t.ImportPath,path,StringComparison.OrdinalIgnoreCase) || string.Equals(t.Path,path,StringComparison.OrdinalIgnoreCase));
   if(selected is null){StatusText.Text=Localizer.Phrase("Не удалось прочитать трек","Could not read the track");return false;}
   CancelExplorerExpansion();
   var favoriteIds=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var track in plan.First)track.IsFavorite=favoriteIds.Contains(track.Identity);
   previous=queue;initial=queue=plan.First;RefreshQueue();play=StartTrackAsync(selected,false);
   request=explorerExpansion=new();
  }
  finally{shellOpenGate.Release();}
  await play!;
  if(!ReferenceEquals(explorerExpansion,request)||!ReferenceEquals(current,selected)){request?.Dispose();return false;}
  if(!audio.IsPlaying){CancelExplorerExpansion();request!.Dispose();if(ReferenceEquals(queue,initial)){queue=previous!;RefreshQueue();PrepareFollowingTrack();}return false;}
  if(openPlan!.Neighbors.Length>0 && ReferenceEquals(queue,initial))await ExpandExplorerQueueAsync(openPlan,selected!,false,request!);
  else{if(ReferenceEquals(explorerExpansion,request))explorerExpansion=null;request!.Dispose();}
  if(!ReferenceEquals(current,selected))return false;
  PersistQueue();return true;
 }
}

