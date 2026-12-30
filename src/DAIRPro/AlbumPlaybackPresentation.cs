namespace DAIRPro;
public partial class MainWindow
{
 readonly Dictionary<string,AlbumCard> albumByTrack=new(StringComparer.OrdinalIgnoreCase);
 AlbumCard? playingAlbum;
 void RebuildPlayingAlbumIndex()
 {
  if(playingAlbum is not null)playingAlbum.SetPlaybackActivity(false,false);
  playingAlbum=null;albumByTrack.Clear();
  foreach(var card in albums)
  {
   var members=card.Versions.Count>0?card.Versions.SelectMany(version=>version.Tracks):card.Tracks;
   foreach(var track in members)albumByTrack.TryAdd(track.Identity,card);
  }
  RefreshPlayingAlbum();
 }
 void RefreshPlayingAlbum()
 {
  // The transport timer touches only the previous/current card. No collection
  // scans, album rebuilds, tag reads or per-track subscriptions during playback.
  AlbumCard? next=null;
  if(!openingTrack && audio.HasTrack && (audio.IsPlaying||audio.IsPaused) && current is not null && audio.ActiveTrack?.Identity.Equals(current.Identity,StringComparison.OrdinalIgnoreCase)==true)albumByTrack.TryGetValue(current.Identity,out next);
  if(!ReferenceEquals(next,playingAlbum)){playingAlbum?.SetPlaybackActivity(false,false);playingAlbum=next;}
  next?.SetPlaybackActivity(audio.IsPlaying,audio.IsPaused);
 }
}
