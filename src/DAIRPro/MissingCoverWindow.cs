using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;
internal static class LocalCover{
 static readonly string[] sidecars=["cover.jpg","folder.jpg","front.jpg","cover.png","folder.png","cover.jpeg"];
 static string Root=>Path.Combine(App.DataDirectory,"LibraryArt");
 static string Hash(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
 internal static string Link(Track t)=>Path.Combine(Root,"links",Hash(t.Identity.ToUpperInvariant())+".ref");
 internal static string? ImageFile(Track t){try{var p=Link(t);if(!File.Exists(p))return null;var hash=File.ReadAllText(p);return hash.Length==64&&hash.All(Uri.IsHexDigit)?Path.Combine(Root,hash+".art"):null;}catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}}
 internal sealed record Album(string Artist,string Name);
 internal static Album? Missing(Track t){
  try{if(t.CuePath!=null||File.Exists(Link(t))||!File.Exists(t.Path))return null;
   string dir=Path.GetDirectoryName(t.Path)!;if(sidecars.Any(n=>File.Exists(Path.Combine(dir,n))))return null;
   using var file=TagLib.File.Create(t.Path);if(file.Tag.Pictures.Length>0)return null;
   string artist=(file.Tag.FirstAlbumArtist??file.Tag.FirstPerformer??"").Trim(),album=(file.Tag.Album??"").Trim();
   if(artist.Length==0||album.Length==0||artist.Length>256||album.Length>256)return null;
   return new(artist.Normalize(),album.Normalize());
  }catch(Exception e)when(e is not OutOfMemoryException){return null;}
 }
 internal static bool Same(Album a,Album b)=>StringComparer.OrdinalIgnoreCase.Equals(a.Artist,b.Artist)&&StringComparer.OrdinalIgnoreCase.Equals(a.Name,b.Name);
}
internal sealed class MissingCoverWindow:StudioDialog{
 internal record Choice(ArtworkCandidate Release,ArtworkImage Image){public override string ToString()=>$"{Image.Width} × {Image.Height} · {Release.Title} {Release.Year}";}
 internal record Group(LocalCover.Album Album,Track[] Tracks,List<Choice> Choices){public override string ToString()=>$"{Album.Artist} · {Album.Name} ({Tracks.Length})";}
 readonly Button start=new(){Content="Начать / продолжить"},pause=new(){Content="Пауза",IsEnabled=false},hide=new(){Content="В фон"},apply=new(){Content="Встроить в файлы альбома",IsEnabled=false},skip=new(){Content="Пропустить альбом"};
 readonly ComboBox albums=new(),variants=new();readonly Image picture=new(){Height=128,Stretch=System.Windows.Media.Stretch.Uniform};readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap};
 readonly Func<Track[]> tracks;readonly Action refresh;readonly ArtworkSearch search;CancellationTokenSource? stop;bool ending,writing;int index,found,notFound;List<(LocalCover.Album Album,Track[] Tracks)>? plan;
 internal MissingCoverWindow(Func<Track[]> tracks,Action refresh,ArtworkSearch? search=null,Func<Track,string?>? blocked=null){this.tracks=tracks;this.refresh=refresh;this.search=search??new();
  Width=570;Height=580;Title="Найти недостающие обложки · D’AIR Pro";var p=new StackPanel{Margin=new Thickness(18)};Content=new ScrollViewer{Content=p};
  p.Children.Add(new TextBlock{Text="Только треки без картинки с указанными в файле исполнителем и альбомом. После нажатия MusicBrainz получит исполнителя и название альбома; Cover Art Archive получит идентификатор издания. Аудио и пути не отправляются. Команда «Встроить в файлы альбома» запишет выбранную картинку в теги отдельных файлов. Уже имеющиеся обложки не заменяются. До нажатия файлы не меняются. До 4 изданий на альбом; размер указан для полученной картинки, не для неизвестного оригинала.",TextWrapping=TextWrapping.Wrap});
  var buttons=new WrapPanel();p.Children.Add(buttons);foreach(var b in new[]{start,pause,hide})buttons.Children.Add(b);p.Children.Add(status);p.Children.Add(albums);p.Children.Add(variants);p.Children.Add(picture);p.Children.Add(apply);p.Children.Add(skip);
  System.Windows.Automation.AutomationProperties.SetName(albums,"Найденные альбомы");System.Windows.Automation.AutomationProperties.SetName(variants,"Варианты по размеру полученного изображения");
  albums.SelectionChanged+=(_,_)=>{variants.ItemsSource=(albums.SelectedItem as Group)?.Choices;variants.SelectedIndex=0;};
  variants.SelectionChanged+=(_,_)=>{apply.Content=albums.SelectedItem is Group g?$"Встроить в файлы альбома ({g.Tracks.Length})":"Встроить в файлы альбома";picture.Source=(variants.SelectedItem as Choice)?.Image.Preview;apply.IsEnabled=!writing&&variants.SelectedItem is Choice;};
  start.Click+=async(_,_)=>await Run();pause.Click+=(_,_)=>stop?.Cancel();hide.Click+=(_,_)=>Hide();
  skip.Click+=(_,_)=>{if(!writing&&albums.SelectedItem is Group g)Remove(g);};
  Closing+=(_,e)=>{if(!ending){e.Cancel=true;Hide();}else stop?.Cancel();};
  apply.Click+=async(_,_)=>{if(writing||albums.SelectedItem is not Group g||variants.SelectedItem is not Choice c)return;writing=true;apply.IsEnabled=skip.IsEnabled=false;
   try{int n=0;var skipped=new Dictionary<string,int>();foreach(var t in g.Tracks.DistinctBy(x=>x.Path,StringComparer.OrdinalIgnoreCase)){try{if(await Task.Run(()=>LocalCover.Missing(t)) is not {} actual||!LocalCover.Same(actual,g.Album))throw new IOException("обложка уже есть, файл недоступен или изменились теги");await PortableArtwork.Embed(t,c.Image,g.Album,blocked,CancellationToken.None);n++;}catch(Exception ex)when(ex is not OutOfMemoryException){skipped[ex.Message]=1+skipped.GetValueOrDefault(ex.Message);}}refresh();Remove(g);status.Text=$"Встроено в файлы: {n}. Пропущено: {skipped.Values.Sum()}. "+string.Join("; ",skipped.Select(x=>$"{x.Key}: {x.Value}"));}catch(Exception e){status.Text="Не удалось сохранить обложку: "+e.Message;}finally{writing=false;skip.IsEnabled=true;apply.IsEnabled=variants.SelectedItem is Choice;}};
 }
 internal async Task VerifyWorkflow(Track[] fixtures,TaskCompletionSource<bool> first){
  start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await first.Task.WaitAsync(TimeSpan.FromSeconds(10));hide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(IsVisible)throw new Exception("Background failed");Show();pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));while(stop!=null)await Task.Delay(20);
  start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));while(stop!=null)await Task.Delay(20);
  if(albums.Items.Count!=1||variants.Items.Count!=2||variants.Items[0] is not Choice c||c.Image.Width!=320||fixtures.Any(t=>File.Exists(LocalCover.Link(t))))throw new Exception("Album matching, sort or opt-in preview failed: "+status.Text);
  apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));while(writing)await Task.Delay(20);
  if(fixtures.Take(2).Any(t=>File.Exists(LocalCover.Link(t))||Library.Cover(t)==null)||!status.Text.StartsWith("Встроено в файлы: 2."))throw new Exception("Cover persistence or existing image guard failed");
 }
 internal bool IsBusy=>stop!=null||writing;
 void Remove(Group g){albums.Items.Remove(g);if(albums.Items.Count>0)albums.SelectedIndex=0;}
 internal void End(){ending=true;stop?.Cancel();Close();}
 async Task Run(){
  if(stop!=null)return;stop=new();var ct=stop.Token;start.IsEnabled=false;pause.IsEnabled=true;
  try{if(plan!=null&&index==plan.Count&&albums.Items.Count==0){plan=null;index=found=notFound=0;}if(plan==null){status.Text="Проверяю локальные теги…";var snapshot=tracks();plan=await Task.Run(()=>{var groups=new Dictionary<string,(LocalCover.Album Album,List<Track> Tracks)>(StringComparer.OrdinalIgnoreCase);foreach(var t in snapshot){ct.ThrowIfCancellationRequested();if(LocalCover.Missing(t) is not {} album)continue;var key=album.Artist+"\0"+album.Name;if(!groups.TryGetValue(key,out var g))groups[key]=g=(album,[]);g.Tracks.Add(t);}return groups.Values.Select(g=>(g.Album,g.Tracks.ToArray())).ToList();},ct);}
   while(index<plan.Count){ct.ThrowIfCancellationRequested();if(albums.Items.Count>=6){status.Text="Готовы 6 альбомов. Примените или пропустите варианты и нажмите «Продолжить».";return;}var group=plan[index];status.Text=$"Проверено {index}/{plan.Count}. {group.Album.Artist} · {group.Album.Name}";
    var rows=await search.ExactReleases(group.Album,ct);var choices=new List<Choice>();var hashes=new HashSet<string>();foreach(var row in rows.Take(4)){ct.ThrowIfCancellationRequested();try{if(await search.BatchImage(row,ct) is {} image&&hashes.Add(Convert.ToHexString(SHA256.HashData(image.Bytes))))choices.Add(new(row,image));}catch(InvalidDataException){}}
    if(choices.Count>0){found++;albums.Items.Add(new Group(group.Album,group.Tracks,choices.OrderByDescending(c=>(long)c.Image.Width*c.Image.Height).ToList()));if(albums.SelectedIndex<0)albums.SelectedIndex=0;}else notFound++;index++;
   }status.Text=$"Готово. Найдено альбомов: {found}, без картинки: {notFound}. Просмотрите варианты перед применением.";
  }catch(OperationCanceledException){status.Text=$"На паузе. Обработано: {index}.";}catch(Exception ex){status.Text="Поиск приостановлен: "+ex.Message;}finally{stop.Dispose();stop=null;pause.IsEnabled=false;start.IsEnabled=true;}
 }
}
public partial class MainWindow{
 MissingCoverWindow? missingWindow;
 void MissingCovers_Click(object sender,RoutedEventArgs e){missingWindow??=new MissingCoverWindow(()=>tracks.ToArray(),()=>{foreach(var t in tracks)t.InvalidateArtwork();if(inspectorTrack is {} i)UpdateInspector(i,true);},blocked:EmbeddedCoverBlock){Owner=this};missingWindow.Show();missingWindow.Activate();}
 void GalleryQuick_Click(object sender,RoutedEventArgs e)
 {
  if(ToggleTrackPresentation())return;if(AlbumDensityAvailable)CycleCurrentGalleryDensity();
 }
 void RefreshGalleryButton()=>SetGalleryActionHint();
}
