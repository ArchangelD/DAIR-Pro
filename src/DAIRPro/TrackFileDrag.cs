using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DAIRPro;

internal sealed class TrackFileDragGesture
{
 const string SourceFormat="DAIRPro.TrackFileCopy";
 Track? track;
 Point origin;
 public const DragDropEffects AllowedEffects=DragDropEffects.Copy;
 public void Arm(Track? candidate,Point position){track=candidate;origin=position;}
 public void Cancel()=>track=null;
 public DataObject? Take(Point position,bool leftPressed)
 {
  if(!leftPressed){Cancel();return null;}
  if(track is null || (Math.Abs(position.X-origin.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(position.Y-origin.Y)<SystemParameters.MinimumVerticalDragDistance))return null;
  var candidate=track;Cancel();
  return CreateCopyData([candidate.Path]);
 }
 internal static DataObject? CreateCopyData(IEnumerable<string> paths)
 {
  var files=paths.Where(File.Exists).Select(System.IO.Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  if(files.Length==0)return null;
  var data=new DataObject();
  data.SetData(DataFormats.FileDrop,files);
  // Explorer receives a real file and may only copy it, even with Shift held.
  data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes((int)AllowedEffects)));
  data.SetData(SourceFormat,true);
  return data;
 }
 public static bool IsOwnCopy(IDataObject data)=>data.GetDataPresent(SourceFormat);
 public static DragDropEffects ImportEffect(IDataObject data,DragDropEffects allowed)=>!IsOwnCopy(data) && data.GetDataPresent(DataFormats.FileDrop)?allowed & DragDropEffects.Copy:DragDropEffects.None;
}

public partial class MainWindow
{
 readonly TrackFileDragGesture trackFileDrag=new();
 System.Windows.Media.ImageSource? currentDragArtwork;
 void InitializeTrackFileDrag()
 {
  foreach(var list in new UIElement[]{TrackGrid,AlbumTracks,TrackCards})
  {
   list.AddHandler(PreviewMouseLeftButtonDownEvent,new MouseButtonEventHandler(TrackFile_MouseDown),true);
   list.AddHandler(PreviewMouseMoveEvent,new MouseEventHandler(TrackFile_MouseMove),true);
   list.AddHandler(PreviewMouseLeftButtonUpEvent,new MouseButtonEventHandler((_,_)=>trackFileDrag.Cancel()),true);
  }
  Deactivated+=(_,_)=>trackFileDrag.Cancel();
  AddHandler(PreviewDragEnterEvent,new DragEventHandler(Files_DragOver),true);
  AddHandler(PreviewDragOverEvent,new DragEventHandler(Files_DragOver),true);
 }
 void ArmTrackFileDrag(object sender,DependencyObject? source,Point position)
 {
  var row=source is null?null:ItemsControl.ContainerFromElement((ItemsControl)sender,source);
  var track=row switch{DataGridRow gridRow=>gridRow.Item as Track,ListBoxItem item=>item.Content as Track,_=>null};
  trackFileDrag.Arm(track,position);currentDragArtwork=track?.Thumbnail;
 }
 void TrackFile_MouseDown(object sender,MouseButtonEventArgs e)
 {
  // Let WPF select the clicked row and handle a normal double-click itself.
  if(e.ClickCount!=1){trackFileDrag.Cancel();return;}
  ArmTrackFileDrag(sender,e.OriginalSource as DependencyObject,e.GetPosition(this));
 }
 void TrackFile_MouseMove(object sender,MouseEventArgs e)
 {
  var data=trackFileDrag.Take(e.GetPosition(this),e.LeftButton==MouseButtonState.Pressed);
  if(data is null)return;
  e.Handled=true;
  try{FileDragPreview.Run((UIElement)sender,data,InterfaceMotion.Enabled(preferences) && preferences.AnimateArtwork,[currentDragArtwork]);}
  catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.T("Не удалось перетащить файл. Попробуй ещё раз.");}
  finally{trackFileDrag.Cancel();}
 }
 internal static bool IsNavigationDrag(IDataObject data)=>data.GetDataPresent(NavigationDragFormat);
 void Files_DragOver(object sender,DragEventArgs e)
 {
  if(IsNavigationDrag(e.Data))return;
  e.Effects=TrackFileDragGesture.ImportEffect(e.Data,e.AllowedEffects);
  e.Handled=true;
 }
}
