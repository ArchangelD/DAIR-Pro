using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfData=System.Windows.IDataObject;

namespace DAIRPro;

// Read only actual, explicitly transferred raster data; never interpret a URL,
// HTML, arbitrary serialized objects, virtual filenames as paths, or web links.
internal static class ArtworkTransfer
{
 const int Limit=ArtworkImage.MaximumBytes;
 const string DescriptorW="FileGroupDescriptorW", DescriptorA="FileGroupDescriptor", Contents="FileContents";
 static readonly string[] RawFormats=["PNG","image/png","image/jpeg","JFIF"];
 static readonly HashSet<string> ImageExtensions=new(StringComparer.OrdinalIgnoreCase){".png",".jpg",".jpeg",".jfif",".bmp",".gif",".tif",".tiff",".webp",".heic",".heif",".ico"};
 internal sealed record BitmapPixels(int Width,int Height,double DpiX,double DpiY,byte[] Bgra);
 internal sealed record Payload(byte[]? Bytes=null,BitmapPixels? Bitmap=null,string? LocalPath=null)
 {
  internal async Task<ArtworkImage> DecodeAsync(CancellationToken token)
  {
   token.ThrowIfCancellationRequested();
   byte[] bytes=Bytes??(LocalPath is {} path?await ReadLocalFileAsync(path,token):await Task.Run(()=>EncodeBitmap(Bitmap??throw new InvalidDataException("Нет изображения."),token),token));
   token.ThrowIfCancellationRequested();var image=await Task.Run(()=>ArtworkImage.Read(bytes),token);token.ThrowIfCancellationRequested();return image;
  }
 }
 static bool Present(WpfData data,string format,bool auto=false){try{return data.GetDataPresent(format,auto);}catch(Exception e)when(e is ExternalException or InvalidOperationException or ArgumentException or NotSupportedException){return false;}}
 static bool Listed(WpfData data,string format){if(Present(data,format))return true;try{return data.GetFormats(false).Contains(format,StringComparer.OrdinalIgnoreCase);}catch(Exception e)when(e is ExternalException or InvalidOperationException or ArgumentException or NotSupportedException){return false;}}
 internal static bool HasText(WpfData? data)=>data!=null&&(Present(data,DataFormats.UnicodeText,true)||Present(data,DataFormats.Text,true)||Present(data,DataFormats.StringFormat));
 internal static bool OffersImage(WpfData? data)=>data!=null&&(RawFormats.Any(f=>Present(data,f))||Present(data,DataFormats.Bitmap,true)||Present(data,DataFormats.FileDrop)||((Listed(data,DescriptorW)||Listed(data,DescriptorA))&&Listed(data,Contents)));
 internal static Payload? Capture(WpfData? data)
 {
  if(data is null)return null;
  foreach(string format in RawFormats)if(Present(data,format)&&RegisteredBytes(data,format,Limit,-1) is {} encoded)return new(Bytes:encoded);
  if(Present(data,DataFormats.Bitmap,true)&&data.GetData(DataFormats.Bitmap,true) is BitmapSource bitmap)
  {
   ValidateDimensions(bitmap.PixelWidth,bitmap.PixelHeight);
   // A frozen BitmapFrame can still retain decoder metadata owned by the STA.
   // Snapshot plain pixels while the data object is alive, not the WPF frame.
   BitmapSource source=bitmap.Format==PixelFormats.Bgra32?bitmap:new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
   int stride=checked(bitmap.PixelWidth*4);var pixels=new byte[checked(stride*bitmap.PixelHeight)];source.CopyPixels(pixels,stride,0);
   double SafeDpi(double dpi)=>double.IsFinite(dpi)&&dpi>=1&&dpi<=9600?dpi:96;
   return new(Bitmap:new BitmapPixels(bitmap.PixelWidth,bitmap.PixelHeight,SafeDpi(bitmap.DpiX),SafeDpi(bitmap.DpiY),pixels));
  }
  if(Present(data,DataFormats.FileDrop))
  {
   if(data.GetData(DataFormats.FileDrop,false) is not string[] {Length:1} files)throw new InvalidDataException("Перетащите одно изображение за раз.");
   return new(LocalPath:ValidatePath(files[0]));
  }
  if((Listed(data,DescriptorW)||Listed(data,DescriptorA))&&Listed(data,Contents))
  {
   bool wide=Listed(data,DescriptorW);byte[]? descriptor=RegisteredBytes(data,wide?DescriptorW:DescriptorA,4096,-1);if(descriptor is null)return null;
   ValidateDescriptor(descriptor,wide);
   // FileContents is requested only after the descriptor proves one raster file,
   // with index zero. It is never interpreted as a pathname or remote URL.
   byte[]? bytes=RegisteredBytes(data,Contents,Limit,0);return bytes is null?null:new(Bytes:bytes);
  }
  return null;
 }
 static string ValidatePath(string path)
 {
  if(string.IsNullOrWhiteSpace(path)||!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\",StringComparison.Ordinal)||!ImageExtensions.Contains(Path.GetExtension(path)))throw new InvalidDataException("Выберите один локальный файл растрового изображения (PNG, JPEG и т. п.). Ссылка или сетевой путь не загружаются.");
  string full=Path.GetFullPath(path);string root=Path.GetPathRoot(full)??throw new InvalidDataException("Некорректный путь изображения.");
  if(new DriveInfo(root).DriveType==DriveType.Network)throw new InvalidDataException("Сетевой путь не загружается. Скопируйте само изображение.");
  return full;
 }
 static async Task<byte[]> ReadLocalFileAsync(string path,CancellationToken token)
 {
  using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
  if(file.Length>Limit)throw TooLarge();
  using var result=new MemoryStream((int)Math.Min(file.Length,Limit));byte[] buffer=new byte[65536];
  while(true){int n=await file.ReadAsync(buffer,token);if(n==0)break;if(result.Length+n>Limit)throw TooLarge();result.Write(buffer,0,n);}return result.ToArray();
 }
 static void ValidateDimensions(int w,int h)
 {
  if(w<1||h<1||w>10000||h>10000||(long)w*h>32_000_000)throw new InvalidDataException("Слишком большое изображение: предел 32 мегапикселя и 10000 px на сторону.");
 }
 static InvalidDataException TooLarge()=>new("Изображение должно быть не больше 16 МБ.");
 sealed class BoundedPngStream:MemoryStream
 {
  void Bound(long n){if(n<0||n>Limit)throw TooLarge();}
  public override void Write(byte[] buffer,int offset,int count){Bound(Position+count);base.Write(buffer,offset,count);}
  public override void Write(ReadOnlySpan<byte> buffer){Bound(Position+buffer.Length);base.Write(buffer);}
  public override void WriteByte(byte value){Bound(Position+1);base.WriteByte(value);}
  public override void SetLength(long value){Bound(value);base.SetLength(value);}
 }
 static byte[] EncodeBitmap(BitmapPixels bitmap,CancellationToken token)
 {
  ValidateDimensions(bitmap.Width,bitmap.Height);token.ThrowIfCancellationRequested();int stride=checked(bitmap.Width*4);if(bitmap.Bgra.Length!=checked(stride*bitmap.Height))throw new InvalidDataException("Некорректные данные изображения.");var source=BitmapSource.Create(bitmap.Width,bitmap.Height,bitmap.DpiX,bitmap.DpiY,PixelFormats.Bgra32,null,bitmap.Bgra,stride);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(source));using var bytes=new BoundedPngStream();png.Save(bytes);token.ThrowIfCancellationRequested();return bytes.ToArray();
 }
 static void ValidateDescriptor(byte[] bytes,bool wide)
 {
  int nameBytes=wide?520:260,needed=4+72+nameBytes;
  if(bytes.Length<needed||BinaryPrimitives.ReadUInt32LittleEndian(bytes)!=1)throw new InvalidDataException("Перетащите одно изображение за раз.");
  uint flags=BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4,4)),attrs=BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40,4));
  if((flags&4)!=0&&(attrs&16)!=0)throw new InvalidDataException("Нужен файл изображения, не папка.");
  if((flags&64)!=0)
  {
   ulong size=((ulong)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(68,4))<<32)|BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(72,4));
   if(size>Limit)throw TooLarge();
  }
  string name=(wide?Encoding.Unicode:Encoding.Latin1).GetString(bytes,76,nameBytes).Split('\0')[0];
  if(string.IsNullOrWhiteSpace(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.Contains('/')||name.Contains('\\')||!ImageExtensions.Contains(Path.GetExtension(name)))throw new InvalidDataException("Браузер передал не файл изображения. Выберите «Копировать изображение» → Ctrl+V.");
 }
 static byte[]? RegisteredBytes(WpfData data,string format,int limit,int index)
 {
  if(index>=0&&data is System.Runtime.InteropServices.ComTypes.IDataObject indexed&&ReadNative(indexed,format,limit,index) is {} indexedBytes)return indexedBytes;
  object? value=null;
  try{value=data.GetData(format,false);}catch(Exception e)when(e is ExternalException or InvalidOperationException or ArgumentException or NotSupportedException){}
  if(value is byte[] bytes){if(bytes.Length>limit)throw TooLarge();return (byte[])bytes.Clone();}
  if(value is Stream stream)return ReadBounded(stream,limit);
  // Some browser virtual files expose only a COM IStream with lindex=0.
  // Read only explicitly allowed registered formats, cap allocation, release the native medium.
  return data is System.Runtime.InteropServices.ComTypes.IDataObject native?ReadNative(native,format,limit,index):null;
 }
 static byte[] ReadBounded(Stream stream,int limit)
 {
  long? start=null;
  try{
   if(stream.CanSeek){start=stream.Position;if(stream.Length>limit)throw TooLarge();stream.Position=0;}
   using var result=new MemoryStream();var buffer=new byte[65536];
   while(true){int n=stream.Read(buffer,0,buffer.Length);if(n==0)break;if(n<0||n>buffer.Length||result.Length+n>limit)throw TooLarge();result.Write(buffer,0,n);}return result.ToArray();
  }finally{if(start is {} old&&stream.CanSeek){try{stream.Position=old;}catch(IOException){}}}
 }
 [DllImport("ole32.dll")]static extern void ReleaseStgMedium(ref STGMEDIUM medium);
 [DllImport("kernel32.dll")]static extern UIntPtr GlobalSize(IntPtr memory);
 [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr memory);
 [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr memory);
 static byte[]? ReadNative(System.Runtime.InteropServices.ComTypes.IDataObject data,string format,int limit,int index)
 {
  var request=new FORMATETC{cfFormat=unchecked((short)DataFormats.GetDataFormat(format).Id),dwAspect=DVASPECT.DVASPECT_CONTENT,lindex=index,tymed=TYMED.TYMED_HGLOBAL|TYMED.TYMED_ISTREAM,ptd=IntPtr.Zero};
  STGMEDIUM medium;
  try{data.GetData(ref request,out medium);}catch(Exception e)when(e is COMException or InvalidOperationException or NotSupportedException or ArgumentException){return null;}
  try{
   if(medium.unionmember==IntPtr.Zero)return null;
   if(medium.tymed==TYMED.TYMED_HGLOBAL)
   {
    ulong size=GlobalSize(medium.unionmember).ToUInt64();if(size>(ulong)limit)throw TooLarge();if(size==0)return null;
    IntPtr ptr=GlobalLock(medium.unionmember);if(ptr==IntPtr.Zero)return null;
    try{var bytes=new byte[(int)size];Marshal.Copy(ptr,bytes,0,bytes.Length);return bytes;}finally{GlobalUnlock(medium.unionmember);}
   }
   if(medium.tymed==TYMED.TYMED_ISTREAM)
   {
    object instance=Marshal.GetObjectForIUnknown(medium.unionmember);IntPtr count=Marshal.AllocHGlobal(sizeof(int));
    try{
     if(instance is not IStream stream)return null;
     try{stream.Stat(out var stat,1);if(stat.cbSize>limit)throw TooLarge();}catch(COMException){}
     using var result=new MemoryStream();var buffer=new byte[65536];
     while(true){Marshal.WriteInt32(count,0);stream.Read(buffer,buffer.Length,count);int n=Marshal.ReadInt32(count);if(n==0)break;if(n<0||n>buffer.Length||result.Length+n>limit)throw TooLarge();result.Write(buffer,0,n);}return result.ToArray();
    }finally{Marshal.FreeHGlobal(count);if(Marshal.IsComObject(instance))Marshal.ReleaseComObject(instance);}
   }
   return null;
  }finally{ReleaseStgMedium(ref medium);}
 }
}