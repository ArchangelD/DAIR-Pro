using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
namespace DAIRPro;

internal sealed partial class ArtworkWindow:StudioDialog
{
 readonly Track track;readonly bool forAlbum;readonly ArtworkSearch service;readonly Func<ArtworkImage,Action<string>,CancellationToken,Task> save;
 readonly TextBox artist=new(),album=new();
 internal readonly ComboBox ProviderChoice=new();readonly Button sourceLink=new(){IsEnabled=false};ArtworkCandidate? chosenCandidate;string lookupStatus="";readonly Button searchButton=new(){Content=Localizer.T("Найти обложки")},localButton=new(){Content=Localizer.T("Выбрать файл…")};
 internal Button SearchButton=>searchButton;
 internal readonly Button SaveButton=new(){Content=Localizer.T("Встроить в музыкальный файл"),IsEnabled=false};
 internal readonly ListBox Results=new(){DisplayMemberPath=nameof(ArtworkCandidate.Label),BorderThickness=new(0),Background=Brushes.Transparent};
 internal readonly Image Preview=new(){Stretch=Stretch.Uniform};
 internal readonly TextBlock Status=new(){TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new(0,8,0,0)};
 readonly StackPanel sourceStatuses=new(){Name="ArtworkSourceStatuses"};readonly ScrollViewer sourceStatusScroll=new(){Name="ArtworkSourceStatusScroll",Visibility=Visibility.Collapsed,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
 readonly Button cancelWrite=new(){Visibility=Visibility.Collapsed};
 readonly TextBlock imageDetails=new(){FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new(0,8,0,0)};
 readonly ProgressBar progress=new(){Height=3,IsIndeterminate=true,Visibility=Visibility.Collapsed,Margin=new(0,10,0,0)};
 CancellationTokenSource? request,writing;bool saving,pendingClose,suppressSelection,searching;int requestVersion;internal ArtworkImage? ChosenImage{get;private set;}
 internal ArtworkWindow(Track track,bool online,Func<ArtworkImage,Action<string>,CancellationToken,Task> save,ArtworkSearch? service=null,bool automatic=true,string? albumScope=null)
 {
  RoundedArtwork.SetRadius(Preview,8);forAlbum=albumScope!=null;this.track=track;this.save=save;this.service=service??new();Title=Localizer.T("Обложка трека — D’AIR Pro");if(forAlbum){Title=Localizer.Phrase("Обложка альбома — D’AIR Pro","Album artwork — D’AIR Pro");SaveButton.Content=Localizer.Phrase("Встроить в альбом…","Embed in album…");}Width=680;Height=660;MinWidth=620;MinHeight=620;MaxHeight=Math.Max(MinHeight,SystemParameters.WorkArea.Height*.96);
  var root=new DockPanel{Margin=new(22)};Content=root;
  var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);var heading=new TextBlock{Name="ArtworkTitleHeading",Text=albumScope??track.Title,FontSize=21,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.None,ToolTip=albumScope??track.Title};
  top.Children.Add(new ScrollViewer{Name="ArtworkTitleViewport",Content=heading,MaxHeight=150,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=Brushes.Transparent,BorderThickness=new(0)});
  root.SizeChanged+=(_,e)=>heading.FontSize=e.NewSize.Width>0&&e.NewSize.Width<700?18:21;
  top.Children.Add(new TextBlock{Text=forAlbum?Localizer.Phrase("Только выбранное издание. Выберите изображение; перед записью будет показано количество файлов и режим замены.","Only the selected edition. Choose an image; the file count and replacement mode will be confirmed before writing."):online && track.CuePath!=null?"Фрагмент CUE: встраивание онлайн-обложки в общий файл недоступно.":track.CuePath is null?"Обложка будет записана внутрь файла: "+Path.GetFileName(track.Path):"CUE: обложка запишется в общий аудиофайл и будет общей для всех его фрагментов.",FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new(0,5,0,12)});
  var fields=new Grid();fields.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});fields.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});fields.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  artist.Text=track.AlbumArtist.Length>0?track.AlbumArtist:track.Artist=="Неизвестный исполнитель"?"":track.Artist;album.Text=ArtworkSearch.AlbumTitle(artist.Text,track.Album.Length>0?AlbumVersions.BaseTitle(track.Album):track.Title);
  foreach(var (label,box,index) in new[]{("Исполнитель",artist,0),("Альбом / сингл",album,1)}){var panel=new StackPanel{Margin=new(0,0,10,0)};panel.Children.Add(new TextBlock{Text=label,FontSize=10,Margin=new(0,0,0,4)});box.MinWidth=100;System.Windows.Automation.AutomationProperties.SetName(box,label);if(!SystemParameters.HighContrast){box.Background=Brushes.Transparent;box.BorderBrush=Brushes.Transparent;box.BorderThickness=new(0);box.Padding=new(0,7,0,7);box.MinHeight=32;box.FocusVisualStyle=(Style)FindResource("KeyboardFocus");}panel.Children.Add(box);Grid.SetColumn(panel,index);fields.Children.Add(panel);}
  searchButton.VerticalAlignment=VerticalAlignment.Bottom;Grid.SetColumn(searchButton,2);fields.Children.Add(searchButton);top.Children.Add(fields);
  var sourceRow=new DockPanel{Margin=new(0,7,0,0)};var links=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(links,Dock.Right);sourceRow.Children.Add(links);
  var deezerLink=new Button{Content="Deezer ↗",ToolTip=Localizer.Phrase("Открыть ручной поиск на сайте Deezer. API не используется.","Open the Deezer website manually; no API is used.")};links.Children.Add(deezerLink);
  var yandexLink=new Button{Content=Localizer.Phrase("Яндекс Музыка ↗","Yandex Music ↗"),Margin=new(6,0,0,0),ToolTip=Localizer.Phrase("Ручной поиск в браузере. Приложение не обращается к API Яндекс Музыки и не скачивает обложки с сайта.","Manual browser search. The app does not use a Yandex Music API or download artwork from that website.")};links.Children.Add(yandexLink);
  ProviderChoice.ItemsSource=new[]{Localizer.Phrase("Авто · доступные источники","Auto · enabled sources"),"MusicBrainz / Cover Art Archive","TheAudioDB","Wikimedia Commons",Localizer.Phrase("MusicBrainz / CAA — ссылка или ID","MusicBrainz / CAA release link or ID")};
#if DAIRPRO_PERSONAL
  ProviderChoice.ItemsSource=((IEnumerable<string>)ProviderChoice.ItemsSource).Append(Localizer.Phrase("Личный источник · отдельно","Personal source · optional")).ToArray();
#endif
  ProviderChoice.SelectedIndex=0;ProviderChoice.Margin=new(0,0,8,0);ProviderChoice.ToolTip=Localizer.Phrase("Авто ищет в MusicBrainz / CAA и Wikimedia Commons. TheAudioDB доступен с отдельным разрешённым ключом DAIRPRO_AUDIODB_KEY.","Auto searches MusicBrainz / CAA and Wikimedia Commons. TheAudioDB requires a separately authorized DAIRPRO_AUDIODB_KEY.");System.Windows.Automation.AutomationProperties.SetName(ProviderChoice,Localizer.Phrase("Источник поиска обложек","Cover search source"));if(!SystemParameters.HighContrast){
   // Scope the unpainted closed field/hover face to this selector only. Keep the existing
   // ComboBox template, keyboard selection and the matte pop-up material intact.
   ProviderChoice.Background=Brushes.Transparent;ProviderChoice.BorderBrush=Brushes.Transparent;ProviderChoice.BorderThickness=new(0);ProviderChoice.FocusVisualStyle=(Style)FindResource("KeyboardFocus");ProviderChoice.Cursor=System.Windows.Input.Cursors.Hand;
   foreach(string key in new[]{"ComboFieldFill","ComboFieldOutline","ComboFieldHover"})ProviderChoice.Resources[key]=Brushes.Transparent;
  }
  sourceRow.Children.Add(ProviderChoice);top.Children.Add(sourceRow);
  void OpenSource(Uri uri){try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});}catch(Exception e){Status.Text=e.Message;}}
  deezerLink.Click+=(_,_)=>OpenSource(new Uri("https://www.deezer.com/search/"+Uri.EscapeDataString(artist.Text+" "+album.Text)));
  yandexLink.Click+=(_,_)=>OpenSource(ArtworkSearch.YandexMusicSearchUri(artist.Text,album.Text));
  ProviderChoice.SelectionChanged+=(_,_)=>{album.ToolTip=ProviderChoice.SelectedIndex==(int)ArtworkProvider.Direct?Localizer.Phrase("Вставьте URL release / release-group MusicBrainz или CAA","Paste MusicBrainz or CAA release / release-group URL"):null;};
  var help=new DockPanel{Margin=new(0,10,0,12)};DockPanel.SetDock(localButton,Dock.Right);help.Children.Add(localButton);help.Children.Add(new TextBlock{Text=Localizer.Phrase("Поиск передаёт только исполнителя и название. Deezer / Яндекс — ссылки в браузер. Перетащите картинку сюда или «Копировать изображение» → Ctrl+V (если вправе сохранить).","Search sends only artist and title. Deezer / Yandex are browser links. Drop an image here or Copy image → Ctrl+V (if you have permission to save it)."),FontSize=10,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Margin=new(0,0,10,0)});top.Children.Add(help);
  var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);var detailsRow=new DockPanel{Margin=new(0,4,0,0)};DockPanel.SetDock(sourceLink,Dock.Right);sourceLink.Margin=new(10,0,0,0);detailsRow.Children.Add(sourceLink);detailsRow.Children.Add(imageDetails);bottom.Children.Add(detailsRow);bottom.Children.Add(new TextBlock{Text=Localizer.T("Картинка сохраняется в тегах. Исходное изображение после записи можно переместить или удалить."),FontSize=10,TextWrapping=TextWrapping.Wrap,Margin=new(0,6,0,0)});bottom.Children.Add(new ScrollViewer{Content=Status,MaxHeight=48,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});sourceLink.Visibility=Visibility.Collapsed;sourceLink.Content=Localizer.Phrase("Открыть источник ↗","Open source ↗");sourceLink.HorizontalAlignment=HorizontalAlignment.Left;sourceLink.Click+=(_,_)=>{if(chosenCandidate is {} c)OpenSource(c.SourceUri);};bottom.Children.Add(progress);
  var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,12,0,0)};var close=new Button{Content=Localizer.T("Закрыть"),Margin=new(10,0,0,0)};actions.Children.Add(SaveButton);if(forAlbum){cancelWrite.Content=Localizer.Phrase("Отменить запись","Cancel writing");cancelWrite.Click+=(_,_)=>writing?.Cancel();actions.Children.Add(cancelWrite);}actions.Children.Add(close);bottom.Children.Add(actions);close.Click+=(_,_)=>Close();
  var body=new Grid{Name="ArtworkBody"};body.ColumnDefinitions.Add(new(){Width=new(222)});body.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
  var sidebar=new DockPanel{Margin=new(0,0,14,0)};sourceStatusScroll.Content=sourceStatuses;DockPanel.SetDock(sourceStatusScroll,Dock.Bottom);sidebar.Children.Add(sourceStatusScroll);Results.SetResourceReference(ForegroundProperty,"Ink");sidebar.Children.Add(Results);body.Children.Add(sidebar);body.SizeChanged+=(_,_)=>ResizeSourceStatuses(body.ActualHeight);var frame=new Border{Name="ArtworkPreviewFrame",Background=Brushes.Transparent,CornerRadius=new(8),Padding=new(2),Child=Preview};Grid.SetColumn(frame,1);body.Children.Add(frame);root.Children.Add(body);InitializeArtworkTransfer(frame);
  Results.HorizontalContentAlignment=HorizontalAlignment.Stretch;ScrollViewer.SetHorizontalScrollBarVisibility(Results,ScrollBarVisibility.Disabled);
  var itemStyle=new Style(typeof(ListBoxItem));itemStyle.Setters.Add(new Setter(ForegroundProperty,FindResource("Ink")));itemStyle.Setters.Add(new Setter(HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));
  var itemSurface=new FrameworkElementFactory(typeof(Border));itemSurface.Name="ArtworkResultSurface";itemSurface.SetValue(Border.BackgroundProperty,Brushes.Transparent);itemSurface.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));itemSurface.SetValue(MarginProperty,new Thickness(0,0,0,4));
  itemSurface.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));var itemControl=new ControlTemplate(typeof(ListBoxItem)){VisualTree=itemSurface};
  foreach(var (property,color) in new[]{(IsMouseOverProperty,"#292929"),(ListBoxItem.IsSelectedProperty,"#41382B")}){var trigger=new Trigger{Property=property,Value=true};trigger.Setters.Add(new Setter(Border.BackgroundProperty,new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),"ArtworkResultSurface"));itemControl.Triggers.Add(trigger);}
  itemStyle.Setters.Add(new Setter(TemplateProperty,itemControl));Results.ItemContainerStyle=itemStyle;
  var resultTemplate=new DataTemplate();var resultText=new FrameworkElementFactory(typeof(TextBlock));resultText.SetBinding(TextBlock.TextProperty,new Binding(nameof(ArtworkCandidate.Label)));resultText.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);resultText.SetValue(TextBlock.FontSizeProperty,11d);resultText.SetValue(MarginProperty,new Thickness(7));resultTemplate.VisualTree=resultText;Results.DisplayMemberPath="";Results.ItemTemplate=resultTemplate;
  searchButton.Click+=async(_,_)=>{if(searching)request?.Cancel();else await SearchAsync();};localButton.Click+=async(_,_)=>{var picker=new OpenFileDialog{Title=Localizer.T("Выбери обложку"),Filter="Изображения|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.gif|Все файлы|*.*",CheckFileExists=true};if(picker.ShowDialog(this)==true)await LocalAsync(picker.FileName);};
  Results.SelectionChanged+=async(_,_)=>{if(!suppressSelection && Results.SelectedItem is ArtworkCandidate candidate)await SelectAsync(candidate);};SaveButton.Click+=async(_,_)=>await SaveAsync();
  Closing+=OnClosing;Closed+=(_,_)=>{request?.Cancel();request?.Dispose();writing?.Cancel();};
  if(automatic)Loaded+=async(_,_)=>{if(online)await SearchAsync();else localButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};
 }
 void ResizeSourceStatuses(double height)
 {
  // When there are search results, leave room to navigate them; otherwise the
  // source diagnostics can use the full sidebar without stealing preview height.
  DockPanel.SetDock(sourceStatusScroll,Results.Items.Count>0?Dock.Bottom:Dock.Top);sourceStatusScroll.MaxHeight=Math.Max(0,Results.Items.Count>0?height*.48:height);
 }
 void DisplaySourceStatuses(string value)
 {
  sourceStatuses.Children.Clear();
  foreach(string line in value.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
  {
   int split=line.IndexOf(": ",StringComparison.Ordinal);string title=split>=0?line[..split]:line;string detail=split>=0?line[(split+2)..]:"";
   var entry=new StackPanel{Margin=new(0,0,7,10)};
   var name=new TextBlock{Text=title,FontSize=12,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};name.SetResourceReference(ForegroundProperty,"Ink");entry.Children.Add(name);
   if(detail.Length>0){var unavailable=Localizer.Phrase("источник недоступен","source unavailable");var message=new TextBlock{Text=detail.StartsWith(unavailable+" (",StringComparison.Ordinal)?unavailable:detail,ToolTip=detail,FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new(0,3,0,0)};message.SetResourceReference(ForegroundProperty,"Muted");entry.Children.Add(message);}
   sourceStatuses.Children.Add(entry);
  }
  sourceStatusScroll.Visibility=sourceStatuses.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
  if(sourceStatusScroll.Parent is FrameworkElement sidebar&&sidebar.Parent is FrameworkElement body)ResizeSourceStatuses(body.ActualHeight);
  sourceStatusScroll.ScrollToTop();
 }
 void SetSearching(bool active){searching=active;searchButton.Content=active?Localizer.Phrase("Отменить поиск","Cancel search"):Localizer.T("Найти обложки");searchButton.IsEnabled=true;}
 int BeginRequest()
 {
  request?.Cancel();request?.Dispose();request=new();transferImporting=false;SetSearching(false);ChosenImage=null;chosenCandidate=null;sourceLink.IsEnabled=false;sourceLink.Visibility=Visibility.Collapsed;DisplaySourceStatuses("");Preview.Source=null;SaveButton.IsEnabled=false;imageDetails.Text="";progress.Visibility=Visibility.Visible;return ++requestVersion;
 }
 internal bool OnlineImage{get;private set;}
 void Choose(ArtworkImage image,string origin,ArtworkCandidate? candidate=null)
 {
  chosenCandidate=candidate;OnlineImage=candidate!=null;sourceLink.IsEnabled=candidate!=null;sourceLink.Visibility=candidate!=null?Visibility.Visible:Visibility.Collapsed;ChosenImage=image;Preview.Source=image.Preview;
  imageDetails.Text=$"{image.Width} × {image.Height} px · {image.Bytes.Length/1024d:0} КБ · {origin}"+(image.Attribution is null?"":"\n"+image.Attribution);
  SaveButton.IsEnabled=true;Status.Text=(forAlbum?Localizer.Phrase("Проверьте изображение и нажмите «Встроить в альбом…».","Review the image and choose Embed in album…"):Localizer.Phrase("Проверьте изображение перед встраиванием.","Review the image before embedding."));DisplaySourceStatuses(candidate!=null?lookupStatus:"");
 }
 internal async Task LocalAsync(string path)
 {
  if(saving)return;int version=BeginRequest();var token=request!.Token;
  try{var image=await ArtworkImage.FromFileAsync(path,token);if(version==requestVersion){suppressSelection=true;Results.SelectedItem=null;suppressSelection=false;Choose(image,"Локальное изображение");}}
  catch(OperationCanceledException){}catch(Exception ex){if(version==requestVersion)Status.Text=Localizer.T("Не удалось прочитать изображение: ")+ex.Message;}
  finally{if(version==requestVersion)progress.Visibility=Visibility.Collapsed;}
 }
 internal async Task SearchAsync()
 {
  if(saving)return;lookupStatus="";int version=BeginRequest();var token=request!.Token;SetSearching(true);suppressSelection=true;Results.ItemsSource=null;suppressSelection=false;Status.Text=Localizer.T("Ищу обложки. Сервисы получают только исполнителя и название.");
  try
  {
   var lookup=await service.FindAcrossAsync(artist.Text,album.Text,(ArtworkProvider)Math.Max(0,ProviderChoice.SelectedIndex),token);if(version!=requestVersion)return;var rows=lookup.Rows;lookupStatus=lookup.Status;
   suppressSelection=true;Results.ItemsSource=rows;suppressSelection=false;
   foreach(var candidate in rows.Take(4))
   {
    Status.Text=Localizer.Phrase("Загружаю обложку: ","Loading artwork: ")+candidate.Title;ArtworkImage? image;using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(5));try{image=await service.ImageAsync(candidate,deadline.Token).WaitAsync(deadline.Token);}catch(OperationCanceledException)when(!token.IsCancellationRequested&&deadline.IsCancellationRequested){lookupStatus+="\n"+candidate.Provider+": "+Localizer.Phrase("изображение не загрузилось вовремя","image timed out");continue;}catch(Exception e)when(e is not OperationCanceledException&&e is not OutOfMemoryException){lookupStatus+="\n"+candidate.Provider+": "+e.Message;continue;}if(version!=requestVersion)return;
    if(image is null)continue;suppressSelection=true;Results.SelectedItem=candidate;suppressSelection=false;Choose(image,candidate.Provider,candidate);return;
   }
   Status.Text=(rows.Count==0?Localizer.Phrase("Нет подходящих обложек. Уточните теги или выберите другой источник.","No matching artwork; refine tags or select a source."):Localizer.Phrase("Изображения не загрузились. Выберите другой результат или источник.","Images could not be loaded; choose another result or provider."));DisplaySourceStatuses(lookupStatus);
  }
  catch(OperationCanceledException){if(version==requestVersion)Status.Text=Localizer.Phrase("Поиск отменён.","Search canceled.");}catch(Exception ex){if(version==requestVersion)Status.Text=Localizer.T("Поиск недоступен: ")+ex.Message;}
  finally{if(version==requestVersion){progress.Visibility=Visibility.Collapsed;SetSearching(false);}}
 }
 async Task SelectAsync(ArtworkCandidate candidate)
 {
  if(saving)return;int version=BeginRequest();var token=request!.Token;Status.Text=Localizer.T("Загружаю обложку…");
  using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(15));
  try{var image=await service.ImageAsync(candidate,deadline.Token).WaitAsync(deadline.Token);if(version!=requestVersion)return;if(image is null)Status.Text=Localizer.T("Для этого издания обложки нет. Выбери другое или локальный файл.");else Choose(image,candidate.Provider,candidate);}
  catch(OperationCanceledException)when(!token.IsCancellationRequested&&deadline.IsCancellationRequested){if(version==requestVersion)Status.Text=Localizer.Phrase("Изображение не загрузилось вовремя. Выберите другую обложку.","Image timed out. Choose another artwork.");}catch(OperationCanceledException){}catch(Exception ex){if(version==requestVersion)Status.Text=Localizer.T("Не удалось загрузить обложку: ")+ex.Message;}
  finally{if(version==requestVersion)progress.Visibility=Visibility.Collapsed;}
 }
 internal async Task SaveAsync()
 {
  if(saving || transferImporting || ChosenImage is not {} image)return;request?.Cancel();saving=true;writing=new();if(forAlbum)cancelWrite.Visibility=Visibility.Visible;SaveButton.IsEnabled=false;searchButton.IsEnabled=localButton.IsEnabled=Results.IsEnabled=artist.IsEnabled=album.IsEnabled=ProviderChoice.IsEnabled=false;progress.Visibility=Visibility.Visible;
  try{await save(image,message=>Status.Text=message,writing.Token);if(!forAlbum){Status.Text=Localizer.T("Обложка встроена в музыкальный файл.");pendingClose=true;}}
  catch(OperationCanceledException){Status.Text=Localizer.T("Запись отменена.");}catch(Exception ex){App.Log(ex);Status.Text=Localizer.T("Не удалось записать обложку: ")+ex.Message;}
  finally{saving=false;cancelWrite.Visibility=Visibility.Collapsed;writing.Dispose();writing=null;progress.Visibility=Visibility.Collapsed;searchButton.IsEnabled=localButton.IsEnabled=Results.IsEnabled=artist.IsEnabled=album.IsEnabled=ProviderChoice.IsEnabled=true;SaveButton.IsEnabled=ChosenImage is not null;if(pendingClose)Close();}
 }
 void OnClosing(object? sender,CancelEventArgs e){request?.Cancel();if(saving){e.Cancel=true;pendingClose=true;writing?.Cancel();Status.Text=Localizer.T("Отменяю запись…");}}
}
