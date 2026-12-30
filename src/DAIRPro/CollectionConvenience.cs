using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
namespace DAIRPro;

public partial class MainWindow
{
 sealed record CollectionUndo(string Label,Track[] Before,Track[] After,Track[] QueueBefore,Track[] QueueAfter);
 readonly List<CollectionUndo> collectionUndo=[];
 void InitializeCollectionConvenience()
 {
  preferences.AlbumScale=double.IsFinite(preferences.AlbumScale)?Math.Clamp(preferences.AlbumScale,.65,1.65):1;
  preferences.AlbumFullscreenScale=double.IsFinite(preferences.AlbumFullscreenScale??preferences.AlbumScale)?Math.Clamp(preferences.AlbumFullscreenScale??preferences.AlbumScale,.65,1.65):1;
  AlbumList.PreviewMouseWheel+=(_,e)=>{if(Keyboard.Modifiers!=ModifierKeys.Control)return;e.Handled=true;ChangeAlbumScale(e.Delta>0?1.1:1/1.1);};
  var sizing=new MenuItem{Header=Localizer.T("Размер обложек")};
  foreach(var (label,value) in new[]{("Меньше",.8),("Обычный",1d),("Крупнее",1.3)}){var item=new MenuItem{Header=label};item.Click+=(_,_)=>SetAlbumScale(value);sizing.Items.Add(item);}AddButton.ContextMenu.Items.Add(sizing);
  var adjust=new MenuItem{Header=Localizer.T("Настроить масштаб…")};adjust.Click+=(_,_)=>OpenAppearance();sizing.Items.Add(new Separator());sizing.Items.Add(adjust);
  foreach(var menu in new[]{AddButton.ContextMenu,TrackGrid.ContextMenu,AlbumTracks.ContextMenu})
  {
   var undo=new MenuItem{Header=Localizer.T("Отменить последнее действие"),InputGestureText="Ctrl+Z"};undo.Click+=(_,_)=>UndoCollectionAction();menu.Items.Add(undo);
   menu.Opened+=(_,_)=>{undo.IsEnabled=CanUndoCollection();undo.Header=undo.IsEnabled?"Отменить: "+collectionUndo[^1].Label:"Отменить последнее действие";};
  }
  QueueList.ContextMenu??=new ContextMenu();var queueUndo=new MenuItem{Header=Localizer.T("Отменить изменение очереди"),InputGestureText="Ctrl+Z"};queueUndo.Click+=(_,_)=>UndoCollectionAction();QueueList.ContextMenu.Items.Add(queueUndo);QueueList.ContextMenu.Opened+=(_,_)=>queueUndo.IsEnabled=CanUndoCollection();
  MakeMetadataLink(InspectorArtist,()=>BrowseMetadata("artist",inspectorTrack?.Artist??""),"Показать альбомы исполнителя");
  MakeMetadataLink(InspectorGenre,()=>
  {
   var genres=(inspectorTrack?.Genre??"").Split('·',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
   if(genres.Length<=1){BrowseMetadata("genre",genres.FirstOrDefault()??"");return;}
   var menu=new ContextMenu{PlacementTarget=InspectorGenre};foreach(string genre in genres){var item=new MenuItem{Header=genre};item.Click+=(_,_)=>BrowseMetadata("genre",genre);menu.Items.Add(item);}menu.IsOpen=true;
  },"Показать альбомы этого жанра");
 }
 void MakeMetadataLink(TextBlock text,Action action,string label)
 {
  text.Cursor=Cursors.Hand;text.Focusable=true;System.Windows.Automation.AutomationProperties.SetName(text,label);text.ToolTip=label;
  text.MouseEnter+=(_,_)=>text.TextDecorations=TextDecorations.Underline;text.MouseLeave+=(_,_)=>text.TextDecorations=null;
  text.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;action();};text.KeyDown+=(_,e)=>{if(e.Key is Key.Enter or Key.Space){e.Handled=true;action();}};
 }
 void BrowseMetadata(string field,string value)
 {
  if(string.IsNullOrWhiteSpace(value) || importing)return;
  HideHistory();compactAlbumTracks=false;SetCategory("all",librarySession?"Библиотека":"Коллекция");SetAlbumView(true,false);
  SearchBox.Text=field+":\""+value.Replace('"',' ').Trim()+"\"";ApplySearch();LayoutAlbums(albumWidth);StatusText.Text=(field=="artist"?"Альбомы исполнителя: ":"Жанр: ")+value;
 }
 double CurrentAlbumScale=>fullscreen?preferences.AlbumFullscreenScale??preferences.AlbumScale:preferences.AlbumScale;
 void ChangeAlbumScale(double multiplier)=>SetAlbumScale(CurrentAlbumScale*multiplier);
 void SetAlbumScale(double value)
 {
  value=Math.Clamp(double.IsFinite(value)?value:1,.65,1.65);if(Math.Abs(value-CurrentAlbumScale)<.001)return;
  SmoothScrolling.For(AlbumList)?.Cancel();if(fullscreen)preferences.AlbumFullscreenScale=value;else preferences.AlbumScale=value;LayoutAlbums(albumWidth);saveTimer.Stop();saveTimer.Start();
  StatusText.Text=$"Размер обложек · {value:P0} · Ctrl + колесо";
 }
 void RememberCollectionAction(string label,Track[] before,Track[] queueBefore)
 {
  if(before.SequenceEqual(tracks) && queueBefore.SequenceEqual(queue))return;
  if(collectionUndo.Count>0 && (!collectionUndo[^1].After.SequenceEqual(before) || !collectionUndo[^1].QueueAfter.SequenceEqual(queueBefore)))collectionUndo.Clear();
  collectionUndo.Add(new(label,before,tracks.ToArray(),queueBefore,queue.ToArray()));if(collectionUndo.Count>20)collectionUndo.RemoveAt(0);
 }
 bool CanUndoCollection()
 {
  if(collectionUndo.Count==0)return false;var action=collectionUndo[^1];
  if(!action.After.SequenceEqual(tracks) || !action.QueueAfter.SequenceEqual(queue)){collectionUndo.Clear();return false;}
  return !importing && !committingArtwork && !editingTags && !openingTrack;
 }
 bool UndoCollectionAction()
 {
  if(!CanUndoCollection())return false;var action=collectionUndo[^1];collectionUndo.RemoveAt(collectionUndo.Count-1);
  var place=CaptureBrowsingViewport();place.Prime();if(!action.Before.SequenceEqual(tracks))tracks.ReplaceAll(action.Before);queue=action.QueueBefore.ToList();RefreshQueue();Renumber();UpdateCounts();SetPlayIcon();PrepareFollowingTrack();SavePreferences();place.Restore();StatusText.Text=Localizer.T("Отменено: ")+action.Label+" · воспроизведение сохранено";return true;
 }
 static bool IsTextEditing(DependencyObject? source)
 {for(var current=source;current is not null;current=SmoothScrolling.Parent(current))if(current is TextBoxBase || current is ComboBox {IsEditable:true})return true;return false;}
}
