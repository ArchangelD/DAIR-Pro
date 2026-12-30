using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using NAudio.Wave;
namespace DAIRPro;

public sealed partial class MainWindow
{
 internal static async Task VerifyPresetPreviewAsync(string directory)
 {
  var checks=new List<string>();void Check(bool value,string label){if(!value)throw new Exception(label);checks.Add(label);}
  var format=WaveFormat.CreateIeeeFloatWaveFormat(48000,1);byte[] tone=new byte[format.AverageBytesPerSecond*4];for(int i=0;i<tone.Length/4;i++)BitConverter.GetBytes((float)(.01*Math.Sin(2*Math.PI*1000*i/48000))).CopyTo(tone,i*4);
  var minus=new EqualizerPreset{Mode="parametric",AutoHeadroom=false,ParametricBands=[new(){Frequency=1000,Gain=-6,Q=1}]};var plus=minus.Copy();plus.ParametricBands[0].Gain=6;
  var p=new Preferences{EqualizerEnabled=false,EqualizerPresetName="",EqualizerBands=Enumerable.Repeat(-3d,18).ToArray(),EqualizerPresets=new(){["Тестовый срез"]=minus,["Тестовое усиление"]=plus}};Library.Save(p);
  PreviewOutput? output=null;using var player=new AudioPlayer((_,_)=>Task.FromResult(new DecodedTrack(new RawSourceWaveStream(new MemoryStream(tone,false),format))),provider=>output=new PreviewOutput(provider));
  var window=new MainWindow(player,_=>[new("test","Test output")]){Opacity=0,ShowActivated=false,ShowInTaskbar=false};window.timer.Stop();window.Show();var eq=window.CreateEqualizerWindow();eq.Owner=window;eq.Opacity=0;eq.ShowActivated=false;eq.ShowInTaskbar=false;eq.Show();
  try
  {
   var settings=window.preferences;settings.CompareGain=.8;player.UpdateDsp(settings);await player.OpenAsync(new(){Path="memory.wav",Title="Preview test"},settings,CancellationToken.None);
   double Ratio(){var data=new byte[format.BlockAlign*12000];if(output!.Source.Read(data,0,data.Length)!=data.Length)throw new Exception("PCM test ran out of data");double power=0;for(int i=4800;i<12000;i++){double sample=BitConverter.ToSingle(data,i*4);power+=sample*sample;}return Math.Sqrt(power/7200)/(.01/Math.Sqrt(2));}
   var catalog=eq.OpenCatalog("Все",true);Check(ReferenceEquals(catalog,eq.OpenCatalog("Все",true)) && catalog.IsVisible && NativeOwnerEnabled(new System.Windows.Interop.WindowInteropHelper(window).Handle) && NativeOwnerEnabled(new System.Windows.Interop.WindowInteropHelper(eq).Handle),"real modeless catalog leaves main and EQ enabled and opens a single window");Check(Math.Abs(Ratio()-.8)<.001&&!settings.EqualizerEnabled,"opening leaves disabled EQ and comparison level unchanged");
   Select(catalog,"Тестовый срез");Check(Math.Abs(Ratio()-Math.Pow(10,-6/20d))<.001,"row selection immediately reaches the actual audio renderer");
   window.SavePreferences();var disk=Library.Load();Check(!disk.EqualizerEnabled&&disk.EqualizerPresetName==""&&disk.EqualizerBands.All(v=>v==-3),"autosave during audition keeps prior settings on disk");
   Favorite(catalog);await Task.Delay(650);disk=Library.Load();Check(disk.FavoriteEqualizerPresets.Contains("Тестовый срез")&&!disk.EqualizerEnabled,"favorite autosave does not accidentally commit the audition");
   Filter(catalog,"No match");Check(Math.Abs(Ratio()-Math.Pow(10,-6/20d))<.001,"filtering the catalogue does not select a different sound");
   catalog.Close();Check(Math.Abs(Ratio()-.8)<.001&&!settings.EqualizerEnabled&&settings.CompareGain==.8,"closing without save restores disabled EQ and comparison gain");
   catalog=eq.OpenCatalog("Все",true);Select(catalog,"Тестовый срез");settings.Volume=.5;window.DspChanged();Check(Math.Abs(Ratio()-.5*Math.Pow(10,-6/20d))<.001,"volume change keeps audition EQ and current volume");
   player.Seek(.3,settings);Check(Math.Abs(Ratio()-.5*Math.Pow(10,-6/20d))<.001,"seek while modeless catalog open preserves audition");await player.OpenAsync(new(){Path="next-memory.wav"},settings,CancellationToken.None);Check(Math.Abs(Ratio()-.5*Math.Pow(10,-6/20d))<.001,"track change rebuilds output with the audition still active");
   player.Pause();player.Resume(settings);Check(Math.Abs(Ratio()-.5*Math.Pow(10,-6/20d))<.001,"pause/resume preserves audition");
   Commit(catalog);window.SavePreferences();disk=Library.Load();Check(disk.EqualizerEnabled&&disk.EqualizerPresetName=="Тестовый срез"&&disk.ParametricBands.SequenceEqual(minus.ParametricBands),"save selection commits the exact preset for the next launch");
   catalog.RenderPreview(Path.Combine(directory,"catalog-saved.png"));
   Select(catalog,"Тестовое усиление");Check(Math.Abs(Ratio()-.5*Math.Pow(10,6/20d))<.001,"next selection auditions a new sound after a saved selection");
   catalog.RenderPreview(Path.Combine(directory,"catalog-preview.png"));
   var import=Path.Combine(directory,"Preview-import.feq");File.WriteAllLines(import,Enumerable.Repeat("0",18));Import(catalog,import);window.SavePreferences();disk=Library.Load();Check(disk.EqualizerPresetName=="Тестовый срез"&&disk.EqualizerPresets.ContainsKey("Preview-import"),"import saves its file without committing a different active EQ");
   catalog.ChangeCategory(PresetInventory.Own);Select(catalog,"Тестовое усиление");catalog.Close();Check(Math.Abs(Ratio()-.5*Math.Pow(10,-6/20d))<.001&&settings.EqualizerPresetName=="Тестовый срез","close returns to the latest saved selection");
   window.SavePreferences();disk=Library.Load();eq.Close();eq=new EqualizerWindow(disk,()=>{},()=> (0,0));Check(disk.EqualizerPresetName=="Тестовый срез"&&disk.ParametricBands.SequenceEqual(minus.ParametricBands),"reopening retains saved preset rather than the last audition");
   void Select(PresetCatalogWindow catalog,string name)=>catalog.SelectForPreviewTest(name);
   void Favorite(PresetCatalogWindow catalog)=>catalog.ToggleFavorite();
   void Filter(PresetCatalogWindow catalog,string text)=>catalog.SearchForPreviewTest(text);
   void Commit(PresetCatalogWindow catalog)=>catalog.ApplySelected();
   void Import(PresetCatalogWindow catalog,string file)=>catalog.ImportPath(file);
  }
  finally{eq.Close();window.Close();}
  File.WriteAllText(Path.Combine(directory,"preset-preview-verification.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Actual WPF catalogue handlers, production main-window EQ callback, AudioPlayer/PCM renderer with an in-memory output; preview, rollback, commit, autosave, favorites, import, track changes and pause/resume."},new JsonSerializerOptions{WriteIndented=true}));
 }
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="IsWindowEnabled")] static extern bool NativeOwnerEnabled(IntPtr hwnd);
 sealed class PreviewOutput(IWaveProvider source):IWavePlayer
 {
  public IWaveProvider Source=>source;public WaveFormat OutputWaveFormat=>source.WaveFormat;public PlaybackState PlaybackState{get;private set;}public float Volume{get;set;}=1;
  public event EventHandler<StoppedEventArgs>? PlaybackStopped{add{} remove{}}
  public void Init(IWaveProvider provider){}public void Play()=>PlaybackState=PlaybackState.Playing;public void Pause()=>PlaybackState=PlaybackState.Paused;public void Stop()=>PlaybackState=PlaybackState.Stopped;public void Dispose()=>Stop();
 }
}
public sealed partial class PresetCatalogWindow
{
 internal void SelectForPreviewTest(string name)=>list.SelectedItem=list.Items.Cast<ListBoxItem>().Single(i=>((PresetEntry)i.Tag).Name==name);
 internal void SearchForPreviewTest(string text)=>search.Text=text;
}
