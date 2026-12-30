using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyFolderLibraryAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
  var f=new WaveFormat(48000,24,2);byte[] pcm=new byte[f.AverageBytesPerSecond*3];
  string Write(string relative,string album)
  {
   string path=Path.GetFullPath(Path.Combine(directory,relative));Directory.CreateDirectory(Path.GetDirectoryName(path)!);using(var writer=new WaveFileWriter(path,f))writer.Write(pcm,0,pcm.Length);
   using(var file=TagLib.File.Create(path)){file.Tag.Title=Path.GetFileNameWithoutExtension(path);file.Tag.Performers=["Artist"];file.Tag.AlbumArtists=["Artist"];file.Tag.Album=album;file.Save();}return path;
  }
  string root=Path.Combine(directory,"Музыка & Hi-Res"),a=Write("Музыка & Hi-Res/Album A/One.wav","Album A"),b=Write("Музыка & Hi-Res/Album B/Two.wav","Album B"),old=Write("Другой список/Playing.wav","Other");
  File.WriteAllText(Path.Combine(root,"notes.txt"),"Not audio");File.WriteAllText(Path.Combine(root,"broken.flac"),"fLaCbroken");
  var before=SHA256.HashData(File.ReadAllBytes(a));
  Library.Save(new Preferences{Mode="WASAPI Shared",Volume=.37,Gapless=false,LibraryMusicFolder=root,Paths=[old],Favorites=[old]});
  CollectionOutput? output=null;var window=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(pcm,f)),s=>output=new(s))){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  try
  {
   window.Show();await window.InitializeLibraryAsync([]);
   Check(window.tracks.Count==0 && window.albums.Count==0 && !window.librarySession && window.LibraryFolderBar.Visibility==Visibility.Collapsed,"remembering a root never scans or restores music on normal startup");
   Check(window.preferences.LibraryMusicFolder==root,"saved library root is loaded independently of the visible list");
   await window.ImportPathsAsync([old]);await window.StartTrackAsync(window.tracks[0],true);var playing=window.current;var queue=window.queue.ToArray();int starts=output!.Starts,stops=output.Stops;
   window.LibraryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(window.importCompleted is not null)await window.importCompleted.Task;
   await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(window.librarySession && window.tracks.Count==2 && window.tracks.All(t=>t.Path.StartsWith(root)) && window.albums.Count==2,"actual Library tab recursively opens only its saved folder and skips invalid/other files");
   Check(window.current==playing && window.queue.SequenceEqual(queue) && output.Starts==starts && output.Stops==stops && window.audio.IsPlaying,"opening library preserves the current decoder and playback queue without autoplay");
   Check(window.LibraryFolderText.Text==root && window.LibraryFolderBar.Visibility==Visibility.Visible && window.ViewTitle.Text=="Библиотека","saved path and Library context are visible in the collection");
   Check(window.preferences.Volume==.37 && window.preferences.Favorites.Contains(old) && Library.Load().Paths.SequenceEqual([old]),"library browsing preserves volume, favorites and the separate session path history");
   var next=new Track{Path=old,Title="Next outside Library",DurationSeconds=3,Format="WAV",Bits=24,SampleRate=48000};window.queue.Add(next);await window.audio.PrepareNextAsync(next);
   output.Source.Read(new byte[pcm.Length+f.BlockAlign*2],0,pcm.Length+f.BlockAlign*2);window.audio.Poll();
   Check(window.current==next && !playing!.IsPlaying && next.IsPlaying,"queue advances normally outside the browsed library and clears the previous playing marker");
   window.RenderPreview(Path.Combine(directory,"folder-library.png"),1140,790);
   window.RenderPreview(Path.Combine(directory,"folder-library-small.png"),700,540);
   foreach(var element in new FrameworkElement[]{window.LibraryButton,window.LibraryFolderBar})
   {
    var point=element.TranslatePoint(new Point(),window.LibraryPanel);Check(point.X>=0 && point.X+element.ActualWidth<=window.LibraryPanel.ActualWidth+1,"new library control fits the compact collection · "+element.Name);
   }
   var original=window.tracks.ToArray();window.LibraryFolderPickerForTest=()=>null;await window.PickLibraryFolderAsync();
   Check(window.tracks.SequenceEqual(original) && window.preferences.LibraryMusicFolder==root && window.librarySession,"canceling the system picker changes no saved root, list or playback state");
   Check(!await window.OpenLibraryFolderAsync(Path.Combine(directory,"missing"),true) && window.tracks.SequenceEqual(original) && window.preferences.LibraryMusicFolder==root,"unavailable root keeps the current collection and chosen path; no fallback folder");
   string c=Write("Музыка & Hi-Res/Album C/New.wav","Album C");File.Delete(b);
   await window.OpenLibraryFolderAsync(root);Check(window.tracks.Count==2 && window.tracks.Any(t=>t.Path==c) && window.tracks.All(t=>t.Path!=b),"refresh discovers additions and excludes removed files");
   window.SearchBox.Text="does-not-match";window.ApplySearch();window.preferences.LibraryMusicFolder="";window.LibraryFolderPickerForTest=()=>root;await window.PickLibraryFolderAsync();
   Check(Library.Load().LibraryMusicFolder==root && window.tracks.Count==2 && window.SearchBox.Text=="" && window.category=="all","explicit folder selection persists its path and resets filters after successful load");
   window.AllButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(!window.librarySession && window.LibraryFolderBar.Visibility==Visibility.Collapsed && !window.preferences.AlbumView && window.tracks.Count==2,"Tracks returns to the same collection without the Library context");
   await window.OpenLibraryFolderAsync(root);await window.OpenExplorerFilesAsync([old]);
   Check(!window.librarySession && window.LibraryFolderBar.Visibility==Visibility.Collapsed && window.tracks.Count==1 && window.preferences.LibraryMusicFolder==root,"Explorer-open leaves the Library view and retains the remembered folder");
   await window.OpenLibraryFolderAsync(root);string playlist=Path.Combine(directory,"outside.m3u8");PlaylistFile.Write(playlist,[Library.ReadTrack(old)]);await window.LoadPlaylistAsync(playlist);
   Check(!window.librarySession && window.tracks.Count==1 && window.preferences.LibraryMusicFolder==root,"playlist-open leaves the Library view without replacing its saved root");
   string empty=Path.Combine(directory,"Empty library");Directory.CreateDirectory(empty);window.LibraryFolderPickerForTest=()=>empty;await window.PickLibraryFolderAsync();
   Check(window.librarySession && window.tracks.Count==0 && window.EmptyTitle.Text.Contains("нет музыки") && window.LibraryFolderBar.Visibility==Visibility.Visible && window.CoverImage.Source is null,"empty chosen folder has an honest empty state and no stale selected cover");
   await window.OpenLibraryFolderAsync(root,true);Check(SHA256.HashData(File.ReadAllBytes(a)).SequenceEqual(before),"folder selection and browsing never rewrite music files");
   await window.ImportPathsAsync([old]);Check(!window.librarySession && window.LibraryFolderBar.Visibility==Visibility.Collapsed && window.ViewTitle.Text=="Коллекция" && window.preferences.LibraryMusicFolder==root,"explicit Add returns to collection context while retaining the configured Library folder");
   var fresh=new MainWindow(new AudioPlayer((_,_)=>throw new Exception("Startup decoded music"),_=>throw new Exception("Startup opened an output"))){Opacity=0,ShowInTaskbar=false};fresh.timer.Stop();
   try{await fresh.InitializeLibraryAsync([]);Check(fresh.tracks.Count==0 && fresh.preferences.LibraryMusicFolder==root,"new application instance remains empty and retains the Library entry point");}finally{fresh.DisposePlayer();}
  }
  finally{window.Close();}
  File.WriteAllText(Path.Combine(directory,"folder-library.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real folder tree/tagged files, actual Library button and canceled picker seam, persistence, refresh, missing/empty roots, Explorer/playlist transitions, compact layout and memory renderer continuity. No user folder chosen automatically or physical playback."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
