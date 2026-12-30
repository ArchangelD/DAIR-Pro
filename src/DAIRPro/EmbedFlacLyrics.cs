using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;

internal static class EmbedFlacLyrics
{
 static readonly UTF8Encoding Utf8=new(false,true);
 internal static string? Reason(Track t,HashSet<string> shared,string? active){
  if(t.CuePath!=null||shared.Contains(t.Path))return "CUE / общий файл";
  if(!Path.GetExtension(t.Path).Equals(".flac",StringComparison.OrdinalIgnoreCase))return "Формат не FLAC";
  if(string.Equals(t.Path,active,StringComparison.OrdinalIgnoreCase))return "Текущий трек";
  if(!File.Exists(LyricSheet.Cache(t)))return "Нет сохранённого текста D’AIR Pro";
  try{
   var file=new FileInfo(t.Path);
   if(!file.Exists||(file.Attributes&(FileAttributes.ReadOnly|FileAttributes.ReparsePoint))!=0)return "Недоступен для записи";
   using var tagged=TagLib.File.Create(t.Path);
   if(!string.IsNullOrWhiteSpace(tagged.Tag.Lyrics))return "Текст уже встроен";
   if(tagged.GetTag(TagLib.TagTypes.Xiph,false) is not TagLib.Ogg.XiphComment fields)return "Нет проверенного блока комментариев FLAC";
   if(fields.Any(k=>k.Contains("LYRIC",StringComparison.OrdinalIgnoreCase)))return "Тег текста уже есть";
   var cache=new FileInfo(LyricSheet.Cache(t));if(cache.Length<=0||cache.Length>256*1024||LyricSheet.Parse(File.ReadAllText(cache.FullName)).Rows.Length==0)return "Нет пригодного текста";
   return null;
  }catch(Exception e)when(e is not OutOfMemoryException){return "Недоступный файл или метки";}
 }
 static int Int(byte[] data,ref int offset){if(offset>data.Length-4)throw new InvalidDataException();int n=BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));offset+=4;if(n<0)throw new InvalidDataException();return n;}
 static byte[] AddComment(byte[] data,string raw){
  int pos=0;int vendor=Int(data,ref pos);if(vendor>data.Length-pos)throw new InvalidDataException();pos+=vendor;int npos=pos,count=Int(data,ref pos);
  for(int i=0;i<count;i++){int n=Int(data,ref pos);if(n>data.Length-pos)throw new InvalidDataException();var split=Array.IndexOf(data,(byte)'=',pos,n);if(split<pos||Encoding.ASCII.GetString(data,pos,split-pos).Contains("LYRIC",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Тег текста уже есть или повреждён");pos+=n;}
  if(pos!=data.Length)throw new InvalidDataException();var entry=Utf8.GetBytes("LYRICS="+raw);var result=new byte[checked(pos+4+entry.Length)];if(result.Length>0xffffff)throw new InvalidDataException();
  data.CopyTo(result,0);BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(npos),count+1);BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(pos),entry.Length);entry.CopyTo(result,pos+4);return result;
 }
 internal static void Write(Track t,HashSet<string> shared,Func<string?> current,CancellationToken ct){
  ct.ThrowIfCancellationRequested();if(Reason(t,shared,current()) is {} why)throw new IOException(why);
  string src=t.Path,dir=Path.GetDirectoryName(src)!,stem=".dairpro-lyrics-"+Guid.NewGuid().ToString("N"),tmp=Path.Combine(dir,stem+".flac"),backup=Path.Combine(dir,stem+".original.bak");
  var raw=File.ReadAllText(LyricSheet.Cache(t));if(Utf8.GetByteCount(raw)>256*1024||LyricSheet.Parse(raw).Rows.Length==0)throw new InvalidDataException();
  using var guard=new FileStream(src,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
  var before=ArtworkFile.Payload(src,ct);var modified=File.GetLastWriteTimeUtc(src);var length=guard.Length;bool committed=false;
  try{
   using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    byte[] h=new byte[4];guard.ReadExactly(h);if(!h.AsSpan().SequenceEqual("fLaC"u8))throw new InvalidDataException();output.Write(h);bool changed=false,last=false;
    while(!last){ct.ThrowIfCancellationRequested();guard.ReadExactly(h);last=(h[0]&128)!=0;if((h[0]&127)==5)throw new InvalidDataException("FLAC содержит CUESHEET");int n=h[1]<<16|h[2]<<8|h[3];byte[] block=new byte[n];guard.ReadExactly(block);
     if((h[0]&127)==4){if(changed)throw new InvalidDataException();block=AddComment(block,raw);changed=true;h[1]=(byte)(block.Length>>16);h[2]=(byte)(block.Length>>8);h[3]=(byte)block.Length;}output.Write(h);output.Write(block);}
    if(!changed)throw new InvalidDataException();byte[] buf=new byte[1024*1024];int got;while((got=guard.Read(buf))>0){ct.ThrowIfCancellationRequested();output.Write(buf,0,got);}output.Flush(true);
   }
   using(var tag=TagLib.File.Create(tmp)){if(tag.Tag.Lyrics!=raw)throw new InvalidDataException("Не удалось проверить тег LYRICS");}
   if(ArtworkFile.Payload(tmp,ct)!=before)throw new InvalidDataException("Аудиоданные не совпали");
   if(new FileInfo(src).Length!=length||File.GetLastWriteTimeUtc(src)!=modified||string.Equals(current(),src,StringComparison.OrdinalIgnoreCase))throw new IOException("Исходный файл изменился или воспроизводится");
   ct.ThrowIfCancellationRequested();File.Replace(tmp,src,backup);committed=true;
  }finally{ArtworkFile.DeleteTemporary(tmp);if(committed)ArtworkFile.DeleteTemporary(backup);}
 }
}
internal sealed class EmbedLyricsWindow:StudioDialog{
 readonly TextBlock note=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,10)};
 readonly Button preview=new(){Content="Проверить библиотеку"},apply=new(){Content="Подтвердить запись",IsEnabled=false},cancel=new(){Content="Остановить",IsEnabled=false};
 CancellationTokenSource? running;List<Track> choices=[];HashSet<string> shared=new(StringComparer.OrdinalIgnoreCase);
 internal async Task VerifyManualButtons(Track target){
  if(apply.IsEnabled)throw new Exception("Can write before preview");
  var original=EmbeddedArtworkTests.Hash(target.Path);
  preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));while(running!=null)await Task.Delay(15);
  if(!apply.IsEnabled||!note.Text.Contains("Можно встроить: 1")||EmbeddedArtworkTests.Hash(target.Path)!=original)throw new Exception("Invalid preview");
  apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));while(running!=null)await Task.Delay(15);
  using var f=TagLib.File.Create(target.Path);if(!note.Text.Contains("Записано: 1")||f.Tag.Lyrics!="Synthetic plain verse")throw new Exception("Missing portable text after Apply");
 }
 internal EmbedLyricsWindow(Track[] tracks,Func<string?> current){
  Title="Встроить тексты во всю библиотеку · D’AIR Pro";Width=530;Height=430;var panel=new StackPanel{Margin=new Thickness(22)};Content=new ScrollViewer{Content=panel};panel.Children.Add(note);panel.Children.Add(preview);panel.Children.Add(apply);panel.Children.Add(cancel);
  note.Text="Только FLAC с сохранённым текстом D’AIR Pro. Уже встроенные тексты не заменяются. Для проверки и записи нужно свободное место рядом с исходником размером примерно с один трек. Проверка не изменяет файлы.";
  shared=tracks.GroupBy(t=>t.Path,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1||g.Any(t=>t.CuePath!=null)).Select(g=>g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
  cancel.Click+=(_,_)=>running?.Cancel();Closing+=(_,e)=>{if(running!=null){e.Cancel=true;running.Cancel();}};
  preview.Click+=async(_,_)=>{if(running!=null)return;running=new();var token=running.Token;apply.IsEnabled=preview.IsEnabled=false;cancel.IsEnabled=true;choices.Clear();
   try{string? playing=current();var counts=new Dictionary<string,int>();await Task.Run(()=>{foreach(var t in tracks){token.ThrowIfCancellationRequested();var skip=EmbedFlacLyrics.Reason(t,shared,playing);if(skip==null)choices.Add(t);else counts[skip]=counts.GetValueOrDefault(skip)+1;}},token);
    note.Text=$"Проверено: {tracks.Length}. Можно встроить: {choices.Count}.\n"+string.Join("\n",counts.Select(p=>$"{p.Key}: {p.Value}"))+"\nФайлы не изменены.";apply.IsEnabled=choices.Count>0;
   }catch(OperationCanceledException){note.Text="Проверка остановлена.";choices.Clear();}finally{running.Dispose();running=null;preview.IsEnabled=true;cancel.IsEnabled=false;}};
  apply.Click+=async(_,_)=>{if(running!=null||choices.Count==0)return;running=new();var token=running.Token;apply.IsEnabled=preview.IsEnabled=false;cancel.IsEnabled=true;int done=0,skip=0;var reasons=new Dictionary<string,int>();
   try{foreach(var t in choices){token.ThrowIfCancellationRequested();try{await Task.Run(()=>EmbedFlacLyrics.Write(t,shared,()=>Dispatcher.Invoke(current),token),token);done++;}catch(Exception e)when(e is not OperationCanceledException and not OutOfMemoryException){skip++;string key=e is UnauthorizedAccessException?"Нет доступа":e is InvalidDataException?"Не прошёл проверку":"Файл занят, изменён или защищён";reasons[key]=reasons.GetValueOrDefault(key)+1;}note.Text=$"Записано: {done}. Пропущено: {skip}.";}
   }catch(OperationCanceledException){}finally{note.Text=$"Записано: {done}. Пропущено: {skip}. Не обработано: {choices.Count-done-skip}.\n"+string.Join("\n",reasons.Select(p=>$"{p.Key}: {p.Value}"));choices.Clear();running.Dispose();running=null;preview.IsEnabled=true;cancel.IsEnabled=false;}};
 }
}
