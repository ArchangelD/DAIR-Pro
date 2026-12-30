using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Automation;
namespace DAIRPro;

public partial class MainWindow
{
 public static readonly DependencyProperty TrackCardTileSizeProperty=DependencyProperty.Register(nameof(TrackCardTileSize),typeof(double),typeof(MainWindow),new PropertyMetadata(132d));
 public double TrackCardTileSize{get=>(double)GetValue(TrackCardTileSizeProperty);set=>SetValue(TrackCardTileSizeProperty,value);}
 bool trackPresentationReady,trackCardsSyncing;
 ContextMenu? trackSizeMenu;
 static double SafeCardScale(double value)=>Math.Clamp(double.IsFinite(value)?value:1,.65,1.8);
 double CurrentTrackScale=>SafeCardScale(TrackCardsCategory switch{"hires"=>preferences.HiResCardScale,"favorites"=>preferences.FavoriteCardScale,_=>preferences.TrackCardScale});
 void SetTrackCardScale(double value)
 {
  if(TrackCardsCategory is not {} tab||!CardsPreferred(tab))return;
  value=SafeCardScale(value);if(Math.Abs(value-CurrentTrackScale)<.001)return;
  ResetTrackHovers();SmoothScrolling.For(TrackCards)?.Cancel();
  switch(tab){case "hires":preferences.HiResCardScale=value;break;case "favorites":preferences.FavoriteCardScale=value;break;default:preferences.TrackCardScale=value;break;}
  SizeTrackCards(TrackCards.ActualWidth);SetGalleryActionHint();saveTimer.Stop();saveTimer.Start();
 }
 ContextMenu TrackSizeMenu()
 {
  if(trackSizeMenu!=null)return trackSizeMenu;
  var menu=trackSizeMenu=new ContextMenu();
  foreach(var scale in new[]{.65,.8,1,1.2,1.4,1.6,1.8}){
   var item=new MenuItem{Header=$"{scale:0%}",Tag=scale,IsCheckable=true};
   item.Click+=(_,_)=>SetTrackCardScale(scale);menu.Items.Add(item);
  }
  menu.Opened+=(_,_)=>{foreach(var item in menu.Items.OfType<MenuItem>())item.IsChecked=item.Tag is double value&&Math.Abs(value-CurrentTrackScale)<.025;};
  return menu;
 }
 internal ItemsControl TrackPresentationSurface=>TrackCards?.Visibility==Visibility.Visible?TrackCards:TrackGrid;
 string? TrackCardsCategory=>!historyVisible&&!waveVisible&&!preferences.AlbumView&&(category is "hires" or "favorites")?category:!historyVisible&&!waveVisible&&!preferences.AlbumView&&!librarySession&&category=="all"?"all":null;
 bool CardsPreferred(string? tab)=>tab switch{"all"=>preferences.TracksAsCards,"hires"=>preferences.HiResAsCards,"favorites"=>preferences.FavoritesAsCards,_=>false};
 void SetCardsPreference(string tab,bool value){switch(tab){case "all":preferences.TracksAsCards=value;break;case "hires":preferences.HiResAsCards=value;break;case "favorites":preferences.FavoritesAsCards=value;break;}}
 bool AlbumDensityAvailable=>!historyVisible&&!waveVisible&&preferences.AlbumView&&!compactAlbumTracks&&category=="all";
 void EnsureLibraryGalleryDefaults(){preferences.LibraryGalleryGap??=preferences.GalleryGap;preferences.LibraryGalleryLabels??=preferences.GalleryLabels;}
 (int Gap,int Labels) EffectiveGalleryDensity(){EnsureLibraryGalleryDefaults();return librarySession?(Math.Clamp(preferences.LibraryGalleryGap!.Value,0,2),Math.Clamp(preferences.LibraryGalleryLabels!.Value,0,2)):(Math.Clamp(preferences.GalleryGap,0,2),Math.Clamp(preferences.GalleryLabels,0,2));}
 void CycleCurrentGalleryDensity()
 {
  var (gap,labels)=EffectiveGalleryDensity();int mode=labels==gap?(labels+1)%3:0;
  if(librarySession){preferences.LibraryGalleryGap=mode;preferences.LibraryGalleryLabels=mode;}
  else{preferences.GalleryGap=mode;preferences.GalleryLabels=mode;}
  LayoutAlbums(albumWidth);SavePreferences();
 }
 void InitializeTrackPresentation()
 {
  EnsureLibraryGalleryDefaults();
  TrackCards.ContextMenu=TrackGrid.ContextMenu;TrackCards.SizeChanged+=(_,e)=>SizeTrackCards(e.NewSize.Width);
  TrackCards.PreviewMouseWheel+=(_,e)=>{if(Keyboard.Modifiers!=ModifierKeys.Control)return;e.Handled=true;SetTrackCardScale(CurrentTrackScale*Math.Pow(1.1,e.Delta/120d));};
  TrackGrid.SelectionChanged+=(_,e)=>MirrorGridSelection(e);
  TrackCards.SelectionChanged+=(_,e)=>MirrorCardsSelection(e);
  TrackCards.PreviewMouseRightButtonDown+=(_,e)=>{if(e.OriginalSource is DependencyObject origin&&ItemsControl.ContainerFromElement(TrackCards,origin) is ListBoxItem row&&row.Content is Track track&&!TrackCards.SelectedItems.Contains(track))TrackCards.SelectedItem=track;};
  TrackCards.MouseDoubleClick+=TrackCards_DoubleClick;
  TrackCards.PreviewKeyDown+=async(_,e)=>{if(e.Key==Key.Enter&&TrackCards.SelectedItem is Track track){e.Handled=true;await StartTrackAsync(track,true);}};
  ToolTipService.SetShowOnDisabled(GalleryQuick,true);trackPresentationReady=true;SyncTrackPresentation();
 }
 void SizeTrackCards(double width)
 {
  if(!double.IsFinite(width)||width<=0)return;double available=Math.Max(80,width-SystemParameters.VerticalScrollBarWidth-4);
  double size=Math.Max(80,Math.Min(available-14,Math.Round(136*CurrentTrackScale)));
  if(Math.Abs(TrackCardTileSize-size)>.1)TrackCardTileSize=size;
 }
 void SyncTrackPresentation()
 {
  if(!trackPresentationReady||TrackCards is null||view is null)return;
  bool tracks=!historyVisible&&!waveVisible&&!preferences.AlbumView;
  bool cards=tracks&&CardsPreferred(TrackCardsCategory);
  bool changed=cards!=(TrackCards.Visibility==Visibility.Visible);
  if(cards)
  {
   TrackGrid.Visibility=Visibility.Collapsed;TrackCards.Visibility=Visibility.Visible;SizeTrackCards(TrackCards.ActualWidth);
   if(!ReferenceEquals(TrackCards.ItemsSource,view))
   {
    trackCardsSyncing=true;try{TrackCards.ItemsSource=view;CopySelection(TrackGrid.SelectedItems,TrackCards.SelectedItems,TrackCards,TrackCards.SelectAll,TrackCards.UnselectAll);}finally{trackCardsSyncing=false;}
   }
   if(changed&&TrackGrid.SelectedItem is Track selected)TrackCards.ScrollIntoView(selected);
  }
  else
  {
   TrackCards.Visibility=Visibility.Collapsed;
   if(TrackCards.ItemsSource is not null){trackCardsSyncing=true;try{TrackCards.ItemsSource=null;}finally{trackCardsSyncing=false;}}
   TrackGrid.Visibility=tracks?Visibility.Visible:Visibility.Collapsed;
   if(changed&&tracks&&TrackGrid.SelectedItem is Track selected)TrackGrid.ScrollIntoView(selected);
  }
  RefreshGalleryButton();
 }
 static void CopySelection(IList from,IList to,ItemsControl target,Action selectAll,Action clear)
 {
  if(from.Count==0){clear();return;}
  if(from.Count==target.Items.Count&&from.Count>0){selectAll();return;}
  var wanted=new HashSet<object>(from.Cast<object>(),ReferenceEqualityComparer.Instance);
  var present=new HashSet<object>(to.Cast<object>(),ReferenceEqualityComparer.Instance);
  var items=wanted.Count>32?new HashSet<object>(target.Items.Cast<object>(),ReferenceEqualityComparer.Instance):null;
  foreach(var item in present)if(!wanted.Contains(item))to.Remove(item);
  foreach(var item in from)if(!present.Contains(item)&&(items?.Contains(item)??target.Items.Contains(item)))to.Add(item);
 }
 void MirrorGridSelection(SelectionChangedEventArgs e)
 {
  if(trackCardsSyncing||TrackCards.Visibility!=Visibility.Visible||!ReferenceEquals(e.Source,TrackGrid))return;
  trackCardsSyncing=true;try{CopySelection(TrackGrid.SelectedItems,TrackCards.SelectedItems,TrackCards,TrackCards.SelectAll,TrackCards.UnselectAll);}finally{trackCardsSyncing=false;}
  if(TrackGrid.SelectedItems.Count==1&&TrackGrid.SelectedItem is Track selected)TrackCards.ScrollIntoView(selected);
 }
 void MirrorCardsSelection(SelectionChangedEventArgs e)
 {
  if(trackCardsSyncing||TrackCards.Visibility!=Visibility.Visible||!ReferenceEquals(e.Source,TrackCards))return;
  trackCardsSyncing=true;try{CopySelection(TrackCards.SelectedItems,TrackGrid.SelectedItems,TrackGrid,TrackGrid.SelectAll,TrackGrid.UnselectAll);}finally{trackCardsSyncing=false;}
  if(current is null&&!historyVisible&&!preferences.AlbumView)UpdateInspector(TrackGrid.SelectedItem as Track);
 }
 async void TrackCards_DoubleClick(object sender,MouseButtonEventArgs e)
 {
  if(e.OriginalSource is DependencyObject origin&&ItemsControl.ContainerFromElement(TrackCards,origin) is ListBoxItem row&&row.Content is Track track){e.Handled=true;await StartTrackAsync(track,true);}
 }
 bool ToggleTrackPresentation()
 {
  if(TrackCardsCategory is not {} tab)return false;
  SetCardsPreference(tab,!CardsPreferred(tab));SyncTrackPresentation();SavePreferences();return true;
 }
 void SetGalleryActionHint()
 {
  if(GalleryQuick is null)return;
  string hint;
  if(TrackCardsCategory is {} tab){GalleryQuick.IsEnabled=true;hint=CardsPreferred(tab)?Localizer.Phrase("Сетка треков. Нажмите для списка.","Track grid. Click to switch to list."):Localizer.Phrase("Список треков. Нажмите для сетки с обложками.","Track list. Click for cover grid.");}
  else if(AlbumDensityAvailable)
  {
   GalleryQuick.IsEnabled=true;var (gap,labels)=EffectiveGalleryDensity();string text=gap==labels?labels switch{2=>Localizer.Phrase("Плотная сетка без подписей","Dense grid without captions"),1=>Localizer.Phrase("Уменьшенные интервалы, только исполнитель","Closer spacing, artist only"),_=>Localizer.Phrase("Обычные интервалы, название и исполнитель","Normal spacing, title and artist")}:Localizer.Phrase("Пользовательский вид","Custom density");
   hint=Localizer.Phrase(librarySession?"Библиотека: ":"Альбомы: ",librarySession?"Library: ":"Albums: ")+text+Localizer.Phrase(". Нажмите, чтобы изменить плотность.",". Click to change density.");
  }
  else{GalleryQuick.IsEnabled=false;hint=historyVisible||waveVisible?Localizer.Phrase("В этой вкладке доступен только исходный вид.","This tab uses its own fixed layout."):compactAlbumTracks&&preferences.AlbumView?Localizer.Phrase("Вернитесь к альбомам, чтобы изменить плотность обложек.","Return to albums to change cover density."):Localizer.Phrase("В этом представлении переключение недоступно.","This view has no alternate layout.");}
  bool sizeAvailable=TrackCardsCategory is {} cardTab&&CardsPreferred(cardTab);
  GalleryQuick.ContextMenu=sizeAvailable?TrackSizeMenu():null;
  if(sizeAvailable)hint+=Localizer.Phrase($" Размер: {CurrentTrackScale:0%}. Ctrl + колесо или правая кнопка — масштаб.",$" Size: {CurrentTrackScale:0%}. Ctrl + wheel or right-click to resize.");
  GalleryQuick.ToolTip=hint;AutomationProperties.SetName(GalleryQuick,hint);
 }
}
