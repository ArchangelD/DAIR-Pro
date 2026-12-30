using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;
namespace DAIRPro;

internal sealed record ArtworkImage(byte[] Bytes,string Mime,int Width,int Height,BitmapImage Preview,string? Attribution=null)
{
 internal const int MaximumBytes=16*1024*1024;
 internal static ArtworkImage Read(byte[] bytes)
 {
  if(bytes.Length is 0 or >MaximumBytes)throw new InvalidDataException("Изображение должно быть не больше 16 МБ.");
  using var input=new MemoryStream(bytes,false);
  var decoder=BitmapDecoder.Create(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnDemand);var frame=decoder.Frames[0];int width=frame.PixelWidth,height=frame.PixelHeight;
  if(width<1 || height<1 || width>10000 || height>10000 || (long)width*height>32_000_000)throw new InvalidDataException("Слишком большое изображение: предел 32 мегапикселя и 10000 px на сторону.");
  string mime;
  if(bytes.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10}))mime="image/png";
  else if(bytes.Length>2 && bytes[0]==255 && bytes[1]==216)mime="image/jpeg";
  else
  {
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(frame));using var converted=new MemoryStream();png.Save(converted);bytes=converted.ToArray();mime="image/png";
   if(bytes.Length>MaximumBytes)throw new InvalidDataException("После преобразования в PNG изображение превышает 16 МБ. Выбери JPEG или PNG меньшего размера.");
  }
  return new(bytes,mime,width,height,Library.Bitmap(bytes,720));
 }
 internal static async Task<ArtworkImage> FromFileAsync(string path,CancellationToken token)
 {
  if(new FileInfo(path).Length>MaximumBytes)throw new InvalidDataException("Изображение должно быть не больше 16 МБ.");
  byte[] bytes=await System.IO.File.ReadAllBytesAsync(path,token);return await Task.Run(()=>Read(bytes),token);
 }
}

internal sealed record AudioPayload(string Hash,long Bytes,int Rate,int Bits,int Channels);
internal static class ArtworkFile
{
 static readonly HashSet<string> extensions=new(StringComparer.OrdinalIgnoreCase){".flac",".mp3",".m4a",".wav",".aif",".aiff",".wma"};
 internal static bool Supported(Track track)=>extensions.Contains(Path.GetExtension(track.Path));
 internal static AudioPayload Payload(string path,CancellationToken token)
 {
  long start,end;int rate,bits,channels;
  using(var file=TagLib.File.Create(path)){start=file.InvariantStartPosition;end=file.InvariantEndPosition;rate=file.Properties.AudioSampleRate;bits=file.Properties.BitsPerSample;channels=file.Properties.AudioChannels;}
  using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);long total=0;
  byte[] buffer=new byte[1024*1024];
  void Range(long offset,long length)
  {
   if(offset<0 || length<0 || offset>stream.Length-length)throw new InvalidDataException("Некорректные границы аудиоданных.");stream.Position=offset;
   while(length>0){token.ThrowIfCancellationRequested();int read=stream.Read(buffer,0,(int)Math.Min(buffer.Length,length));if(read==0)throw new EndOfStreamException();hash.AppendData(buffer,0,read);length-=read;total+=read;}
  }
  string extension=Path.GetExtension(path).ToLowerInvariant();
  if(extension==".flac")
  {
   var header=new byte[4];stream.ReadExactly(header);if(!header.AsSpan().SequenceEqual("fLaC"u8))throw new InvalidDataException("Некорректный FLAC.");bool last=false;
   while(!last){stream.ReadExactly(header);last=(header[0]&128)!=0;long length=(header[1]<<16)|(header[2]<<8)|header[3];if(length>stream.Length-stream.Position)throw new InvalidDataException("Повреждены метаданные FLAC.");stream.Position+=length;}
   Range(stream.Position,stream.Length-stream.Position);
  }
  else if(extension is ".wav" or ".aif" or ".aiff")
  {
   bool wave=extension==".wav";var header=new byte[12];stream.ReadExactly(header);
   if(!(wave?header.AsSpan(0,4).SequenceEqual("RIFF"u8):header.AsSpan(0,4).SequenceEqual("FORM"u8)))throw new NotSupportedException("Этот вариант контейнера пока не поддерживает безопасную запись обложки.");
   var chunk=new byte[8];long position=12;
   while(position+8<=stream.Length)
   {
    stream.Position=position;stream.ReadExactly(chunk);long length=wave?BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(4)):BinaryPrimitives.ReadUInt32BigEndian(chunk.AsSpan(4));
    if(length>stream.Length-position-8)throw new InvalidDataException("Некорректный размер блока аудиофайла.");
    if(wave?chunk.AsSpan(0,4).SequenceEqual("data"u8):chunk.AsSpan(0,4).SequenceEqual("SSND"u8))Range(position+8,length);
    position+=8+length+(length&1);
   }
  }
  else if(extension==".m4a")
  {
   var atom=new byte[16];long position=0;
   while(position+8<=stream.Length)
   {
    stream.Position=position;stream.ReadExactly(atom.AsSpan(0,8));long length=BinaryPrimitives.ReadUInt32BigEndian(atom);int header=8;
    if(length==1){stream.ReadExactly(atom.AsSpan(8,8));ulong wide=BinaryPrimitives.ReadUInt64BigEndian(atom.AsSpan(8));if(wide>long.MaxValue)throw new InvalidDataException("Некорректный MP4.");length=(long)wide;header=16;}
    if(length==0)length=stream.Length-position;
    if(length<header || length>stream.Length-position)throw new InvalidDataException("Некорректный блок MP4.");
    if(atom.AsSpan(4,4).SequenceEqual("mdat"u8))Range(position+header,length-header);position+=length;
   }
  }
  else
  {
   if(start<0 || end<=start)throw new NotSupportedException("Не удалось определить аудиоданные: исходный файл не будет изменён.");Range(start,end-start);
  }
  if(total==0)throw new InvalidDataException("Не найдены аудиоданные для проверки.");
  return new(Convert.ToHexString(hash.GetHashAndReset()),total,rate,bits,channels);
 }
 internal static Task<PreparedArtwork> PrepareAsync(Track track,ArtworkImage image,CancellationToken token,bool missingOnly=false,LocalCover.Album? expected=null,bool verifyTags=false){string? originalTags=null;return PrepareChangeAsync(track,file=>
 {
  if(missingOnly && file.Tag.Pictures.Length>0)throw new IOException("В файле уже есть обложка.");if(expected!=null&&!LocalCover.Same(new((file.Tag.FirstAlbumArtist??file.Tag.FirstPerformer??"").Trim(),(file.Tag.Album??"").Trim()),expected))throw new IOException("Изменились исполнитель или альбом.");
  if(verifyTags)originalTags=AlbumArtworkBatch.MetadataFingerprint(file.Tag);
  var front=new TagLib.Picture(new TagLib.ByteVector(image.Bytes)){Type=TagLib.PictureType.FrontCover,MimeType=image.Mime,Description=image.Attribution is null?"Front cover":"Front cover · "+image.Attribution};
  file.Tag.Pictures=new TagLib.IPicture[]{front}.Concat(file.Tag.Pictures.Where(p=>p.Type!=TagLib.PictureType.FrontCover)).ToArray();
 },file=>{if(verifyTags&&originalTags!=AlbumArtworkBatch.MetadataFingerprint(file.Tag))throw new InvalidDataException("Проверка остальных тегов не пройдена. Исходный файл не изменён.");if(!file.Tag.Pictures.Any(p=>p.Type==TagLib.PictureType.FrontCover && p.Data.Data.AsSpan().SequenceEqual(image.Bytes)))throw new InvalidDataException("Контейнер не сохранил встроенную обложку. Исходный файл не изменён.");},token);}

 internal static async Task<PreparedArtwork> PrepareChangeAsync(Track track,Action<TagLib.File> edit,Action<TagLib.File> verify,CancellationToken token)
 {
  if(!Supported(track))throw new NotSupportedException("Встроенная обложка поддерживается для FLAC, MP3, M4A, WAV, AIFF и WMA. Отдельный AAC пока не поддерживается.");
  var original=new FileInfo(track.Path);if(!original.Exists)throw new FileNotFoundException("Музыкальный файл недоступен.",track.Path);
  if((original.Attributes&FileAttributes.ReadOnly)!=0)throw new IOException("У музыкального файла установлен атрибут «Только чтение».");
  long length=original.Length;DateTime modified=original.LastWriteTimeUtc;var attributes=original.Attributes;
  string temp=Path.Combine(original.DirectoryName!,".dairpro-artwork-"+Guid.NewGuid().ToString("N")+original.Extension);bool prepared=false;
  try
  {
   var before=await Task.Run(()=>Payload(track.Path,token),token);
   await using(var input=new FileStream(track.Path,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.Asynchronous|FileOptions.SequentialScan))
   await using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1024*1024,FileOptions.Asynchronous))
   {await input.CopyToAsync(output,1024*1024,token);await output.FlushAsync(token);}
   System.IO.File.SetAttributes(temp,FileAttributes.Hidden|FileAttributes.System|FileAttributes.Temporary);
   await Task.Run(()=>
   {
    token.ThrowIfCancellationRequested();using(var file=TagLib.File.Create(temp))
    {
     if(!file.Writeable)throw new NotSupportedException("В этот контейнер нельзя безопасно записать обложку.");
     edit(file);file.Save();
    }
    using(var check=TagLib.File.Create(temp))verify(check);
    if(Payload(temp,token)!=before)throw new InvalidDataException("Проверка аудиоданных не пройдена. Исходный файл не изменён.");
   },token);
   token.ThrowIfCancellationRequested();System.IO.File.SetAttributes(temp,attributes);System.IO.File.SetLastWriteTimeUtc(temp,DateTime.UtcNow);
   prepared=true;return new(track.Path,temp,length,modified,before);
  }
  finally{if(!prepared)DeleteTemporary(temp);}
 }
 internal static void DeleteTemporary(string path){try{if(System.IO.File.Exists(path)){System.IO.File.SetAttributes(path,FileAttributes.Normal);System.IO.File.Delete(path);}}catch(IOException){}catch(UnauthorizedAccessException){}}
}

internal sealed class PreparedArtwork(string path,string temporary,long length,DateTime modified,AudioPayload payload):IDisposable
{
 bool committed;internal string Temporary=>temporary;
 internal async Task CommitAsync(CancellationToken token,Action? validateCurrent=null)
 {
  for(int attempt=0;;attempt++)
  {
   token.ThrowIfCancellationRequested();var info=new FileInfo(path);
   if(info.Length!=length || info.LastWriteTimeUtc!=modified)throw new IOException("Музыкальный файл изменился во время подготовки. Повтори добавление обложки.");
   try
   {
    // Deny concurrent writers but permit the single atomic replacement.
    using var guard=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
    if(await Task.Run(()=>ArtworkFile.Payload(path,token),token)!=payload)throw new IOException("Аудиоданные исходного файла изменились. Повтори запись.");
    info.Refresh();if(info.Length!=length || info.LastWriteTimeUtc!=modified)throw new IOException("Музыкальный файл изменился во время проверки. Повтори запись.");
    token.ThrowIfCancellationRequested();validateCurrent?.Invoke();System.IO.File.Replace(temporary,path,null);committed=true;return;
   }
   catch(IOException ex) when((ex.HResult&0xffff) is 32 or 33 && attempt<20){await Task.Delay(100,token);}
   catch(IOException ex) when((ex.HResult&0xffff) is 32 or 33){throw new IOException("Файл занят другим плеером или анализом. Закрой использующее его приложение и повтори запись.",ex);}
  }
 }
 public void Dispose(){if(!committed)ArtworkFile.DeleteTemporary(temporary);}
}
