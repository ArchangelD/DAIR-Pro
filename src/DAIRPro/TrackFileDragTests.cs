using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace DAIRPro;
public partial class MainWindow
{
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern uint DragQueryFile(IntPtr drop,uint index,StringBuilder? path,uint size);
 [DllImport("ole32.dll")]static extern void ReleaseStgMedium(ref STGMEDIUM medium);
 void VerifyTrackFileCopy(string directory,string file)
 {
  void Check(bool value,string message){if(!value)throw new Exception(message);}
  var gesture=new TrackFileDragGesture();var origin=new Point(10,10);var moved=new Point(10+SystemParameters.MinimumHorizontalDragDistance+1,10);
  var source=new Track{Path=file};var bytes=File.ReadAllBytes(file);
  gesture.Arm(source,origin);Check(gesture.Take(origin,true) is null,"A click started a file drag");
  Check(gesture.Take(new Point(10.1,10.1),true) is null,"Tiny pointer movement started a file drag");
  var data=gesture.Take(moved,true)!;Check(data is not null,"A left-button drag did not prepare the file");
  Check(gesture.Take(moved,true) is null,"One gesture started a second drag");
  Check(TrackFileDragGesture.AllowedEffects==DragDropEffects.Copy && TrackFileDragGesture.IsOwnCopy(data!),"Drag allowed moving or lost its own-drop marker");
  Check(((string[])data!.GetData(DataFormats.FileDrop)).SequenceEqual(new[]{file}),"Drag copied a different selected file");
  Check(BitConverter.ToInt32(((MemoryStream)data.GetData("Preferred DropEffect")).ToArray())==1,"Explorer preferred effect is not copy");
  var format=new FORMATETC{cfFormat=15,dwAspect=DVASPECT.DVASPECT_CONTENT,lindex=-1,tymed=TYMED.TYMED_HGLOBAL};
  ((System.Runtime.InteropServices.ComTypes.IDataObject)data).GetData(ref format,out var medium);
  try
  {
   Check(DragQueryFile(medium.unionmember,uint.MaxValue,null,0)==1,"Native Explorer payload has wrong file count");
   var path=new StringBuilder(checked((int)DragQueryFile(medium.unionmember,0,null,0)+1));
   DragQueryFile(medium.unionmember,0,path,(uint)path.Capacity);Check(path.ToString()==file,"Native Explorer payload changed Unicode path");
  }
  finally{ReleaseStgMedium(ref medium);}
  gesture.Arm(source,origin);Check(gesture.Take(moved,false) is null && gesture.Take(moved,true) is null,"Released mouse started a stale drag");
  gesture.Arm(source,origin);gesture.Cancel();Check(gesture.Take(moved,true) is null,"Cancelled gesture started a drag");
  gesture.Arm(new Track{Path=Path.Combine(directory,"missing.flac")},origin);Check(gesture.Take(moved,true) is null,"Missing file was offered to Explorer");
  gesture.Arm(new Track{Path=file,CuePath="album.cue"},origin);Check(((string[])gesture.Take(moved,true)!.GetData(DataFormats.FileDrop)).Single()==file,"CUE did not supply the real source file");
  RenderPreview(Path.Combine(directory,"drag-source.png"));
  var row=TrackGrid.ItemContainerGenerator.ContainerFromItem(tracks.First(t=>t.Path==file)) as DataGridRow;
  Check(row is not null,"Actual track row was not generated");
  TrackGrid.SelectedItem=tracks.First(t=>t.Path!=file);
  ArmTrackFileDrag(TrackGrid,row,origin);Check(((string[])trackFileDrag.Take(moved,true)!.GetData(DataFormats.FileDrop)).Single()==file,"Track row dragged the previously selected file");
  ArmTrackFileDrag(TrackGrid,TrackGrid,origin);Check(trackFileDrag.Take(moved,true) is null,"Empty space armed file copy");
  SetAlbumView(true);OpenAlbumTracks();RenderPreview(Path.Combine(directory,"drag-album-source.png"));
  var albumTrack=selectedAlbum!.Tracks.First();
  var albumRow=AlbumTracks.ItemContainerGenerator.ContainerFromItem(albumTrack) as ListBoxItem;
  Check(albumRow is not null,"Actual album track row was not generated");
  ArmTrackFileDrag(AlbumTracks,albumRow,origin);Check(((string[])trackFileDrag.Take(moved,true)!.GetData(DataFormats.FileDrop)).Single()==albumTrack.Path,"Album track row did not offer its source file");
  Check(TrackFileDragGesture.ImportEffect(data,DragDropEffects.Copy)==DragDropEffects.None,"Internal drag was accepted by DAIRPro");
  var external=new DataObject(DataFormats.FileDrop,new[]{file});
  Check(TrackFileDragGesture.ImportEffect(external,DragDropEffects.Copy|DragDropEffects.Move)==DragDropEffects.Copy,"External file import no longer offered copy");
  Check(File.Exists(file) && File.ReadAllBytes(file).SequenceEqual(bytes),"Drag preparation changed the source file");
 }
}
