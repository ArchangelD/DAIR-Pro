using System.IO;
using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;

public partial class MainWindow
{
 // Test-only provider fixture; production keeps the normal search and automatic loading.
 ArtworkSearch? trackArtworkSearchForTest;
 ArtworkWindow? artworkWindow;bool committingArtwork;
 void InitializeArtworkEditing()
 {
  void Menu(FrameworkElement control,Func<Track?> target)
  {
   var menu=control.ContextMenu??=new ContextMenu();menu.Items.Add(new Separator());var group=new MenuItem{Header=Localizer.T("Обложка трека")};
   foreach(var (label,online) in new[]{("Найти обложку в интернете…",true),("Добавить обложку из файла…",false)})
   {var item=new MenuItem{Header=label};item.Click+=(_,_)=>{if(target() is Track track)OpenArtworkEditor(track,online);};group.Items.Add(item);}
   menu.Items.Add(group);menu.Opened+=(_,_)=>{group.IsEnabled=target() is Track track && ArtworkFile.Supported(track);group.ToolTip=group.IsEnabled?"Картинка будет встроена внутрь музыкального файла":"Поддерживаются FLAC, MP3, M4A, WAV, AIFF и WMA";};
  }
  Menu(TrackGrid,()=>TrackGrid.SelectedItem as Track);Menu(AlbumTracks,()=>AlbumTracks.SelectedItem as Track);Menu(QueueList,()=>QueueList.SelectedItem as Track);
  CoverFrame.ContextMenu=CoverImage.ContextMenu;Menu(CoverFrame,()=>inspectorTrack);
  InitializeAlbumArtworkEditing();
  var lyrics=new MenuItem{Header="Текст текущей песни…"};lyrics.Click+=FooterLyric_Click;CoverFrame.ContextMenu!.Items.Add(lyrics);
  var openAlbum=new MenuItem{Header=Localizer.Phrase("Открыть альбом текущего трека","Open current track’s album")};
  openAlbum.Click+=async(_,_)=>await OpenCurrentAlbumAsync();CoverFrame.ContextMenu!.Items.Insert(0,openAlbum);
  CoverFrame.ContextMenu.Opened+=(_,_)=>openAlbum.IsEnabled=current is not null && !historyBusy && !importing;

 }
 string? EmbeddedCoverBlock(Track t)=>closing||committingArtwork?"Плеер завершает другую операцию.":audio.ReadsFile(t.Path)?"Трек открыт для воспроизведения.":tracks.Any(x=>x.CuePath!=null&&SameMusicPath(x.Path,t.Path))?"Общий файл CUE.":null;
 void OpenArtworkEditor(Track track,bool online)
 {
  if(closing)return;if(artworkWindow is not null){artworkWindow.Activate();return;}
  artworkWindow=new(track,online,async (image,status,token)=>{if(!online && artworkWindow?.OnlineImage!=true){await SaveArtworkAsync(track,image,status,token);return;}status("Проверяю файл и встраиваю обложку…");await PortableArtwork.Embed(track,image,null,EmbeddedCoverBlock,token);foreach(var t in tracks.Concat(queue).Append(track).Where(x=>SameMusicPath(x.Path,track.Path)))t.InvalidateArtwork();if(inspectorTrack is {} i&&SameMusicPath(i.Path,track.Path))UpdateInspector(i,true);mediaControls?.InvalidateMetadata();SyncMiniPlayer();SyncWindowsMedia(true);},trackArtworkSearchForTest,automatic:trackArtworkSearchForTest is null){Owner=UtilityOwner};
  artworkWindow.Closed+=(_,_)=>artworkWindow=null;artworkWindow.ShowDialog();
 }
 internal async Task SaveArtworkAsync(Track track,ArtworkImage image,Action<string> status,CancellationToken token)
 {
  if(committingArtwork)throw new InvalidOperationException("Уже сохраняется другая обложка.");
  status("Ожидаю завершения фонового анализа…");using var analysis=await MediaWork.AnalysisAsync(token);
  status("Подготавливаю копию файла и проверяю аудиоданные…");using var prepared=await ArtworkFile.PrepareAsync(track,image,token);
  await CommitMusicEditAsync(track,prepared,()=>
  {
   foreach(var affected in tracks.Concat(queue).Concat(new[]{current,inspectorTrack}.OfType<Track>()).Distinct().Where(t=>SameMusicPath(t.Path,track.Path)))affected.InvalidateArtwork();
   if(inspectorTrack is {} inspected && SameMusicPath(inspected.Path,track.Path))UpdateInspector(inspected,true);
   coverViewer?.Close();mediaControls?.InvalidateMetadata();SyncMiniPlayer();SyncWindowsMedia(true);
   StatusText.Text=Localizer.T("Обложка встроена: ")+track.Title;
  },token);
  await InspectorReady;
 }
 internal async Task CommitMusicEditAsync(Track track,PreparedArtwork prepared,Action refresh,CancellationToken token)
 {
  token.ThrowIfCancellationRequested();if(closing || !await EnsureAudioControlAsync())throw new OperationCanceledException();
  audio.Poll();Track? active=audio.ActiveTrack;bool reopen=active is not null && audio.ReadsFile(track.Path);bool wasPlaying=audio.IsPlaying;
  double position=audio.Position;var segment=audio.Segment;bool committed=false;committingArtwork=true;musicEditEpoch++;
  try
  {
   audio.CancelPreparedNext();
   if(reopen)
   {
    playCancellation?.Cancel();openingTrack=false;pendingSeek=null;audio.Stop();foreach(var t in tracks)t.IsPlaying=false;if(current is not null)current.IsPlaying=false;
    SetPlayIcon();UpdateOutputLabels();
   }
   await ReadAheadWaveStream.WaitForPathAsync(track.Path,token);await prepared.CommitAsync(token);committed=true;
   refresh();
  }
  finally
  {
   try
   {
    if(reopen && !closing && active is not null)
    {
     await audio.OpenAsync(active,preferences,CancellationToken.None,()=>position,startPaused:!wasPlaying);
     if(segment is not null)audio.SetSegment(segment);active.IsPlaying=wasPlaying;current=active;RefreshPlaybackPosition();UpdateOutputLabels();SetPlayIcon();SyncWindowsMedia(true);
    }
   }
   catch(Exception ex){App.Log(ex);StatusText.Text=(committed?"Изменения записаны. ":"")+"Выход не удалось открыть: "+ex.Message;SetPlayIcon();throw new IOException((committed?"Изменения уже записаны, но ":"")+"не удалось восстановить воспроизведение: "+ex.Message,ex);}
   finally{committingArtwork=false;if(!closing)PrepareFollowingTrack();}
  }
 }
 static bool SameMusicPath(string a,string b)=>string.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);
}
