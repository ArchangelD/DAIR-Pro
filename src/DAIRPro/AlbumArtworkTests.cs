using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 sealed class AlbumArtworkHttp : HttpMessageHandler{
  readonly byte[] image;internal int Requests;internal AlbumArtworkHttp(byte[] img)=>image=img;
  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
   Requests++;string json="{\"release-groups\":[{\"id\":\"e147f950-e22b-4aba-8a5d-19b0f8983de1\",\"title\":\"Album Batch Fixture\",\"first-release-date\":\"2025-01-01\",\"artist-credit\":[{\"name\":\"Synthetic Artist\"}]}]}";
   return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=req.RequestUri!.Host=="musicbrainz.org"?new StringContent(json,Encoding.UTF8,"application/json"):new ByteArrayContent(image)});
  }
 }
 internal static async Task VerifyArtworkMatte227Async(string dir)
 {
  Directory.CreateDirectory(dir);var checks=new List<string>();void Assert(bool yes,string s){if(!yes)throw new InvalidOperationException(s);checks.Add(s);}
  const string title="Синтетическое очень длинное название композиции без сокращений — полная концертная версия с инструментальными эпизодами, дополнительными переходами, альтернативным вступлением и продолжительным финалом";
  const string albumTitle="Синтетическое очень длинное название альбома с дополнительным подзаголовком, специальным изданием, инструментальной частью и полной коллекцией бонусных записей";
  string music=Path.Combine(dir,"Fixture");Directory.CreateDirectory(music);string path=EmbeddedArtworkTests.Wave(music,44100,16),second=Path.Combine(music,"Second.wav");File.Copy(path,second);
  foreach(var (f,i) in new[]{(path,1),(second,2)}){using var tags=TagLib.File.Create(f);tags.Tag.Title=i==1?title:"Second synthetic track";tags.Tag.Performers=["Synthetic Artist"];tags.Tag.AlbumArtists=["Synthetic Artist"];tags.Tag.Album=albumTitle;tags.Tag.Track=(uint)i;tags.Save();}
  var rows=new[]{path,second}.Select(Library.ReadTrack).ToArray();var hashes=new[]{path,second}.Select(EmbeddedArtworkTests.Hash).ToArray();
  Library.Save(new Preferences{Theme="graphite",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
  var w=new MainWindow(){Width=1140,Height=790,Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.timer.Stop();
  using var handler=new AlbumArtworkHttp(EmbeddedArtworkTests.Picture(177));using var trackClient=new HttpClient(handler,false);using var albumClient=new HttpClient(handler,false);w.albumArtworkSearchForTest=new ArtworkSearch(albumClient);w.trackArtworkSearchForTest=new ArtworkSearch(trackClient);
  EventManager.RegisterClassHandler(typeof(ArtworkWindow),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,e)=>{if(sender is ArtworkWindow d){d.Opacity=0;d.ShowInTaskbar=false;}}),true);
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(50);w.artworkWindow?.UpdateLayout();await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  IEnumerable<System.Windows.DependencyObject> Desc(System.Windows.DependencyObject parent){yield return parent;for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);i++)foreach(var ch in Desc(System.Windows.Media.VisualTreeHelper.GetChild(parent,i)))yield return ch;}
  bool Clear(System.Windows.Media.Brush? b)=>b is null||b is System.Windows.Media.SolidColorBrush {Color.A:0};
  Rect Bounds(FrameworkElement el,FrameworkElement parent)=>new(el.TranslatePoint(new Point(),parent),el.RenderSize);
  async Task<ArtworkWindow> Open(MenuItem item){w.Dispatcher.BeginInvoke(new Action(()=>item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent))));for(int i=0;i<60&&w.artworkWindow is null;i++){await Task.Delay(50);await Idle();}var d=w.artworkWindow??throw new InvalidOperationException("Actual context command did not open chooser");await Idle();return d;}
  try{
   w.Show();w.tracks.AddRange(rows);w.UpdateCounts();await Idle();w.SetAlbumView(false,false);w.TrackGrid.SelectedItem=rows[0];await Idle();
   var trackGroup=w.TrackGrid.ContextMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"Обложка трека"));
   var trackSearch=trackGroup.Items.OfType<MenuItem>().First();
   foreach(bool isAlbum in new[]{false,true}){
    MenuItem menu;if(isAlbum){w.SetAlbumView(true,false);await Idle();var card=w.albums.Single(a=>a.Tracks.Count==2);w.AlbumList.SelectedItem=card;w.selectedAlbum=card;w.ShowAlbum(false);await Idle();menu=w.AlbumList.ContextMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Tag,"album-artwork"));}else menu=trackSearch;
    var d=await Open(menu);string prefix=isAlbum?"album":"track";
    try{
     Assert(d.Title.Contains(isAlbum?"альбома":"трека"),prefix+" real user context command opens correct chooser");
     var heading=Desc(d).OfType<TextBlock>().Single(t=>t.Name=="ArtworkTitleHeading");var header=Desc(d).OfType<ScrollViewer>().Single(t=>t.Name=="ArtworkTitleViewport");
     var artist=Desc(d).OfType<TextBox>().Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Исполнитель");var album=Desc(d).OfType<TextBox>().Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Альбом / сингл");var combo=d.ProviderChoice;
     string full=heading.Text;Assert(isAlbum?full.Contains(albumTitle)&&full.Contains("2"):full==title,prefix+" exact title metadata shown in header");Assert(heading.TextWrapping==TextWrapping.Wrap&&heading.TextTrimming==TextTrimming.None&&Equals(heading.ToolTip,full),prefix+" title wraps without ellipsis and full tooltip remains");
     foreach(var size in new[]{(680d,660d),(620d,620d),(820d,660d)}){
      d.Width=size.Item1;d.Height=size.Item2;await Idle();var root=(FrameworkElement)d.Content;var titleBounds=Bounds(heading,root);var viewportBounds=Bounds(header,root);
      Assert(heading.FontSize==(size.Item1<720?18:21)&&heading.ActualHeight>32&&header.ExtentHeight<=header.ViewportHeight+1.5&&titleBounds.Left>=-.5&&titleBounds.Right<=root.ActualWidth+.5&&viewportBounds.Bottom<=root.ActualHeight+.5,prefix+" full long heading on multiple visible lines at "+size+$" heading={heading.ActualHeight:F1}; extent={header.ExtentHeight:F1}; viewport={header.ViewportHeight:F1}; title={titleBounds}; viewportRect={viewportBounds}; root={root.ActualWidth:F1}x{root.ActualHeight:F1}");
      foreach(var el in new FrameworkElement[]{artist,album,combo,d.SearchButton,d.SaveButton,d.Results,(FrameworkElement)d.Preview.Parent}){var b=Bounds(el,root);Assert(b.Left>=-.5&&b.Top>=-.5&&b.Right<=root.ActualWidth+.5&&b.Bottom<=root.ActualHeight+.5&&b.Width>12&&b.Height>12,prefix+" "+el.GetType().Name+" fits after wrapped title at "+size);}
      if(!SystemParameters.HighContrast){foreach(var field in new[]{artist,album}){field.ApplyTemplate();Assert(Clear(field.Background)&&Clear(field.BorderBrush)&&field.BorderThickness==new Thickness(0)&&field.FocusVisualStyle is not null&&field.Template.FindName("PART_ContentHost",field) is FrameworkElement,prefix+" native editable flat text surface and focus style");
        var painted=Desc(field).OfType<Border>().Where(b=>b.IsVisible).Any(b=>!Clear(b.Background)||(!Clear(b.BorderBrush)&&b.BorderThickness!=new Thickness(0)));Assert(!painted,prefix+" no actual drawn gray text box or frame");}
       combo.ApplyTemplate();var surface=Desc(combo).OfType<Border>().Single(b=>b.Name=="ComboSurface");Assert(Clear(surface.Background)&&Clear(surface.BorderBrush)&&combo.FocusVisualStyle is not null&&Clear(combo.Background),prefix+" unpainted actual selector face and keyboard focus");
      }
     }
     d.Width=650;d.Height=620;heading.Text=string.Join(" ",Enumerable.Repeat("Очень длинное название для проверки прокрутки",28));await Idle();Assert(header.ScrollableHeight>0&&header.ExtentHeight>header.ViewportHeight,prefix+" exceptional title gets scroll instead of clipping the editor");header.ScrollToEnd();await Idle();Assert(header.VerticalOffset>0&&Math.Abs(header.VerticalOffset-header.ScrollableHeight)<1,prefix+" final lines remain reachable");heading.Text=full;header.ScrollToTop();d.Width=820;d.Height=660;await Idle();
     foreach(var (field,value) in new[]{(artist,"Synthetic Artist"),(album,"Album Batch Fixture")}){Assert(!field.IsReadOnly&&field.IsEnabled&&field.Focusable,prefix+" field remains editable and focusable");field.Focus();field.SelectAll();field.SelectedText=value;Assert(field.Text==value,prefix+" normal TextBox selection/replacement remains active");}
     combo.SelectedIndex=(int)ArtworkProvider.Direct;await Idle();Assert(combo.Items.Count==5&&album.ToolTip is string direct&&direct.Contains("URL"),prefix+" all providers retained and direct-source hint still reacts");
     combo.IsDropDownOpen=true;await Idle();var popup=(System.Windows.Controls.Primitives.Popup)combo.Template.FindName("PART_Popup",combo);Assert(popup.IsOpen&&popup.Child is FrameworkElement,prefix+" actual dropdown popup remains usable");combo.IsDropDownOpen=false;combo.SelectedIndex=(int)ArtworkProvider.MusicBrainz;await Idle();
     int before=handler.Requests;await d.SearchAsync();await Idle();Assert(handler.Requests>before&&d.ChosenImage is not null&&d.SaveButton.IsEnabled&&d.Preview.ActualWidth>12&&d.Preview.ActualHeight>12,prefix+" edited text and selected provider perform existing fixture search");
     d.RenderPreview(Path.Combine(dir,prefix+"-matte-100.png"),1);d.RenderPreview(Path.Combine(dir,prefix+"-matte-150.png"),1.5);
     d.Width=650;d.Height=620;await Idle();d.RenderPreview(Path.Combine(dir,prefix+"-compact-150.png"),1.5);
     Assert(!w.audio.IsPlaying,prefix+" no audio started");
    }finally{d.Close();await Idle();}
   }
   Assert(new[]{path,second}.Select(EmbeddedArtworkTests.Hash).SequenceEqual(hashes),"track and album entry tests never modify audio or metadata");File.WriteAllLines(Path.Combine(dir,"artwork-matte-227.txt"),checks);
  }finally{w.artworkWindow?.Close();w.Close();w.DisposePlayer();}
 }
 internal static async Task VerifyAlbumArtworkAsync(string dir)
 {
  if(Environment.GetEnvironmentVariable("DAIR_QA_ARTWORK_STATUS")=="1"){await VerifyArtworkStatusAsync(dir);return;}
  if(Environment.GetEnvironmentVariable("DAIR_QA_ARTWORK_MATTE")=="1"){await VerifyArtworkMatte227Async(dir);return;}
  if(Environment.GetEnvironmentVariable("DAIR_QA_ARTWORK_TRANSFER")=="1"){await VerifyArtworkTransfer227Async(dir);return;}
  Directory.CreateDirectory(dir);string main=Path.Combine(dir,"edition-A"),other=Path.Combine(dir,"edition-B");Directory.CreateDirectory(main);Directory.CreateDirectory(other);
  var checks=new List<string>();void Assert(bool yes,string s){if(!yes)throw new InvalidOperationException(s);checks.Add(s);}
  var chosenImage=ArtworkImage.Read(EmbeddedArtworkTests.Picture(177));var oldImage=EmbeddedArtworkTests.Picture(33);
  string wav=EmbeddedArtworkTests.Wave(main,44100,16),flac=await EmbeddedArtworkTests.FlacAsync(wav),mp3=Path.Combine(main,"track2.mp3"),aiff=Path.Combine(main,"track3.aiff"),alternate=Path.Combine(other,"alternate.flac");
  using(var reader=new WaveFileReader(wav))MediaFoundationEncoder.EncodeToMp3(reader,mp3,128000);using(var reader=new WaveFileReader(wav))AiffFileWriter.CreateAiffFile(aiff,reader);File.Copy(flac,alternate);
  string readonlyPath=Path.Combine(main,"readonly.flac");File.Copy(flac,readonlyPath);
  var sourceFiles=new[]{flac,mp3,aiff,wav,readonlyPath,alternate};
  int number=0;foreach(var path in sourceFiles){using var tags=TagLib.File.Create(path);tags.Tag.Title="Synthetic track "+(++number);tags.Tag.Performers=["Synthetic Artist"];tags.Tag.AlbumArtists=["Synthetic Artist"];tags.Tag.Album="Album Batch Fixture";tags.Tag.Track=(uint)number;tags.Tag.Year=2025;tags.Tag.Comment="Preserve me";tags.Tag.Lyrics="Fixture lyrics";if(path==wav||path==alternate)tags.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(oldImage)){Type=TagLib.PictureType.FrontCover,MimeType="image/png"},new TagLib.Picture(new TagLib.ByteVector(oldImage)){Type=TagLib.PictureType.BackCover,MimeType="image/png"}];tags.Save();}
  var rows=sourceFiles.Select(Library.ReadTrack).ToArray();var known=sourceFiles.ToDictionary(p=>p,p=>ArtworkFile.Payload(p,CancellationToken.None));var metadata=sourceFiles.ToDictionary(p=>p,p=>{using var f=TagLib.File.Create(p);return AlbumArtworkBatch.MetadataFingerprint(f.Tag);});
  var nonTargetHash=EmbeddedArtworkTests.Hash(alternate);var originalCoverHash=EmbeddedArtworkTests.Hash(wav);
  File.SetAttributes(readonlyPath,File.GetAttributes(readonlyPath)|FileAttributes.ReadOnly);
  var unsupported=new Track{Path=Path.Combine(main,"unsupported.wv"),Album="Album Batch Fixture",Artist="Synthetic Artist",AlbumArtist="Synthetic Artist"};File.WriteAllBytes(unsupported.Path,[1,2,3]);var unavailable=new Track{Path=Path.Combine(main,"missing.flac"),Album="Album Batch Fixture",Artist="Synthetic Artist"};
  try{
   var scope=new[]{rows[0],rows[1],rows[2],rows[3],rows[4],rows[0],unsupported,unavailable};
   var direct=await AlbumArtworkBatch.PrepareAsync(scope,CancellationToken.None);Assert(direct.UniqueFiles==7&&direct.Duplicates==1&&direct.Entries.Length==4&&direct.Missing==3&&direct.Excluded.Length==3,"Plan uses unique paths, skips read-only, unsupported and missing files");
   var cancel=new CancellationTokenSource();var cancelled=await AlbumArtworkBatch.WriteAsync(direct,chosenImage,false,_=>null,_=>cancel.Cancel(),cancel.Token);Assert(cancelled.Written.Length==0&&cancelled.Cancelled==3,"Cancellation leaves uncommitted originals unchanged");
   var busy=await AlbumArtworkBatch.WriteAsync(direct,chosenImage,false,_=>"Fixture playback guard",_=>{},CancellationToken.None);Assert(busy.Written.Length==0&&busy.Skipped.Length==7,"Playback guard skips active/blocked files without modification");
   Library.Save(new Preferences{Theme="graphite",RestoreQueue=false,InterfaceAnimations=false,AutoFindLyrics=false});
   var w=new MainWindow(){Width=1100,Height=760,ShowActivated=false,ShowInTaskbar=false};var handler=new AlbumArtworkHttp(chosenImage.Bytes);using var client=new HttpClient(handler);w.albumArtworkSearchForTest=new ArtworkSearch(client);
   bool replace=false,decline=true;int confirms=0;
   w.albumArtworkConfirmForTest=ask=>{confirms++;Assert(ask.MissingChoice.IsChecked==true&&!ask.ReplaceExisting,"Confirm defaults to missing only");ask.RenderPreview(Path.Combine(dir,"confirmation-"+confirms+".png"));if(decline){ask.Close();return false;}if(replace)ask.ReplaceChoice.IsChecked=true;Assert(ask.Apply.IsEnabled,"Chosen mode confirms actual eligible file count");ask.Close();return true;};
   async Task Idle()=>await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   try{
    w.Show();w.tracks.AddRange(rows);w.UpdateCounts();await Idle();
    var card=w.albums.Single(a=>a.Versions.Count>=2);card.SelectedVersion=card.Versions.Single(v=>v.Folder==main);w.AlbumList.SelectedItem=card;w.selectedAlbum=card;w.ShowAlbum(false);await Idle();
    var menu=w.AlbumList.ContextMenu.Items.OfType<MenuItem>().Single(x=>Equals(x.Tag,"album-artwork"));
    Assert(w.AlbumHeaderArtwork.ContextMenu.Items.OfType<MenuItem>().Any(x=>Equals(x.Tag,"album-artwork"))&&w.AlbumTracks.ContextMenu.Items.OfType<MenuItem>().Any(x=>Equals(x.Tag,"album-artwork")),"Command appears in album gallery and album page");
    w.Dispatcher.BeginInvoke(new Action(()=>menu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent))));
    for(int i=0;i<60&&w.artworkWindow is null;i++){await Task.Delay(50);await Idle();}
    var dialog=w.artworkWindow??throw new InvalidOperationException("Album command did not open chooser");
    await dialog.SearchAsync();Assert(dialog.ChosenImage is not null&&handler.Requests>=2,"Actual online chooser renders explicit fixture candidate");
    dialog.RenderPreview(Path.Combine(dir,"album-chooser.png"));
    Assert(sourceFiles.All(p=>ArtworkFile.Payload(p,CancellationToken.None)==known[p]),"Online search does not edit files");
    await dialog.SaveAsync();Assert(confirms==1&&EmbeddedArtworkTests.Hash(wav)==originalCoverHash,"Declining confirmation does not write");
    decline=false;await dialog.SaveAsync();Assert(confirms==2&&dialog.Status.Text.Contains("3"),"Default writes three missing eligible files");
    foreach(string path in new[]{flac,mp3,aiff}){using var tag=TagLib.File.Create(path);Assert(tag.Tag.Pictures.Any(p=>p.Type==TagLib.PictureType.FrontCover&&p.Data.Data.SequenceEqual(chosenImage.Bytes)),"Embedded exact selected artwork "+Path.GetExtension(path));}
    Assert(EmbeddedArtworkTests.Hash(wav)==originalCoverHash,"Existing cover stays byte-identical by default");
    Assert(EmbeddedArtworkTests.Hash(alternate)==nonTargetHash,"Other edition remains byte-identical");
    replace=true;await dialog.SaveAsync();Assert(confirms==3&&dialog.Status.Text.Contains("4"),"Explicit replacement processes chosen edition");
    using(var tag=TagLib.File.Create(wav)){Assert(tag.Tag.Pictures.Any(p=>p.Type==TagLib.PictureType.FrontCover&&p.Data.Data.SequenceEqual(chosenImage.Bytes))&&tag.Tag.Pictures.Any(p=>p.Type==TagLib.PictureType.BackCover&&p.Data.Data.SequenceEqual(oldImage)),"Replacement changes front cover only; booklet preserved");}
    foreach(string path in sourceFiles){using var tag=TagLib.File.Create(path);Assert(ArtworkFile.Payload(path,CancellationToken.None)==known[path]&&AlbumArtworkBatch.MetadataFingerprint(tag.Tag)==metadata[path],"Audio and other metadata unchanged "+Path.GetFileName(path));}
    Assert(EmbeddedArtworkTests.Hash(alternate)==nonTargetHash,"Other edition still untouched");
    Assert(!Directory.EnumerateFiles(main,".dairpro-artwork-*").Any(),"Temporary files removed");
    Assert(await rows[0].EnsureThumbnailAsync() is not null,"Artwork refresh makes new thumbnail available");
    dialog.RenderPreview(Path.Combine(dir,"album-completed.png"));dialog.Close();
   }finally{w.artworkWindow?.Close();w.Close();w.DisposePlayer();}
   File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);
  }finally{File.SetAttributes(readonlyPath,FileAttributes.Normal);}
 }
}
