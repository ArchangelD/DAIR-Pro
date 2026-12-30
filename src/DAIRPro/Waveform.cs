using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using NAudio.Wave;

namespace DAIRPro;

public sealed record WaveformData(float[] Peaks,float[] Rms,float[]? Bass=null);
internal static class WaveformAnalyzer
{
 const int Bins=2048;

 internal static string Key(Track track)
 {
  var info=new FileInfo(track.Path);
  string text=$"wave-v1|{info.FullName.ToUpperInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{track.StartSeconds:R}|{track.EndSeconds:R}";
  return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
 }
 internal static WaveformData Scan(WaveStream stream,Track track,CancellationToken token,bool requireBass=false)
 {
  var format=stream.WaveFormat;int channels=format.Channels;
  long total=stream.Length/format.BlockAlign;
  long start=Math.Clamp((long)Math.Round(track.StartSeconds*format.SampleRate),0,total);
  long end=track.EndSeconds is double stop?Math.Clamp((long)Math.Round(stop*format.SampleRate),start,total):total;
  long frames=end-start;
  if(frames<=0)return new(new float[Bins],new float[Bins]);
  stream.Position=start*format.BlockAlign;var samples=stream.ToSampleProvider();
  var bass=requireBass?new CoverBassScan(format.SampleRate,channels,frames):null;
  var peak=new float[Bins];var squares=new double[Bins];var counts=new long[Bins];
  var buffer=new float[8192*channels];long frame=0;
  while(frame<frames)
  {
   MediaWork.Checkpoint(token);
   int count=samples.Read(buffer,0,(int)Math.Min(buffer.Length,(frames-frame)*channels));if(count==0)break;
   for(int i=0;i+channels<=count;i+=channels,frame++)
   {
    int bin=(int)Math.Min(Bins-1,frame*Bins/frames);double energy=0;float maximum=0;
    for(int channel=0;channel<channels;channel++){float value=buffer[i+channel];if(!float.IsFinite(value))value=0;value=Math.Clamp(value,-1,1);maximum=Math.Max(maximum,Math.Abs(value));energy+=value*value;bass?.Sample(channel,value);}
    bass?.Frame(frame);peak[bin]=Math.Max(peak[bin],maximum);squares[bin]+=energy/channels;counts[bin]++;
   }
  }
  return new(peak,Enumerable.Range(0,Bins).Select(i=>counts[i]==0?0:(float)Math.Sqrt(squares[i]/counts[i])).ToArray(),bass?.Finish());
 }
 internal static async Task<WaveformData> GetAsync(Track track,string? reusableWave,CancellationToken token,bool requireBass=false)=>
  (await AnalyzeAsync(track,reusableWave,token,requireBass,false))!;
 internal static Task<WaveformData?> GetExistingBassAsync(Track track,string? reusableWave,CancellationToken token)=>
  AnalyzeAsync(track,reusableWave,token,true,true);
 static async Task<WaveformData?> AnalyzeAsync(Track track,string? reusableWave,CancellationToken token,bool requireBass,bool existingAudioOnly)
 {
  using var analysis=await MediaWork.AnalysisAsync(token);
  try
  {
   return await Task.Run(async()=>
   {
    string folder=Path.Combine(App.DataDirectory,"Cache","Waveforms");Directory.CreateDirectory(folder);
    string path=Path.Combine(folder,Key(track)+".json");using var pin=CacheMaintenance.Pin(path);
    if(File.Exists(path))
    {
     try{var data=JsonSerializer.Deserialize<WaveformData>(File.ReadAllText(path));if(Valid(data)&&(!requireBass||data!.Bass is {Length:>0})){CacheMaintenance.Touch(path);return data!;}}catch(IOException){}catch(JsonException){}
    }
    token.ThrowIfCancellationRequested();WaveformData result;
    if(reusableWave is not null && File.Exists(reusableWave))
    {
     // Independent read handle: neither the playback cursor nor its DSP is touched.
     using var file=new FileStream(reusableWave,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
     using var reader=new WaveFileReader(file);result=Scan(reader,track,token,requireBass);
    }
    else if(existingAudioOnly)
    {
     if(!Path.GetExtension(track.Path).Equals(".wav",StringComparison.OrdinalIgnoreCase))return null;
     using var reader=new WaveFileReader(track.Path);result=Scan(reader,track,token,requireBass);
    }
    else{using var decoded=await Decoder.OpenAsync(track.Path,token);result=Scan(decoded.Stream,track,token,requireBass);}
    token.ThrowIfCancellationRequested();
    try{File.WriteAllText(path,JsonSerializer.Serialize(result));}catch(IOException){}catch(UnauthorizedAccessException){}
    return result;
   },token);
  }
  finally{CacheMaintenance.Schedule();}
 }
 static bool Valid(WaveformData? data)=>data is not null && data.Peaks.Length==Bins && data.Rms.Length==Bins && data.Peaks.Concat(data.Rms).All(v=>float.IsFinite(v) && v>=0 && v<=1);
}

public sealed partial class WaveformPresenter : FrameworkElement
{
 WaveformData? geometryData;double geometryWidth=-1,geometryHeight=-1;Geometry? waveformGeometry;
 internal int GeometryBuilds{get;private set;}
 public static readonly DependencyProperty DataProperty=DependencyProperty.Register(nameof(Data),typeof(WaveformData),typeof(WaveformPresenter),new FrameworkPropertyMetadata(null,FrameworkPropertyMetadataOptions.AffectsRender));
 public static readonly DependencyProperty PositionProperty=DependencyProperty.Register(nameof(Position),typeof(double),typeof(WaveformPresenter),new FrameworkPropertyMetadata(0d,PositionChanged));
 public static readonly DependencyProperty DurationProperty=DependencyProperty.Register(nameof(Duration),typeof(double),typeof(WaveformPresenter),new FrameworkPropertyMetadata(1d,FrameworkPropertyMetadataOptions.AffectsRender));
 public static readonly DependencyProperty AccentProperty=DependencyProperty.Register(nameof(Accent),typeof(Brush),typeof(WaveformPresenter),new FrameworkPropertyMetadata(Brushes.Silver,FrameworkPropertyMetadataOptions.AffectsRender));
 public static readonly DependencyProperty SegmentStartProperty=DependencyProperty.Register(nameof(SegmentStart),typeof(double),typeof(WaveformPresenter),new FrameworkPropertyMetadata(double.NaN,FrameworkPropertyMetadataOptions.AffectsRender));
 public static readonly DependencyProperty SegmentEndProperty=DependencyProperty.Register(nameof(SegmentEnd),typeof(double),typeof(WaveformPresenter),new FrameworkPropertyMetadata(double.NaN,FrameworkPropertyMetadataOptions.AffectsRender));
 public double SegmentStart{get=>(double)GetValue(SegmentStartProperty);set=>SetValue(SegmentStartProperty,value);}
 public double SegmentEnd{get=>(double)GetValue(SegmentEndProperty);set=>SetValue(SegmentEndProperty,value);}
 public WaveformData? Data{get=>(WaveformData?)GetValue(DataProperty);set=>SetValue(DataProperty,value);}
 public double Position{get=>(double)GetValue(PositionProperty);set=>SetValue(PositionProperty,value);}
 public double Duration{get=>(double)GetValue(DurationProperty);set=>SetValue(DurationProperty,value);}
 public Brush Accent{get=>(Brush)GetValue(AccentProperty);set=>SetValue(AccentProperty,value);}
 public static readonly DependencyProperty DisplayPositionProperty=DependencyProperty.Register(nameof(DisplayPosition),typeof(double),typeof(WaveformPresenter),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
 public double DisplayPosition{get=>(double)GetValue(DisplayPositionProperty);set=>SetValue(DisplayPositionProperty,value);}
 bool smoothMotion;
 internal bool SmoothMotion{get=>smoothMotion;set{smoothMotion=value;if(!value){BeginAnimation(DisplayPositionProperty,null);DisplayPosition=Position;}}}
 static void PositionChanged(DependencyObject d,DependencyPropertyChangedEventArgs e)
 {
  var view=(WaveformPresenter)d;double next=(double)e.NewValue,old=view.DisplayPosition;
  bool animate=view.SmoothMotion && view.IsVisible && next>=old && next-old<1 &&
   view.TemplatedParent is Slider {IsMouseCaptureWithin:false,IsKeyboardFocusWithin:false};
  view.BeginAnimation(DisplayPositionProperty,null);view.DisplayPosition=next;
  if(animate)view.BeginAnimation(DisplayPositionProperty,new DoubleAnimation(old,next,TimeSpan.FromMilliseconds(200)){FillBehavior=FillBehavior.Stop});
 }
 protected override void OnRender(DrawingContext dc)
 {
  if(HaloComet){DrawComet(dc);return;}
  double width=Math.Max(0,ActualWidth-12),left=6,mid=ActualHeight/2;
  if(Data is null){dc.DrawLine(new Pen(Brushes.DimGray,1),new(left,mid),new(left+width,mid));dc.DrawLine(new Pen(Accent,1.5),new(left,mid),new(left+width*Math.Clamp(Duration>0?DisplayPosition/Duration:0,0,1),mid));DrawPlayhead(dc,left,width,mid);DrawSegment(dc,left,width);return;}
  if(!ReferenceEquals(geometryData,Data) || geometryWidth!=ActualWidth || geometryHeight!=ActualHeight)
  {
   var geometry=new GeometryGroup();int count=Math.Max(1,(int)(width/3));double normal=Math.Max(.02,Data.Peaks.DefaultIfEmpty().Max());
   for(int bar=0;bar<count;bar++)
   {
    int start=bar*Data.Peaks.Length/count,end=Math.Max(start+1,(bar+1)*Data.Peaks.Length/count);float value=0;
    for(int i=start;i<Math.Min(end,Data.Peaks.Length);i++)value=Math.Max(value,Data.Peaks[i]);
    double height=Math.Max(.7,Math.Pow(value/normal,.65)*ActualHeight/2),x=left+(bar+.5)*width/count;
    geometry.Children.Add(new RectangleGeometry(new Rect(x-.8,mid-height,1.6,height*2),.6,.6));
   }
   geometry.Freeze();waveformGeometry=geometry;geometryData=Data;geometryWidth=ActualWidth;geometryHeight=ActualHeight;GeometryBuilds++;
  }
  dc.DrawGeometry(Brushes.DimGray,null,waveformGeometry);
  dc.PushClip(new RectangleGeometry(new Rect(left,0,width*Math.Clamp(Duration>0?DisplayPosition/Duration:0,0,1),ActualHeight)));dc.DrawGeometry(Accent,null,waveformGeometry);dc.Pop();
  DrawPlayhead(dc,left,width,mid);DrawSegment(dc,left,width);
 }
 void DrawPlayhead(DrawingContext dc,double left,double width,double mid)
 {
  if(Duration<=1 || DisplayPosition<=0 || SystemParameters.HighContrast)return;
  double x=left+width*Math.Clamp(DisplayPosition/Duration,0,1);
  var color=(Accent as SolidColorBrush)?.Color??Color.FromRgb(202,212,228);
  var glow=new RadialGradientBrush(Color.FromArgb(85,color.R,color.G,color.B),Color.FromArgb(0,color.R,color.G,color.B));glow.Freeze();
  dc.DrawEllipse(glow,null,new Point(x,mid),12,Math.Min(9,mid));
  dc.DrawLine(new Pen(Accent,1.2),new Point(x,mid-5),new Point(x,mid+5));
 }
 void DrawSegment(DrawingContext dc,double left,double width)
 {
  if(!double.IsFinite(SegmentStart) || !double.IsFinite(SegmentEnd) || Duration<=0 || SegmentEnd<=SegmentStart)return;
  double from=left+width*Math.Clamp(SegmentStart/Duration,0,1),to=left+width*Math.Clamp(SegmentEnd/Duration,0,1);var tint=Accent.CloneCurrentValue();tint.Opacity*=.12;tint.Freeze();
  dc.DrawRectangle(tint,null,new Rect(from,0,to-from,ActualHeight));var pen=new Pen(Accent,1);dc.DrawLine(pen,new(from,0),new(from,ActualHeight));dc.DrawLine(pen,new(to,0),new(to,ActualHeight));
 }
}
