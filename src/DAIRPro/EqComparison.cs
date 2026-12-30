using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NAudio.Wave;
namespace DAIRPro;

public sealed class EqComparison
{
 public EqualizerPreset A {get;set;}=new();public EqualizerPreset B {get;set;}=new();
 public string NameA {get;set;}="Текущие настройки";
 public string NameB {get;set;}="Ровно";
 public string Active {get;set;}="";public bool MatchLevel {get;set;}=true;
 public bool Initialized {get;set;}
 public bool EngineComparison {get;set;}
 [System.Text.Json.Serialization.JsonIgnore]public double GainA {get;set;}=1;
 [System.Text.Json.Serialization.JsonIgnore]public double GainB {get;set;}=1;
 public void Apply(Preferences p,string slot)
 {var value=(slot=="A"?A:B).Copy();EngineComparison=false;p.CompareEngines=false;p.EqualizerEngine="fir";p.EqualizerMode=value.Mode;p.ParametricBands=value.ParametricBands;p.EqualizerBands=value.Bands;p.EqualizerPreamp=value.Preamp;p.EqualizerStereoWidth=value.StereoWidth;p.AutoHeadroom=value.AutoHeadroom;p.EqualizerEnabled=true;p.EqualizerPresetName=slot=="A"?NameA:NameB;Active=slot;p.CompareGain=MatchLevel?(slot=="A"?GainA:GainB):1;}
}

internal static class ComparisonMeter
{
 sealed class Bytes(byte[] data,WaveFormat format):IWaveProvider
 {
  int position;public WaveFormat WaveFormat=>format;
  public int Read(byte[] buffer,int offset,int count){int n=Math.Min(count,data.Length-position);Buffer.BlockCopy(data,position,buffer,offset,n);position+=n;return n;}
 }
 public static (double rms,double peak) Measure(byte[] pcm,WaveFormat format,EqualizerPreset preset,string engine="fir",bool compareEngines=false)
 {
  var p=new Preferences{Volume=1,EqualizerEnabled=true,EqualizerEngine=engine,CompareEngines=compareEngines,EqualizerMode=preset.Mode,ParametricBands=preset.ParametricBands,EqualizerBands=preset.Bands,EqualizerPreamp=preset.Preamp,EqualizerStereoWidth=preset.StereoWidth,AutoHeadroom=preset.AutoHeadroom};
  using var dsp=new DspProvider(new Bytes(pcm,format),p);var buffer=new byte[format.BlockAlign*4096];double energy=0,peak=0;long samples=0;int read,bytes=format.BitsPerSample/8;
  while((read=dsp.Read(buffer,0,buffer.Length))>0)for(int i=0;i<read;i+=bytes){double value=DspProvider.Decode(buffer.AsSpan(i,bytes),format);energy+=value*value;peak=Math.Max(peak,Math.Abs(value));samples++;}
  return (samples>0?Math.Sqrt(energy/samples):0,peak);
 }
 public static (double a,double b) Gains(double a,double b){double common=Math.Min(a,b);return a>1e-9 && b>1e-9?(Math.Clamp(common/a,0,1),Math.Clamp(common/b,0,1)):(1,1);}
 public static async Task<(double a,double b)> MatchAsync(Track track,double position,EqualizerPreset a,EqualizerPreset b,CancellationToken token,bool compareEngines=false,string normalEngine="fir")
 {
  using var decoded=await Decoder.OpenAsync(track.Path,token);var stream=decoded.Stream;var format=stream.WaveFormat;
  double end=track.EndSeconds??stream.TotalTime.TotalSeconds;
  stream.CurrentTime=TimeSpan.FromSeconds(Math.Clamp(track.StartSeconds+position,track.StartSeconds,Math.Max(track.StartSeconds,end-.1)));
  int count=(int)Math.Min(32*1024*1024,Math.Min(12,Math.Max(0,end-stream.CurrentTime.TotalSeconds))*format.AverageBytesPerSecond);count=count/format.BlockAlign*format.BlockAlign;
  var pcm=new byte[count];int total=0;while(total<count){token.ThrowIfCancellationRequested();int read=stream.Read(pcm,total,count-total);if(read==0)break;total+=read;}
  if(total!=count)Array.Resize(ref pcm,total);
  return await Task.Run(()=>{token.ThrowIfCancellationRequested();var left=Measure(pcm,format,a,compareEngines?"iir":normalEngine,compareEngines);token.ThrowIfCancellationRequested();var right=Measure(pcm,format,b,compareEngines?"fir":normalEngine,compareEngines);return Gains(left.rms,right.rms);},token);
 }
}

public sealed class EqComparisonWindow : StudioDialog
{
 readonly Preferences preferences;readonly Action changed;readonly Func<(Track? track,double position)> source;
 readonly ComboBox choiceA=new(),choiceB=new();readonly CheckBox match=new(){Content=Localizer.T("Выровнять уровень A/B")};readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,FontSize=11};
 readonly Button buttonA=new(){Content=Localizer.T("Слушать A")},buttonB=new(){Content=Localizer.T("Слушать B")};readonly Canvas graph=new(){Height=150,Background=new SolidColorBrush(Color.FromRgb(24,24,24)),ClipToBounds=true};
 readonly Dictionary<string,EqualizerPreset> choices;CancellationTokenSource? measurement;bool loading;string? matchedTrack;
 public EqComparisonWindow(Preferences p,Action changed,Func<(Track?,double)> source)
 {
  preferences=p;this.changed=changed;this.source=source;Library.NormalizeEqEngine(p);var c=p.Comparison;
  if(!c.Initialized){c.A=DeviceProfile.Snapshot(p).Copy();c.NameA=string.IsNullOrWhiteSpace(p.EqualizerPresetName)?"Текущие настройки":p.EqualizerPresetName;c.B=new();c.Initialized=true;}
  choices=PresetInventory.Available(p);choices[c.NameA]=c.A.Copy();choices[c.NameB]=c.B.Copy();
  Title=Localizer.T("Сравнение EQ — D’AIR Pro");Width=640;Height=515;MinWidth=540;MinHeight=495;
  var surface=new Border{Padding=new Thickness(25),Background=(Brush)FindResource("Bg")};var root=new StackPanel();surface.Child=root;Content=surface;root.Children.Add(new TextBlock{Text=Localizer.T("Сравнение EQ"),FontSize=25,Margin=new Thickness(0,0,0,16)});
  var row=new Grid();row.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});root.Children.Add(row);
  choiceA.ItemsSource=choices.Keys.ToList();choiceB.ItemsSource=choices.Keys.ToList();choiceA.Margin=new Thickness(0,0,8,0);choiceB.Margin=new Thickness(8,0,0,0);var sideA=new StackPanel();var sideB=new StackPanel();sideA.Children.Add(new TextBlock{Text="A",FontSize=11});sideA.Children.Add(choiceA);sideB.Children.Add(new TextBlock{Text="B",FontSize=11,Margin=new Thickness(8,0,0,0)});sideB.Children.Add(choiceB);row.Children.Add(sideA);Grid.SetColumn(sideB,1);row.Children.Add(sideB);
  loading=true;choiceA.SelectedItem=c.NameA;choiceB.SelectedItem=c.NameB;match.IsChecked=c.MatchLevel;loading=false;
  choiceA.SelectionChanged+=(_,_)=>Select("A");choiceB.SelectionChanged+=(_,_)=>Select("B");
  graph.Margin=new Thickness(0,10,0,8);root.Children.Add(graph);graph.SizeChanged+=(_,_)=>Draw();
  root.Children.Add(new TextBlock{Text=Localizer.T("20 Гц                                     1 кГц                                      20 кГц"),FontSize=10,Foreground=(Brush)FindResource("Muted")});
  var buttons=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,10)};root.Children.Add(buttons);buttonA.Padding=buttonB.Padding=new Thickness(22,9,22,9);buttonA.Margin=new Thickness(0,0,10,0);buttons.Children.Add(buttonA);buttons.Children.Add(buttonB);
  var capture=new Button{Content=Localizer.T("Текущие → A"),Padding=new Thickness(12,9,12,9),Margin=new Thickness(10,0,0,0)};buttons.Children.Add(capture);
  capture.Click+=(_,_)=>{c.A=DeviceProfile.Snapshot(p).Copy();c.NameA=string.IsNullOrWhiteSpace(p.EqualizerPresetName)?"Текущие настройки":p.EqualizerPresetName;choices[c.NameA]=c.A.Copy();loading=true;choiceA.ItemsSource=choices.Keys.ToList();choiceA.SelectedItem=c.NameA;loading=false;Invalidate();};
  buttonA.Click+=(_,_)=>Listen("A");buttonB.Click+=(_,_)=>Listen("B");
  root.Children.Add(match);root.Children.Add(status);
  match.Checked+=(_,_)=>{c.MatchLevel=true;Invalidate();};match.Unchecked+=(_,_)=>{c.MatchLevel=false;measurement?.Cancel();p.CompareGain=1;changed();status.Text=Localizer.T("Уровень пресетов без выравнивания.");};
  Closed+=(_,_)=>{measurement?.Cancel();measurement?.Dispose();};Draw();RefreshButtons();
  status.Text=Localizer.T("A и B переключают EQ текущего трека. Уровень оценивается по одному фрагменту записи.");
 }
 void Select(string slot)
 {if(loading)return;var name=(slot=="A"?choiceA:choiceB).SelectedItem as string;if(name is null)return;var c=preferences.Comparison;if(slot=="A"){c.NameA=name;c.A=choices[name].Copy();}else{c.NameB=name;c.B=choices[name].Copy();}Invalidate();}
 void Invalidate(){matchedTrack=null;var c=preferences.Comparison;c.GainA=c.GainB=1;preferences.CompareGain=1;Draw();if(c.Active.Length>0)c.Apply(preferences,c.Active);changed();if(c.MatchLevel)_=MeasureAsync();}
 void Listen(string slot){preferences.Comparison.Apply(preferences,slot);changed();RefreshButtons();if(preferences.Comparison.MatchLevel && matchedTrack!=source().track?.Identity)_=MeasureAsync();}
 void RefreshButtons(){buttonA.Background=(Brush)FindResource(preferences.Comparison.Active=="A"?"Line":"Panel");buttonB.Background=(Brush)FindResource(preferences.Comparison.Active=="B"?"Line":"Panel");}
 async Task MeasureAsync()
 {
  measurement?.Cancel();measurement?.Dispose();measurement=new();var token=measurement.Token;var (track,position)=source();if(track is null){status.Text=Localizer.T("Выбери трек для выравнивания уровня.");return;}var c=preferences.Comparison;var a=c.A.Copy();var b=c.B.Copy();bool compareEngines=false;status.Text=Localizer.T("Оцениваю уровень на одном фрагменте записи…");
  try
  {var gains=await ComparisonMeter.MatchAsync(track,position,a,b,token,compareEngines,preferences.EqualizerEngine);if(token.IsCancellationRequested)return;if(source().track?.Identity!=track.Identity){status.Text=Localizer.T("Трек сменился. Нажми A или B для нового сравнения.");return;}matchedTrack=track.Identity;c.GainA=gains.a;c.GainB=gains.b;if(c.Active.Length>0 && c.MatchLevel)c.Apply(preferences,c.Active);changed();status.Text=$"RMS фрагмента · A {20*Math.Log10(Math.Max(gains.a,1e-9)):0.0} дБ · B {20*Math.Log10(Math.Max(gains.b,1e-9)):0.0} дБ. Выравнивание только уменьшает уровень.";}
  catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested){App.Log(ex);status.Text=Localizer.T("Не удалось оценить уровень: ")+ex.Message;}}
 }
 void Draw()
 {
  graph.Children.Clear();double width=Math.Max(1,graph.ActualWidth),height=graph.Height;
  for(int i=0;i<5;i++){double y=i*height/4;graph.Children.Add(new Line{X1=0,Y1=y,X2=width,Y2=y,Stroke=new SolidColorBrush(Color.FromRgb(50,50,50))});}
  foreach(var (preset,color) in new[]{(preferences.Comparison.A,Color.FromRgb(223,192,148)),(preferences.Comparison.B,Color.FromRgb(175,175,175))})
  {var response=EqualizerResponse.Curve(preset,257);var line=new Polyline{Stroke=new SolidColorBrush(color),StrokeThickness=1.7};for(int i=0;i<=256;i++){double db=preset.Preamp+response[i];line.Points.Add(new(i*width/256,height/2-db/24*height/2));}graph.Children.Add(line);}
 }
}
