
using System.Buffers.Binary;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using OleTypes=System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;

public partial class MainWindow
{
 static byte[] TransferDescriptor(string name,int size,bool wide=true,uint count=1)
 {
  var bytes=new byte[4+72+(wide?520:260)];BinaryPrimitives.WriteUInt32LittleEndian(bytes,count);BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4,4),64);BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(72,4),(uint)size);
  (wide?Encoding.Unicode:Encoding.Latin1).GetBytes(name+'\0').CopyTo(bytes,76);return bytes;
 }
 sealed class NativeArtworkFixture(byte[] descriptor,byte[] content,bool streamType=false):System.Windows.IDataObject,OleTypes.IDataObject
 {
  internal int NativeRequests;internal int LastIndex=-999;
  static bool Supported(string f)=>f=="FileGroupDescriptorW"||f=="FileContents";
  public object GetData(string f,bool auto)=>f=="FileGroupDescriptorW"?new MemoryStream(descriptor,false):null!;
  public object GetData(string f)=>GetData(f,false);public object GetData(Type f)=>GetData(f.FullName!,false);
  public bool GetDataPresent(string f,bool auto)=>Supported(f);public bool GetDataPresent(string f)=>Supported(f);public bool GetDataPresent(Type f)=>Supported(f.FullName!);
  public string[] GetFormats(bool auto)=>["FileGroupDescriptorW","FileContents"];public string[] GetFormats()=>GetFormats(false);
  public void SetData(string f,object v,bool auto)=>throw new NotSupportedException();public void SetData(string f,object v)=>throw new NotSupportedException();public void SetData(Type f,object v)=>throw new NotSupportedException();public void SetData(object v)=>throw new NotSupportedException();
  [DllImport("kernel32.dll")]static extern IntPtr GlobalAlloc(uint flags,UIntPtr size);
  [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr memory);
  [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr memory);
  [DllImport("kernel32.dll")]static extern IntPtr GlobalFree(IntPtr memory);
  [DllImport("ole32.dll")]static extern int CreateStreamOnHGlobal(IntPtr memory,[MarshalAs(UnmanagedType.Bool)]bool deleteOnRelease,out OleTypes.IStream stream);
  void OleTypes.IDataObject.GetData(ref OleTypes.FORMATETC format,out OleTypes.STGMEDIUM medium)
  {
   NativeRequests++;LastIndex=format.lindex;
   if(format.cfFormat!=unchecked((short)DataFormats.GetDataFormat("FileContents").Id)||format.lindex!=0||(format.tymed&OleTypes.TYMED.TYMED_HGLOBAL)==0)throw new COMException("Wrong virtual source index",unchecked((int)0x80040064));
   IntPtr h=GlobalAlloc(2,(UIntPtr)content.Length);if(h==IntPtr.Zero)throw new OutOfMemoryException();
   IntPtr p=GlobalLock(h);if(p==IntPtr.Zero){GlobalFree(h);throw new IOException("Cannot lock fixture memory");}
   Marshal.Copy(content,0,p,content.Length);GlobalUnlock(h);
   if(streamType){
    int hr=CreateStreamOnHGlobal(h,true,out var stream);if(hr<0){GlobalFree(h);Marshal.ThrowExceptionForHR(hr);}
    try{stream.SetSize(content.Length);stream.Seek(0,0,IntPtr.Zero);medium=new(){tymed=OleTypes.TYMED.TYMED_ISTREAM,unionmember=Marshal.GetComInterfaceForObject(stream,typeof(OleTypes.IStream)),pUnkForRelease=null};}
    finally{if(Marshal.IsComObject(stream))Marshal.ReleaseComObject(stream);}
    return;
   }
   medium=new(){tymed=OleTypes.TYMED.TYMED_HGLOBAL,unionmember=h,pUnkForRelease=null}; // caller releases
  }
  void OleTypes.IDataObject.GetDataHere(ref OleTypes.FORMATETC f,ref OleTypes.STGMEDIUM m)=>throw new NotSupportedException();
  int OleTypes.IDataObject.QueryGetData(ref OleTypes.FORMATETC f)=>0;
  int OleTypes.IDataObject.GetCanonicalFormatEtc(ref OleTypes.FORMATETC f,out OleTypes.FORMATETC canonical){canonical=f;return 0;}
  void OleTypes.IDataObject.SetData(ref OleTypes.FORMATETC f,ref OleTypes.STGMEDIUM m,bool release)=>throw new NotSupportedException();
  OleTypes.IEnumFORMATETC OleTypes.IDataObject.EnumFormatEtc(OleTypes.DATADIR direction)=>throw new NotSupportedException();
  int OleTypes.IDataObject.DAdvise(ref OleTypes.FORMATETC f,OleTypes.ADVF flags,OleTypes.IAdviseSink sink,out int connection){connection=0;return unchecked((int)0x80040003);}
  void OleTypes.IDataObject.DUnadvise(int connection)=>throw new NotSupportedException();
  int OleTypes.IDataObject.EnumDAdvise(out OleTypes.IEnumSTATDATA data){data=null!;return unchecked((int)0x80040003);}
 }
 internal static async Task VerifyArtworkTransfer227Async(string dir)
 {
  Directory.CreateDirectory(dir);var checks=new List<string>();void Assert(bool yes,string s){if(!yes)throw new InvalidOperationException(s);checks.Add(s);}
  var png1=EmbeddedArtworkTests.Picture(41);var png2=EmbeddedArtworkTests.Picture(157);string imagePath=Path.Combine(dir,"actual-image.png");File.WriteAllBytes(imagePath,png2);
  string huge=Path.Combine(dir,"too-large.png");using(var file=File.Create(huge))file.SetLength(ArtworkImage.MaximumBytes+1L);
  DataObject Raw(byte[] bytes,string format="PNG"){var d=new DataObject();d.SetData(format,new MemoryStream(bytes,false),false);return d;}
  DataObject FileDrop(params string[] paths){var d=new DataObject();d.SetData(DataFormats.FileDrop,paths);return d;}
  DataObject Virtual(byte[] bytes,string name="web-picture.png",uint count=1){var d=new DataObject();d.SetData("FileGroupDescriptorW",new MemoryStream(TransferDescriptor(name,bytes.Length,true,count),false),false);d.SetData("FileContents",new MemoryStream(bytes,false),false);return d;}
  var url=new DataObject();url.SetData(DataFormats.UnicodeText,"https://example.invalid/not-read.png");url.SetData(DataFormats.Html,"<img src='https://example.invalid/not-read.png'>");
  Assert(!ArtworkTransfer.OffersImage(url)&&ArtworkTransfer.Capture(url) is null,"URL/HTML/text only never enters image decode");
  var native=new NativeArtworkFixture(TransferDescriptor("native-browser.png",png1.Length),png1);var nativeData=ArtworkTransfer.Capture(native);Assert(nativeData?.Bytes?.SequenceEqual(png1)==true&&native.NativeRequests==1&&native.LastIndex==0,"native OLE virtual file reads bounded HGLOBAL with exact index zero");
  var nativeStream=new NativeArtworkFixture(TransferDescriptor("native-browser-stream.png",png1.Length),png1,true);var nativeStreamData=ArtworkTransfer.Capture(nativeStream);Assert(nativeStreamData?.Bytes?.SequenceEqual(png1)==true&&nativeStream.NativeRequests==1&&nativeStream.LastIndex==0,"native OLE virtual file reads bounded true IStream and releases medium");
  var oversizeStream=new NativeArtworkFixture(TransferDescriptor("lying-descriptor.png",png1.Length),new byte[ArtworkImage.MaximumBytes+1],true);bool oversizeRejected=false;try{ArtworkTransfer.Capture(oversizeStream);}catch(InvalidDataException){oversizeRejected=true;}Assert(oversizeRejected&&oversizeStream.NativeRequests==1,"native stream actual Stat size bounded independently of descriptor's claimed size");
  var rejected=new NativeArtworkFixture(TransferDescriptor("not-an-image.url",png1.Length),png1);try{ArtworkTransfer.Capture(rejected);throw new Exception("URL descriptor was accepted");}catch(InvalidDataException){}Assert(rejected.NativeRequests==0,"virtual URL descriptor rejected before requesting contents");
  using(var canceled=new CancellationTokenSource()){canceled.Cancel();bool cancelled=false;try{await ArtworkTransfer.Capture(Raw(png1))!.DecodeAsync(canceled.Token);}catch(OperationCanceledException){cancelled=true;}Assert(cancelled,"explicit canceled token prevents decoding");}
  string music=Path.Combine(dir,"Fixture");Directory.CreateDirectory(music);string path=EmbeddedArtworkTests.Wave(music,44100,16),second=Path.Combine(music,"Second.wav");File.Copy(path,second);
  foreach(var (f,i) in new[]{(path,1),(second,2)}){using var tags=TagLib.File.Create(f);tags.Tag.Title="Transfer fixture "+i;tags.Tag.Performers=["Synthetic Artist"];tags.Tag.AlbumArtists=["Synthetic Artist"];tags.Tag.Album="Album Batch Fixture";tags.Tag.Track=(uint)i;tags.Save();}
  var rows=new[]{path,second}.Select(Library.ReadTrack).ToArray();var hashes=new[]{path,second,imagePath}.Select(EmbeddedArtworkTests.Hash).ToArray();
  Library.Save(new Preferences{Theme="graphite",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var w=new MainWindow(){Width=1140,Height=790,Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
  using var handler=new AlbumArtworkHttp(png1);using var client=new HttpClient(handler);w.albumArtworkSearchForTest=w.trackArtworkSearchForTest=new ArtworkSearch(client);
  EventManager.RegisterClassHandler(typeof(ArtworkWindow),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,e)=>{if(sender is ArtworkWindow d){d.Opacity=0;d.ShowInTaskbar=false;}}),true);
  int confirms=0;w.albumArtworkConfirmForTest=ask=>{confirms++;Assert(ask.MissingChoice.IsChecked==true&&!ask.ReplaceExisting,"album transfer retains default missing-only confirmation");ask.Close();return false;};
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(40);w.artworkWindow?.UpdateLayout();}
  IEnumerable<DependencyObject> Desc(DependencyObject parent){yield return parent;for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)foreach(var ch in Desc(VisualTreeHelper.GetChild(parent,i)))yield return ch;}
  async Task<ArtworkWindow> Open(MenuItem item){w.Dispatcher.BeginInvoke(new Action(()=>item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent))));for(int i=0;i<60&&w.artworkWindow is null;i++){await Task.Delay(40);await Idle();}var d=w.artworkWindow??throw new InvalidOperationException("Actual artwork context command did not open chooser");await Idle();return d;}
  bool Exact(ArtworkWindow d,byte[] bytes)=>d.ChosenImage?.Bytes.SequenceEqual(bytes)==true;
  var bigBitmap=BitmapSource.Create(2048,2048,96,96,PixelFormats.Bgra32,null,new byte[2048*2048*4],2048*4);bigBitmap.Freeze();var bigData=new DataObject();bigData.SetImage(bigBitmap);
  try{
   w.Show();w.tracks.AddRange(rows);w.UpdateCounts();await Idle();w.SetAlbumView(false,false);w.TrackGrid.SelectedItem=rows[0];await Idle();
   var trackSearch=w.TrackGrid.ContextMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"Обложка трека")).Items.OfType<MenuItem>().First();
   foreach(bool isAlbum in new[]{false,true}){
    MenuItem menu;if(isAlbum){w.SetAlbumView(true,false);await Idle();var card=w.albums.Single(a=>a.Tracks.Count==2);w.AlbumList.SelectedItem=card;w.selectedAlbum=card;w.ShowAlbum(false);await Idle();menu=w.AlbumList.ContextMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Tag,"album-artwork"));}else menu=trackSearch;
    var d=await Open(menu);string prefix=isAlbum?"album":"track";
    try{
     Assert(d.AllowDrop&&d.Title.Contains(isAlbum?"альбома":"трека")&&!d.SaveButton.IsEnabled,prefix+" real context entry enables drop but no image to save");
     var hint=Desc(d).OfType<TextBlock>().Single(t=>t.Name=="ArtworkTransferHint");Assert(hint.IsVisible&&hint.Text.Contains("Ctrl+V"),prefix+" visible empty-preview guidance");
     Assert(await d.PasteArtworkAsync(Raw(png1),false)&&Exact(d,png1)&&d.SaveButton.IsEnabled&&!d.OnlineImage,prefix+" actual browser PNG bytes paste unchanged and only enable explicit Save");
     await Idle();Assert(!hint.IsVisible,prefix+" selected image replaces empty preview hint");
     Assert(await d.DropArtworkAsync(FileDrop(imagePath))&&Exact(d,png2)&&!d.OnlineImage,prefix+" local image file drop preserves encoded bytes");
     using var bitmapStream=new MemoryStream(png1,false);var bmp=BitmapFrame.Create(bitmapStream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);bmp.Freeze();var bitmapData=new DataObject();bitmapData.SetImage(bmp);var bitmapPayload=ArtworkTransfer.Capture(bitmapData);Assert(bitmapPayload?.Bitmap is not null,prefix+" bitmap format capture");var decodedBitmap=await bitmapPayload!.DecodeAsync(CancellationToken.None);Assert(decodedBitmap.Width==128&&decodedBitmap.Height==128,prefix+" raw bitmap decode");var beforeBitmap=d.ChosenImage;
     Assert(await d.PasteArtworkAsync(bitmapData,false)&&d.ChosenImage is {Mime:"image/png",Width:128,Height:128}&&!ReferenceEquals(beforeBitmap,d.ChosenImage),prefix+" raw bitmap clipboard produces validated PNG: "+d.Status.Text+" size="+d.ChosenImage?.Width+"x"+d.ChosenImage?.Height);
     var rgb=new FormatConvertedBitmap(d.ChosenImage!.Preview,PixelFormats.Bgra32,null,0);var expectedRgb=new FormatConvertedBitmap(bmp,PixelFormats.Bgra32,null,0);var actualPixel=new byte[4];var expectedPixel=new byte[4];rgb.CopyPixels(new Int32Rect(64,64,1,1),actualPixel,4,0);expectedRgb.CopyPixels(new Int32Rect(64,64,1,1),expectedPixel,4,0);Assert(actualPixel.SequenceEqual(expectedPixel),prefix+" bitmap pixels survive conversion: actual="+string.Join(",",actualPixel)+" expected="+string.Join(",",expectedPixel)+" status="+d.Status.Text);
     var jpegEncoder=new JpegBitmapEncoder();jpegEncoder.Frames.Add(BitmapFrame.Create(bmp));using var jpegStream=new MemoryStream();jpegEncoder.Save(jpegStream);var jpeg=jpegStream.ToArray();
     Assert(await d.PasteArtworkAsync(Raw(jpeg,"image/jpeg"),false)&&Exact(d,jpeg)&&d.ChosenImage!.Mime=="image/jpeg",prefix+" registered JPEG bytes preserved");
     Assert(await d.DropArtworkAsync(Virtual(png1))&&Exact(d,png1),prefix+" browser virtual image descriptor/content accepted without path or URL");
     var nativeDrop=new NativeArtworkFixture(TransferDescriptor("native-cover.png",png2.Length),png2);Assert(await d.DropArtworkAsync(nativeDrop)&&Exact(d,png2)&&nativeDrop.LastIndex==0,prefix+" virtual native image actual bytes reach preview");
     var textAndImage=Raw(png1);textAndImage.SetData(DataFormats.UnicodeText,"editable text");
     Assert(!await d.PasteArtworkAsync(textAndImage,true)&&Exact(d,png2),prefix+" Ctrl+V in metadata TextBox gives text precedence and never changes image");
     Assert(await d.PasteArtworkAsync(textAndImage,false)&&Exact(d,png1),prefix+" clipboard image plus text in preview selects actual image");
     Assert(await d.PasteArtworkAsync(url,false)&&Exact(d,png1)&&d.Status.Text.Contains("Ctrl+V")&&!ArtworkTransfer.OffersImage(url),prefix+" URL/HTML only displays copy-image hint and does not load or erase");
     Assert(!await d.PasteArtworkAsync(url,true)&&Exact(d,png1),prefix+" text-field paste remains native with URL text");
     Assert(!await d.DropArtworkAsync(FileDrop(@"\\server.invalid\share\cover.png"))&&Exact(d,png1),prefix+" UNC image rejected before reading share");
     Assert(!await d.DropArtworkAsync(FileDrop(imagePath,imagePath))&&Exact(d,png1),prefix+" multiple files rejected without changing preview");
     Assert(!await d.DropArtworkAsync(Virtual(png1,"link.url"))&&Exact(d,png1),prefix+" virtual URL rejected");
     Assert(!await d.DropArtworkAsync(Virtual(png1,"cover.png",2))&&Exact(d,png1),prefix+" multiple virtual files rejected");
     Assert(!await d.DropArtworkAsync(Raw([137,80,78,71,13,10,26,10,1,2,3]))&&Exact(d,png1)&&d.SaveButton.IsEnabled,prefix+" malformed image rejected and previous valid preview remains");
     Assert(!await d.DropArtworkAsync(FileDrop(huge))&&Exact(d,png1)&&d.Status.Text.Contains("16 МБ"),prefix+" oversized local file rejected before allocation");
     Assert(!await d.DropArtworkAsync(Raw(new byte[ArtworkImage.MaximumBytes+1]))&&Exact(d,png1)&&d.Status.Text.Contains("16 МБ"),prefix+" oversized registered data rejected");
     var tooWide=BitmapSource.Create(10001,1,96,96,PixelFormats.Bgra32,null,new byte[40004],40004);tooWide.Freeze();var tooWideData=new DataObject();tooWideData.SetImage(tooWide);
     Assert(!await d.DropArtworkAsync(tooWideData)&&Exact(d,png1)&&d.Status.Text.Contains("10000"),prefix+" oversized bitmap dimensions rejected");
     var cancelLoad=d.DropArtworkAsync(bigData);Assert(!d.SaveButton.IsEnabled,prefix+" Save unavailable while new transfer is decoding");await d.SaveAsync();d.SearchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     Assert(!await cancelLoad&&Exact(d,png1)&&d.SaveButton.IsEnabled&&confirms==0,prefix+" cancel loading retains previous image, no explicit or implicit write");
     var stale=d.DropArtworkAsync(bigData);var latest=d.DropArtworkAsync(Raw(png2));await Task.WhenAll(stale,latest);Assert(latest.Result&&Exact(d,png2)&&d.SaveButton.IsEnabled,prefix+" newest transfer wins over canceled previous image decode");
     Assert(handler.Requests==0&&new[]{path,second,imagePath}.Select(EmbeddedArtworkTests.Hash).SequenceEqual(hashes),prefix+" all pasted/dropped previews leave files byte-identical and no HTTP");
     d.RenderPreview(Path.Combine(dir,prefix+"-transfer-100.png"),1);d.RenderPreview(Path.Combine(dir,prefix+"-transfer-150.png"),1.5);
     if(isAlbum){await d.SaveAsync();Assert(confirms==1&&new[]{path,second,imagePath}.Select(EmbeddedArtworkTests.Hash).SequenceEqual(hashes),"explicit album Save still opens confirmation, denial writes nothing");}
     var closingLoad=d.DropArtworkAsync(bigData);d.Close();Assert(!await closingLoad&&!w.audio.IsPlaying,prefix+" closing while transfer is pending cancels safely");
    }finally{if(d.IsVisible)d.Close();await Idle();}
   }
   Assert(handler.Requests==0&&confirms==1&&new[]{path,second,imagePath}.Select(EmbeddedArtworkTests.Hash).SequenceEqual(hashes),"all tests remain offline, no audio or file edits");File.WriteAllLines(Path.Combine(dir,"artwork-transfer-227.txt"),checks);
  }finally{w.artworkWindow?.Close();w.Close();w.DisposePlayer();}
 }
}
