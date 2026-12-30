using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using NAudio.Wave;
namespace DAIRPro;

public sealed partial class EqualizerWindow
{
 internal static void VerifyParametricUi(string directory,List<string> checks)
 {
  void Check(bool b,string s){if(!b)throw new Exception(s);checks.Add(s);}
  var p=new Preferences();int changes=0;var eq=new EqualizerWindow(p,()=>changes++,()=> (0,0));
  eq.eqTabs.SelectedIndex=1;eq.enabled.IsChecked=true;eq.parametricValues[0].Frequency=90;eq.parametricValues[0].Gain=-3;eq.parametricValues[0].Q=2;eq.BuildParametricRows();eq.Push();
  Check(p.EqualizerMode=="parametric" && p.ParametricBands[0].Frequency==90 && p.ParametricBands[0].Gain==-3 && p.ParametricBands[0].Q==2,"parametric tab edits the actual playback preferences");
  eq.presetName.Text="Parametric test";eq.SaveOwn();Library.Save(p);eq.Close();int before=changes;eq=new EqualizerWindow(Library.Load(),()=>changes++,()=> (0,0));
  Check(eq.eqTabs.SelectedIndex==1 && (string?)eq.presets.SelectedItem=="Parametric test" && changes==before,"parametric preset restores its tab, name and settings without changing sound");
  string json=Path.Combine(directory,"parametric-preset.json");Equalizer.Write(json,eq.Snapshot());Check(Equalizer.Read(json).ParametricBands.SequenceEqual(eq.parametricValues),"parametric JSON export roundtrips frequency, gain, Q and enable state");
  bool rejected=false;try{Equalizer.Write(Path.Combine(directory,"unsupported.feq"),eq.Snapshot());}catch(InvalidDataException){rejected=true;}Check(rejected,"FEQ export cannot silently discard parametric settings");
  eq.RenderPreview(Path.Combine(directory,"parametric-eq.png"));eq.eqTabs.SelectedIndex=0;Check(eq.preferences.EqualizerMode=="graphic","graphic and parametric tabs select one processing mode");eq.Close();
 }
}
public partial class MainWindow
{
 internal static async Task VerifyListeningFeaturesAsync(string directory)
 {
  var checks=new List<string>();void Check(bool b,string s){if(!b)throw new Exception(s);checks.Add(s);}
  static float[] Vector(float angle){var v=new float[WaveEngine.Dimension];v[0]=MathF.Cos(angle);v[1]=MathF.Sin(angle);if(WaveEngine.Dimension==2560){v[1280]=v[0];v[1281]=v[1];}return v;}
  var seedRadio=new Track{Path="seed",Artist="Artist A",Genre="Ambient"};var similar=new Track{Path="similar",Artist="Other",Genre="Rock"};var sameTags=new Track{Path="tags",Artist="Artist A",Genre="Ambient"};var unavailable=new Track{Path="unavailable",IsUnavailable=true};
  var vectors=new Dictionary<string,float[]>{{"seed",Vector(0)},{"similar",Vector(.1f)},{"tags",Vector(1.5f)},{"unavailable",Vector(0)}};
  Check(LocalRadio.Build(seedRadio,new[]{seedRadio,similar,sameTags,similar,unavailable},vectors).SequenceEqual(new[]{similar,sameTags}),"wave ranks only audio vectors, excludes seed, unavailable and duplicate paths");
  Check(LocalRadio.Build(seedRadio,new[]{similar,sameTags},new Dictionary<string,float[]>()).Count==0,"no audio index means no tag fallback");
  byte[] Tone(WaveFormat f,double peak,int seconds=4){var data=new byte[f.AverageBytesPerSecond*seconds];int size=f.BitsPerSample/8;for(int frame=0;frame<f.SampleRate*seconds;frame++)for(int ch=0;ch<f.Channels;ch++)DspProvider.Encode(data.AsSpan(frame*f.BlockAlign+ch*size,size),f,peak*Math.Sin(2*Math.PI*1000*frame/f.SampleRate));return data;}
  foreach(int rate in new[]{44100,48000,96000,192000})
  {
   var f=new WaveFormat(rate,24,2);using var decoded=MemoryTrack(Tone(f,Math.Pow(10,-23/20d)),f);var result=LoudnessAnalyzer.Scan(decoded.Stream,new(),CancellationToken.None);
   Check(Math.Abs(result.Gain!.Value-5)<.1,"1 kHz stereo reference measures -23 LUFS · "+rate);
   using var quiet=MemoryTrack(Tone(f,Math.Pow(10,-29.020599913/20d)),f);var softer=LoudnessAnalyzer.Scan(quiet.Stream,new(),CancellationToken.None);
   Check(Math.Abs(softer.Gain!.Value-result.Gain.Value-6.020599913)<.01,"half-amplitude loudness differs by 6.02 LU · "+rate);
   var boost=new PeakFilter(rate,2,1000,6,2);Check(Math.Abs(20*Math.Log10(boost.Magnitude(2*Math.PI*1000/rate))-6)<1e-8,"parametric center gain matches 6 dB · "+rate);
  }
  Check(new PeakFilter(192000,2,1000,6,4).Magnitude(2*Math.PI*1600/192000)<new PeakFilter(192000,2,1000,6,.5).Magnitude(2*Math.PI*1600/192000),"larger Q produces a narrower boost");
  Check(LoudnessAnalyzer.Integrated([0,0,0]) is null && Math.Abs(LoudnessAnalyzer.Integrated([.01,.01,1e-7])!.Value-LoudnessAnalyzer.Integrated([.01,.01])!.Value)<1e-12,"silence and relative gating do not invent gain or dilute loud sections");
  var quietFixture=new Track{Path="unavailable-fixture"};var lowEnergy=Math.Pow(10,(-65+.691)/10);LoudnessAnalyzer.ApplyAlbum([quietFixture],[new("fixture",30,.001,[lowEnergy])]);
  Check(Math.Abs(quietFixture.AnalyzedLufs!.Value+65)<.001 && TrackPassport.Read(quietFixture).Contains("-65,0 LUFS") || Math.Abs(quietFixture.AnalyzedLufs!.Value+65)<.001 && TrackPassport.Read(quietFixture).Contains("-65.0 LUFS"),"LUFS display uses measured blocks rather than clamped ReplayGain");
  var high=new WaveFormat(192000,24,2);var source=Tone(high,.05);using(var silence=MemoryTrack(new byte[high.AverageBytesPerSecond],high))Check(LoudnessAnalyzer.Scan(silence.Stream,new(),CancellationToken.None).Gain is null,"digital silence receives no loudness boost");
  using(var shortStream=MemoryTrack(new byte[high.AverageBytesPerSecond/5],high))Check(LoudnessAnalyzer.Scan(shortStream.Stream,new(),CancellationToken.None).Gain is null,"incomplete 400 ms blocks do not produce a misleading loudness result");
  using(var original=MemoryTrack(source,high))
  {
   var p=new Preferences{EqualizerEnabled=true,EqualizerMode="parametric",ParametricBands=[new(){Frequency=1000,Gain=0,Q=1}],EqualizerBands=Enumerable.Repeat(20d,18).ToArray()};var dsp=new DspProvider(original.Stream,p);var data=new byte[source.Length];dsp.Read(data,0,data.Length);
   Check(data.SequenceEqual(source),"flat parametric mode ignores graphic boosts and retains all Hi-Res bytes");
  }
  using(var original=MemoryTrack(source,high))
  {
   var p=new Preferences{EqualizerEnabled=true,EqualizerMode="parametric",ParametricBands=[new(){Frequency=1000,Gain=6,Q=2}],AutoHeadroom=false};var dsp=new DspProvider(original.Stream,p);var data=new byte[source.Length];dsp.Read(data,0,data.Length);
   var measured=ComparisonMeter.Measure(source,high,new(){Mode="parametric",ParametricBands=p.ParametricBands,AutoHeadroom=false});var flat=ComparisonMeter.Measure(source,high,new());
   Check(Math.Abs(20*Math.Log10(measured.rms/flat.rms)-6)<.03 && dsp.ClippedSamples==0,"rendered parametric DSP and A/B metering apply the same response");
   p.AutoHeadroom=true;dsp.Configure(p);Check(dsp.HeadroomDb<=-6+1e-6,"parametric boosts are included in automatic headroom");
  }
  var remembered=new Preferences{Mode="ASIO",Device="Fixture",EqualizerMode="parametric",ParametricBands=[new(){Frequency=123,Gain=-2,Q=3}],ReplayGainAnalyzeMissing=true};OutputMemory.Save(remembered);remembered.ParametricBands=[];remembered.ReplayGainAnalyzeMissing=false;OutputMemory.Restore(remembered,"ASIO","Fixture");
  Check(remembered.EqualizerMode=="parametric" && remembered.ParametricBands[0].Frequency==123 && remembered.ReplayGainAnalyzeMissing,"output memories preserve parametric EQ and analysis preference");
  EqualizerWindow.VerifyParametricUi(directory,checks);
  var files=new List<string>();for(int i=0;i<3;i++){string file=Path.Combine(directory,$"track-{i}.wav");using(var writer=new WaveFileWriter(file,high))writer.Write(source,0,source.Length);files.Add(file);}
  var originalHash=SHA256.HashData(File.ReadAllBytes(files[0]));var track=Library.ReadTrack(files[0]);var analysis=await LoudnessAnalyzer.GetAsync(track,CancellationToken.None);string cache=Path.Combine(App.DataDirectory,"Cache","Loudness",analysis.Key+".json");var stamp=File.GetLastWriteTimeUtc(cache);var cached=await LoudnessAnalyzer.GetAsync(track,CancellationToken.None);
  Check(cached.Gain==analysis.Gain && File.GetLastWriteTimeUtc(cache)==stamp && originalHash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(files[0]))),"cached analysis reuses results and never modifies the music file");
  string oldKey=LoudnessAnalyzer.Key(track);File.SetLastWriteTimeUtc(files[0],File.GetLastWriteTimeUtc(files[0]).AddSeconds(2));Check(LoudnessAnalyzer.Key(track)!=oldKey,"changed source metadata invalidates the loudness cache");
  Track a=new(),b=new();LoudnessAnalyzer.ApplyAlbum([a,b],[analysis,analysis with{Gain=analysis.Gain+6,Blocks=analysis.Blocks.Select(v=>v/4).ToArray(),Peak=analysis.Peak/2}]);
  Check(a.AnalyzedAlbumGain==b.AnalyzedAlbumGain && a.AnalyzedGain!=b.AnalyzedGain,"album analysis uses a common level and preserves relative track loudness");
  a.ReplayGainTrackGain=-8;Check(ReplayGain.Resolve(a,new("track",true,true)).Status.Contains("-8,0") || ReplayGain.Resolve(a,new("track",true,true)).Status.Contains("-8.0"),"existing ReplayGain tags take priority over analysis");a.ReplayGainTrackGain=null;
  Check(ReplayGain.Resolve(a,new("track",false,true)).Status.Contains("анализ") && ReplayGain.Resolve(a,new("track",false,false)).Gain==1,"analysis is optional and visibly identified in the audio status");
  double time=0;var clock=new SleepSchedule(()=>time);clock.Configure("30");time=10;clock.Configure("30");Check(clock.Remaining==1790,"other settings do not restart an armed sleep timer");clock.Configure("30",true);Check(clock.Remaining==1800,"sleep countdown can be explicitly restarted");time=1810;Check(clock.Due,"30-minute timer expires using elapsed time");clock.Configure("60");Check(clock.Remaining==3600,"60-minute timer duration");clock.Configure("end");Check(!clock.Due,"end-of-track timer has no wall-clock deadline");clock.BeginFade(3);time+=3.6;Check(clock.FadeExpired,"blocked output has a bounded fade completion fallback");clock.Reset();Check(clock.Mode=="off","timer resets without persisting across sessions");
  using(var original=MemoryTrack(source,high))
  {
   var dsp=new DspProvider(original.Stream,new());dsp.BeginSleepFade(3);var data=new byte[high.AverageBytesPerSecond*3];dsp.Read(data,0,data.Length);int size=high.BitsPerSample/8;bool monotonic=true;double previous=1;
   for(int i=100;i<high.SampleRate*3;i+=100){double input=DspProvider.Decode(source.AsSpan(i*high.BlockAlign,size),high);if(Math.Abs(input)<.001)continue;double ratio=DspProvider.Decode(data.AsSpan(i*high.BlockAlign,size),high)/input;if(ratio>previous+.001)monotonic=false;previous=ratio;}
   Check(monotonic && dsp.SleepFadeComplete && data.TakeLast(high.BlockAlign).All(v=>v==0),"sleep DSP fades smoothly to digital silence at 192 kHz");dsp.CancelSleepFade();var tail=new byte[high.BlockAlign*100];dsp.Read(tail,0,tail.Length);Check(tail.SequenceEqual(source.Skip(data.Length).Take(tail.Length)),"cancelled sleep gain returns to byte-exact playback");
  }
  Library.Save(new Preferences{Mode="WASAPI Shared",Gapless=true,Volume=.5,MainCoverRounding=0});CollectionOutput? output=null;var ui=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(source,high)),s=>output=new(s))){Opacity=0,ShowInTaskbar=false,ShowActivated=false};ui.timer.Stop();
  try
  {
   var sample=new Grid{Width=64,Height=64};sample.Children.Add(new Border{Background=System.Windows.Media.Brushes.Red});sample.Children.Add(new Border{Background=System.Windows.Media.Brushes.Blue});RoundedArtwork.SetRadius(sample,10);
   sample.Measure(new Size(64,64));sample.Arrange(new Rect(0,0,64,64));sample.UpdateLayout();RoundedArtwork.Update(sample);
   var pixels=new System.Windows.Media.Imaging.RenderTargetBitmap(64,64,96,96,System.Windows.Media.PixelFormats.Pbgra32);pixels.Render(sample);var bytes=new byte[64*64*4];pixels.CopyPixels(bytes,64*4,0);
   Check(bytes[3]==0 && bytes[(32*64+32)*4+3]>240 && bytes[(32*64+32)*4]>200,"rounded cover clips image, placeholder and overlay while retaining center pixels");
   sample.Width=32;sample.Height=32;sample.Measure(new Size(32,32));sample.Arrange(new Rect(0,0,32,32));sample.UpdateLayout();RoundedArtwork.Update(sample);
   Check(sample.Clip is System.Windows.Media.RectangleGeometry rounded && rounded.Rect.Width==32 && rounded.RadiusX==10,"rounded artwork clip updates when resized");
   ui.Show();await ui.InitializeLibraryAsync(files);Check(RoundedArtwork.GetRadius(ui.CoverFrame)==0 && ui.CoverFrame.ClipToBounds && ((Border)ui.CoverFrame.Children[0]).CornerRadius==new CornerRadius(0) && RoundedArtwork.GetRadius(ui.AlbumHeaderArtwork)>0,"main cover and placeholder have square corners while album artwork stays rounded");var originalTabs=ui.NavigationPanel.Children.OfType<Button>().Select(b=>b.Name).ToArray();
   Check(IsNavigationDrag(new DataObject(NavigationDragFormat,"WaveButton")) && !IsNavigationDrag(new DataObject(DataFormats.FileDrop,new[]{"test.flac"})),"file drop preview must allow navigation drags through and still recognize file drops");
   var normalTransforms=ui.NavigationPanel.Children.OfType<Button>().ToDictionary(b=>b,b=>b.RenderTransform);
   ui.StartNavigationWiggle(ui.WaveButton);
   Check(!ui.WaveButton.RenderTransform.HasAnimatedProperties && (!SystemParameters.ClientAreaAnimation || ((System.Windows.Media.TransformGroup)ui.AllButton.RenderTransform).Children[0].HasAnimatedProperties),"other navigation tabs animate during drag, respecting system animation settings");
   ui.StopNavigationWiggle();Check(normalTransforms.All(pair=>ReferenceEquals(pair.Key.RenderTransform,pair.Value)),"navigation animation restores all transforms after drag");
   Check(NavigationLabel(ui.AllButton)=="Треки" && NavigationLabel(ui.WaveButton).Contains("Волна"),"drag preview contains navigation text including the wave symbol");
   ui.navigationGrab=new Point(5,5);ui.StartNavigationDrag(ui.WaveButton,new Point(5,5));
   var firstSlot=ui.navigationSlots.First().Rect;ui.UpdateNavigationDrag(new Point(firstSlot.Left+1,firstSlot.Top+firstSlot.Height/2));
   Check(ui.navigationInsert==0 && ui.navigationAdorner is not null && ui.navigationTranslations.ContainsKey(ui.AllButton),"drag preview follows pointer and opens insertion slot");
   ui.StopNavigationDrag();Check(ui.navigationAdorner is null && ui.navigationSlots.Count==0 && normalTransforms.All(pair=>ReferenceEquals(pair.Key.RenderTransform,pair.Value)),"cancelled drag removes preview and restores tabs");
   Check(ui.DropNavigation("WaveButton","AllButton",false) && ui.NavigationPanel.Children.OfType<Button>().First().Name=="WaveButton" && Library.Load().NavigationOrder.First()=="WaveButton","dragging a tab changes the order and persists it");
   var backupTabs=SettingsBackup.Clone(ui.preferences);Check(backupTabs.NavigationOrder.First()=="WaveButton","navigation order is included in settings backups");
   ui.preferences.NavigationOrder=["HistoryButton","HistoryButton","obsolete","WaveButton"];ui.ApplyNavigationOrder();Check(ui.NavigationPanel.Children.OfType<Button>().Select(b=>b.Name).Take(2).SequenceEqual(new[]{"HistoryButton","WaveButton"}) && ui.NavigationPanel.Children.Count==7,"invalid and duplicate saved tabs are repaired without dropping controls");
   ui.preferences.NavigationOrder=originalTabs.ToList();ui.ApplyNavigationOrder();ui.SavePreferences();Check(ui.NavigationPanel.Children.OfType<Button>().Select(b=>b.Name).SequenceEqual(originalTabs),"restored tab order preserves all navigation buttons");
   await ui.StartTrackAsync(ui.tracks[0],true);var first=ui.current!;var second=ui.tracks[1];var third=ui.tracks[2];int starts=output!.Starts;
   ui.EnqueueTrack(third,true);Check(ui.queue.SequenceEqual(new[]{first,third,second}) && output.Starts==starts && output.Stops==0,"play-next reorders the queue without restarting the playing track");
   ui.EnqueueTrack(third,false);Check(ui.queue.SequenceEqual(new[]{first,second,third}),"enqueue moves an existing track to the tail without duplicates");ui.MoveQueueTrack(third,1);Check(ui.queue[1]==third && ui.current==first && ui.QueueList.Items.Count==3,"queue reordering updates the actual list and preserves current playback");
   await ui.NextTrackReady;var data=new byte[source.Length+high.BlockAlign*50];output.Source.Read(data,0,data.Length);ui.audio.Poll();Check(ui.current==third,"gapless preparation follows the edited queue order");
   ui.ConfigureSleep("end");Check(ui.sleep.Mode=="end","end timer arms during playback");ui.TickSleep();ui.StatusText.Text.Contains("Таймер");
   ui.audio.Seek(1.5,ui.preferences);output.Source.Read(new byte[high.BlockAlign*2000],0,high.BlockAlign*2000);ui.TickSleep();Check(ui.sleep.Fading,"end-of-track timer begins the fade before the boundary");
   output.Source.Read(new byte[high.AverageBytesPerSecond*3],0,high.AverageBytesPerSecond*3);ui.TickSleep();Check(ui.audio.IsPaused && ui.sleep.Mode=="off" && ui.preferences.Volume==.5,"sleep pauses without changing the stored volume or continuing to another track");
   await ui.StartTrackAsync(second,true);ui.ConfigureSleep("end");ui.OnPlaybackEnded(null);Check(ui.audio.IsPaused && ui.current==second,"natural end is intercepted even when queue and repeat logic could continue");
   ui.RenderPreview(Path.Combine(directory,"queue-player.png"),1140,790);ui.QueuePopup.IsOpen=true;ui.QueueList.UpdateLayout();ui.QueuePopup.IsOpen=false;
   var settings=new OutputSettings(ui.preferences,"30",ui.AnalyzeCurrentListAsync,"Таймер · 29:00");settings.RenderPreview(Path.Combine(directory,"listening-settings.png"));var tabs=FindVisual<TabControl>((DependencyObject)settings.Content)!;tabs.SelectedIndex=1;settings.RenderPreview(Path.Combine(directory,"loudness-settings.png"));tabs.SelectedIndex=2;settings.RenderPreview(Path.Combine(directory,"sleep-settings.png"));settings.Close();
   ui.waveTestVectors=true;ui.waveVectors[ui.tracks[0].Identity]=Vector(0);ui.waveVectors[ui.tracks[1].Identity]=Vector(.8f);ui.waveVectors[ui.tracks[2].Identity]=Vector(.3f);ui.waveRevision++;ui.tracks[0].Artist="Artist A";ui.tracks[0].Genre="Ambient";ui.tracks[1].Artist="Artist A";ui.tracks[1].Genre="Rock";ui.tracks[2].Artist="Artist B";ui.tracks[2].Genre="Ambient";
   var albumWave=ui.AlbumList.ContextMenu.Items.OfType<MenuItem>().FirstOrDefault(item=>Equals(item.Header,"Волна по треку"));Check(albumWave is not null && albumWave.HasItems && ui.WaveList.ContextMenu.Items.OfType<MenuItem>().Any(item=>Equals(item.Header,"Волна по треку")),"album and wave list offer the context action");
   ui.SetAlbumView(true,false);ui.AlbumList.SelectedItem=ui.albums.First(card=>card.Tracks.Any(t=>t.Identity==ui.tracks[2].Identity));ui.PopulateAlbumWaveMenu(albumWave!);var albumChoice=albumWave!.Items.OfType<MenuItem>().First(item=>ReferenceEquals(item.Tag,ui.tracks[2]));albumChoice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));var radioWait=System.Diagnostics.Stopwatch.StartNew();while((ui.current!=ui.tracks[2] || !ui.audio.IsPlaying || ui.openingTrack) && radioWait.ElapsedMilliseconds<5000)await Task.Delay(10);Check(ui.current==ui.tracks[2] && ui.audio.IsPlaying && ui.queue[0]==ui.tracks[2],"album context submenu launches the specifically selected track");await ui.NextTrackReady;ui.SetAlbumView(false,false);
   Check(ui.TrackGrid.ContextMenu.Items.OfType<MenuItem>().Any(item=>Equals(item.Header,"Волна по треку")) && ui.AlbumTracks.ContextMenu.Items.OfType<MenuItem>().Any(item=>Equals(item.Header,"Волна по треку")),"radio is accessible from track and album menus");
   Check(await ui.StartLocalRadioAsync(ui.tracks[0]) && ui.audio.IsPlaying && ui.queue.SequenceEqual(new[]{ui.tracks[0],ui.tracks[2],ui.tracks[1]}),"radio plays the seed and queues ranked local matches");await ui.NextTrackReady;
   output!.Source.Read(new byte[high.BlockAlign*19200],0,high.BlockAlign*19200);double radioPosition=ui.audio.Position;var originalOutput=output;int radioStarts=output.Starts,radioStops=output.Stops;string? session=ui.listeningHistory.ActiveId;
   var sameIdentity=ui.tracks[0].MetadataCopy();Check(await ui.StartLocalRadioAsync(sameIdentity),"radio accepts a different track object with the playing identity");await ui.NextTrackReady;
   Check(ui.audio.IsPlaying && ReferenceEquals(output,originalOutput) && output.Starts==radioStarts && output.Stops==radioStops && Math.Abs(ui.audio.Position-radioPosition)<.00001 && radioPosition>0 && ui.listeningHistory.ActiveId==session && ReferenceEquals(ui.queue[0],ui.current),"radio on playing track preserves position, output, session and queue cursor");
   output.Source.Read(new byte[high.BlockAlign*19200],0,high.BlockAlign*19200);Check(ui.audio.Position>radioPosition,"the original track continues advancing after radio activation");
   Check(await ui.StartLocalRadioAsync(ui.tracks[1]) && ReferenceEquals(ui.current,ui.tracks[1]) && ui.audio.Position<.01,"radio on a different selected track still starts that track");await ui.NextTrackReady;
   var beforeWaveOutput=output;double beforeWavePosition=ui.audio.Position;var beforeWaveQueue=ui.queue.ToArray();ui.WaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await ui.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   Check(ui.waveVisible && ui.WaveSurface.IsVisible && ui.ViewTitle.Text=="Волна" && ui.waveSeed?.Identity==ui.current?.Identity && ui.WaveList.Items.Count>0,"wave tab shows local recommendations for the current track");
   Check(ReferenceEquals(output,beforeWaveOutput) && ui.audio.IsPlaying && ui.audio.Position==beforeWavePosition && ui.queue.SequenceEqual(beforeWaveQueue),"opening wave only browses and preserves playback and queue");
   Check(ui.WaveButton.Content is StackPanel waveLabel && waveLabel.Children.OfType<TextBlock>().Select(t=>t.Text).SequenceEqual(new[]{"∿","Волна"}),"wave tab displays a wave icon beside its label");ui.RenderPreview(Path.Combine(directory,"wave-700.png"),700,540);ui.RenderPreview(Path.Combine(directory,"wave-1140.png"),1140,790);
   ui.SearchBox.Text="artist:\"Artist A\"";ui.ApplySearch();Check(ui.WaveList.Items.Count>0 && ui.WaveList.Items.OfType<Track>().All(t=>t.Artist.Contains("Artist A")),"wave search filters the displayed recommendations");ui.SearchBox.Clear();ui.WaveList.SelectedItem=ui.WaveList.Items.OfType<Track>().First();var waveChoice=(Track)ui.WaveList.SelectedItem;ui.WaveList.ContextMenu.Items.OfType<MenuItem>().First(item=>Equals(item.Header,"Волна по треку")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));var waveWait=System.Diagnostics.Stopwatch.StartNew();while((ui.waveSeed!=waveChoice || ui.openingTrack || !ui.audio.IsPlaying) && waveWait.ElapsedMilliseconds<5000)await Task.Delay(10);Check(ui.waveSeed==waveChoice && ui.current==waveChoice && ui.waveCandidates.Select(t=>t.Identity).SequenceEqual(ui.queue.Skip(1).Select(t=>t.Identity)),"wave context action launches the selected track and keeps its preview in queue order");ui.All_Click(ui,new());Check(!ui.waveVisible && ui.TrackGrid.IsVisible && ui.audio.IsPlaying,"leaving wave restores the collection without interrupting playback");
   ui.ShowWave();ui.History_Click(ui,new());Check(!ui.waveVisible && ui.historyVisible && ui.audio.IsPlaying,"history and wave tabs remain exclusive without interrupting playback");ui.All_Click(ui,new());
   var hash=SHA256.HashData(File.ReadAllBytes(files[1]));await ui.AnalyzeCurrentListAsync(_=>{});Check(ui.tracks.All(t=>t.AnalyzedGain is not null) && hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(files[1]))),"current-list analysis fills playback metadata without rewriting originals");
  }
  finally{ui.Close();}
  File.WriteAllText(Path.Combine(directory,"listening-features.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="192 kHz PCM rendering, reference-tone K loudness and gates, real cache/files, WPF parameter presets, queue/gapless handlers and sleep lifecycle with an in-memory output. Not an EBU meter certification or audible hardware test."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
