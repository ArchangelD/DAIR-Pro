using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
namespace DAIRPro;

// Optional only within the existing file-analysis pass. Never attached to an audio device.
internal sealed class CoverBassScan{
 readonly int channels,step;readonly long frames;readonly double hp,lp;readonly double[] sum,dc,l1,l2,power;readonly int[] count;int sub;
 internal CoverBassScan(int rate,int ch,long frames){channels=ch;this.frames=frames;step=Math.Max(1,rate/8000);
  hp=1-Math.Exp(-2*Math.PI*35*step/rate);lp=1-Math.Exp(-2*Math.PI*150*step/rate);
  sum=new double[ch];dc=new double[ch];l1=new double[ch];l2=new double[ch];int bins=Math.Clamp((int)Math.Min(32768,Math.Ceiling(frames/(double)rate*20)),1,32768);power=new double[bins];count=new int[bins];}
 internal void Sample(int ch,double value)=>sum[ch]+=value;
 internal void Frame(long frame){if(++sub<step&&frame+1<frames)return;double e=0;
  for(int c=0;c<channels;c++){double x=sum[c]/sub;sum[c]=0;dc[c]+=hp*(x-dc[c]);l1[c]+=lp*(x-dc[c]-l1[c]);l2[c]+=lp*(l1[c]-l2[c]);e+=l2[c]*l2[c];}
  int i=(int)Math.Min(power.Length-1,frame*(double)power.Length/frames);power[i]+=e/channels;count[i]++;sub=0;}
 internal float[] Finish()=>Enumerable.Range(0,count.Length).Select(i=>(float)Math.Clamp(Math.Sqrt(power[i]/Math.Max(1,count[i])),0,1)).ToArray();
}
public partial class MainWindow{
 Canvas? breathingHost;Border? breathingGlow;readonly ScaleTransform breatheScale=new(1,1);ImageSource? breathingArt;
 CancellationTokenSource? bassUpgrade;Track? requestedBass;float[]? readyBass;double breatheLast=-1;
 string? requestedBassPath;bool requestedBassMayDecode,bassPreviewVisible;
 bool FullCoverBreathingActive=>preferences.Theme=="breath"&&CoverFrame.IsVisible&&CoverImage.Source is not null;
 bool CanReadCoverBass=>!closing&&InterfaceMotion.Enabled(preferences)&&audio.IsPlaying&&!openingTrack&&current is not null&&ReferenceEquals(current,audio.ActiveTrack)&&ReferenceEquals(current,inspectorTrack);
 void SetBassPreviewVisible(bool visible)
 {
  if(bassPreviewVisible==visible)return;
  bassPreviewVisible=visible;
  if(!visible&&!FullCoverBreathingActive)CancelCoverBass();
 }
 double ReadCoverBreathingEnergy(bool fullTheme)
 {
  if(!ReferenceEquals(requestedBass,current))CancelCoverBass();
  if(!CanReadCoverBass)
  {
   if(bassUpgrade is not null)CancelCoverBass();
   return 0;
  }
  var bins=waveform?.Bass??readyBass;
  if(bins is not {Length:>0}&&current is Track track)
  {
   string? decoded=audio.AnalysisWavePath;
   if(requestedBass is null||requestedBassPath!=decoded||(fullTheme&&!requestedBassMayDecode))
   {
    CancelCoverBass();
    requestedBass=track;requestedBassPath=decoded;requestedBassMayDecode=fullTheme;
    bassUpgrade=new();
    _=UpgradeCoverBass(track,decoded,fullTheme,bassUpgrade);
   }
   return 0;
  }
  if(audio.Duration<=0)return 0;
  double pos=Math.Clamp(audio.Position/audio.Duration,0,1)*(bins!.Length-1);
  int i=(int)pos;double val=bins[i]+(bins[Math.Min(i+1,bins.Length-1)]-bins[i])*(pos-i);
  return Math.Clamp((Math.Log10(Math.Max(.0001,val))+2.7)/2.15,0,1);
 }
 // Called by existing main-window refresh/tick, no additional timer or work while the theme is off.
 internal void RefreshCoverBreathing(){
  bool enabled=preferences.Theme=="breath"&&!SystemParameters.HighContrast&&!closing;
  if(!enabled||CoverFrame?.Parent is not StackPanel||CoverImage.Source==null||!CoverFrame.IsVisible){
   if(!bassPreviewVisible)CancelCoverBass();if(breathingHost!=null)breathingHost.Visibility=Visibility.Collapsed;breatheLast=-1;return;}
  if(breathingHost==null){breathingHost=new Canvas{IsHitTestVisible=false,Focusable=false,ClipToBounds=false};Grid.SetRowSpan(breathingHost,MainContents.RowDefinitions.Count);
   breathingGlow=new Border{IsHitTestVisible=false,CacheMode=new BitmapCache(),RenderTransformOrigin=new Point(.5,.5),RenderTransform=breatheScale};breathingHost.Children.Add(breathingGlow);MainContents.Children.Insert(MainContents.Children.IndexOf(TitleBar),breathingHost);Closed+=(_,_)=>CancelCoverBass();}
  // Draw behind the interface, outside the inspector ScrollViewer that used to cut the halo straight.
  var origin=CoverFrame.TranslatePoint(new Point(),MainContents);
  var viewport=InspectorSurface.TranslatePoint(new Point(),MainContents);
  double shown=Math.Min(origin.Y+CoverFrame.ActualHeight,viewport.Y+InspectorSurface.ActualHeight)-Math.Max(origin.Y,viewport.Y);
  breathingHost.Opacity=Math.Clamp(shown/Math.Max(1,CoverFrame.ActualHeight),0,1);
  breathingHost.Visibility=Visibility.Visible;var glow=breathingGlow!;
  if(!ReferenceEquals(CoverImage.Source,breathingArt)){breathingArt=CoverImage.Source;glow.Background=CreateBreathingGlow(breathingArt as BitmapSource);breatheLast=-1;}
  double spread=Math.Clamp(CoverFrame.ActualWidth*.24,52,110);glow.Width=CoverFrame.ActualWidth+2*spread;glow.Height=CoverFrame.ActualHeight+2*spread;Canvas.SetLeft(glow,origin.X-spread);Canvas.SetTop(glow,origin.Y-spread);
  bool motion=CanReadCoverBass;
  double energy=ReadCoverBreathingEnergy(fullTheme:true);
  if(Math.Abs(energy-breatheLast)<.012)return;breatheLast=energy;
  void Set(Animatable target,DependencyProperty property,double value){if(!motion){target.BeginAnimation(property,null);target.SetValue(property,value);}else target.BeginAnimation(property,new DoubleAnimation(value,TimeSpan.FromMilliseconds(160)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});}
  Set(breatheScale,ScaleTransform.ScaleXProperty,BreathingCoverScale(energy));Set(breatheScale,ScaleTransform.ScaleYProperty,BreathingCoverScale(energy));
  if(!motion){glow.BeginAnimation(OpacityProperty,null);glow.Opacity=BreathingGlowOpacity(0);}else glow.BeginAnimation(OpacityProperty,new DoubleAnimation(BreathingGlowOpacity(energy),TimeSpan.FromMilliseconds(160)));
 }
 static double BreathingCoverScale(double energy)=>1+.046*energy;
 static double BreathingGlowOpacity(double energy)=>.31+.48*energy;
 static RadialGradientBrush CreateBreathingGlow(BitmapSource? cover){var c=DeepTint(cover);var tint=Color.FromRgb((byte)Math.Min(255,60+2*c.R),(byte)Math.Min(255,60+2*c.G),(byte)Math.Min(255,60+2*c.B));var brush=new RadialGradientBrush{Center=new Point(.5,.5),GradientOrigin=new Point(.5,.5),RadiusX=.5,RadiusY=.5,ColorInterpolationMode=ColorInterpolationMode.SRgbLinearInterpolation}; for(int k=0;k<=32;k++){double u=k/32.0,v=Math.Clamp((u-.42)/.58,0,1);byte a=(byte)Math.Round(255*(1-v*v*(3-2*v)));brush.GradientStops.Add(new GradientStop(Color.FromArgb(a,tint.R,tint.G,tint.B),u));}brush.Freeze();return brush;}
 void CancelCoverBass(){bassUpgrade?.Cancel();bassUpgrade?.Dispose();bassUpgrade=null;requestedBass=null;requestedBassPath=null;requestedBassMayDecode=false;readyBass=null;}
 async Task UpgradeCoverBass(Track track,string? decoded,bool mayDecode,CancellationTokenSource request)
 {
  var token=request.Token;
  try
  {
   var data=mayDecode?await WaveformAnalyzer.GetAsync(track,decoded,token,true):await WaveformAnalyzer.GetExistingBassAsync(track,decoded,token);
   if(!token.IsCancellationRequested&&ReferenceEquals(track,requestedBass))readyBass=data?.Bass;
  }
  catch(OperationCanceledException){}
  catch(Exception ex){System.Diagnostics.Debug.WriteLine("Cover bass analysis unavailable: "+ex.GetType().Name);}
  finally{if(ReferenceEquals(request,bassUpgrade)){bassUpgrade=null;request.Dispose();}}
 }
}