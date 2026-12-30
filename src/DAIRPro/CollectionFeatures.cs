using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;

public sealed class AlbumRowWidthConverter : System.Windows.Data.IValueConverter
{
 public static AlbumRowWidthConverter Instance {get;}=new();
 public object Convert(object value,Type target,object parameter,System.Globalization.CultureInfo culture)=>Math.Max(50,(double)value-38);
 public object ConvertBack(object value,Type target,object parameter,System.Globalization.CultureInfo culture)=>throw new NotSupportedException();
}

public sealed class AlbumTrackNumberConverter : System.Windows.Data.IValueConverter
{
 public static AlbumTrackNumberConverter Instance {get;}=new();
 public object Convert(object value,Type target,object parameter,System.Globalization.CultureInfo culture)=>((int)value+1).ToString("00");
 public object ConvertBack(object value,Type target,object parameter,System.Globalization.CultureInfo culture)=>throw new NotSupportedException();
}

public sealed class AlbumCard : System.ComponentModel.INotifyPropertyChanged
{
 List<Track> tracks=[];public List<Track> Tracks {get=>SelectedVersion?.Tracks??tracks;init=>tracks=value;}
 public List<AlbumVersion> Versions {get;init;}=[];AlbumVersion? selectedVersion;
 public AlbumVersion? SelectedVersion {get=>selectedVersion;set{selectedVersion=value;foreach(string name in new[]{nameof(Tracks),nameof(Title),nameof(Artist),nameof(GalleryCaption),nameof(GalleryCaptionRepeatsTitle),nameof(Details),nameof(Artwork)})PropertyChanged?.Invoke(this,new(name));}}
 public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
 public string VersionSummary=>Versions.Count>1?Localizer.Phrase($"{Versions.Count} версии",$"{Versions.Count} versions"):"";
 public string Key {get;init;}="";
 public string Title=>string.IsNullOrWhiteSpace(Tracks[0].Album)?System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Tracks[0].Path))??Localizer.Phrase("Без альбома","No album"):AlbumVersions.BaseTitle(Tracks[0].Album);
 public string Artist=>(Tracks.Count>0 && Tracks.All(t=>t.IsUnavailable)?Localizer.Phrase("Недоступно · ","Unavailable · "):"")+ArtistName;
 string ArtistName=>Tracks.Select(t=>string.IsNullOrWhiteSpace(t.AlbumArtist)?t.Artist:t.AlbumArtist).Distinct(StringComparer.OrdinalIgnoreCase).Count()==1?(string.IsNullOrWhiteSpace(Tracks[0].AlbumArtist)?Tracks[0].Artist:Tracks[0].AlbumArtist):Localizer.Phrase("Разные исполнители","Various artists");
 static string? KnownCaption(string? value)
 {
  var text=value?.Trim();
  return string.IsNullOrEmpty(text)||text.ToUpperInvariant() is "НЕИЗВЕСТНЫЙ ИСПОЛНИТЕЛЬ" or "НЕИЗВЕСТНЫЙ АРТИСТ" or "UNKNOWN ARTIST" or "UNKNOWN" or "<UNKNOWN>" or "НЕИЗВЕСТНО" or "НЕИЗВЕСТНЫЙ АЛЬБОМ" or "UNKNOWN ALBUM" or "БЕЗ НАЗВАНИЯ" or "UNTITLED" or "UNKNOWN TITLE" or "UNKNOWN TRACK" or "-" or "—"?null:text;
 }
 public string GalleryCaption
 {
  get
  {
   var list=Tracks;
   if(list.Count==0)return "";
   string? credited=null;
   foreach(var track in list)
   {
    var name=KnownCaption(track.AlbumArtist)??KnownCaption(track.Artist);
    if(name is null)continue;
    if(credited is null)credited=name;
    else if(!string.Equals(credited,name,StringComparison.OrdinalIgnoreCase)){credited=Localizer.Phrase("Разные исполнители","Various artists");break;}
   }
   var first=list[0];
   var caption=credited??KnownCaption(AlbumVersions.BaseTitle(first.Album))??KnownCaption(first.Title)??System.IO.Path.GetFileNameWithoutExtension(first.Path);
   return (list.All(t=>t.IsUnavailable)?Localizer.Phrase("Недоступно · ","Unavailable · "):"")+caption;
  }
 }
 public bool GalleryCaptionRepeatsTitle=>Tracks.Count>0&&string.Equals(GalleryCaption,Title,StringComparison.OrdinalIgnoreCase);
 public string Details=>$"{Localizer.TrackCount(Tracks.Count)} · {Library.Time(Tracks.Sum(t=>t.DurationSeconds))}"+(Tracks.Any(t=>t.CuePath is not null)?" · CUE":"");
 public Track Artwork=>Tracks[0];
 PlaybackIndicatorState indicator;
 public bool IsPlaying=>indicator.IsPlaying;
 public bool IsActiveTile=>indicator.IsActiveTile;
 public bool IsPausedTile=>indicator.IsPausedTile;
 internal void SetPlaybackActivity(bool playing,bool paused)=>indicator.Set(playing,paused,name=>PropertyChanged?.Invoke(this,new(name)));
}

public partial class MainWindow
{
 public static readonly DependencyProperty AlbumTileSizeProperty=DependencyProperty.Register(nameof(AlbumTileSize),typeof(double),typeof(MainWindow),new PropertyMetadata(112d));
 public double AlbumTileSize {get=>(double)GetValue(AlbumTileSizeProperty);set=>SetValue(AlbumTileSizeProperty,value);}
 public static readonly DependencyProperty GalleryInsetProperty=DependencyProperty.Register(nameof(GalleryInset),typeof(GridLength),typeof(MainWindow),new PropertyMetadata(new GridLength(1,GridUnitType.Star)));
 public GridLength GalleryInset {get=>(GridLength)GetValue(GalleryInsetProperty);set=>SetValue(GalleryInsetProperty,value);}
 public static readonly DependencyProperty GalleryPadProperty=DependencyProperty.Register(nameof(GalleryPad),typeof(Thickness),typeof(MainWindow),new PropertyMetadata(new Thickness(5)));
 public Thickness GalleryPad {get=>(Thickness)GetValue(GalleryPadProperty);set=>SetValue(GalleryPadProperty,value);}
 public static readonly DependencyProperty GalleryMarginProperty=DependencyProperty.Register(nameof(GalleryMargin),typeof(Thickness),typeof(MainWindow),new PropertyMetadata(new Thickness(0,0,5,10)));
 public Thickness GalleryMargin {get=>(Thickness)GetValue(GalleryMarginProperty);set=>SetValue(GalleryMarginProperty,value);}
 public static readonly DependencyProperty GallerySlotProperty=DependencyProperty.Register(nameof(GallerySlot),typeof(double),typeof(MainWindow),new PropertyMetadata(17d));
 public double GallerySlot {get=>(double)GetValue(GallerySlotProperty);set=>SetValue(GallerySlotProperty,value);}
 public static readonly DependencyProperty GalleryTitleProperty=DependencyProperty.Register(nameof(GalleryTitle),typeof(Visibility),typeof(MainWindow),new PropertyMetadata(Visibility.Visible));
 public Visibility GalleryTitle {get=>(Visibility)GetValue(GalleryTitleProperty);set=>SetValue(GalleryTitleProperty,value);}
 public static readonly DependencyProperty GalleryArtistProperty=DependencyProperty.Register(nameof(GalleryArtist),typeof(Visibility),typeof(MainWindow),new PropertyMetadata(Visibility.Visible));
 public Visibility GalleryArtist {get=>(Visibility)GetValue(GalleryArtistProperty);set=>SetValue(GalleryArtistProperty,value);}
 readonly AlbumCollection albums=new();
 AlbumCard? selectedAlbum;DeviceProfilesWindow? profilesWindow;EqComparisonWindow? comparisonWindow;DeviceDisconnectedWindow? disconnectedWindow;
 bool deviceBlocked;double suspendedPosition;int devicePollTicks;bool rebuildingAlbums,compactAlbumTracks;double albumWidth;
 EndpointWatcher? deviceWatcher;
 void InitializeCollectionFeatures()
 {
  preferences.AlbumVersionChoices??=[];DeviceProfile.Initialize(preferences);ProfileButton.Content=ProfileLabel()+" ▾";AlbumList.ItemsSource=albums;AlbumSurface.SizeChanged+=(_,_)=>FitAlbumDetailHeight();InitializeAlbumTrackViews();InitializeTrackPresentation();
  controlsReady=false;GaplessToggle.IsChecked=preferences.Gapless;controlsReady=true;SetAlbumView(preferences.AlbumView,false);
  try{deviceWatcher=new EndpointWatcher(id=>Dispatcher.BeginInvoke(new Action(()=>{if(!closing && preferences.Mode!="ASIO" && (audio.HasOutput || openingTrack) && id==(audio.EndpointId??preferences.Device))BlockDisconnectedOutput();})));}catch(Exception ex){App.Log(ex);}
  audio.TrackChanged+=track=>
  {
   listeningHistory.CompleteActive();listeningHistory.Begin(track,audio.Position);
   if(closing || deviceBlocked)return;if(current is not null)current.IsPlaying=false;foreach(var t in tracks)t.IsPlaying=false;ClearSegmentSelection();ResetWaveform();current=track;track.IsPlaying=true;UpdateInspector(track);BeginWaveform(track,audio.AnalysisWavePath);BeginLoudnessAnalysis(track);DurationText.Text=Library.Time(audio.Duration);UpdateOutputLabels();QueueRevealPlayingItem(true);PrepareFollowingTrack();
  };
 }
 string ProfileLabel()=>preferences.DeviceProfiles.FirstOrDefault(p=>p.Id==preferences.ActiveProfileId)?.Name??(Localizer.Language=="en"?"Profiles":"Профили");
 static List<Track> ReadInputTracks(IEnumerable<string> paths,Action<Exception>? onError=null,CancellationToken token=default)
 {
  var result=new List<Track>();var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
  {token.ThrowIfCancellationRequested();try{foreach(var track in Library.ReadTracks(path))if(ids.Add(track.Identity)){track.AddedUtc??=DateTimeOffset.UtcNow;result.Add(track);}}catch(Exception ex){onError?.Invoke(ex);}}
  var cueSources=result.Where(t=>t.CuePath is not null).Select(t=>t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
  return result.Where(t=>t.CuePath is not null || !cueSources.Contains(t.Path)).ToList();
 }
 readonly record struct AlbumInput(Track Track,string Path,string? Cue,string Title,string Artist,string AlbumArtist,string Album,string Edition,string Format,
  int Disc,int Number,int Bits,int Rate,int Year,double Duration,bool Unavailable);
 static AlbumInput AlbumInputKey(Track t)=>new(t,t.Path,t.CuePath,t.Title,t.Artist,t.AlbumArtist,t.Album,t.Edition,t.Format,t.DiscNumber,t.TrackNumber,t.Bits,t.SampleRate,t.Year,t.DurationSeconds,t.IsUnavailable);
 readonly TrackInputSnapshot<AlbumInput> albumInputs=new(AlbumInputKey);
 sealed record AlbumViewCache(TrackInputSnapshot<AlbumInput> Inputs,Dictionary<string,string> Choices,List<AlbumCard> Cards);
 readonly LinkedList<AlbumViewCache> albumViewCache=new();
 static bool SameChoices(IReadOnlyDictionary<string,string> a,IReadOnlyDictionary<string,string> b)=>a.Count==b.Count&&a.All(x=>b.TryGetValue(x.Key,out var value)&&value==x.Value);
 Dictionary<string,string>? albumChoiceInputs;
 internal int AlbumBuilds{get;private set;}
 void RefreshAlbums(IReadOnlyList<Track>? visible=null)
 {
  if(!controlsReady || rebuildingAlbums || view is null)return;
  visible??=view.Cast<Track>().ToArray();
  var choices=preferences.AlbumVersionChoices;
  if(albumChoiceInputs is {} previous&&previous.Count==choices.Count&&previous.All(p=>choices.TryGetValue(p.Key,out var value)&&value==p.Value)&&albumInputs.Matches(visible))return;
  rebuildingAlbums=true;
  try
  {
   string? key=selectedAlbum?.Key;
   AlbumViewCache? cached=null;for(var node=albumViewCache.First;node is not null;node=node.Next){if(SameChoices(node.Value.Choices,choices)&&node.Value.Inputs.Matches(visible)){cached=node.Value;albumViewCache.Remove(node);break;}}
   if(cached is null){var inputs=new TrackInputSnapshot<AlbumInput>(AlbumInputKey);inputs.Capture(visible);cached=new(inputs,new(choices),AlbumVersions.Build(visible,choices));AlbumBuilds++;}
   albumViewCache.AddFirst(cached);while(albumViewCache.Count>4)albumViewCache.RemoveLast();
   albums.Replace(cached.Cards);RebuildPlayingAlbumIndex();
   albumInputs.Capture(visible);albumChoiceInputs=new(choices);
   selectedAlbum=albums.FirstOrDefault(a=>a.Key==key)??albums.FirstOrDefault();AlbumList.SelectedItem=selectedAlbum;ShowAlbum(false);
  }
  finally{rebuildingAlbums=false;}
 }
 static string AlbumKey(Track t)=>AlbumVersions.SourceKey(t);
 void ShowAlbum(bool preview=true)
 {
  string? selection=(AlbumTracks.SelectedItem as Track)?.Identity;
  RefreshVersionSelector();AlbumHeaderCover.SetBinding(System.Windows.Controls.Image.SourceProperty,new System.Windows.Data.Binding("SelectedItem.Artwork.Thumbnail"){Source=AlbumList});AlbumTracks.ItemsSource=selectedAlbum?.Tracks;AlbumTitle.Text=selectedAlbum?.Title??Localizer.T("Выбери альбом");AlbumDetails.Text=selectedAlbum?.Details??"";AlbumArtist.Text=selectedAlbum?.Artist??"";
  AlbumTracks.SelectedItem=selectedAlbum?.Tracks.FirstOrDefault(t=>t.Identity==selection)??selectedAlbum?.Tracks.FirstOrDefault(t=>t==current)??selectedAlbum?.Tracks.FirstOrDefault();
  if(preview && !rebuildingAlbums && !historyVisible && preferences.AlbumView && current is null && selectedAlbum is not null)UpdateInspector(compactAlbumTracks?AlbumTracks.SelectedItem as Track??selectedAlbum.Artwork:selectedAlbum.Artwork);FitAlbumDetailHeight();
 }
 void Album_SelectionChanged(object sender,SelectionChangedEventArgs e){if(rebuildingAlbums)return;selectedAlbum=AlbumList.SelectedItem as AlbumCard;ShowAlbum();}
 void AlbumTrack_SelectionChanged(object sender,SelectionChangedEventArgs e){if(!rebuildingAlbums && !historyVisible && preferences.AlbumView && compactAlbumTracks && current is null)UpdateInspector(AlbumTracks.SelectedItem as Track);}
 async void AlbumTrack_DoubleClick(object sender,System.Windows.Input.MouseButtonEventArgs e)
 {
  if(FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is not null && AlbumTracks.SelectedItem is Track track){queue=selectedAlbum!.Tracks.ToList();QueueList.ItemsSource=queue;await StartTrackAsync(track,false);}
 }
 async void Album_DoubleClick(object sender,System.Windows.Input.MouseButtonEventArgs e)
 {if(FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is not null && selectedAlbum is not null){e.Handled=true;await ActivateSelectedAlbumAsync();}}
 void OpenAlbumTracks(){if(selectedAlbum is null)return;if(!compactAlbumTracks)RememberAlbumReturn();var frame=CaptureAlbumMotion(AlbumList.ItemContainerGenerator.ContainerFromItem(selectedAlbum) as FrameworkElement);compactAlbumTracks=true;ShowAlbum();LayoutAlbums(albumWidth);if(librarySession)RefreshLibraryTab();QueueRevealPlayingItem(false);InterfaceMotion.Fade(AlbumDetail,preferences,.76,210);InterfaceMotion.Slide(AlbumTracks,preferences,8,240);AnimateAlbumCover(frame,true);}
 async void Album_KeyDown(object sender,System.Windows.Input.KeyEventArgs e)
 {if(e.Key==System.Windows.Input.Key.Enter && selectedAlbum is not null){e.Handled=true;await ActivateSelectedAlbumAsync();}}
 void Albums_Click(object sender,RoutedEventArgs e)
 {
  if(ShowingCollectionContent && !librarySession && preferences.AlbumView && category=="all")
  {
   if(compactAlbumTracks)AlbumBack_Click(sender,e);
   return;
  }
  CancelAlbumFlight();ExitLibrarySession();ForgetAlbumReturn();compactAlbumTracks=false;
  if(category=="all")SetAlbumView(true,false);else{SetAlbumView(true,false,false);SetCategory("all","Коллекция");}LayoutAlbums(albumWidth);saveTimer.Stop();saveTimer.Start();QueueRevealPlayingItem(true);
  AnimateSection(AlbumSurface);InterfaceMotion.RevealRows(AlbumList,preferences);
 }
 void AlbumBack_Click(object sender,RoutedEventArgs e){var frame=CaptureAlbumMotion(AlbumHeaderArtwork);compactAlbumTracks=false;LayoutAlbums(albumWidth);RestoreAlbumReturn();InterfaceMotion.Fade(AlbumList,preferences,.76,210);AnimateAlbumCover(frame,false);}
 void SetAlbumView(bool value,bool save=true,bool update=true)
 {
  HideWave();HideHistory();preferences.AlbumView=value;AlbumSurface.Visibility=value?Visibility.Visible:Visibility.Collapsed;TrackGrid.Visibility=value?Visibility.Collapsed:Visibility.Visible;
  if(category=="all")ViewTitle.Text=Localizer.T(librarySession?"Библиотека":"Коллекция");
  CountLabel.Visibility=value?Visibility.Collapsed:Visibility.Visible;
  AllButton.Content=Localizer.T("Треки");
  SyncNavigationSelection();if(update)UpdateCounts();if(save)SavePreferences();
 }
 void LayoutAlbums(double width)
 {
  albumWidth=width;AlbumGridColumn.Width=new GridLength(1,GridUnitType.Star);AlbumDetailColumn.Width=new GridLength(0);
  ApplyLibraryPresentation();
  // Reserve a vertical scrollbar and the tile's padding, border and margin.
  double cardsWidth=width-SystemParameters.VerticalScrollBarWidth-4;
  // In a restored window, add a column rather than stretching a few covers.
  // Fullscreen and maximized layouts retain their existing density.
  double slots=cardsWidth/((librarySession?195:145)*CurrentAlbumScale);
  int columns=Math.Max(2,(int)(!fullscreen && WindowState==WindowState.Normal?Math.Ceiling(slots):Math.Floor(slots)));
  RefreshGalleryButton();var (gap,labels)=EffectiveGalleryDensity();
  GallerySlot=gap==0?17:gap==1?9:4;GalleryPad=new Thickness(gap==0?5:gap==1?2:0);GalleryMargin=new Thickness(0,0,gap==0?5:gap==1?3:2,gap==0?10:gap==1?4:2);
  GalleryInset=new GridLength(gap==0?1:gap==1?.4:0,GridUnitType.Star);
  TrackTileCaptionHeight=25+2+2*GalleryPad.Top+GalleryMargin.Bottom;
  GalleryTitle=labels==0?Visibility.Visible:Visibility.Collapsed;GalleryArtist=labels!=2?Visibility.Visible:Visibility.Collapsed;
  if(labels!=0)AlbumCaptionHeight=(labels==1?22:0)+2+GalleryPad.Top*2+GalleryMargin.Bottom;else if(gap>0)AlbumCaptionHeight-=gap==1?10:18;
  AlbumTileSize=Math.Max(80,Math.Floor(cardsWidth/columns)-GallerySlot);
  Grid.SetRow(AlbumDetail,0);Grid.SetColumn(AlbumDetail,0);Grid.SetColumnSpan(AlbumDetail,2);AlbumSurface.RowDefinitions[1].Height=new GridLength(0);AlbumDetail.Margin=new Thickness(0);
  AlbumList.Visibility=compactAlbumTracks?Visibility.Collapsed:Visibility.Visible;AlbumDetail.Visibility=compactAlbumTracks?Visibility.Visible:Visibility.Collapsed;AlbumBackButton.Visibility=compactAlbumTracks && !librarySession?Visibility.Visible:Visibility.Collapsed;
  FitAlbumDetailHeight();
 }
 void FitAlbumDetailHeight()
 {
  AlbumDetail.Height=double.NaN;
  double usableHeight=AlbumSurface.ActualHeight-(FooterSurface?.ActualHeight??0);
  bool shortView=usableHeight>0 && usableHeight<230;
  bool tinyLibrary=librarySession && usableHeight>0 && usableHeight<160;
  AlbumHeader.Visibility=shortView?Visibility.Collapsed:Visibility.Visible;
  AlbumTracksHeader.Visibility=tinyLibrary || preferences.AlbumTrackLayout is "tiles" or "groups" or "columns"?Visibility.Collapsed:Visibility.Visible;
  AlbumCompactTitle.Visibility=shortView && librarySession && !(tinyLibrary && selectedAlbum?.Versions.Count>1)?Visibility.Visible:Visibility.Collapsed;
  AlbumDetail.Padding=new Thickness(tinyLibrary?4:shortView?8:12);
  AlbumBackButton.Content=Localizer.T("← Альбомы")+(shortView?" · "+(selectedAlbum?.Title??""):"");
  AlbumBackButton.Padding=new Thickness(0,2,8,shortView?4:9);
  AlbumVersionSelector.Margin=new Thickness(0,0,0,shortView?3:12);
 }
 ContextMenu CreateProfilesMenu()
 {
  var menu=new ContextMenu();
  foreach(var profile in preferences.DeviceProfiles){var item=new MenuItem{Header=profile.Name,IsCheckable=true,IsChecked=profile.Id==preferences.ActiveProfileId};item.Click+=(_,_)=>UseProfile(profile);menu.Items.Add(item);}
  menu.Items.Add(new Separator());var edit=new MenuItem{Header=Localizer.T("Настроить профили…")};edit.Click+=(_,_)=>OpenProfiles();menu.Items.Add(edit);menu.PlacementTarget=ProfileButton;return menu;
 }
 void Profiles_Click(object sender,RoutedEventArgs e){var menu=CreateProfilesMenu();AnimateMenu(menu);menu.IsOpen=true;}
 void OpenProfiles(DeviceProfile? target=null)
 {
  if(profilesWindow is not null){if(target is not null)profilesWindow.SelectProfile(target);profilesWindow.Activate();return;}
  profilesWindow=new(preferences,()=>{ProfileButton.Content=ProfileLabel()+" ▾";SavePreferences();},()=>{if(profilesWindow?.SelectedProfile is DeviceProfile profile)UseProfile(profile,false);},enumerateOutputs){Owner=this};if(target is not null)profilesWindow.SelectProfile(target);profilesWindow.Closed+=(_,_)=>profilesWindow=null;profilesWindow.Show();
 }
 bool OutputAvailable(string mode,string device)
 {
  // Keep injected enumerators and ASIO checks unchanged; WASAPI endpoints can
  // be queried directly without resolving the friendly name of every device.
  if(mode!="ASIO" && enumerateOutputs==AudioPlayer.Devices && !string.IsNullOrWhiteSpace(device))
  {
   try{using var enumerator=new NAudio.CoreAudioApi.MMDeviceEnumerator();using var endpoint=enumerator.GetDevice(device);return (endpoint.State & NAudio.CoreAudioApi.DeviceState.Active)!=0;}
   catch(System.Runtime.InteropServices.COMException){ /* fall back to the existing full scan */ }
   catch(ArgumentException){ /* invalid or stale ID: use the existing full scan */ }
  }
  return enumerateOutputs(mode).Any(d=>d.Id==device);
 }
 string selectedOutputKey="",selectedOutputLabel="";
 string SelectedOutputLabel()
 {
  string key=preferences.Mode+"|"+preferences.Device;
  if(key!=selectedOutputKey){selectedOutputKey=key;try{selectedOutputLabel=enumerateOutputs(preferences.Mode).FirstOrDefault(d=>d.Id==preferences.Device)?.Label??(Localizer.Language=="en"?"Output unavailable":"Выход недоступен");}catch{selectedOutputLabel=Localizer.Language=="en"?"Output unavailable":"Выход недоступен";}}
  return selectedOutputLabel;
 }
 void PauseForProfileChange()
 {
  CaptureListeningPosition();
  playCancellation?.Cancel();if(audio.HasTrack)audio.SuspendForDeviceLoss();audio.CancelPreparedNext();openingTrack=false;pendingSeek=null;PlayButton.IsEnabled=true;SetPausedTileTrack(audio.IsPaused&&audio.HasTrack?current:null);foreach(var track in tracks)track.IsPlaying=false;
 }
 async void UseProfile(DeviceProfile profile,bool restoreRemembered=true)
 {
  if(!await EnsureAudioControlAsync())return;
  try
  {
   var target=profile.ResolveOutput(enumerateOutputs(profile.Mode));
   if(target is null){PauseForProfileChange();UpdateOutputLabels();SetPlayIcon();StatusText.Text=profile.Name+": выход недоступен · музыка на паузе. Подключи устройство или выбери выход профиля.";OpenProfiles(profile);return;}
   OutputMemory.Save(preferences);profile.Device=target.Id;profile.DeviceLabel=target.Label;PauseForProfileChange();deviceBlocked=false;disconnectedWindow?.Close();
   if(!restoreRemembered || !OutputMemory.Restore(preferences,profile.Mode,profile.Device,profile.Id))profile.Apply(preferences);
   controlsReady=false;VolumeSlider.Value=preferences.Volume*100;controlsReady=true;UpdateVolumeLabels();equalizer?.Close();comparisonWindow?.Close();audio.UpdateDsp(preferences);ProfileButton.Content=ProfileLabel()+" ▾";SavePreferences();UpdateOutputLabels();SetPlayIcon();StatusText.Text=Localizer.T("Профиль: ")+profile.Name+" · нажми Play для продолжения";
  }
  catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.T("Не удалось выбрать профиль: ")+ex.Message;}
 }
 void Comparison_Click(object sender,RoutedEventArgs e)
 {
  if(comparisonWindow is not null){comparisonWindow.PresentModeless();return;}
  equalizer?.Close();comparisonWindow=new(preferences,DspChanged,()=> (current??TrackGrid.SelectedItem as Track,audio.Position)){Owner=this};comparisonWindow.Closed+=(_,_)=>{comparisonWindow=null;SavePreferences();};comparisonWindow.PresentModeless();
 }
 void Gapless_Changed(object sender,RoutedEventArgs e){if(!controlsReady)return;preferences.Gapless=GaplessToggle.IsChecked==true;PrepareFollowingTrack();SavePreferences();}
 internal Task NextTrackReady {get;private set;}=Task.CompletedTask;
 void PrepareFollowingTrack()
 {
  if(audio.SourceReadDelayed || transportSettling)return;
  if(audio.Segment is not null || sleep.Mode=="end" || shuffled || current is null || deviceBlocked){audio.CancelPreparedNext();return;}
  Track? next=null;int index=queue.IndexOf(current);
  if(repeatMode==2)next=current;
  else if(index>=0 && index+1<queue.Count)next=queue[index+1];
  else if(repeatMode==1 && queue.Count>0)next=queue[0];
  NextTrackReady=audio.PrepareNextAsync(next,preferences.Gapless,MixChoice.From(preferences));
 }
 Task? deviceConnectionCheck;
 void CheckDeviceConnection()
 {
  if(++devicePollTicks%5!=0 || deviceBlocked || openingTrack || !audio.HasOutput || audio.Route=="Diagnostic output")return;
  BeginDeviceConnectionCheck();
 }
 void BeginDeviceConnectionCheck()
 {
  if(deviceConnectionCheck is {IsCompleted:false} || closing || deviceBlocked || openingTrack || !audio.HasOutput)return;
  string mode=preferences.Mode,device=preferences.Device,id=audio.EndpointId??device;var output=audio.OutputIdentity;
  deviceConnectionCheck=ProbeDeviceConnectionAsync(mode,device,id,output);
 }
 async Task ProbeDeviceConnectionAsync(string mode,string device,string id,object? output)
 {
  try
  {
   bool available=await Task.Run(()=>OutputAvailable(mode,id));
   // A slow driver may finish after a stop, profile change or output rebuild.
   if(closing || deviceBlocked || openingTrack || !audio.HasOutput || !ReferenceEquals(output,audio.OutputIdentity) || preferences.Mode!=mode || preferences.Device!=device || (audio.EndpointId??preferences.Device)!=id)return;
   if(!available)BlockDisconnectedOutput();
  }
  catch(Exception ex){if(!closing)App.Log(ex);}
 }
 void BlockDisconnectedOutput(string? reason=null,bool record=true)
 {
  CaptureListeningPosition();
  if(!deviceBlocked && !closing && record)RecordPlaybackProblem(reason:reason,disconnected:reason is null);
  if(deviceBlocked || closing)return;deviceBlocked=true;suspendedPosition=audio.Position;playCancellation?.Cancel();openingTrack=false;pendingSeek=null;PlayButton.IsEnabled=true;audio.CancelPreparedNext();
  try{audio.SuspendForDeviceLoss();}catch(Exception ex){App.Log(ex);}
  SetPausedTileTrack(audio.IsPaused&&audio.HasTrack?current:null);if(current is not null)current.IsPlaying=false;UpdateOutputLabels();SetPlayIcon();StatusText.Text=reason is null?"Устройство отключено · воспроизведение на паузе":"Аудиовыход остановлен · "+reason;
  disconnectedWindow=new DeviceDisconnectedWindow(preferences,ResumeSelectedOutput,reason){Owner=this};disconnectedWindow.Closed+=(_,_)=>disconnectedWindow=null;disconnectedWindow.Show();
 }
 void BlockOrReopenDisconnect()
 {
  if(disconnectedWindow is not null){disconnectedWindow.Activate();return;}
  disconnectedWindow=new DeviceDisconnectedWindow(preferences,ResumeSelectedOutput){Owner=this};disconnectedWindow.Closed+=(_,_)=>disconnectedWindow=null;disconnectedWindow.Show();
 }
 async Task<bool> ResumeSelectedOutput(string mode,string device)
 {
  string selectedMode=preferences.Mode,selectedDevice=preferences.Device;string? selectedProfile=preferences.ActiveProfileId;bool wasStopped=stoppedByUser;var request=playCancellation;
  try
  {
   bool available=await Task.Run(()=>OutputAvailable(mode,device));if(closing || !available || preferences.Mode!=selectedMode || preferences.Device!=selectedDevice || preferences.ActiveProfileId!=selectedProfile || stoppedByUser!=wasStopped || !ReferenceEquals(request,playCancellation))return false;
   bool sameRoute=preferences.Mode==mode && preferences.Device==device;string? profile=preferences.ActiveProfileId;
   OutputMemory.Save(preferences);bool restored=sameRoute || OutputMemory.Restore(preferences,mode,device);
   preferences.Mode=mode;preferences.Device=device;if(!restored)preferences.ChannelOffset=0;preferences.ActiveProfileId=sameRoute?profile:null;
   controlsReady=false;VolumeSlider.Value=preferences.Volume*100;controlsReady=true;UpdateVolumeLabels();equalizer?.Close();comparisonWindow?.Close();
   ProfileButton.Content=ProfileLabel()+" ▾";deviceBlocked=false;
   if(audio.HasTrack){audio.Resume(preferences);if(current is not null)current.IsPlaying=true;PrepareFollowingTrack();}
   else if(current is not null){await StartTrackAsync(current,false);SafeSeek(suspendedPosition);}
   SavePreferences();UpdateOutputLabels();SetPlayIcon();RecordPlaybackRecovery("Выбранный выход восстановлен по нажатию Play / «Продолжить»");return true;
  }
  catch(Exception ex){deviceBlocked=true;App.Log(ex);StatusText.Text=ex.Message;return false;}
 }
}

public sealed class DeviceDisconnectedWindow : StudioDialog
{
 readonly ComboBox modes=new(),devices=new();readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,FontSize=11};
 readonly System.Windows.Threading.DispatcherTimer refresh=new(){Interval=TimeSpan.FromSeconds(2)};bool refreshing,closed;
 public DeviceDisconnectedWindow(Preferences p,Func<string,string,Task<bool>> resume,string? reason=null)
 {
  Title=(reason is null?"Устройство отключено":"Аудиовыход остановлен")+" — D’AIR Pro";Width=430;Height=reason is null?355:460;ResizeMode=ResizeMode.NoResize;var root=new StackPanel{Margin=new Thickness(25)};Content=new Border{Background=(Brush)FindResource("Bg"),Child=root};
  if(reason is not null)root.Children.Add(new TextBlock{Text=reason,TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,0,0,14)});
  root.Children.Add(new TextBlock{Text=Localizer.T("Воспроизведение на паузе"),FontSize=21,Margin=new Thickness(0,0,0,10)});root.Children.Add(new TextBlock{Text=Localizer.T("Выбери выход для продолжения"),FontSize=12});root.Children.Add(modes);root.Children.Add(devices);root.Children.Add(status);
  modes.ItemsSource=new[]{"WASAPI Shared","WASAPI Exclusive","ASIO"};
  async void Refresh(){if(refreshing || closed || modes.SelectedItem is not string mode)return;refreshing=true;string? selected=(devices.SelectedItem as OutputDevice)?.Id;try{var items=await Task.Run(()=>AudioPlayer.Devices(mode));if(closed || modes.SelectedItem as string!=mode)return;if(!items.SequenceEqual(devices.Items.Cast<OutputDevice>())){devices.ItemsSource=items;devices.SelectedItem=items.FirstOrDefault(d=>d.Id==(selected??p.Device));}status.Text=devices.SelectedItem is null?"Устройство пока недоступно. Список обновляется автоматически.":"Выход готов. Нажми «Продолжить» или Play в плеере.";}catch(Exception ex){if(!closed)status.Text=ex.Message;}finally{refreshing=false;}}
  modes.SelectionChanged+=(_,_)=>Refresh();modes.SelectedItem=p.Mode;refresh.Tick+=(_,_)=>Refresh();refresh.Start();Closed+=(_,_)=>{closed=true;refresh.Stop();};
  var buttons=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,10,0,0)};root.Children.Add(buttons);var update=new Button{Content=Localizer.T("Обновить"),Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,10,0)};var next=new Button{Content=Localizer.T("Продолжить"),Padding=new Thickness(12,8,12,8)};buttons.Children.Add(update);buttons.Children.Add(next);update.Click+=(_,_)=>Refresh();
  next.Click+=async(_,_)=>{if(devices.SelectedItem is not OutputDevice selected){status.Text=Localizer.T("Выбери доступное устройство.");return;}next.IsEnabled=false;try{if(await resume((string)modes.SelectedItem,selected.Id))Close();else status.Text=Localizer.T("Не удалось открыть выход. Проверь устройство и режим.");}finally{next.IsEnabled=true;}};
 }
}
