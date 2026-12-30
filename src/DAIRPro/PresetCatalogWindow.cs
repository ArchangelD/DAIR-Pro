using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using Microsoft.Win32;
namespace DAIRPro;

public sealed record PresetEntry(string Name,EqualizerPreset Preset,string Category,string Description)
{
 public string DisplayName=>Name.Replace("foobar · ","").Replace('_',' ');
 public override string ToString()=>DisplayName;
}
public static class PresetCatalog
{
 public static List<PresetEntry> Entries(Preferences p)
 {
  var all=PresetInventory.Available(p);
  return all.Select(pair=>{var v=pair.Value;string category=PresetInventory.CustomCategory(p,pair.Key)??SignaturePresets.CategoryFor(p,pair.Key)??(v.Source=="AutoEq"?"Наушники":v.Source=="foobar2000"||pair.Key.StartsWith("foobar · ")?"foobar2000":p.EqualizerPresets.ContainsKey(pair.Key)?(string.IsNullOrWhiteSpace(v.Source)?"Свои":"Импортированные"):"Характер звучания");return new PresetEntry(pair.Key,v,category,Describe(pair.Key,v,category));}).OrderBy(e=>e.DisplayName,StringComparer.CurrentCultureIgnoreCase).ToList();
 }
 static string Describe(string name,EqualizerPreset v,string category)
 {
  if(!string.IsNullOrWhiteSpace(v.Description))return v.Description;
  if(Localizer.Language=="en")
  {
   if(v.Mode=="parametric")return $"Saved parametric EQ · {v.ParametricBands.Count(b=>b.Enabled)} active filters.";
   var gains=Equalizer.Normalize(v.Bands);if(gains.All(b=>Math.Abs(b)<.01))return "Flat curve: frequency balance unchanged.";
   string RegionEnglish(int start,int count,string label){double value=gains.Skip(start).Take(count).OrderByDescending(Math.Abs).First();return Math.Abs(value)<.5?label+" unchanged":label+" "+value.ToString("+0.#;-0.#",CultureInfo.InvariantCulture)+" dB";}
   return RegionEnglish(0,5,"Bass")+" · "+RegionEnglish(5,8,"Mids")+" · "+RegionEnglish(13,5,"Treble")+". "+(name.Contains("Q350")?"Q350 listening preference; not a measured room correction.":category=="foobar2000"?"Imported foobar2000 preset.":"Sound character preset.");
  }
  if(v.Mode=="parametric")return $"Сохранённый параметрический EQ · {v.ParametricBands.Count(b=>b.Enabled)} активных фильтров.";
  var values=Equalizer.Normalize(v.Bands);if(values.All(b=>Math.Abs(b)<.01))return "Ровная кривая: частотный баланс без изменений.";
  string Region(int start,int count,string label){var region=values.Skip(start).Take(count).ToArray();double value=region.OrderByDescending(Math.Abs).First();return Math.Abs(value)<.5?label+" без заметных изменений":label+" "+value.ToString("+0.#;-0.#",CultureInfo.InvariantCulture)+" дБ";}
  return Region(0,5,"Бас")+" · "+Region(5,8,"Середина")+" · "+Region(13,5,"Высокие")+". "+(name.Contains("Q350")?"Настройка характера звучания Q350; не измеренная коррекция комнаты.":category=="foobar2000"?"Импортированный пресет foobar2000.":"Настройка характера звучания.");
 }
 public static string Import(Preferences p,string path)
 {
  // Parse everything before changing persisted state.
  var preset=Equalizer.Read(path);string basis=Path.GetFileNameWithoutExtension(path).Replace(" ParametricEQ","",StringComparison.OrdinalIgnoreCase).Trim();if(basis.Length==0)basis="Импортированный пресет";
  if(preset.Source=="AutoEq")basis="AutoEq · "+basis;
  string name=basis;int number=2;var bundled=Equalizer.Bundled();while(p.EqualizerPresets.ContainsKey(name)||bundled.ContainsKey(name))name=basis+$" ({number++})";
  if(string.IsNullOrWhiteSpace(preset.Source))preset.Source="DAIRPro JSON";p.EqualizerPresets[name]=preset.Copy();return name;
 }
}

public sealed partial class PresetCatalogWindow : StudioDialog
{
 readonly Preferences preferences;readonly Action<string,EqualizerPreset> apply;readonly Action save;
 readonly Func<EqualizerPreset>? capture;readonly Action<EqualizerPreset?> preview;readonly Action<string>? deletePreset,restoredPreset;string? auditionName;
 sealed record DeletedPreset(string Name,EqualizerPreset? Own,bool WasHidden,bool Favorite,string? CustomGroup);
 sealed record DeletedBatch(DeletedPreset[] Presets,string? Category,bool WasCustom=false);
 readonly Stack<DeletedBatch> deletedPresets=new();
 static readonly string[] allCategories=[AuthorPresets.Category,"Избранные","Свои",SignaturePresets.HiFi,SignaturePresets.Atmosphere,SignaturePresets.Energy,PresetInventory.Bundled,"Импортированные","foobar2000","Наушники","Характер звучания"];
 bool updatingCategories;
 readonly ListBox category=new(){ItemsSource=Array.Empty<string>(),Background=Brushes.Transparent,BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
 readonly TextBox search=new(){Height=36,Background=Brushes.Transparent,BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,ToolTip=Localizer.Phrase("Поиск по всем пресетам","Search all presets")};
 readonly ListBox list=new(){Background=Brushes.Transparent,BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
 readonly TextBlock title=new(){FontSize=23,TextWrapping=TextWrapping.Wrap},description=new(){TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=Brushes.LightGray},details=new(){FontSize=11,Foreground=Brushes.DarkGray,TextWrapping=TextWrapping.Wrap},message=new(){FontSize=11,TextWrapping=TextWrapping.Wrap};
 readonly Button favorite=new(){Padding=new Thickness(10,7,10,7),Background=new SolidColorBrush(Color.FromRgb(39,41,45))},applyButton=new(){Content=Localizer.T("Сохранить выбор"),Padding=new Thickness(18,9,18,9),Background=new SolidColorBrush(Color.FromRgb(52,56,63)),ToolTip=Localizer.T("Использовать выбранный пресет после закрытия каталога и следующего запуска")};
 readonly Button undoButton=new(){Content=Localizer.Phrase("Отменить удаление (Ctrl+Z)","Undo deletion (Ctrl+Z)"),Padding=new Thickness(10,7,10,7),Margin=new Thickness(10,0,0,0),IsEnabled=false};
 readonly Button exportButton=new(){Content=Localizer.Phrase("Экспорт…","Export…")},renameButton=new(){Content=Localizer.Phrase("Переименовать…","Rename…")},moveButton=new(){Content=Localizer.Phrase("В категорию…","Move to category…")};readonly PresetCurve curve=new(){Height=180,Margin=new Thickness(0,14,0,12)};
 PresetEntry? selected;bool filtering;
 public PresetCatalogWindow(Preferences p,Action<string,EqualizerPreset> apply,Action save,string initial="Все",Action<EqualizerPreset?>? preview=null,Action<string>? deletePreset=null,Action<string>? restoredPreset=null,Func<EqualizerPreset>? capture=null)
 {
  preferences=p;this.capture=capture;p.CustomEqualizerCategories??=[];p.EqualizerPresetCategories??=[];this.apply=apply;this.save=save;this.deletePreset=deletePreset;this.restoredPreset=restoredPreset;this.preview=preview??(_=>{});p.FavoriteEqualizerPresets??=[];
  var categoryText=new FrameworkElementFactory(typeof(TextBlock));categoryText.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding{Converter=new InterfaceTextConverter()});categoryText.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);var categoryRow=new FrameworkElementFactory(typeof(DockPanel));var categoryDelete=new FrameworkElementFactory(typeof(Button));categoryDelete.SetValue(DockPanel.DockProperty,Dock.Right);categoryDelete.SetValue(Button.ContentProperty,"\uE74D");categoryDelete.SetValue(Button.FontFamilyProperty,new FontFamily("Segoe MDL2 Assets"));categoryDelete.SetValue(Button.FontSizeProperty,12d);categoryDelete.SetValue(Button.WidthProperty,28d);categoryDelete.SetValue(Button.HeightProperty,28d);categoryDelete.SetValue(Button.PaddingProperty,new Thickness(0));categoryDelete.SetValue(Button.BackgroundProperty,Brushes.Transparent);categoryDelete.SetValue(Button.BorderThicknessProperty,new Thickness(0));categoryDelete.SetValue(Button.ToolTipProperty,Localizer.Phrase("Удалить категорию и её пресеты","Delete category and its presets"));categoryDelete.SetBinding(Button.TagProperty,new System.Windows.Data.Binding());var trashStyle=new Style(typeof(Button),(Style)FindResource("IconButton"));var favoritesTrigger=new DataTrigger{Binding=new System.Windows.Data.Binding(),Value="Избранные"};favoritesTrigger.Setters.Add(new Setter(Button.VisibilityProperty,Visibility.Collapsed));trashStyle.Triggers.Add(favoritesTrigger);categoryDelete.SetValue(Button.StyleProperty,trashStyle);categoryRow.AppendChild(categoryDelete);categoryText.SetValue(TextBlock.VerticalAlignmentProperty,VerticalAlignment.Center);categoryText.SetValue(TextBlock.MarginProperty,new Thickness(0,0,5,0));categoryRow.AppendChild(categoryText);category.ItemTemplate=new DataTemplate{VisualTree=categoryRow};
  category.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,e)=>{if(e.OriginalSource is Button{Tag:string group}){e.Handled=true;DeleteCategory(group);}}));var catStyle=new Style(typeof(ListBoxItem),(Style)FindResource("SettingsProfileItem"));catStyle.Setters.Add(new Setter(ListBoxItem.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));category.ItemContainerStyle=catStyle;category.SizeChanged+=(_,_)=>{double w=Math.Max(0,category.ActualWidth-22);foreach(var item in category.Items)if(category.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem row)row.MaxWidth=w;};category.ItemContainerGenerator.StatusChanged+=(_,_)=>{if(category.ItemContainerGenerator.Status==System.Windows.Controls.Primitives.GeneratorStatus.ContainersGenerated&&category.ActualWidth>22)foreach(var item in category.Items)if(category.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem row)row.MaxWidth=category.ActualWidth-22;};ScrollViewer.SetHorizontalScrollBarVisibility(category,ScrollBarVisibility.Disabled);ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
  Title=Localizer.T("Каталог пресетов — D’AIR Pro");Width=1120;Height=700;MinWidth=720;MinHeight=570;
  var root=new Grid{Background=(Brush)FindResource("Bg")};Content=new Border{Background=(Brush)FindResource("Bg"),Padding=new Thickness(24),Child=root};root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});root.RowDefinitions.Add(new(){Height=GridLength.Auto});
  root.Children.Add(new TextBlock{Text=Localizer.T("Каталог пресетов"),FontSize=26,Margin=new Thickness(0,0,0,18)});
  var bar=new Grid{Margin=new Thickness(0,0,0,16)};bar.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});bar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});Grid.SetRow(bar,1);root.Children.Add(bar);var searchField=new Grid{MaxWidth=440,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,0,12,0)};searchField.MinWidth=145;bar.Children.Add(searchField);searchField.Children.Add(search);var searchHint=new TextBlock{Text=Localizer.Phrase("Поиск по всем пресетам","Search all presets"),Foreground=(Brush)FindResource("Muted"),Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};searchField.Children.Add(searchHint);search.TextChanged+=(_,_)=>searchHint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
  var import=new Button{Content=Localizer.T("Импорт…"),Padding=new Thickness(12,7,12,7),ToolTip=Localizer.T("AutoEq ParametricEQ.txt, foobar2000 .feq или D’AIR Pro .json")};var toolbar=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,MaxWidth=390};Grid.SetColumn(toolbar,1);bar.Children.Add(toolbar);toolbar.Children.Add(import);import.Click+=(_,_)=>ImportFile();toolbar.Children.Add(exportButton);exportButton.Click+=(_,_)=>ExportFile();var addCategory=new Button{Content=Localizer.Phrase("+ Категория","+ Category")};toolbar.Children.Add(addCategory);addCategory.Click+=(_,_)=>{if(PromptName(Localizer.Phrase("Новая категория","New category"),"") is {} name)CreateCategory(name);};
  var addPreset=new Button{Content=Localizer.Phrase("+ Пресет","+ Preset"),ToolTip=Localizer.Phrase("Сохранить текущие настройки EQ в новом пресете","Save current EQ as a new preset")};toolbar.Children.Add(addPreset);addPreset.Click+=(_,_)=>{if(PromptName(Localizer.Phrase("Новый пресет из текущего EQ","New preset from current EQ"),"") is {} name)CreatePreset(name);};
  var body=new Grid();Grid.SetRow(body,2);root.Children.Add(body);body.ColumnDefinitions.Add(new(){Width=new GridLength(.82,GridUnitType.Star),MinWidth=150});body.ColumnDefinitions.Add(new(){Width=new GridLength(10)});body.ColumnDefinitions.Add(new(){Width=new GridLength(1.05,GridUnitType.Star),MinWidth=205});body.ColumnDefinitions.Add(new(){Width=new GridLength(10)});body.ColumnDefinitions.Add(new(){Width=new GridLength(2.5,GridUnitType.Star),MinWidth=275});
  AddDivider(1);AddDivider(3);
  void AddDivider(int column)
  {
   var divider=new GridSplitter{Width=10,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext,Background=Brushes.Transparent,ShowsPreview=false,Cursor=Cursors.SizeWE,ToolTip=Localizer.Phrase("Перетащи, чтобы изменить ширину","Drag to resize")};
   var hit=new FrameworkElementFactory(typeof(Border));hit.SetValue(Border.BackgroundProperty,Brushes.Transparent);
   var line=new FrameworkElementFactory(typeof(Border));line.SetValue(Border.WidthProperty,1d);line.SetValue(Border.HorizontalAlignmentProperty,HorizontalAlignment.Center);line.SetValue(Border.BackgroundProperty,(Brush)FindResource("Line"));hit.AppendChild(line);
   divider.Template=new ControlTemplate(typeof(GridSplitter)){VisualTree=hit};Grid.SetColumn(divider,column);body.Children.Add(divider);
  }
  body.SizeChanged+=(_,_)=>curve.Height=Math.Clamp(body.ActualHeight*.45,180,360);
  body.Children.Add(new Border{Padding=new Thickness(0,0,4,0),Child=category});var listPanel=new Border{Padding=new Thickness(4,0,4,0),Child=list};Grid.SetColumn(listPanel,2);body.Children.Add(listPanel);
  var content=new StackPanel{Margin=new Thickness(12,0,0,0)};var scroll=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};Grid.SetColumn(scroll,4);body.Children.Add(scroll);
  content.Children.Add(title);description.Margin=new Thickness(0,10,0,0);content.Children.Add(description);content.Children.Add(curve);content.Children.Add(new TextBlock{Text=Localizer.T("Кривая EQ · 48 кГц · без предусиления и автозапаса"),FontSize=10,Foreground=(Brush)FindResource("Muted"),TextWrapping=TextWrapping.Wrap});details.Margin=new Thickness(0,10,0,16);content.Children.Add(details);renameButton.Click+=(_,_)=>{if(selected is {} e&&PromptName(Localizer.Phrase("Переименовать пресет","Rename preset"),e.Name) is {} name)RenamePreset(e.Name,name);};moveButton.Click+=(_,_)=>ShowMoveMenu();
  var footer=new StackPanel{Margin=new Thickness(0,14,0,0)};Grid.SetRow(footer,3);root.Children.Add(footer);
  var actions=new WrapPanel{Orientation=Orientation.Horizontal};actions.Children.Add(applyButton);favorite.Margin=new Thickness(10,0,0,0);actions.Children.Add(favorite);actions.Children.Add(renameButton);actions.Children.Add(moveButton);actions.Children.Add(undoButton);undoButton.Click+=(_,_)=>UndoDeletedPreset();
  CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo,(_,e)=>{UndoDeletedPreset();e.Handled=true;},(_,e)=>{e.CanExecute=deletedPresets.Count>0;e.Handled=e.CanExecute;}));
  PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Z&&Keyboard.Modifiers==ModifierKeys.Control&&deletedPresets.Count>0){e.Handled=true;UndoDeletedPreset();}};footer.Children.Add(actions);message.Margin=new Thickness(0,8,0,0);footer.Children.Add(message);
  var help=new TextBlock{Text=Localizer.T("Нажми на пресет, чтобы сразу послушать. «Сохранить выбор» закрепляет настройки. Закрытие без сохранения возвращает прежний EQ."),FontSize=11,Foreground=(Brush)FindResource("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0)};footer.Children.Add(help);
  category.SelectionChanged+=(_,_)=>{if(updatingCategories)return;if(search.Text.Length>0)search.Clear();else Refresh();};category.PreviewMouseLeftButtonDown+=(_,_)=>{if(search.Text.Length>0)search.Clear();};search.TextChanged+=(_,_)=>Refresh();list.SelectionChanged+=(_,_)=>{ShowSelection();if(!filtering)PreviewSelected();};
  list.PreviewMouseLeftButtonUp+=(_,e)=>{if(e.OriginalSource is not DependencyObject item)return;while(item is not null && item is not ListBoxItem){if(item is Button)return;item=item is Visual?VisualTreeHelper.GetParent(item):LogicalTreeHelper.GetParent(item);}if(item is ListBoxItem row && row==list.SelectedItem)PreviewSelected();};
  list.Loaded+=(_,_)=>{if(list.SelectedItem is not null)list.ScrollIntoView(list.SelectedItem);};
  applyButton.Click+=(_,_)=>ApplySelected();favorite.Click+=(_,_)=>ToggleFavorite();UpdateCategories();ChangeCategory(initial);Refresh(p.EqualizerPresetName);
  Closed+=(_,_)=>{deletedPresets.Clear();this.preview(null);};
 }
 bool InCategory(PresetEntry e,string? group)=>group!="Избранные"&&group!="Все"&&group!=null&&PresetInventory.CustomCategory(preferences,e.Name) is {} custom?group==custom:group switch
 {
  "Избранные"=>preferences.FavoriteEqualizerPresets.Contains(e.Name),
  "Мои" or "Свои"=>PresetInventory.Origin(preferences,e.Name)==PresetInventory.Own,
  PresetInventory.Bundled=>PresetInventory.Origin(preferences,e.Name)==PresetInventory.Bundled&&SignaturePresets.CategoryFor(preferences,e.Name) is null,
  PresetInventory.Imported=>PresetInventory.Origin(preferences,e.Name)==PresetInventory.Imported,
  "Все" or null=>true,
  var c=>e.Category==c
 };
 void UpdateCategories(string? prefer=null)
 {
  var entries=PresetCatalog.Entries(preferences);var visible=allCategories.Where(g=>g=="Избранные"||entries.Any(e=>InCategory(e,g))).Concat(preferences.CustomEqualizerCategories).Distinct().ToArray();
  string? old=prefer??category.SelectedItem as string;
  updatingCategories=true;
  if(!category.Items.Cast<string>().SequenceEqual(visible))category.ItemsSource=visible;
  category.SelectedItem=visible.Contains(old??"")?old:visible.FirstOrDefault(g=>g!="Избранные")??"Избранные";
  updatingCategories=false;
 }
 internal void ChangeCategory(string value)
 {
  if(value=="Все")value=CategoryFor(preferences.EqualizerPresetName);else if(value=="Мои")value="Свои";
  if(value!=category.SelectedItem as string){UpdateCategories(value);search.Clear();Refresh();}
 }
 string CategoryFor(string? name){var entry=PresetCatalog.Entries(preferences).FirstOrDefault(e=>e.Name==name);return entry?.Category??(preferences.EqualizerPresets.Any(v=>string.IsNullOrWhiteSpace(v.Value.Source))?"Свои":PresetInventory.Bundled);}
 internal void Refresh(string? prefer=null)
 {
  string? previous=prefer??selected?.Name;filtering=true;list.Items.Clear();var entries=PresetCatalog.Entries(preferences).Where(e=>!string.IsNullOrWhiteSpace(search.Text)||InCategory(e,category.SelectedItem as string)).Where(e=>PresetInventory.Search(e.DisplayName+" "+e.Name+" "+PresetInventory.DisplayName(preferences,e.Name)+" "+e.Category+" "+e.Description,search.Text.Trim()));
  foreach(var entry in entries){string display=DisplayName(entry);var origin=SignaturePresets.CategoryFor(preferences,entry.Name)??PresetInventory.Origin(preferences,entry.Name);var row=new DockPanel{Margin=new Thickness(4,5,4,5),LastChildFill=true,ClipToBounds=true};var trash=new Button{Content="\uE74D",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=14,Width=32,MinWidth=32,Height=32,Padding=new Thickness(0),VerticalAlignment=VerticalAlignment.Center,ToolTip=Localizer.Phrase("Удалить пресет (Ctrl+Z — отменить)","Delete preset (Ctrl+Z — undo)"),Tag=entry.Name};System.Windows.Automation.AutomationProperties.SetName(trash,Localizer.Phrase("Удалить пресет ","Delete preset ")+display);DockPanel.SetDock(trash,Dock.Right);row.Children.Add(trash);trash.Click+=(_,e)=>{e.Handled=true;DeleteNamedPreset(entry.Name);};var labels=new StackPanel{Margin=new Thickness(0,2,6,2)};labels.Children.Add(new TextBlock{Text=(preferences.FavoriteEqualizerPresets.Contains(entry.Name)?"★  ":"")+display,FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis});labels.Children.Add(new TextBlock{Text=Localizer.T(origin)+(origin==entry.Category?"":" · "+Localizer.T(entry.Category)),FontSize=10,Foreground=(Brush)FindResource("Muted"),Margin=new Thickness(0,3,0,0),TextTrimming=TextTrimming.CharacterEllipsis});row.Children.Add(labels);list.Items.Add(new ListBoxItem{Tag=entry,Content=row,ToolTip=display});}
  list.SelectedItem=list.Items.Cast<ListBoxItem>().FirstOrDefault(i=>((PresetEntry)i.Tag).Name==previous)??list.Items.Cast<ListBoxItem>().FirstOrDefault();if(list.SelectedItem is not null)list.ScrollIntoView(list.SelectedItem);filtering=false;ShowSelection();
 }
 void ShowSelection()
 {
  if(filtering)return;selected=(list.SelectedItem as ListBoxItem)?.Tag as PresetEntry;title.Text=selected is null?Localizer.Phrase("Пресетов пока нет","No presets yet"):DisplayName(selected);description.Text=selected?.Description??Localizer.Phrase("Импортируй свой пресет или выбери другую категорию.","Import a preset or choose another category.");curve.Preset=selected?.Preset;curve.InvalidateVisual();applyButton.IsEnabled=favorite.IsEnabled=selected is not null;undoButton.IsEnabled=deletedPresets.Count>0;exportButton.IsEnabled=moveButton.IsEnabled=selected is not null;renameButton.IsEnabled=selected is not null&&preferences.EqualizerPresets.ContainsKey(selected.Name);
  favorite.Content=selected is not null && preferences.FavoriteEqualizerPresets.Contains(selected.Name)?Localizer.Phrase("★ Избранный","★ Favorite"):Localizer.Phrase("☆ В избранные","☆ Add to favorites");
  details.Text=selected is null?"":Localizer.Language=="en"?$"{Localizer.T(selected.Category)} · {(selected.Preset.Mode=="parametric"?selected.Preset.ParametricBands.Count+" filters":"18 bands")}\nPreamp {selected.Preset.Preamp:0.0} dB · auto headroom {(selected.Preset.AutoHeadroom?"on":"off")}":$"{selected.Category} · {(selected.Preset.Mode=="parametric"?selected.Preset.ParametricBands.Count+" фильтров":"18 полос")}\nПредусиление {selected.Preset.Preamp:0.0} дБ · автозапас {(selected.Preset.AutoHeadroom?"включён":"выключен")}";message.Text=auditionName is null?"":Localizer.T("Прослушивание: ")+PresetInventory.DisplayName(preferences,auditionName).Replace("foobar · ","")+Localizer.Phrase(" · выбор ещё не сохранён"," · selection not yet saved");
 }
 string DisplayName(PresetEntry entry)=>PresetInventory.DisplayName(preferences,entry.Name).Replace("foobar · ","").Replace('_',' ');
 internal void PreviewSelected(){if(selected is null||auditionName==selected.Name)return;preview(selected.Preset.Copy());auditionName=selected.Name;message.Text=Localizer.T("Прослушивание: ")+DisplayName(selected)+Localizer.Phrase(" · выбор ещё не сохранён"," · selection not yet saved");}
 internal void ApplySelected(){if(selected is null)return;apply(selected.Name,selected.Preset.Copy());preview(null);auditionName=null;save();message.Text=Localizer.T("Сохранён: ")+DisplayName(selected)+Localizer.Phrase(" · будет использоваться дальше"," · will be used from now on");}
 internal Button TrashForTest(string name){var row=list.Items.Cast<ListBoxItem>().Single(i=>((PresetEntry)i.Tag).Name==name);list.ScrollIntoView(row);return ((DockPanel)row.Content).Children.OfType<Button>().Single();}
 internal void DeleteSelectedPreset(){if(selected is not null)DeleteNamedPreset(selected.Name);}
 DeletedPreset? DeleteOne(string name)
 {
  if(!PresetInventory.Available(preferences).ContainsKey(name))return null;
  var deleted=new DeletedPreset(name,preferences.EqualizerPresets.TryGetValue(name,out var own)?own.Copy():null,preferences.HiddenEqualizerPresets.Contains(name),preferences.FavoriteEqualizerPresets.Contains(name),PresetInventory.CustomCategory(preferences,name));
  if(deletePreset is not null)deletePreset(name);else if(PresetInventory.Delete(preferences,name))save();
  return PresetInventory.Available(preferences).ContainsKey(name)?null:deleted;
 }
 internal void DeleteNamedPreset(string name)
 {
  preview(null);auditionName=null;
  var deleted=DeleteOne(name);if(deleted is null)return;
  deletedPresets.Push(new([deleted],null));UpdateCategories();Refresh();message.Text=Localizer.Phrase("Пресет удалён: ","Preset deleted: ")+name+Localizer.Phrase(" · Ctrl+Z — отменить"," · Ctrl+Z — undo");CommandManager.InvalidateRequerySuggested();
 }
 internal void DeleteCategory(string group,Func<string,int,bool>? confirm=null)
 {
  // Favorites is a view, not a source; never bulk-delete the actual presets through it.
  bool custom=preferences.CustomEqualizerCategories.Contains(group);if(group=="Избранные"||(!custom&&!allCategories.Contains(group)))return;
  var names=PresetCatalog.Entries(preferences).Where(e=>InCategory(e,group)).Select(e=>e.Name).ToArray();
  if(names.Length==0&&!custom)return;
  bool accepted=confirm?.Invoke(group,names.Length)??(MessageBox.Show(this,Localizer.Phrase($"Удалить категорию «{group}» вместе с {names.Length} пресетами? Встроенные будут скрыты, свои/импортированные удалены из каталога. Ctrl+Z восстановит всю группу до закрытия окна.",$"Delete category \"{group}\" and its {names.Length} presets? Built-in presets will be hidden; personal/imported presets removed from the catalog. Ctrl+Z restores the group until this window is closed."),Localizer.Phrase("Удаление категории","Delete category"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes);
  if(!accepted)return;
  preview(null);auditionName=null;var removed=new List<DeletedPreset>();
  foreach(var name in names)if(DeleteOne(name) is {} item)removed.Add(item);
  if(custom)preferences.CustomEqualizerCategories.Remove(group);if(removed.Count==0&&!custom)return;save();
  deletedPresets.Push(new(removed.ToArray(),group,custom));UpdateCategories();Refresh();
  message.Text=Localizer.Phrase($"Удалено пресетов: {removed.Count} · Ctrl+Z — вернуть группу",$"Deleted presets: {removed.Count} · Ctrl+Z restores the group");CommandManager.InvalidateRequerySuggested();
 }
 internal void UndoDeletedPreset()
 {
  if(!deletedPresets.TryPeek(out var batch))return;
  if(batch.Presets.Any(d=>preferences.EqualizerPresets.ContainsKey(d.Name))){message.Text=Localizer.Phrase("Один из пресетов уже существует. Отмена не выполнена.","A preset already exists. Deletion was not undone.");return;}
  deletedPresets.Pop();if(batch.WasCustom&&batch.Category is {} group&&!preferences.CustomEqualizerCategories.Contains(group))preferences.CustomEqualizerCategories.Add(group);
  foreach(var deleted in batch.Presets)
  {
   if(deleted.Own is not null)preferences.EqualizerPresets[deleted.Name]=deleted.Own.Copy();
   PresetInventory.AssignCategory(preferences,deleted.Name,deleted.CustomGroup);if(!deleted.WasHidden)preferences.HiddenEqualizerPresets.RemoveAll(name=>name==deleted.Name);
   if(deleted.Favorite&&!preferences.FavoriteEqualizerPresets.Contains(deleted.Name))preferences.FavoriteEqualizerPresets.Add(deleted.Name);
  }
  foreach(var deleted in batch.Presets)restoredPreset?.Invoke(deleted.Name);
  save();UpdateCategories(batch.Category);Refresh(batch.Presets.FirstOrDefault()?.Name);
  message.Text=Localizer.Phrase("Удаление отменено: ","Deletion undone: ")+(batch.Category??batch.Presets[0].Name);CommandManager.InvalidateRequerySuggested();
 }
 internal void ToggleFavorite(){if(selected is null)return;string name=selected.Name;if(!preferences.FavoriteEqualizerPresets.Remove(name))preferences.FavoriteEqualizerPresets.Add(name);save();Refresh(name);}
 internal string ImportPath(string path){string name=PresetCatalog.Import(preferences,path);if(category.SelectedItem is string group&&PresetInventory.CanAssignCategory(preferences,group))PresetInventory.AssignCategory(preferences,name,group);restoredPreset?.Invoke(name);save();search.Clear();UpdateCategories(CategoryFor(name));Refresh(name);PreviewSelected();return name;}
 string? PromptName(string caption,string value)
 {
  var dialog=new StudioDialog{Owner=this,Title=caption,Width=420,Height=205,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner};var panel=new StackPanel{Margin=new Thickness(22)};dialog.Content=panel;panel.Children.Add(new TextBlock{Text=caption,FontSize=18,Margin=new Thickness(0,0,0,12)});var input=new TextBox{Text=value,MaxLength=100,Height=33};panel.Children.Add(input);var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,15,0,0)};var ok=new Button{Content=Localizer.Phrase("Сохранить","Save"),IsDefault=true};var cancel=new Button{Content=Localizer.Phrase("Отмена","Cancel"),IsCancel=true};buttons.Children.Add(ok);buttons.Children.Add(cancel);panel.Children.Add(buttons);ok.Click+=(_,_)=>dialog.DialogResult=true;dialog.Loaded+=(_,_)=>{input.Focus();input.SelectAll();};return dialog.ShowDialog()==true?input.Text.Trim():null;
 }
 bool ValidPresetName(string name)=>!string.IsNullOrWhiteSpace(name)&&name.Length<=100&&!preferences.EqualizerPresets.Keys.Concat(Equalizer.Bundled().Keys).Contains(name,StringComparer.OrdinalIgnoreCase);
 internal bool CreateCategory(string name)
 {
  name=name.Trim();if(name.Length==0||name.Length>64||allCategories.Concat(preferences.CustomEqualizerCategories).Concat(new[]{"Все","Мои"}).Contains(name,StringComparer.OrdinalIgnoreCase)){message.Text=Localizer.Phrase("Выбери другое название категории.","Choose another category name.");return false;}
  preferences.CustomEqualizerCategories.Add(name);search.Clear();save();UpdateCategories(name);Refresh();return true;
 }
 internal bool MovePreset(string name,string? group)
 {
  if(!PresetInventory.Available(preferences).ContainsKey(name)||(group is not null&&!PresetInventory.CanAssignCategory(preferences,group)))return false;
  PresetInventory.AssignCategory(preferences,name,group);restoredPreset?.Invoke(name);save();search.Clear();UpdateCategories(group??CategoryFor(name));Refresh(name);return true;
 }
 void ShowMoveMenu()
 {
  if(selected is not {} e)return;var menu=new ContextMenu();void Add(string label,string? group){var item=new MenuItem{Header=label};item.Click+=(_,_)=>MovePreset(e.Name,group);menu.Items.Add(item);}
  foreach(var group in new[]{AuthorPresets.Category}.Concat(preferences.CustomEqualizerCategories).Distinct())Add(Localizer.T(group),group);Add(Localizer.Phrase("Вернуть в исходную категорию","Return to original category"),null);menu.PlacementTarget=moveButton;menu.IsOpen=true;
 }
 internal bool CreatePreset(string name)
 {
  name=name.Trim();if(!ValidPresetName(name)){message.Text=Localizer.Phrase("Выбери уникальное название пресета.","Choose a unique preset name.");return false;}
  var value=(capture?.Invoke()??selected?.Preset??new EqualizerPreset()).Copy();value.Source="";value.Description="";preferences.EqualizerPresets[name]=value;var group=category.SelectedItem as string;if(group is not null&&PresetInventory.CanAssignCategory(preferences,group))PresetInventory.AssignCategory(preferences,name,group);restoredPreset?.Invoke(name);save();search.Clear();UpdateCategories(CategoryFor(name));Refresh(name);return true;
 }
 internal bool RenamePreset(string old,string name)
 {
  name=name.Trim();if(old==name)return true;if(!preferences.EqualizerPresets.TryGetValue(old,out var preset)||!ValidPresetName(name)){message.Text=Localizer.Phrase("Нельзя переименовать встроенный пресет или использовать занятое имя.","Built-in presets cannot be renamed; choose a unique name.");return false;}
  var group=PresetInventory.CustomCategory(preferences,old);preferences.EqualizerPresets.Remove(old);preferences.EqualizerPresets[name]=preset;PresetInventory.AssignCategory(preferences,old,null);PresetInventory.AssignCategory(preferences,name,group);if(preferences.FavoriteEqualizerPresets.Remove(old))preferences.FavoriteEqualizerPresets.Add(name);if(preferences.EqualizerPresetName==old)preferences.EqualizerPresetName=name;foreach(var profile in preferences.DeviceProfiles.Concat(preferences.OutputMemories.Values))if(profile.PresetName==old)profile.PresetName=name;if(auditionName==old)auditionName=name;restoredPreset?.Invoke(name);save();search.Clear();UpdateCategories(CategoryFor(name));Refresh(name);return true;
 }
 internal void ExportPath(string path){if(selected is {} e)Equalizer.Write(path,e.Preset);}
 void ExportFile()
 {
  if(selected is not {} e)return;string filename=string.Concat(e.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));var dialog=new SaveFileDialog{Title=Localizer.Phrase("Экспорт пресета","Export preset"),Filter="D’AIR Pro JSON|*.json",FileName=filename,AddExtension=true,DefaultExt=".json"};if(dialog.ShowDialog(this)!=true)return;try{ExportPath(dialog.FileName);message.Text=Localizer.Phrase("Пресет экспортирован.","Preset exported.");}catch(Exception ex){message.Text=ex.Message;}
 }
 void ImportFile(){var dialog=new OpenFileDialog{Title=Localizer.T("Импорт пресета"),Filter="Пресеты EQ|*.txt;*.feq;*.json|AutoEq ParametricEQ|*.txt|foobar2000 FEQ|*.feq|D’AIR Pro JSON|*.json"};if(dialog.ShowDialog(this)!=true)return;try{ImportPath(dialog.FileName);}catch(Exception ex){message.Text=Localizer.T("Не удалось импортировать: ")+ex.Message;}}
}

internal sealed class PresetCurve : FrameworkElement
{
 EqualizerPreset? preset;double[]? response;internal EqualizerPreset? Preset{get=>preset;set{if(ReferenceEquals(preset,value))return;preset=value;response=null;InvalidateVisual();}}
 protected override void OnRender(DrawingContext dc)
 {
  base.OnRender(dc);double width=ActualWidth,height=ActualHeight;if(width<70||height<70)return;var area=new Rect(35,8,width-45,height-34);
  double X(double f)=>area.Left+Math.Log(f/20)/Math.Log(1000)*area.Width;double Y(double db)=>area.Top+(20-db)/40*area.Height;
  void Label(string text,double x,double y){dc.DrawText(new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),10,Brushes.Gray,VisualTreeHelper.GetDpi(this).PixelsPerDip),new Point(x,y));}
  foreach(double f in new[]{20d,100,1000,10000,20000}){dc.DrawLine(new Pen(Brushes.DimGray,.4),new Point(X(f),area.Top),new Point(X(f),area.Bottom));Label(f<1000?f.ToString("0"):f/1000+"k",Math.Min(X(f)-7,width-25),area.Bottom+5);}
  foreach(int db in new[]{-20,-10,0,10,20}){dc.DrawLine(new Pen(db==0?Brushes.Gray:Brushes.DimGray,db==0?.8:.4),new Point(area.Left,Y(db)),new Point(area.Right,Y(db)));Label(db.ToString("+0;-0;0"),3,Y(db)-7);}
  if(Preset is null)return;
  var values=response??=EqualizerResponse.Curve(Preset.Copy(),256);
  var geometry=new StreamGeometry();using(var context=geometry.Open()){for(int i=0;i<256;i++){double f=20*Math.Pow(1000,i/255d),db=values[i];var point=new Point(X(f),Y(Math.Clamp(db,-20,20)));if(i==0)context.BeginFigure(point,false,false);else context.LineTo(point,true,false);}}
  geometry.Freeze();dc.DrawGeometry(null,new Pen(new SolidColorBrush(Color.FromRgb(222,227,233)),2),geometry);
 }
}
