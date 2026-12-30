using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DAIRPro;
internal static class ArtworkTests
{
 public static async Task RunAsync(string directory,string fixture)
 {
  byte[] Png(byte red,byte blue,int width=8,int height=8)
  {
   var pixels=new byte[width*height*4];for(int i=0;i<pixels.Length;i+=4){pixels[i]=blue;pixels[i+1]=20;pixels[i+2]=red;pixels[i+3]=255;}
   var image=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var result=new MemoryStream();encoder.Save(result);return result.ToArray();
  }
  Track Make(string name,byte[]? embedded,byte[]? folder=null)
  {
   var path=Path.Combine(directory,name);Directory.CreateDirectory(path);var file=Path.Combine(path,"track"+Path.GetExtension(fixture));File.Copy(fixture,file,true);
   using(var tags=TagLib.File.Create(file)){tags.Tag.Pictures=embedded is null?[]:[new TagLib.Picture(new TagLib.ByteVector(embedded)){Type=TagLib.PictureType.FrontCover,MimeType="image/png"}];tags.Save();}
   if(folder is not null)File.WriteAllBytes(Path.Combine(path,"cover.png"),folder);
   return Library.ReadTrack(file);
  }
  void Assert(bool condition,string message){if(!condition)throw new Exception(message);}
  byte Red(BitmapSource image){var converted=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);var pixel=new byte[4];converted.CopyPixels(new Int32Rect(1,1,1,1),pixel,4,0);return pixel[2];}
  var red=Png(210,10);var blue=Png(10,210);
  var first=Make("embedded",red,blue);var second=Make("folder",null,blue);var missing=Make("missing",null);
  int notifications=0;first.PropertyChanged+=(_,e)=>{if(e.PropertyName==nameof(Track.Thumbnail))notifications++;};
  var request=first.EnsureThumbnailAsync();var repeated=first.EnsureThumbnailAsync();
  var covers=await Task.WhenAll(request,second.EnsureThumbnailAsync(),missing.EnsureThumbnailAsync());
  Assert(ReferenceEquals(request,repeated) && notifications==1,"Thumbnail reloaded or failed to notify");
  Assert(covers[0] is {IsFrozen:true} && covers[0]!.PixelWidth<=Library.ThumbnailDecodeWidth && Red(covers[0]!)==210,"Embedded front cover failed");
  Assert(covers[1] is {IsFrozen:true} && Red(covers[1]!)==10,"Folder cover failed or wrong track image reused");
  Assert(covers[2] is null,"Missing cover should remain an icon placeholder");
  Assert(ReferenceEquals(first.Thumbnail,covers[0]),"Completed thumbnail not cached on track");
  var full=Make("full-size",Png(210,10,1200,800));
  await MainWindow.VerifyCoverViewerAsync(directory,full);
  VerifyBackdrop(directory);
  File.WriteAllText(Path.Combine(directory,"artwork.json"),JsonSerializer.Serialize(new{passed=true,embeddedFrontCover=true,embeddedPreferredOverFolder=true,folderFallback=true,missingCoverPlaceholder=true,asyncPropertyNotification=true,repeatedRequestsCoalesced=true,perTrackImageIdentity=true,frozenBitmap=true,maxDecodeWidth=Library.ThumbnailDecodeWidth,smoothBackdrop=true,originalCoverResolution=true,fullMonitorViewer=true,centeredUncroppedCover=true,dimmedSurround=true,clickAndEscapeClose=true,fileSizeMegabytes=true,cueSourceSize=true,soundPlayed=false},new JsonSerializerOptions{WriteIndented=true}));
 }
 static void VerifyBackdrop(string directory)
 {
  var colour=Enumerable.Repeat((byte)160,32*32*4).ToArray();for(int i=3;i<colour.Length;i+=4)colour[i]=255;
  var cover=BitmapSource.Create(32,32,96,96,PixelFormats.Bgra32,null,colour,128);
  var field=new AlbumBackdrop(cover);var image=field.Render(960,640);var pixels=new byte[960*640*4];image.CopyPixels(pixels,960*4,0);
  void Check(bool value,string text){if(!value)throw new Exception(text);}
  Check(image.IsFrozen && ReferenceEquals(image,field.Render(960,640)),"Backdrop cache must reuse the frozen image");
  double previous=0,maxStep=0;int variedRows=0;
  for(int y=0;y<640;y++)
  {
   double total=0;int min=255,max=0;
   for(int x=0;x<960;x++){int i=(y*960+x)*4;int v=pixels[i];total+=v;min=Math.Min(min,v);max=Math.Max(max,v);Check(pixels[i+3]==255,"Backdrop must remain opaque");}
   double mean=total/960;if(y>0)maxStep=Math.Max(maxStep,Math.Abs(mean-previous));previous=mean;
   if(max>min)variedRows++;Check(max-min<=2,"Dither must not become a visible texture");
  }
  Check(maxStep<.3 && variedRows>600,"Gradient contains full-width quantization bands or a discontinuity");
  var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var file=File.Create(Path.Combine(directory,"smooth-gradient.png")))encoder.Save(file);
  var resized=field.Render(1280,720);Check(resized.PixelWidth==1280 && resized.PixelHeight==720 && !ReferenceEquals(resized,image),"Backdrop must follow display resolution");
  File.WriteAllText(Path.Combine(directory,"backdrop-verification.json"),JsonSerializer.Serialize(new{passed=true,opaque=true,subLevelDither=true,maxMeanRowStep=maxStep,nonUniformRows=variedRows,frozenCache=true,resize=true,soundPlayed=false},new JsonSerializerOptions{WriteIndented=true}));
 }

}
