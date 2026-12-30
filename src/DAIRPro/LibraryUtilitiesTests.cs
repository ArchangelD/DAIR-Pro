using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
using Windows.Media.Control;

namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyLibraryUtilitiesAsync(string directory)
 {
  var checks=new List<string>();void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);}
  string first=Path.Combine(directory,"# Первая, 你好.wav"),second=Path.Combine(directory,"Вторая.wav");
  var format=new WaveFormat(48000,24,2);var bytes=new byte[format.AverageBytesPerSecond*4];new Random(70).NextBytes(bytes);
  foreach(string path in new[]{first,second})using(var writer=new WaveFileWriter(path,format))writer.Write(bytes,0,bytes.Length);
  var one=Library.ReadTrack(first);var two=Library.ReadTrack(second);var originalHash=SHA256.HashData(File.ReadAllBytes(first));
  string playlist=Path.Combine(directory,"Подборка.m3u8");PlaylistFile.Write(playlist,[two,one,two]);var read=PlaylistFile.Read(playlist);
  Check(read.Issues.Count==0 && read.Tracks.Select(t=>t.Path).SequenceEqual(new[]{second,first,second}),"Unicode M3U8 round trip preserves order, repeated entries and filenames starting with #");
  Check(!File.ReadAllText(playlist).Contains(directory),"playlist stores portable relative paths");
  string moved=Path.Combine(directory,"Перенесённая папка");Directory.CreateDirectory(moved);foreach(var path in new[]{first,second,playlist})File.Copy(path,Path.Combine(moved,Path.GetFileName(path)));
  Check(PlaylistFile.Read(Path.Combine(moved,Path.GetFileName(playlist))).Tracks.Count==3,"playlist resolves music relative to its moved folder");
  string legacy=Path.Combine(directory,"legacy.m3u");Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);File.WriteAllText(legacy,"Вторая.wav\n",Encoding.GetEncoding(1251));Check(PlaylistFile.Read(legacy).Tracks.Single().Path==second,"legacy Cyrillic M3U is read without damaging filenames");
  string errors=Path.Combine(directory,"missing.m3u8");File.WriteAllText(errors,"#EXTM3U\nmissing.flac\nhttps://example.invalid/music.flac\nmissing.m3u8\nВторая.wav\n",new UTF8Encoding(true));var partial=PlaylistFile.Read(errors);Check(partial.Tracks.Count==1 && partial.Issues.Count==3,"missing files, network URLs and recursive playlists are reported without losing readable entries");
  string cue=Path.Combine(directory,"album.cue");File.WriteAllText(cue,"PERFORMER \"Artist\"\nTITLE \"Album\"\nFILE \"Вторая.wav\" WAVE\n TRACK 01 AUDIO\n TITLE \"Part one\"\n INDEX 01 00:00:00\n TRACK 02 AUDIO\n TITLE \"Part two\"\n INDEX 01 00:02:00\n");var cueTracks=Library.ReadTracks(cue);string cueList=Path.Combine(directory,"cue.m3u8");PlaylistFile.Write(cueList,[cueTracks[1],cueTracks[0]]);var cueRead=PlaylistFile.Read(cueList);Check(cueRead.Tracks.Select(t=>t.Identity).SequenceEqual(new[]{cueTracks[1].Identity,cueTracks[0].Identity}),"DAIRPro playlist restores individual CUE tracks in the selected order");
  string flac=Path.Combine(directory,"Valid.flac");var start=new ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};foreach(string arg in new[]{"--silent","--output-name",flac,"--",first})start.ArgumentList.Add(arg);using(var encoder=Process.Start(start)!){string error=await encoder.StandardError.ReadToEndAsync();await encoder.WaitForExitAsync();Check(encoder.ExitCode==0,"integrity test encodes a known 24-bit source · "+error);}
  byte[] goodBytes=File.ReadAllBytes(flac);var good=await FlacIntegrity.CheckAsync(flac,CancellationToken.None);Check(good.Passed && good.HasMd5,"native FLAC checker validates frame CRC and matching audio MD5");
  string wrongDigest=Path.Combine(directory,"Wrong digest.flac");var wrong=(byte[])goodBytes.Clone();wrong[26]^=1;File.WriteAllBytes(wrongDigest,wrong);var badDigest=await FlacIntegrity.CheckAsync(wrongDigest,CancellationToken.None);Check(!badDigest.Passed,"valid bitstream with a changed stored MD5 is rejected");
  string noDigest=Path.Combine(directory,"No digest.flac");var missing=(byte[])goodBytes.Clone();Array.Clear(missing,26,16);File.WriteAllBytes(noDigest,missing);var uncheckedDigest=await FlacIntegrity.CheckAsync(noDigest,CancellationToken.None);Check(uncheckedDigest.Passed && !uncheckedDigest.HasMd5 && uncheckedDigest.Status.Contains("отсутствует"),"missing MD5 is distinguished from verified audio MD5");
  string truncated=Path.Combine(directory,"Truncated.flac");File.WriteAllBytes(truncated,goodBytes[..(goodBytes.Length/2)]);Check(!(await FlacIntegrity.CheckAsync(truncated,CancellationToken.None)).Passed,"truncated audio produces an error");
  using(var cancelled=new CancellationTokenSource()){cancelled.Cancel();bool stopped=false;try{await FlacIntegrity.CheckAsync(flac,cancelled.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped,"cancelled integrity request does not start the decoder");}
  Check(File.ReadAllBytes(flac).SequenceEqual(goodBytes) && SHA256.HashData(File.ReadAllBytes(first)).SequenceEqual(originalHash),"playlists and integrity checking do not rewrite music");
  Library.Save(new Preferences{Mode="WASAPI Shared",Gapless=false,Volume=.2});int decodes=0;CollectionOutput? output=null;
  var player=new AudioPlayer((path,_)=>{decodes++;return Task.FromResult(new DecodedTrack(new WaveFileReader(path)));},source=>output=new(source));var window=new MainWindow(player){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  try{
   window.Show();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await window.InitializeLibraryAsync([]);Check(window.tracks.Count==0,"ordinary startup stays empty even when saved playlists exist");
   await window.LoadPlaylistAsync(playlist);Check(window.tracks.Select(t=>t.Path).SequenceEqual(new[]{second,first,second}) && !player.IsPlaying && window.queue.Count==3,"opening a playlist replaces the visible session in exact order without auto-playing");
   var mark=window.StoreBookmark(window.tracks[1],1.25,"Красивый переход");var cueMark=window.StoreBookmark(cueTracks[1],.5,"CUE moment");var saved=Library.Load();Check(saved.Bookmarks.Any(b=>b.Name==mark.Name && b.Seconds==1.25) && saved.Bookmarks.Any(b=>b.TrackId==cueTracks[1].Identity),"named bookmarks and distinct CUE identities persist in preferences");
   Check(!window.BookmarksFor(cueTracks[0]).Any() && window.BookmarksFor(window.tracks[1]).Single().Seconds==1.25,"bookmarks belong to their exact file or CUE track");
   await window.StartTrackAsync(window.tracks[0],false);window.AttachBookmarkMenu(window.SeekBar);window.SeekBar.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));Check(window.SeekBar.ContextMenu.Items.OfType<MenuItem>().Any(i=>i.Header.ToString()!.Contains("Добавить закладку")),"waveform context menu offers timestamp bookmarks without a new toolbar control");
   Check(window.TrackGrid.ContextMenu.Items.OfType<MenuItem>().Any(i=>i.Header.ToString()=="Показать файл в проводнике") && window.AlbumTracks.ContextMenu.Items.OfType<MenuItem>().Any(i=>i.Header.ToString()=="Проверить FLAC…") && window.AlbumList.ContextMenu.Items.OfType<MenuItem>().Any(i=>i.Header.ToString()=="Проверить FLAC альбома…"),"track, album and queue utilities are located in context menus");
   Check(window.AddButton.ContextMenu.Items.OfType<MenuItem>().Any(i=>i.Header.ToString()=="Открыть плейлист…"),"playlist actions extend the existing Add menu");
   window.StoreBookmark(window.current!,.75,"Слушать отсюда");window.EnterMiniPlayer();var mini=window.miniPlayer!;mini.Seek.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));var jump=mini.Seek.ContextMenu.Items.OfType<MenuItem>().Single(i=>i.Header.ToString()!.Contains("Слушать отсюда"));jump.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Check(Math.Abs(player.Position-.75)<.001 && player.IsPlaying,"mini waveform bookmark jumps using the same playing audio stream");window.ReturnFromMini();
   await window.InspectorReady;await window.NextTrackReady;int preparedDecodes=decodes;
   string title="DAIRPro utility test "+Guid.NewGuid().ToString("N");window.current!.Title=title;var pixels=new byte[]{255,100,60,255,255,100,60,255,255,100,60,255,255,100,60,255};var cover=BitmapSource.Create(2,2,96,96,PixelFormats.Bgra32,null,pixels,8);cover.Freeze();window.CoverImage.Source=cover;window.InitializeWindowsMedia();Check(window.mediaControls is not null,"real HWND activates the Windows media transport interface");window.SyncWindowsMedia(true);
   var manager=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();GlobalSystemMediaTransportControlsSession? session=null;
   for(int attempt=0;attempt<20 && session is null;attempt++){foreach(var candidate in manager.GetSessions()){var properties=await candidate.TryGetMediaPropertiesAsync();if(properties.Title==title){session=candidate;break;}}if(session is null)await Task.Delay(100);}
   Check(session is not null,"DAIRPro metadata is visible to the actual Windows media session manager");var metadata=await session!.TryGetMediaPropertiesAsync();Check(metadata.Thumbnail is not null && metadata.Artist==window.current.Artist,"system media card includes artwork and artist");
   Check(await session.TryPauseAsync(),"Windows accepts the pause command");await Task.Delay(150);Check(player.IsPaused && decodes==preparedDecodes,"native Windows pause event reaches the existing audio player once");
   Check(await session.TryPlayAsync(),"Windows accepts the play command");await Task.Delay(150);Check(player.IsPlaying && decodes==preparedDecodes,"native Windows play event resumes without decoding again");
   Check(await session.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(1.5).Ticks),"Windows accepts a timeline seek");await Task.Delay(150);Check(Math.Abs(player.Position-1.5)<.001,"native Windows timeline seeks to the requested timestamp");
   window.EnterMiniPlayer();Check(await session.TryPauseAsync(),"Windows accepts media commands while the full window is hidden");await Task.Delay(150);Check(player.IsPaused && window.miniPlayer is not null,"media keys remain connected while using the widget");window.ReturnFromMini();
   Check(await session.TrySkipNextAsync(),"Windows accepts next track");await Task.Delay(250);Check(window.current?.Path==first && decodes<=preparedDecodes+1,"native next event follows the saved playlist order and reuses the prepared decoder");
   int beforePrevious=decodes;Check(await session.TrySkipPreviousAsync(),"Windows accepts previous track");await Task.Delay(250);Check(window.current?.Path==second && decodes<=beforePrevious+1,"native previous event follows the saved playlist order");
   window.RenderPreview(Path.Combine(directory,"utilities-player.png"));
   var reportWindow=new FlacCheckWindow([flac,wrongDigest,noDigest,truncated]){Opacity=0,ShowInTaskbar=false,ShowActivated=false};reportWindow.Show();await Task.Delay(700);reportWindow.RenderPreview(Path.Combine(directory,"flac-check.png"));reportWindow.Close();
   Check(SHA256.HashData(File.ReadAllBytes(first)).SequenceEqual(originalHash),"all integration tests preserve original audio bytes");
   File.WriteAllText(Path.Combine(directory,"library-utilities.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,nativeWindowsSession=true,scope="M3U8 and legacy M3U/CUE round trips, relative paths, duplicate order, missing/cyclic inputs, persisted bookmarks, real Windows media metadata, play/pause/seek/next/previous callbacks including hidden main window; native FLAC test mode on valid, truncated, mismatched and absent MD5 data. Audio uses an in-memory output."},new JsonSerializerOptions{WriteIndented=true}));
  }finally{window.Close();}
 }
}
