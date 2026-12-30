using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ShapePath=System.Windows.Shapes.Path;
namespace DAIRPro;
public partial class MainWindow
{
 Button missingArtworkFilter=null!;
 bool missingArtworkOnly,missingArtworkFailed;
 int missingArtworkChecked,missingArtworkTotal;
 readonly Dictionary<Track,bool> missingArtworkResults=new();
 readonly HashSet<Track> missingArtworkObserved=new();
 readonly DispatcherTimer missingArtworkRefresh=new(){Interval=TimeSpan.FromMilliseconds(250)};
 CancellationTokenSource? missingArtworkScan;
 void InitializeMissingArtworkFilter()
 {
  missingArtworkFilter=new Button{Name="MissingArtworkFilter",Style=(Style)FindResource("IconButton"),Width=30,Margin=new Thickness(0,0,4,0)};
  var canvas=new Canvas{Width=24,Height=24,IsHitTestVisible=false};
  var glyph=new ShapePath{Data=Geometry.Parse("M20.5,15 V19.5 Q20.5,21 19,21 H4 Q2.5,21 2.5,19.5 V4.5 Q2.5,3 4,3 H19 Q20.5,3 20.5,4.5 V7 M3,17 L8.5,11.5 L13,16 M12,6.5 L22,16"),StrokeThickness=1.35,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
  glyph.SetBinding(ShapePath.StrokeProperty,new System.Windows.Data.Binding("Foreground"){Source=missingArtworkFilter});
  canvas.Children.Add(glyph);missingArtworkFilter.Content=canvas;
  SearchSurface.ColumnDefinitions.Insert(1,new ColumnDefinition{Width=GridLength.Auto});
  Grid.SetColumn(SearchFrame,2);Grid.SetColumn(missingArtworkFilter,1);SearchSurface.Children.Add(missingArtworkFilter);
  missingArtworkFilter.Click+=MissingArtwork_Click;missingArtworkRefresh.Tick+=(_,_)=>{missingArtworkRefresh.Stop();_ = ScanMissingArtworkAsync();};
  tracks.CollectionChanged+=(_,_)=>{if(missingArtworkOnly){ObserveMissingArtworkTracks();ScheduleMissingArtworkScan();}};
  PresentMissingArtworkFilter();
 }
 bool MissingArtworkMatches(Track track)=>!missingArtworkOnly||missingArtworkResults.TryGetValue(track,out bool missing)&&missing;
 void MissingArtwork_Click(object sender,RoutedEventArgs e)
 {
  if(closing)return;
  if(missingArtworkOnly){StopMissingArtworkFilter();view?.Refresh();UpdateCounts();return;}
  // Keep the loaded collection or folder library; turn on the filter in the track view.
  HideWave();HideHistory();compactAlbumTracks=false;SetAlbumView(false,false,false);
  missingArtworkOnly=true;missingArtworkFailed=false;missingArtworkChecked=0;missingArtworkTotal=tracks.Count;
  ObserveMissingArtworkTracks();SetCategory("all",librarySession?"Библиотека":"Коллекция");
  _ = ScanMissingArtworkAsync();
 }
 void ObserveMissingArtworkTracks()
 {
  var currentTracks=tracks.ToHashSet();
  foreach(var old in missingArtworkObserved.Where(t=>!currentTracks.Contains(t)).ToArray())
  {old.ArtworkInvalidated-=MissingArtworkTrackChanged;old.PropertyChanged-=MissingArtworkTrackPropertyChanged;missingArtworkObserved.Remove(old);missingArtworkResults.Remove(old);}
  foreach(var track in currentTracks)
   if(missingArtworkObserved.Add(track)){track.ArtworkInvalidated+=MissingArtworkTrackChanged;track.PropertyChanged+=MissingArtworkTrackPropertyChanged;}
 }
 void MissingArtworkTrackPropertyChanged(object? sender,System.ComponentModel.PropertyChangedEventArgs e)
 {if(sender is Track track&&e.PropertyName==nameof(Track.IsUnavailable))MissingArtworkTrackChanged(track);}
 void MissingArtworkTrackChanged(Track track)
 {
  if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(new Action(()=>MissingArtworkTrackChanged(track)));return;}
  if(!missingArtworkOnly||closing||!missingArtworkObserved.Contains(track))return;
  missingArtworkResults.Remove(track);ScheduleMissingArtworkScan();
 }
 void ScheduleMissingArtworkScan()
 {
  if(!missingArtworkOnly||closing)return;
  missingArtworkScan?.Cancel();missingArtworkRefresh.Stop();missingArtworkRefresh.Start();
  missingArtworkChecked=missingArtworkResults.Count;missingArtworkTotal=tracks.Count;PresentMissingArtworkFilter();
 }
 async Task ScanMissingArtworkAsync()
 {
  if(!missingArtworkOnly||closing)return;
  missingArtworkScan?.Cancel();missingArtworkFailed=false;var source=new CancellationTokenSource();missingArtworkScan=source;var token=source.Token;
  var snapshot=tracks.Select(t=>(Original:t,Input:new Track{Path=t.Path,CuePath=t.CuePath,TrackNumber=t.TrackNumber,IsUnavailable=t.IsUnavailable})).ToArray();
  var known=new Dictionary<Track,bool>(missingArtworkResults);
  missingArtworkChecked=known.Count;missingArtworkTotal=snapshot.Length;PresentMissingArtworkFilter();
  try
  {
   int checkedCount=known.Count;
   var progress=new Progress<(int Checked,KeyValuePair<Track,bool>[] Batch)>(p=>{if(ReferenceEquals(missingArtworkScan,source)&&!token.IsCancellationRequested&&!closing){missingArtworkChecked=p.Checked;foreach(var entry in p.Batch)missingArtworkResults[entry.Key]=entry.Value;view?.Refresh();UpdateCounts();}});
   var results=await Task.Run(()=>{
    var batch=new List<KeyValuePair<Track,bool>>();long reportAt=Environment.TickCount64;
    foreach(var item in snapshot)
    {
     token.ThrowIfCancellationRequested();if(known.ContainsKey(item.Original))continue;
     MediaWork.Checkpoint(token);
     var t=item.Input;
     // A real, displayable embedded, folder or local library cover counts.
     // Unavailable audio files are not advertised as missing artwork.
     bool missing=!t.IsUnavailable&&File.Exists(t.Path)&&PersistentThumbnails.TryRead(t,out _)==null&&Library.Cover(t,32)==null;
     known[item.Original]=missing;
     checkedCount++;batch.Add(new(item.Original,missing));if(batch.Count>=32&&Environment.TickCount64-reportAt>=750){((IProgress<(int Checked,KeyValuePair<Track,bool>[] Batch)>)progress).Report((checkedCount,batch.ToArray()));batch.Clear();reportAt=Environment.TickCount64;}
    }
    return known;
   },token);
   if(token.IsCancellationRequested||!ReferenceEquals(missingArtworkScan,source)||!missingArtworkOnly||closing)return;
   missingArtworkResults.Clear();foreach(var entry in results)missingArtworkResults.Add(entry.Key,entry.Value);
   missingArtworkChecked=missingArtworkTotal;missingArtworkScan=null;
   view?.Refresh();UpdateCounts();
  }
  catch(OperationCanceledException){}
  catch(Exception ex){if(!closing){if(ReferenceEquals(missingArtworkScan,source)&&!token.IsCancellationRequested)missingArtworkFailed=true;App.Log(ex);}}
  finally{if(ReferenceEquals(missingArtworkScan,source)){missingArtworkScan=null;PresentMissingArtworkFilter();}source.Dispose();}
 }
 void PresentMissingArtworkFilter()
 {
  if(missingArtworkFilter is null)return;
  bool running=missingArtworkOnly&&!missingArtworkFailed&&(missingArtworkScan!=null||missingArtworkRefresh.IsEnabled||missingArtworkChecked<missingArtworkTotal);
  string name=Localizer.Phrase("Без обложки","Missing artwork");
  string hint=missingArtworkOnly?(running?Localizer.Phrase($"Проверяю обложки: {missingArtworkChecked}/{missingArtworkTotal}",$"Checking artwork: {missingArtworkChecked}/{missingArtworkTotal}"):Localizer.Phrase($"Без обложки: {missingArtworkResults.Count(x=>x.Value)}",$"Missing artwork: {missingArtworkResults.Count(x=>x.Value)}"))+Localizer.Phrase(" · нажми, чтобы снять фильтр"," · click to clear filter"):Localizer.Phrase("Без обложки · показать треки без изображений","Missing artwork · show tracks without artwork");
  if(missingArtworkFailed)hint=Localizer.Phrase("Проверка прервана · нажми, чтобы снять фильтр и повторить","Check interrupted · click to clear and retry");
  missingArtworkFilter.ToolTip=hint;
  AutomationProperties.SetName(missingArtworkFilter,name);AutomationProperties.SetHelpText(missingArtworkFilter,hint);
  missingArtworkFilter.Background=missingArtworkOnly?new SolidColorBrush(Color.FromArgb(56,180,185,196)):Brushes.Transparent;
  missingArtworkFilter.SetResourceReference(Control.ForegroundProperty,missingArtworkOnly?"Accent":"Muted");
  if(missingArtworkOnly&&ShowingCollectionContent&&EmptyState.IsVisible&&tracks.Count>0)
  {
   if(running){EmptyTitle.Text=Localizer.Phrase("Проверяю обложки…","Checking artwork…");EmptyHint.Text=Localizer.Phrase($"Проверено: {missingArtworkChecked} из {missingArtworkTotal}",$"Checked: {missingArtworkChecked} of {missingArtworkTotal}");}
   else if(missingArtworkFailed){EmptyTitle.Text=Localizer.Phrase("Проверка прервана","Check interrupted");EmptyHint.Text=hint;}
   else if(!missingArtworkResults.Values.Any(v=>v)){EmptyTitle.Text=Localizer.Phrase("Все доступные треки с обложками","All available tracks have artwork");EmptyHint.Text=Localizer.Phrase("Нажми «Без обложки», чтобы вернуться ко всей коллекции","Click Missing artwork to show the full collection");}
  }
 }
 void StopMissingArtworkFilter()
 {
  missingArtworkOnly=false;missingArtworkFailed=false;missingArtworkRefresh.Stop();missingArtworkScan?.Cancel();missingArtworkScan=null;
  foreach(var t in missingArtworkObserved){t.ArtworkInvalidated-=MissingArtworkTrackChanged;t.PropertyChanged-=MissingArtworkTrackPropertyChanged;}
  missingArtworkObserved.Clear();missingArtworkResults.Clear();missingArtworkChecked=missingArtworkTotal=0;PresentMissingArtworkFilter();
 }
}
