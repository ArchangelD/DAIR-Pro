using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DAIRPro;

internal sealed class BrowserFileDragGesture
{
 BrowserEntry[]? armed;Point origin;
 internal void Arm(IEnumerable<BrowserEntry> candidates,Point position){armed=candidates.Where(x=>!x.IsFolder).ToArray();origin=position;}
 internal void Cancel()=>armed=null;
 internal DataObject? Take(Point position,bool leftPressed)
 {
  if(!leftPressed){Cancel();return null;}
  if(armed is null || Math.Abs(position.X-origin.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(position.Y-origin.Y)<SystemParameters.MinimumVerticalDragDistance)return null;
  var files=armed;Cancel();return TrackFileDragGesture.CreateCopyData(files.Select(x=>x.Path));
 }
}

internal sealed partial class FileBrowserWindow
{
 internal readonly BrowserFileDragGesture browserFileDrag=new();
 BrowserEntry[] dragSelection=[];
 internal void ArmBrowserFileDrag(BrowserEntry? clicked,Point position,bool keepSelection)
 {
  dragSelection=clicked is null?[]:keepSelection && entries.SelectedItems.Contains(clicked)?entries.SelectedItems.OfType<BrowserEntry>().ToArray():[clicked];
  browserFileDrag.Arm(dragSelection,position);
 }
 void InitializeBrowserFileDrag()
 {
  entries.AllowDrop=true;
  entries.PreviewDragOver+=BrowserFileDragOver;
  entries.PreviewDragEnter+=BrowserFileDragOver;
  entries.Drop+=BrowserFileDrop;
  entries.AddHandler(PreviewMouseLeftButtonDownEvent,new MouseButtonEventHandler((_,e)=>{
   if(e.ClickCount!=1){browserFileDrag.Cancel();dragSelection=[];return;}
   var source=e.OriginalSource as DependencyObject;var row=source is null?null:ItemsControl.ContainerFromElement(entries,source) as ListBoxItem;
   ArmBrowserFileDrag(row?.DataContext as BrowserEntry,e.GetPosition(this),Keyboard.Modifiers==ModifierKeys.None);
  }),true);
  entries.AddHandler(PreviewMouseLeftButtonUpEvent,new MouseButtonEventHandler((_,_)=>{browserFileDrag.Cancel();dragSelection=[];}),true);
  entries.AddHandler(PreviewMouseMoveEvent,new MouseEventHandler((_,e)=>{
   var data=browserFileDrag.Take(e.GetPosition(this),e.LeftButton==MouseButtonState.Pressed);if(data is null)return;
   // WPF collapses an extended selection on mouse-down; restore it only once a drag starts.
   if(dragSelection.Length>1){entries.SelectedItems.Clear();foreach(var item in dragSelection)if(entries.Items.Contains(item))entries.SelectedItems.Add(item);}
   e.Handled=true;
   try{var p=AppearanceOwner?.MotionPreferences;FileDragPreview.Run(entries,data,p is not null && InterfaceMotion.Enabled(p) && p.AnimateArtwork,dragSelection.Take(3).Select(item=>item.Artwork?.Thumbnail??item.ImagePreview?.Thumbnail));}
   catch(Exception ex){App.Log(ex);status.Text=Tr("Не удалось перетащить файл. Попробуй ещё раз.","Could not drag the file. Please try again.");}
   finally{browserFileDrag.Cancel();dragSelection=[];}
  }),true);
  Deactivated+=(_,_)=>{browserFileDrag.Cancel();dragSelection=[];};
 }
 internal string? BrowserDropFolder(DependencyObject? source)
 {
  var row=source is null?null:ItemsControl.ContainerFromElement(entries,source) as ListBoxItem;
  string target=row?.DataContext is BrowserEntry {IsFolder:true} folder?folder.Path:CurrentFolder;
  return !string.IsNullOrWhiteSpace(target)?target:null;
 }
 void BrowserFileDragOver(object sender,DragEventArgs e)
 {
  e.Effects=TrackFileDragGesture.IsOwnCopy(e.Data) && e.Data.GetDataPresent(DataFormats.FileDrop) && BrowserDropFolder(e.OriginalSource as DependencyObject) is not null && (e.AllowedEffects & DragDropEffects.Copy)!=0?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
 }
 async void BrowserFileDrop(object sender,DragEventArgs e)
 {
  e.Handled=true;var target=BrowserDropFolder(e.OriginalSource as DependencyObject);
  if(target is null || !TrackFileDragGesture.IsOwnCopy(e.Data) || (e.AllowedEffects & DragDropEffects.Copy)==0 || e.Data.GetData(DataFormats.FileDrop) is not string[] files){e.Effects=DragDropEffects.None;return;}
  var eligible=files.Where(File.Exists).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  if(eligible.Length==0 || eligible.Any(path=>string.Equals(path,Path.GetFullPath(Path.Combine(target,Path.GetFileName(path))),StringComparison.OrdinalIgnoreCase)))
  {e.Effects=DragDropEffects.None;status.Text=Tr("Выбери другую папку для копирования.","Choose a different folder for copying.");return;}
  e.Effects=DragDropEffects.Copy;await CopyBrowserFilesAsync(eligible,target);
 }
 internal Func<IReadOnlyList<string>,string,IntPtr,Task<BrowserShellCopy.Result>> CopyBrowserOperation=BrowserShellCopy.CopyAsync;
 internal async Task CopyBrowserFilesAsync(string[] eligible,string target)
 {
  int navigationAtDrop=generation,searchAtDrop=searchRevision;
  status.Text=Tr("Копирую файлы…","Copying files…");
  try
  {
   // The Shell may skip or rename an existing file. Only identify unambiguous new names.
   var candidates=await Task.Run(()=>eligible.GroupBy(Path.GetFileName,StringComparer.OrdinalIgnoreCase)
    .Where(g=>g.Count()==1).Select(g=>(Source:g.Single(),Destination:Path.Combine(target,g.Key!)))
    .Where(x=>!File.Exists(x.Destination) && !Directory.Exists(x.Destination))
    .Select(x=>(x.Destination,Length:new FileInfo(x.Source).Length)).ToArray());
   var result=await CopyBrowserOperation(eligible,target,new WindowInteropHelper(this).Handle);
   if(closed)return;
   if(result.Code!=0 || result.Aborted){status.Text=result.Aborted?Tr("Копирование отменено. Некоторые файлы могли скопироваться.","Copy cancelled. Some files may have been copied."):Tr("Не удалось скопировать файлы.","Could not copy the files.");return;}
   var found=await Task.Run(()=>candidates.Where(x=>{try{var f=new FileInfo(x.Destination);return f.Exists && f.Length==x.Length;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}).Select(x=>x.Destination).ToHashSet(StringComparer.OrdinalIgnoreCase));
   if(closed)return;
   if(generation!=navigationAtDrop || searchRevision!=searchAtDrop){status.Text=Tr("Копирование завершено. Проверь папку назначения.","Copy finished. Check the destination folder.");return;}
   bool same=string.Equals(CurrentFolder,target,StringComparison.OrdinalIgnoreCase);
   if(same && browserSearch.Text.Length>0)browserSearch.Text="";
   if(!await NavigateAsync(target,!same) || closed)return;
   entries.SelectedItems.Clear();var selected=CurrentEntries.Where(x=>!x.IsFolder && found.Contains(x.Path)).ToArray();
   foreach(var item in selected)entries.SelectedItems.Add(item);
   if(selected.Length>0){entries.ScrollIntoView(selected[0]);await Dispatcher.InvokeAsync(()=>entries.ScrollIntoView(selected[0]),System.Windows.Threading.DispatcherPriority.Loaded);}
   status.Text=selected.Length==eligible.Length?Tr("Скопированные файлы показаны и выделены.","Copied files are shown and selected."):Tr("Проверь папку: некоторые файлы могли быть пропущены или переименованы.","Check the folder: some files may have been skipped or renamed.");
  }
  catch(Exception ex){if(!closed){App.Log(ex);status.Text=Tr("Не удалось завершить проверку копирования: ","Could not finish checking the copy: ")+ex.Message;}}
 }
}

internal static class BrowserShellCopy
{
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct ShellFileOperation
 {
  internal IntPtr Window;internal uint Function;internal IntPtr From;internal IntPtr To;internal ushort Flags;
  [MarshalAs(UnmanagedType.Bool)] internal bool Aborted;
  internal IntPtr NameMappings;internal IntPtr ProgressTitle;
 }
 [DllImport("shell32.dll",CharSet=CharSet.Unicode,EntryPoint="SHFileOperationW")]
 static extern int SHFileOperation(ref ShellFileOperation operation);
 internal readonly record struct Result(int Code,bool Aborted);
 internal static Task<Result> CopyAsync(IReadOnlyList<string> files,string target,IntPtr owner)
 {
  if(files.Count==0 || string.IsNullOrWhiteSpace(target))throw new ArgumentException("A destination and at least one file are required.");
  var completion=new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
  var thread=new Thread(()=>{
   IntPtr from=IntPtr.Zero,to=IntPtr.Zero;
   try
   {
    from=Marshal.StringToHGlobalUni(string.Join('\0',files)+"\0\0");to=Marshal.StringToHGlobalUni(target+"\0\0");
    // FO_COPY with no silent or no-confirmation flags keeps the normal Windows collision dialog.
    var operation=new ShellFileOperation{Window=owner,Function=2,From=from,To=to,Flags=0};int code=SHFileOperation(ref operation);completion.SetResult(new(code,operation.Aborted));
   }
   catch(Exception ex){completion.SetException(ex);}
   finally{if(from!=IntPtr.Zero)Marshal.FreeHGlobal(from);if(to!=IntPtr.Zero)Marshal.FreeHGlobal(to);}
  }){IsBackground=true,Name="DAIRPro file copy"};thread.SetApartmentState(ApartmentState.STA);thread.Start();return completion.Task;
 }
}
