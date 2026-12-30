using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;

internal static class AlbumArtworkBatch
{
 internal sealed record Entry(Track Track,LocalCover.Album Album,bool HasPicture,long Length,DateTime Modified);
 internal sealed record Issue(string File,string Reason);
 internal sealed record Plan(Entry[] Entries,Issue[] Excluded,int UniqueFiles,int Duplicates)
 {
  internal int Missing=>Entries.Count(e=>!e.HasPicture);
 }
 internal sealed record Result(Track[] Written,Issue[] Skipped,Issue[] Errors,int Cancelled)
 {
  internal string Summary=>$"{Localizer.Phrase("Встроено","Written")}: {Written.Length}; {Localizer.Phrase("пропущено","skipped")}: {Skipped.Length}; {Localizer.Phrase("ошибки","errors")}: {Errors.Length}"+(Cancelled>0?$"; {Localizer.Phrase("не обработано после отмены","remaining after cancellation")}: {Cancelled}":"");
  internal string Details=>Summary+string.Concat(Skipped.Concat(Errors).GroupBy(x=>x.Reason).Take(12).Select(g=>$"\n{g.Count()} × {g.Key}"));
 }
 static string Name(Track t)=>Path.GetFileName(t.Path);
 internal static string MetadataFingerprint(TagLib.Tag tag)
 {
  // Standard text, numbering, gain and other TagLib scalar/array fields plus
  // every other picture are verified on the temporary file before atomic replacement.
  var keys=typeof(TagLib.Tag).GetProperties().Where(p=>p.CanRead&&p.GetIndexParameters().Length==0&&p.Name is not ("Pictures" or "IsEmpty" or "TagTypes")&&(p.PropertyType==typeof(string)||p.PropertyType==typeof(string[])||p.PropertyType.IsPrimitive)).OrderBy(p=>p.Name);
  var fields=keys.Select(p=>new{p.Name,Value=p.GetValue(tag) is string[] a?JsonSerializer.Serialize(a):Convert.ToString(p.GetValue(tag),CultureInfo.InvariantCulture)}).ToArray();
  var other=tag.Pictures.Where(p=>p.Type!=TagLib.PictureType.FrontCover).Select(p=>new{p.Type,p.MimeType,p.Description,Hash=Convert.ToHexString(SHA256.HashData(p.Data.Data))}).ToArray();
  return JsonSerializer.Serialize(new{fields,other});
 }
 internal static Task<Plan> PrepareAsync(Track[] snapshot,CancellationToken token)=>Task.Run(()=>
 {
  var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var entries=new List<Entry>();var excluded=new List<Issue>();int duplicates=0;
  foreach(var t in snapshot){
   token.ThrowIfCancellationRequested();
   try{
    if(!Path.IsPathFullyQualified(t.Path))throw new IOException(Localizer.Phrase("Некорректный путь","Invalid path"));
    if(!paths.Add(Path.GetFullPath(t.Path))){duplicates++;continue;}
    PortableArtwork.Guard(t);
    using var file=TagLib.File.Create(t.Path);if(!file.Writeable)throw new IOException(Localizer.Phrase("Формат недоступен для записи","Format not writable"));
    var album=new LocalCover.Album((file.Tag.FirstAlbumArtist??file.Tag.FirstPerformer??"").Trim(),(file.Tag.Album??"").Trim());
    if(album.Name.Length==0||!string.Equals(album.Name,t.Album.Trim(),StringComparison.OrdinalIgnoreCase))throw new IOException(Localizer.Phrase("Тег альбома изменился или отсутствует","Album tag changed or unavailable"));
    var info=new FileInfo(t.Path);entries.Add(new(t,album,file.Tag.Pictures.Length>0,info.Length,info.LastWriteTimeUtc));
   }catch(Exception e)when(e is not OutOfMemoryException&&e is not OperationCanceledException){excluded.Add(new(Name(t),e.Message));}
  }
  return new Plan(entries.ToArray(),excluded.ToArray(),entries.Count+excluded.Count,duplicates);
 },token);
 static void CheckUnchanged(Entry e){var info=new FileInfo(e.Track.Path);if(!info.Exists||info.Length!=e.Length||info.LastWriteTimeUtc!=e.Modified)throw new IOException(Localizer.Phrase("Файл изменился после подтверждения — обновите список","File changed after confirmation; refresh the list"));}
 internal static async Task<Result> WriteAsync(Plan plan,ArtworkImage image,bool replaceExisting,Func<Track,string?> blocked,Action<string> progress,CancellationToken ct)
 {
  var written=new List<Track>();var skipped=plan.Excluded.ToList();var errors=new List<Issue>();
  var targets=plan.Entries.Where(x=>replaceExisting||!x.HasPicture).ToArray();
  foreach(var e in plan.Entries.Except(targets))skipped.Add(new(Name(e.Track),Localizer.Phrase("Уже есть встроенное изображение","Already has embedded artwork")));
  int index=0;
  foreach(var e in targets){
   if(ct.IsCancellationRequested)break;
   var t=e.Track;progress($"{index+1}/{targets.Length} · {Name(t)}");
   if(blocked(t) is string reason){skipped.Add(new(Name(t),reason));index++;continue;}
   try{
    await Task.Run(()=>{PortableArtwork.Guard(t);CheckUnchanged(e);},ct);
    using var ready=await ArtworkFile.PrepareAsync(t,image,ct,!replaceExisting,e.Album,verifyTags:true);
    if(blocked(t) is string later){skipped.Add(new(Name(t),later));index++;continue;}
    await Task.Run(()=>{PortableArtwork.Guard(t);CheckUnchanged(e);},ct);
    // Last busy check on the UI dispatcher, immediately before same-volume atomic swap.
    // Preparation verified the encoded audio and non-cover metadata; no partial file is installed.
    await ready.CommitAsync(ct,()=>{ct.ThrowIfCancellationRequested();if(blocked(t) is string final)throw new IOException(final);});
    written.Add(t);index++;
   }catch(OperationCanceledException)when(ct.IsCancellationRequested){break;}
   catch(Exception ex)when(ex is not OutOfMemoryException){errors.Add(new(Name(t),ex.Message));index++;}
  }
  return new(written.ToArray(),skipped.ToArray(),errors.ToArray(),targets.Length-index);
 }
}

internal sealed class AlbumArtworkConfirmWindow:StudioDialog
{
 readonly RadioButton missing=new(){IsChecked=true},replace=new();
 internal readonly Button Apply=new(){IsDefault=true};
 internal bool ReplaceExisting=>replace.IsChecked==true;
 internal RadioButton MissingChoice=>missing;
 internal RadioButton ReplaceChoice=>replace;
 public AlbumArtworkConfirmWindow(string scope,AlbumArtworkBatch.Plan plan)
 {
  Title=Localizer.Phrase("Встроить обложку в альбом","Embed album artwork");Width=540;Height=380;MinWidth=450;MinHeight=365;ResizeMode=ResizeMode.NoResize;
  var root=new DockPanel{Margin=new(22,16,22,18)};Content=root;var bottom=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
  Apply.Content=Localizer.Phrase("Встроить","Embed");var cancel=new Button{Content=Localizer.Phrase("Отмена","Cancel"),IsCancel=true};bottom.Children.Add(Apply);bottom.Children.Add(cancel);Apply.Click+=(_,_)=>DialogResult=true;
  var body=new StackPanel();root.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});body.Children.Add(new TextBlock{Text=scope,FontSize=21,TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,10)});
  body.Children.Add(new TextBlock{Text=Localizer.Phrase($"Файлов в выбранном издании: {plan.UniqueFiles}. Доступно для записи: {plan.Entries.Length}. Пропусков до записи: {plan.Excluded.Length}.",$"Files in the selected edition: {plan.UniqueFiles}. Eligible: {plan.Entries.Length}. Excluded: {plan.Excluded.Length}."),TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,12)});
  missing.Content=Localizer.Phrase($"Только без встроенной обложки ({plan.Missing})",$"Only without embedded artwork ({plan.Missing})");replace.Content=Localizer.Phrase($"Заменить существующие лицевые обложки ({plan.Entries.Length})",$"Replace existing front covers ({plan.Entries.Length})");
  foreach(var option in new[]{missing,replace}){option.Foreground=(System.Windows.Media.Brush)FindResource("Ink");option.Margin=new(0,7,0,7);body.Children.Add(option);}
  body.Children.Add(new TextBlock{Text=Localizer.Phrase("Записывается выбранное изображение. Аудиоданные, остальные теги и изображения буклета сохраняются. Файлы CUE, занятые воспроизведением и недоступные форматы не меняются.","The selected image is embedded. Audio, other tags and booklet images are preserved. CUE sources, files in playback and inaccessible formats are not changed."),TextWrapping=TextWrapping.Wrap,Foreground=(System.Windows.Media.Brush)FindResource("Muted"),FontSize=12,Margin=new(0,12,0,0)});
  void Update(){int n=ReplaceExisting?plan.Entries.Length:plan.Missing;Apply.IsEnabled=n>0;Apply.Content=Localizer.Phrase($"Встроить в {n} файл(ов)",$"Embed in {n} file(s)");}
  missing.Checked+=(_,_)=>Update();replace.Checked+=(_,_)=>Update();Update();
 }
}

public partial class MainWindow
{
 // Isolated fixture hooks; production always uses the catalog and modal confirmation.
 ArtworkSearch? albumArtworkSearchForTest;Func<AlbumArtworkConfirmWindow,bool?>? albumArtworkConfirmForTest;
 void InitializeAlbumArtworkEditing()
 {
  void Add(FrameworkElement control,Func<AlbumCard?> target)
  {
   var menu=control.ContextMenu??=new ContextMenu();if(menu.Items.Count>0)menu.Items.Add(new Separator());
   var item=new MenuItem{Header=Localizer.Phrase("Найти и встроить обложку во все треки альбома…","Find and embed artwork in all album tracks…"),Tag="album-artwork"};
   item.Click+=(_,_)=>{if(target() is AlbumCard album)OpenAlbumArtworkEditor(album);};menu.Items.Add(item);
   menu.Opened+=(_,_)=>item.IsEnabled=target()?.Tracks.Count>0;
  }
  Add(AlbumList,()=>AlbumList.SelectedItem as AlbumCard);Add(AlbumHeaderArtwork,()=>selectedAlbum);Add(AlbumTracks,()=>selectedAlbum);
 }
 void OpenAlbumArtworkEditor(AlbumCard album)
 {
  if(closing||album.Tracks.Count==0)return;if(artworkWindow!=null){artworkWindow.Activate();return;}
  // Snapshot exactly this edition; search text is not used to select files.
  var version=album.SelectedVersion;var snapshot=album.Tracks.ToArray();var artTrack=snapshot[0];
  string scope=album.Title+" · "+Localizer.TrackCount(snapshot.Length)+(version is null?"":" · "+version.Label);
  artworkWindow=new(artTrack,true,async(image,status,ct)=>{
   status(Localizer.Phrase("Проверяем файлы выбранного издания…","Checking files in the selected edition…"));
   var plan=await AlbumArtworkBatch.PrepareAsync(snapshot,ct);ct.ThrowIfCancellationRequested();
   var ask=new AlbumArtworkConfirmWindow(scope,plan){Owner=artworkWindow};
   if((albumArtworkConfirmForTest is null?ask.ShowDialog():albumArtworkConfirmForTest(ask))!=true)throw new OperationCanceledException();
   var result=await AlbumArtworkBatch.WriteAsync(plan,image,ask.ReplaceExisting,EmbeddedCoverBlock,status,ct);
   var paths=result.Written.Select(t=>Path.GetFullPath(t.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
   foreach(var affected in tracks.Concat(queue).Concat(result.Written).Concat(new[]{current,inspectorTrack}.OfType<Track>()).Distinct().Where(t=>paths.Contains(Path.GetFullPath(t.Path))))affected.InvalidateArtwork();
   if(inspectorTrack is {} inspected&&paths.Contains(Path.GetFullPath(inspected.Path))){UpdateInspector(inspected,true);coverViewer?.Close();}
   mediaControls?.InvalidateMetadata();SyncMiniPlayer();SyncWindowsMedia(true);
   status(result.Details);StatusText.Text=result.Summary;
  },albumArtworkSearchForTest,automatic:albumArtworkSearchForTest is null,albumScope:scope){Owner=UtilityOwner};
  artworkWindow.Closed+=(_,_)=>artworkWindow=null;artworkWindow.ShowDialog();
 }
}
