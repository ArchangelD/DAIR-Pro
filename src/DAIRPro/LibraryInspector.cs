using System.Windows;
using System.Windows.Media.Imaging;
namespace DAIRPro;
public partial class MainWindow
{
 readonly SemaphoreSlim libraryInspectorWorker=new(2);
 internal Func<Track,int,BitmapImage?> InspectorCoverReader=Library.Cover;
 CancellationTokenSource? inspectorArtworkCancellation;
 bool animateInspectorCover;
 ArtworkDissolve? inspectorDissolve;
 bool idleCoverShowsRealArt;
 void SetInspectorArtwork(BitmapSource? cover)
 {
  // Preserve the established backing under a real image, including alpha PNG.
  // Only the empty inspector cover receives the smoked-glass material.
  bool hasArt=cover is not null;
  if(idleCoverShowsRealArt!=hasArt){idleCoverShowsRealArt=hasArt;IdleCoverSurface.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty,hasArt?IdleArtwork.BackgroundKey:IdleArtwork.MainBackgroundKey);}
  var previous=CoverImage.Source;
  (inspectorDissolve??=new ArtworkDissolve(CoverImage,PreviousCoverImage,preferences,false)).Show(cover,inspectorTrack?.Identity??"",animateInspectorCover);
  if(animateInspectorCover && previous is not null && cover is not null && !ReferenceEquals(previous,cover))AnimateVinylChange(previous);
  UpdatePlayingPalette(cover);backdrop=SystemParameters.HighContrast || cover is null?null:new AlbumBackdrop(cover);RefreshBackdrop();SyncMiniPlayer();
 }
 internal Task InspectorReady {get;private set;}=Task.CompletedTask;
 void LoadLibraryInspector(Track track)=>InspectorReady=LoadLibraryInspectorAsync(track);
 async Task LoadLibraryInspectorAsync(Track track)
 {
  inspectorArtworkCancellation?.Cancel();using var cancellation=CancellationTokenSource.CreateLinkedTokenSource(libraryFolderCancellation.Token);inspectorArtworkCancellation=cancellation;
  var token=cancellation.Token;int width=fullscreen || WindowState==WindowState.Maximized?1024:480;bool entered=false;
  using var operation=BeginBackgroundOperation("Загрузка обложки · "+track.Title,cancellation.Cancel,notify:false);
  try
  {
   await libraryInspectorWorker.WaitAsync(token);entered=true;
   var result=await Task.Run(()=>{MediaWork.Checkpoint(token);var cover=InspectorCoverReader==Library.Cover?InspectorArtworkCache.Read(track,width,token):InspectorCoverReader(track,width);token.ThrowIfCancellationRequested();return (Cover:cover,Size:Library.FileSizeLabel(track));},token);
   if(closing || token.IsCancellationRequested || !ReferenceEquals(track,inspectorTrack))return;
   SourceText.Text=$"{track.Format} · {track.Resolution}"+Environment.NewLine+result.Size;SetInspectorArtwork(result.Cover);
  }
  catch(OperationCanceledException){}catch(Exception ex){if(!closing){App.Log(ex);if(!token.IsCancellationRequested && ReferenceEquals(track,inspectorTrack))SetInspectorArtwork(null);}}
  finally{if(entered)libraryInspectorWorker.Release();if(ReferenceEquals(inspectorArtworkCancellation,cancellation))inspectorArtworkCancellation=null;}
 }
}

