using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;

public partial class MainWindow
{
 sealed class ToolsBytes(byte[] data,WaveFormat format):IWaveProvider
 {
  int position;public WaveFormat WaveFormat=>format;
  public int Read(byte[] buffer,int offset,int count){int read=Math.Min(count,data.Length-position);Array.Copy(data,position,buffer,offset,read);position+=read;return read;}
 }
 internal static async Task VerifyCollectionToolsAsync(string directory)
 {
  var checks=new List<string>();void Check(bool b,string s){if(!b)throw new Exception(s);checks.Add(s);}
  foreach(int rate in new[]{44100,192000})foreach(int bits in new[]{16,24,32})
  {
   var format=new WaveFormat(rate,bits,2);int bytes=bits/8;var raw=new byte[rate/10*format.BlockAlign];
   for(int i=0;i<raw.Length;i+=format.BlockAlign){DspProvider.Encode(raw.AsSpan(i,bytes),format,.4);DspProvider.Encode(raw.AsSpan(i+bytes,bytes),format,.4);}
   var p=new Preferences();var flat=new DspProvider(new ToolsBytes(raw,format),p);var buffer=new byte[raw.Length];flat.Read(buffer,0,buffer.Length);Check(raw.SequenceEqual(buffer),$"centre balance keeps exact PCM · {bits}/{rate}");
   p.ChannelBalance=.5;var dsp=new DspProvider(new ToolsBytes(raw,format),p);dsp.Read(buffer,0,buffer.Length);Check(Math.Abs(DspProvider.Decode(buffer.AsSpan(0,bytes),format)-.2)<.00004 && Math.Abs(DspProvider.Decode(buffer.AsSpan(bytes,bytes),format)-.4)<.00004 && dsp.ClippedSamples==0,$"right balance attenuates only left with EQ off · {bits}/{rate}");
   p.ChannelBalance=-1;dsp=new DspProvider(new ToolsBytes(raw,format),p);dsp.Read(buffer,0,buffer.Length);Check(DspProvider.Decode(buffer.AsSpan(bytes,bytes),format)==0,$"full left mutes right · {bits}/{rate}");
   p.ChannelBalance=0;dsp=new DspProvider(new ToolsBytes(raw,format),p);int block=rate/50*format.BlockAlign;dsp.Read(buffer,0,block);p.ChannelBalance=1;dsp.Configure(p);dsp.Read(buffer,0,block);Check(DspProvider.Decode(buffer.AsSpan(0,bytes),format)>.39 && Math.Abs(DspProvider.Decode(buffer.AsSpan(block-format.BlockAlign,bytes),format))<.0001,$"live balance uses 20 ms ramp · {bits}/{rate}");
  }
  var mono=new WaveFormat(48000,24,1);var monoRaw=new byte[300];for(int i=0;i<300;i+=3)DspProvider.Encode(monoRaw.AsSpan(i,3),mono,.3);var monoDsp=new DspProvider(new ToolsBytes(monoRaw,mono),new(){ChannelBalance=1});var monoResult=new byte[300];monoDsp.Read(monoResult,0,300);Check(monoResult.SequenceEqual(monoRaw),"balance leaves mono recordings exact");
  var floatFormat=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);var clipRaw=new byte[1024];for(int i=0;i<clipRaw.Length;i+=4)BitConverter.GetBytes(1.5f).CopyTo(clipRaw,i);
  var clipped=new DspProvider(new ToolsBytes(clipRaw,floatFormat),new(){Volume=.9});clipped.Read(clipRaw,0,clipRaw.Length);Check(clipped.ClippedSamples>0 && clipped.RecentClipping && ClipStatus("Статус",true).Contains("Перегрузка"),"real DSP overrange appears in audio status");clipped.Reset();Check(!clipped.RecentClipping && ClipStatus("Статус",false)=="Статус","reset clears clipping and normal status stays quiet");
  var prefs=new Preferences{ChannelBalance=-.35,Mode="WASAPI Shared",Device="test"};OutputMemory.Save(prefs);prefs.ChannelBalance=.8;Check(OutputMemory.Restore(prefs,"WASAPI Shared","test") && prefs.ChannelBalance==-.35,"balance is remembered per output");Library.Save(prefs);Check(Library.Load().ChannelBalance==-.35,"balance persists across restart");
  var media=Path.Combine(directory,"album-files");Directory.CreateDirectory(media);var wave=Path.Combine(media,"booklet.wav");using(var writer=new WaveFileWriter(wave,new WaveFormat(48000,24,2)))writer.Write(new byte[48000*6],0,48000*6);
  byte[] Png(byte red){var pixels=new byte[8*8*4];for(int i=0;i<pixels.Length;i+=4){pixels[i+2]=red;pixels[i+3]=255;}var image=BitmapSource.Create(8,8,96,96,PixelFormats.Bgra32,null,pixels,32);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var stream=new MemoryStream();encoder.Save(stream);return stream.ToArray();}
  var front=Png(100);using(var file=TagLib.File.Create(wave)){file.Tag.Title="Проверка Hi-Res";file.Tag.Year=2026;file.Tag.Disc=2;file.Tag.Track=3;file.Tag.AlbumArtists=["DAIRPro Test"];file.Tag.Pictures=[new TagLib.Picture(new TagLib.ByteVector(front)){Type=TagLib.PictureType.FrontCover}];file.Save();}
  File.WriteAllBytes(Path.Combine(media,"cover.png"),front);var scans=Path.Combine(media,"booklet");Directory.CreateDirectory(scans);File.WriteAllBytes(Path.Combine(scans,"page 10.png"),Png(150));File.WriteAllBytes(Path.Combine(scans,"page 2.png"),Png(200));File.WriteAllText(Path.Combine(scans,"page 3.png"),"broken image");
  var track=Library.ReadTrack(wave);byte[] hash=SHA256.HashData(File.ReadAllBytes(wave));Check(track.Year==2026 && track.DiscNumber==2 && track.TrackNumber==3 && track.Bitrate>0 && track.AlbumArtist=="DAIRPro Test","metadata reader carries year, disc, album artist and bitrate");
  track.ReplayGainTrackGain=-3;var passport=TrackPassport.Read(track);Check(passport.Contains("2026") && passport.Contains("Каналы: 2") && passport.Contains("Размер файла:") && passport.Contains("По треку:") && passport.Contains(wave),"passport shows technical metadata, gain and source path");
  var detailWindow=new TrackPassportWindow(passport){Opacity=0,ShowInTaskbar=false};detailWindow.RenderPreview(Path.Combine(directory,"track-passport.png"));detailWindow.Close();
  var pages=AlbumBooklet.Read(track);Check(pages.Count==4 && pages[1].Title=="page 2.png" && pages[3].Title=="page 10.png","gallery deduplicates front cover and sorts scan page numbers naturally");
  using(var unlocked=File.Open(wave,FileMode.Open,FileAccess.ReadWrite,FileShare.None))Check(unlocked.Length>0,"booklet discovery releases source audio file");
  var viewer=new CoverViewer(pages,pages[0].Decode()!,new Rect(0,0,1000,700)){Opacity=0,Topmost=false,ShowActivated=false};viewer.Show();await viewer.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await viewer.MovePageAsync(1);Check(viewer.PageIndex==1,"booklet navigation moves to next page");await viewer.MovePageAsync(1);Check(viewer.PageIndex==3,"booklet skips corrupted image while navigating");await viewer.MovePageAsync(1);Check(viewer.PageIndex==0,"booklet wraps to cover");viewer.Close();
  Library.Save(new Preferences{Mode="WASAPI Shared",Volume=1,Gapless=false});CollectionOutput? output=null;var player=new AudioPlayer((path,_)=>Task.FromResult(new DecodedTrack(new WaveFileReader(path))),p=>output=new(p));var window=new MainWindow(player){Opacity=0,ShowInTaskbar=false,ShowActivated=false};window.timer.Stop();
  try
  {
   window.Show();await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   var d2=new Track{Path=wave,Title="Disc 2",Album="Album",Artist="Artist",DiscNumber=2,TrackNumber=1,Year=2020,SampleRate=48000,Bits=24};var d1=new Track{Path=wave,Title="Disc 1",Album="Album",Artist="Artist",DiscNumber=1,TrackNumber=9,Year=2020,SampleRate=48000,Bits=24};var hi=new Track{Path=wave,Title="Hi Res",Album="Other",Artist="Z",Year=2026,SampleRate=192000,Bits=24};
   window.tracks.AddRange([d2,d1,hi]);window.UpdateCounts();Check(window.albums.First(a=>a.Title=="Album").Tracks.SequenceEqual(new[]{d1,d2}),"album tracks sort by disc before track number");
   window.queue=[track,d2];window.QueueList.ItemsSource=window.queue;await window.StartTrackAsync(track,false);int starts=output!.Starts;
   foreach(string mode in new[]{"artist","album","year","quality"}){window.preferences.CollectionSort=mode;window.ApplyCollectionSort();Check(player.IsPlaying && output.Starts==starts && window.queue.SequenceEqual(new[]{track,d2}),"sorting leaves playing stream and explicit queue unchanged · "+mode);Check(window.view!.Cast<Track>().First()==(mode is "year" or "quality"?hi:d1),"collection order follows chosen metadata · "+mode);}
   Check(window.view!.Cast<Track>().First()==hi,"quality ordering puts 192 kHz before 48 kHz");Check(Library.Load().CollectionSort=="quality","chosen sort persists");
   window.preferences.CollectionSort="manual";window.ApplyCollectionSort();Check(window.view!.Cast<Track>().SequenceEqual(new[]{d2,d1,hi}),"manual order restores original session order");
   Check(window.TrackGrid.ContextMenu.Items.OfType<MenuItem>().Any(m=>m.Header.ToString()=="Паспорт трека…") && window.AddButton.ContextMenu.Items.OfType<MenuItem>().Any(m=>m.Header.ToString()=="Сортировка коллекции"),"new library utilities use existing menus");
   var eq=window.CreateEqualizerWindow();eq.balance.Value=30;Check(window.preferences.ChannelBalance==.3,"EQ balance slider updates playback settings");eq.RenderPreview(Path.Combine(directory,"eq-balance.png"));eq.Width=850;eq.Height=575;eq.RenderPreview(Path.Combine(directory,"eq-balance-compact.png"));eq.Close();
   Check(SHA256.HashData(File.ReadAllBytes(wave)).SequenceEqual(hash),"all new utilities preserve audio file bytes");
  }
  finally{window.DisposePlayer();window.Close();}
  File.WriteAllText(Path.Combine(directory,"collection-tools.json"),JsonSerializer.Serialize(new{passed=true,checks,soundPlayed=false},new JsonSerializerOptions{WriteIndented=true}));
 }
}
