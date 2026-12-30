using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using NAudio.Wave;

namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyFileBrowserAsync(string directory)
 {
  var checks=new List<string>();void Check(bool value,string label){if(!value)throw new Exception(label);checks.Add(label);}
  var labelled=FileBrowserWindow.CreateDriveEntry(@"I:\",()=>"Музыка");var empty=FileBrowserWindow.CreateDriveEntry(@"J:\",()=>"");var unavailable=FileBrowserWindow.CreateDriveEntry(@"K:\",()=>throw new IOException("not ready"));
  Check(labelled.Name=="Музыка (I:)" && labelled.Path==@"I:\" && labelled.IsFolder,"drive labels show beside letters without changing navigation paths");
  Check(empty.Name==@"J:\" && unavailable.Name==@"K:\" && unavailable.Path==@"K:\","unnamed and unavailable drives retain their letters");
  string root=Path.Combine(directory,"music"),nested=Path.Combine(root,"Album");Directory.CreateDirectory(nested);
  var format=new WaveFormat(44100,16,2);string first=Path.Combine(root,"01 First.wav"),second=Path.Combine(root,"02 Second.wav");
  foreach(var file in new[]{first,second})using(var writer=new WaveFileWriter(file,format))writer.Write(new byte[format.AverageBytesPerSecond*2],0,format.AverageBytesPerSecond*2);
  using(var file=TagLib.File.Create(first)){file.Tag.Pictures=[new TagLib.Picture(EmbeddedArtworkTests.Picture(100)){Type=TagLib.PictureType.FrontCover}];file.Save();}
  string cover=Path.Combine(root,"cover.jpg"),image=Path.Combine(root,"front.png"),bad=Path.Combine(root,"broken.jpg");
  var fixture=Library.Bitmap(EmbeddedArtworkTests.Picture(150),128);var jpeg=new JpegBitmapEncoder();jpeg.Frames.Add(BitmapFrame.Create(fixture));using(var stream=File.Create(cover))jpeg.Save(stream);
  File.WriteAllBytes(image,EmbeddedArtworkTests.Picture(210));File.WriteAllText(bad,"invalid image");
  File.WriteAllText(Path.Combine(root,"notes.txt"),"fixture");byte[] hash=SHA256.HashData(File.ReadAllBytes(first));
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",LibraryMusicFolder=root,Gapless=false});
  CollectionOutput? output=null;var audio=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),source=>output=new(source));
  var main=new MainWindow(audio,_=>[new("fixture","Fixture")]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};main.timer.Stop();bool closedMain=false;
  try
  {
   main.Show();await main.InitializeLibraryAsync([],false);main.OpenFileBrowser();await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   var browser=main.fileBrowsers.Single();Check(browser.IsVisible && browser.Owner is null && browser.AppearanceOwner==main,"independent browser window follows the player appearance");
   browser.Opacity=0;
   var native=new WindowInteropHelper(browser);int nativeStyle=GetWindowLong(native.Handle,-16);Check(native.Owner==IntPtr.Zero && (nativeStyle&0x00050000)==0x00050000 && browser.ResizeMode==ResizeMode.CanResize,"browser is unowned and retains native resize and maximize styles for Windows snap");
   Check(browser.browserCaption.Background==Brushes.Transparent && WindowChrome.GetWindowChrome(browser) is {CaptionHeight:36} && WindowChrome.GetIsHitTestVisibleInChrome(browser.FullscreenControl),"transparent caption retains native drag and usable fullscreen control");
   foreach(var monitor in FileBrowserWindow.ReadMonitors())
   {
    var r=monitor.Work;var leftWindow=new FileBrowserWindow.BrowserRect{Left=monitor.Monitor.Left,Right=monitor.Monitor.Left+900,Top=r.Top+100,Bottom=r.Top+700};var rightWindow=new FileBrowserWindow.BrowserRect{Left=monitor.Monitor.Right-900,Right=monitor.Monitor.Right,Top=r.Top+100,Bottom=r.Top+700};
    Check(FileBrowserWindow.SnapBounds(monitor.Monitor,r,leftWindow,new(){X=monitor.Monitor.Left+300,Y=monitor.Monitor.Top+150},24) is {} left && left.Left==r.Left && left.Right==r.Left+(r.Right-r.Left)/2,"left snap uses window edge while cursor remains inside each monitor");
    Check(FileBrowserWindow.SnapBounds(monitor.Monitor,r,rightWindow,new(){X=monitor.Monitor.Right-300,Y=monitor.Monitor.Top+150},24) is {} right && right.Right==r.Right && right.Left==r.Left+(r.Right-r.Left)/2,"right snap uses window edge while cursor remains inside each monitor");
    Check(FileBrowserWindow.SetWindowPos(native.Handle,IntPtr.Zero,r.Left+40,r.Top+40,900,650,0x0014),"place browser on monitor for fullscreen test");
    await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);browser.UpdateLayout();
    int Hit(Point point){int x=(int)Math.Round(point.X),y=(int)Math.Round(point.Y);long packed=(ushort)x|((long)(ushort)y<<16);return SendMessage(native.Handle,0x0084,IntPtr.Zero,new IntPtr(packed)).ToInt32();}
    Check(Hit(browser.browserCaption.PointToScreen(new Point(200,18)))==2 && Hit(browser.FullscreenControl.PointToScreen(new Point(20,18)))==1,"caption is draggable and fullscreen button is clickable on each monitor");
    Check(FileBrowserWindow.GetWindowRect(native.Handle,out var before),"read window bounds before fullscreen");browser.ToggleBrowserFullscreen();
    Check(FileBrowserWindow.GetWindowRect(native.Handle,out var full) && full.Left==monitor.Monitor.Left && full.Top==monitor.Monitor.Top && full.Right==monitor.Monitor.Right && full.Bottom==monitor.Monitor.Bottom,"fullscreen covers the selected monitor in physical pixels");
    browser.ToggleBrowserFullscreen();Check(FileBrowserWindow.GetWindowRect(native.Handle,out var after) && before.Left==after.Left && before.Top==after.Top && before.Right==after.Right && before.Bottom==after.Bottom,"leaving fullscreen restores the previous window rectangle");
    var half=FileBrowserWindow.SnapBounds(monitor.Monitor,r,leftWindow,new(){X=monitor.Monitor.Left+300,Y=monitor.Monitor.Top+150},24)!.Value;
    Check(FileBrowserWindow.SetWindowPos(native.Handle,IntPtr.Zero,half.Left,half.Top,half.Right-half.Left,half.Bottom-half.Top,0x0014),"place browser in half-screen position");
    FileBrowserWindow.GetWindowRect(native.Handle,out var halfBefore);browser.ToggleBrowserFullscreen();
    Check(FileBrowserWindow.GetWindowRect(native.Handle,out var halfFullRaw),"read fullscreen half bounds");var halfFull=FileBrowserWindow.VisibleBounds(native.Handle,halfFullRaw);var halfMonitor=FileBrowserWindow.HalfMonitor(monitor.Monitor,-1);
    Check(Math.Abs(halfFull.Left-halfMonitor.Left)<=2 && Math.Abs(halfFull.Right-halfMonitor.Right)<=2 && Math.Abs(halfFull.Top-halfMonitor.Top)<=2 && Math.Abs(halfFull.Bottom-halfMonitor.Bottom)<=2,"fullscreen keeps a snapped window on its own monitor half");browser.ToggleBrowserFullscreen();
    Check(FileBrowserWindow.GetWindowRect(native.Handle,out var halfAfter) && halfBefore.Left==halfAfter.Left && halfBefore.Top==halfAfter.Top && halfBefore.Right==halfAfter.Right && halfBefore.Bottom==halfAfter.Bottom,"fullscreen restores a half-screen window on each monitor");
    browser.WindowState=WindowState.Maximized;await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);browser.ToggleBrowserFullscreen();browser.ToggleBrowserFullscreen();
    Check(browser.WindowState==WindowState.Maximized,"fullscreen restores a maximized browser");browser.WindowState=WindowState.Normal;
   }
   await browser!.NavigationReady;Check(browser.CurrentFolder==root && browser.CurrentEntries.Count==7,"initial music folder shows subfolder, tracks and other files");
   Check(await browser.NavigateAsync("") && browser.CurrentFolder=="" && browser.CurrentEntries.All(item=>item.IsFolder && item.Path.EndsWith(@"\")),"This PC lists drive roots and keeps paths separate from display names");
   Check(await browser.NavigateAsync(root,false),"returning from the drive list opens the original folder");
   Check(browser.CurrentEntries[0].Name=="Album" && browser.CurrentEntries[0].IsFolder,"folders are sorted before files");
   Check(browser.CurrentEntries.Count(x=>x.IsMusic)==2 && browser.CurrentEntries.Any(x=>x.Name=="notes.txt" && !x.IsMusic),"music and non-music files are distinguished");
   Check(browser.entries.SelectionMode==SelectionMode.Extended,"file browser supports Ctrl and Shift selection");
   browser.browserSearchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(browser.browserSearchPanel.Visibility==Visibility.Visible,"search button opens folder search");
   browser.browserSearch.Text="fIrSt";Check(browser.entries.Items.Count==1 && ((BrowserEntry)browser.entries.Items[0]).Path==first && browser.CurrentEntries.Count==7,"search filters names without regard to case and preserves the full folder");
   browser.browserSearch.Text="no-such-file";Check(browser.entries.Items.Count==0,"search shows no rows for an absent file");
   browser.browserSearch.Text="";Check(browser.entries.Items.Count==7,"clearing search restores the folder");

   var firstEntry=browser.CurrentEntries.Single(x=>x.Path==first);var secondEntry=browser.CurrentEntries.Single(x=>x.Path==second);var folderEntry=browser.CurrentEntries[0];
   browser.entries.SelectedItems.Clear();browser.entries.SelectedItems.Add(firstEntry);browser.entries.SelectedItems.Add(secondEntry);
   var origin=new Point(10,10);var moved=new Point(10+SystemParameters.MinimumHorizontalDragDistance+1,10);
   browser.ArmBrowserFileDrag(firstEntry,origin,true);Check(browser.browserFileDrag.Take(origin,true) is null,"clicking a file does not start a drag");
   var drop=browser.browserFileDrag.Take(moved,true);var paths=drop?.GetData(DataFormats.FileDrop) as string[];
   Check(paths is not null && paths.SequenceEqual(new[]{first,second}) && TrackFileDragGesture.AllowedEffects==DragDropEffects.Copy && TrackFileDragGesture.IsOwnCopy(drop!),"dragging a selected file exposes all selected tracks as copy-only file paths");
   Check(BitConverter.ToInt32(((MemoryStream)drop!.GetData("Preferred DropEffect")).ToArray())==1,"Windows preferred drag effect is copy");
   var formatDrop=new System.Runtime.InteropServices.ComTypes.FORMATETC{cfFormat=15,dwAspect=System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT,lindex=-1,tymed=System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL};
   ((System.Runtime.InteropServices.ComTypes.IDataObject)drop).GetData(ref formatDrop,out var medium);
   try{Check(DragQueryFile(medium.unionmember,uint.MaxValue,null,0)==2,"native Windows file-drop payload contains both tracks");var nativePath=new System.Text.StringBuilder(checked((int)DragQueryFile(medium.unionmember,0,null,0)+1));DragQueryFile(medium.unionmember,0,nativePath,(uint)nativePath.Capacity);Check(nativePath.ToString()==first,"native file-drop payload preserves Unicode path");}finally{ReleaseStgMedium(ref medium);}
   browser.ArmBrowserFileDrag(folderEntry,origin,false);Check(browser.browserFileDrag.Take(moved,true) is null,"dragging a folder does not invent a track file");
   browser.ArmBrowserFileDrag(firstEntry,origin,false);Check(browser.browserFileDrag.Take(moved,false) is null && browser.browserFileDrag.Take(moved,true) is null,"releasing the mouse cancels an unfinished drag");
   Check(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(first))),"preparing a drag leaves the original file unchanged");
   var collectionGesture=new TrackFileDragGesture();collectionGesture.Arm(new Track{Path=second},origin);var collectionDrop=collectionGesture.Take(moved,true);Check((collectionDrop?.GetData(DataFormats.FileDrop) as string[])?.SequenceEqual(new[]{second})==true && TrackFileDragGesture.ImportEffect(collectionDrop!,DragDropEffects.Copy)==DragDropEffects.None,"collection track drag remains copy-only and does not reimport its own file");
   Check(browser.BrowserDropFolder(null)==root,"dropping onto the browser background targets the open folder");
   browser.entries.ScrollIntoView(folderEntry);browser.UpdateLayout();var folderRow=browser.entries.ItemContainerGenerator.ContainerFromItem(folderEntry) as ListBoxItem;Check(folderRow is not null && browser.BrowserDropFolder(folderRow)==nested,"dropping onto a folder targets that folder");
   string copyTarget=Path.Combine(directory,"копии");Directory.CreateDirectory(copyTarget);var copyResult=await BrowserShellCopy.CopyAsync(new[]{first,second},copyTarget,IntPtr.Zero);
   Check(copyResult.Code==0 && !copyResult.Aborted && File.Exists(Path.Combine(copyTarget,Path.GetFileName(first))) && File.Exists(Path.Combine(copyTarget,Path.GetFileName(second))),"Windows Shell copies both tracks to an isolated target folder");
   Check(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(Path.Combine(copyTarget,Path.GetFileName(first))))) && hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(first))),"copied file matches and the original remains intact");
   void CheckSelection(FileBrowserWindow target,string context)
   {
    target.entries.SelectedIndex=0;target.entries.ScrollIntoView(target.entries.SelectedItem);target.UpdateLayout();
    var item=target.entries.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem;item?.ApplyTemplate();
    var fill=item?.Template.FindName("SelectionSurface",item) as Border;
    Check(fill is not null && fill.CornerRadius==new CornerRadius(6) && fill.Background is SolidColorBrush brush && target.Resources["BrowserRowSelected"] is SolidColorBrush selected && brush.Color==selected.Color,context+" uses the rounded theme selection");
   }
   CheckSelection(browser,"file list");
   main.OpenFileBrowser();await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   var another=main.fileBrowsers.Last();await another.NavigationReady;
   Check(main.fileBrowsers.Count==2 && another.IsVisible && another!=browser,"the player opens another independent browser window");
   CheckSelection(another,"second file browser");
   browser.pinFolderButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(main.preferences.BrowserPinnedFolders.SequenceEqual(new[]{FileBrowserWindow.NormalizePinnedPath(root)}) && browser.IsPinnedFolder(root) && another.IsPinnedFolder(root),"pin current folder updates all browser windows");
   Check(browser.pinnedFolderList.Children.OfType<Button>().Count()==1 && another.pinnedFolderList.Children.OfType<Button>().Count()==1 && !browser.pinFolderButton.IsEnabled,"pinned folder is visible and cannot be duplicated with the button");
   main.SetBrowserPinnedFolder(root+Path.DirectorySeparatorChar,true);Check(main.preferences.BrowserPinnedFolders.Count==1,"case and trailing separators do not create duplicate pins");
   var folderMenu=browser.CreateFolderPinMenu(nested);((MenuItem)folderMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
   Check(main.preferences.BrowserPinnedFolders.Count==2 && another.IsPinnedFolder(nested),"folder context menu pins a folder in each window");
   Library.Save(main.preferences);Check(Library.Load().BrowserPinnedFolders.SequenceEqual(main.preferences.BrowserPinnedFolders),"pinned folders survive a settings reload");
   var nestedButton=another.pinnedFolderList.Children.OfType<Button>().Single(b=>Equals(b.Tag,FileBrowserWindow.NormalizePinnedPath(nested)));
   nestedButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   for(int attempt=0;attempt<100 && another.CurrentFolder!=nested;attempt++)await Task.Delay(10);
   Check(another.CurrentFolder==nested && browser.CurrentFolder==root,"clicking a pinned folder opens it only in its own window");
   await another.NavigateAsync(root,false);
   ((MenuItem)nestedButton.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
   Check(!browser.IsPinnedFolder(nested) && !another.IsPinnedFolder(nested),"unpin from sidebar updates all windows without deleting the folder");
   Check(Directory.Exists(nested),"unpin does not change the underlying folder");
   var rootButton=browser.pinnedFolderList.Children.OfType<Button>().Single();((MenuItem)rootButton.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
   Check(main.preferences.BrowserPinnedFolders.Count==0 && browser.pinFolderButton.IsEnabled,"unpin removes just the shortcut and allows pinning again");

   string revealTarget=Path.Combine(directory,"reveal");Directory.CreateDirectory(revealTarget);
   for(int n=0;n<100;n++)File.WriteAllText(Path.Combine(revealTarget,$"A{n:000}.txt"),"fixture");
   await another.CopyBrowserFilesAsync(new[]{first,second},revealTarget);
   Check(another.CurrentFolder==revealTarget && another.entries.SelectedItems.Count==2 && another.entries.SelectedItems.OfType<BrowserEntry>().Select(x=>x.Path).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(new[]{Path.Combine(revealTarget,Path.GetFileName(first)),Path.Combine(revealTarget,Path.GetFileName(second))}),"copy into a folder opens it and selects both new files");
   await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);another.UpdateLayout();
   var selectedRow=another.entries.ItemContainerGenerator.ContainerFromItem(another.entries.SelectedItems[0]) as ListBoxItem;
   Check(selectedRow is not null && selectedRow.IsVisible,"copied selection is brought into view");
   Check(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(Path.Combine(revealTarget,Path.GetFileName(first))))),"revealed copy has the expected contents");
   another.browserSearch.Text="Second";Check(another.entries.Items.Count==1 && browser.entries.Items.Count==7,"each browser searches independently");
   await another.NavigateAsync(root,false);Check(another.browserSearch.Text=="" && another.entries.Items.Count==7,"changing folders clears the previous folder search");
   var started=new TaskCompletionSource<bool>();var release=new TaskCompletionSource<bool>();
   another.CopyBrowserOperation=async(files,dest,owner)=>{started.SetResult(true);await release.Task;File.Copy(files[0],Path.Combine(dest,Path.GetFileName(files[0])));return new(0,false);};
   string delayedTarget=Path.Combine(directory,"delayed");Directory.CreateDirectory(delayedTarget);
   var pending=another.CopyBrowserFilesAsync(new[]{first},delayedTarget);await started.Task;await another.NavigateAsync(nested,false);release.SetResult(true);await pending;
   Check(another.CurrentFolder==nested && File.Exists(Path.Combine(delayedTarget,Path.GetFileName(first))),"finishing a copy does not override later user navigation");
   another.CopyBrowserOperation=BrowserShellCopy.CopyAsync;await another.NavigateAsync(root,false);

   await another.NavigateAsync(nested);Check(another.CurrentFolder==nested && browser.CurrentFolder==root,"windows navigate independently");
   another.NewWindowButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   var third=main.fileBrowsers.Last();await third.NavigationReady;
   Check(main.fileBrowsers.Count==3 && third.CurrentFolder==nested && third.IsVisible,"new window button opens the current folder in a third window");
   browser.SetCoverView(true);browser.SetCoverSize(180);await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(browser.CoversVisible && main.preferences.BrowserShowCovers && main.preferences.BrowserCoverSize==180 && !third.CoversVisible,"cover view and size are configurable without changing another open window");
   CheckSelection(browser,"cover view");
   browser.browserSearch.Text="second";Check(browser.entries.Items.Count==1 && ((BrowserEntry)browser.entries.Items[0]).Path==second,"folder search also works with covers");browser.browserSearch.Text="";
   browser.entries.SelectedItem=firstEntry;browser.ArmBrowserFileDrag(secondEntry,origin,true);var coverDrop=browser.browserFileDrag.Take(moved,true);Check((coverDrop?.GetData(DataFormats.FileDrop) as string[])?.SequenceEqual(new[]{second})==true,"cover view drags the clicked track rather than a previously selected file");
   var art=browser.CurrentEntries.Single(x=>x.Path==first).Artwork!;Check(await art.EnsureThumbnailAsync() is not null,"cover view reads embedded artwork asynchronously");
   var coverPreview=browser.CurrentEntries.Single(x=>x.Path==cover).ImagePreview!;var imagePreview=browser.CurrentEntries.Single(x=>x.Path==image).ImagePreview!;
   Check(await coverPreview.EnsureAsync() is {IsFrozen:true} && await imagePreview.EnsureAsync() is {IsFrozen:true},"JPG and PNG image files have decoded asynchronous thumbnails");
   Check(await browser.CurrentEntries.Single(x=>x.Path==bad).ImagePreview!.EnsureAsync() is null,"invalid images keep their placeholder without stopping the browser");
   await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);browser.RenderPreview(Path.Combine(directory,"file-browser-covers.png"));
   browser.NewWindowButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await main.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);var fourth=main.fileBrowsers.Last();await fourth.NavigationReady;
   Check(fourth.CoversVisible && main.preferences.BrowserCoverSize==180,"new windows restore the preferred cover view and scale");fourth.Close();
   browser.SetCoverView(false);Check(!browser.CoversVisible && !main.preferences.BrowserShowCovers,"list view can be restored");
   foreach(var theme in new[]{"graphite","glass","album"})
   {
    main.preferences.Theme=theme;main.ApplyTheme();await main.BackdropReady;
    if(theme=="glass")Check(new[]{browser,third}.All(w=>w.GlassBackdropActive || w.BrowserBaseFill is System.Windows.Media.SolidColorBrush b && b.Color==System.Windows.Media.Color.FromRgb(56,56,56)),"all open browsers follow glass theme");
    else Check(new[]{browser,third}.All(w=>!w.GlassBackdropActive),"all open browsers leave glass for "+theme);
   }
   if(!SystemParameters.HighContrast)
   {
    BitmapSource ColorField(byte r,byte b){
     var pixels=Enumerable.Repeat(new byte[]{b,24,r,255},16*16).SelectMany(x=>x).ToArray();
     var picture=BitmapSource.Create(16,16,96,96,PixelFormats.Bgra32,null,pixels,64);picture.Freeze();return picture;
    }
    Color Base(FileBrowserWindow w)=>(w.BrowserBaseFill as SolidColorBrush??throw new Exception("Browser did not choose a calm solid background")).Color;
    var warmCover=ColorField(220,18);var coolCover=ColorField(18,220);
    void ReadPalette(BitmapSource field){main.backdropResize.Stop();main.AlbumBackground.Source=field;main.DialogAppearanceChanged?.Invoke();}
    var list=browser.CurrentEntries;var selection=browser.entries.SelectedItem;ReadPalette(warmCover);
    var warm=Base(browser);var rowAccent=((SolidColorBrush)browser.Resources["BrowserRowSelected"]).Color;
    Check(warm.R>warm.B&&Base(third)==warm&&rowAccent.R>rowAccent.B&&ReferenceEquals(browser.BrowserStyleVisual,main.AlbumBackground),"artwork hue reaches existing browser windows and row selection");
    browser.RenderPreview(Path.Combine(directory,"file-browser-warm.png"));
    ReadPalette(coolCover);var cold=Base(browser);
    Check(cold.B>cold.R&&Base(third)==cold&&ReferenceEquals(browser.CurrentEntries,list)&&ReferenceEquals(browser.entries.SelectedItem,selection),"album color change retints both windows without changing folder or selection");
    browser.RenderPreview(Path.Combine(directory,"file-browser-cool.png"));
    main.preferences.Theme="live-pulse";main.ApplyTheme();await main.BackdropReady;main.backdropResize.Stop();main.RefreshLiving(warmCover);main.DialogAppearanceChanged?.Invoke();
    var live=Base(browser);Check(live.R>live.B&&Base(third)==live&&browser.BrowserStyleVisual is null&&third.BrowserStyleVisual is null,"both browsers keep the live palette tint without mirroring its animation");
    main.livingEffect!.Phase=.8;
    Check(Base(browser)==live&&Base(third)==live,"live palette phase changes do not affect either browser");
    foreach(var mood in new[]{"aurora","cinema-pulse","breath"}){
     main.preferences.Theme=mood;main.ApplyTheme();await main.BackdropReady;main.backdropResize.Stop();
     main.RefreshAmbient(warmCover,false);main.DialogAppearanceChanged?.Invoke();
     var staticColor=Base(browser);
     if(mood!="breath")Check(staticColor.R>staticColor.B,"browser retains the artwork tint in "+mood);
     Check(browser.BrowserStyleVisual is null&&third.BrowserStyleVisual is null,"no browser uses an animated surface for "+mood);
     if(main.ambientEffect is not null)main.ambientEffect.Phase=.75;
     Check(Base(browser)==staticColor&&Base(third)==staticColor&&ReferenceEquals(browser.CurrentEntries,list)&&ReferenceEquals(browser.entries.SelectedItem,selection),"both browsers and their selection remain stable in "+mood);
     browser.RenderPreview(Path.Combine(directory,"file-browser-"+mood+".png"));
    }
    main.preferences.Theme="graphite";main.ApplyTheme();await main.BackdropReady;
    var fixedGraphite=((SolidColorBrush)main.Resources["MainBg"]).Color;
    Check(Base(browser)==fixedGraphite&&Base(third)==fixedGraphite&&browser.BrowserStyleVisual is null,"graphite browser returns to the main background color");
    main.preferences.Theme="album";main.ApplyTheme();await main.BackdropReady;
   }
   await another.BackAsync();Check(another.CurrentFolder==root && third.CurrentFolder==nested && browser.CurrentFolder==root,"navigation history belongs to each window");
   another.Close();Check(main.fileBrowsers.Count==2 && third.IsVisible && browser.IsVisible,"closing one browser leaves the other windows open");
   browser.RenderPreview(Path.Combine(directory,"file-browser.png"));
   Check(!audio.IsPlaying && main.queue.Count==0 && main.tracks.Count==0,"browsing never starts playback or changes the collection and queue");
   await browser.OpenEntryAsync(browser.CurrentEntries[0]);Check(browser.CurrentFolder==nested && browser.CurrentEntries.Count==0,"opening a folder stays inside the browser");
   await browser.BackAsync();Check(browser.CurrentFolder==root && browser.CurrentEntries.Count==7,"Back returns to the previous folder");
   bool missing=await browser.NavigateAsync(Path.Combine(root,"missing"));Check(!missing && browser.CurrentFolder==root,"an inaccessible path leaves the previous folder intact");
   var stale=browser.NavigateAsync(root);var latest=browser.NavigateAsync(nested);await Task.WhenAll(stale,latest);Check(browser.CurrentFolder==nested,"newer navigation wins when requests overlap");
   await browser.NavigateAsync(root);await browser.OpenEntryAsync(browser.CurrentEntries.Single(x=>x.Path==second));
   Check(audio.IsPlaying && main.current?.Path==second && main.queue.Count==2 && main.queue[0].Path==first && main.tracks.Count==0,"opening a track plays it and queues the folder without replacing the visible library");
   Check(output is not null && output.Starts==1,"the normal playback path is used");
   Check(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(first))),"browsing and playback do not modify music files");
   browser.Close();Check(main.fileBrowsers.Count==1 && third.IsVisible && audio.IsPlaying,"closing a browser keeps the other window and playback running");
   main.Close();closedMain=true;Check(main.fileBrowsers.Count==0 && !third.IsVisible,"closing the player also closes independent browser windows");
  }
  finally{if(!closedMain)main.Close();}
  File.WriteAllText(Path.Combine(directory,"file-browser.json"),JsonSerializer.Serialize(new{passed=true,checks,soundPlayed=false,scope="Real WPF file browser, isolated folders and WAV files, native file-drop payload and Windows Shell copy to test folder, in-memory audio output. No live mouse drop or hardware audio."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
