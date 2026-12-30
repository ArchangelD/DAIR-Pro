using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;

public sealed class EqualizerPreset
{
 public string Mode {get;set;}="graphic";
 public List<ParametricBand> ParametricBands {get;set;}=[];
 public double[] Bands {get;set;}=new double[18];
 public double Preamp {get;set;}
 public bool AutoHeadroom {get;set;}=true;
 public double StereoWidth {get;set;}=1;
 public string Source {get;set;}="";
 public string Description {get;set;}="";
 public EqualizerPreset Copy()=>new(){Mode=Mode=="parametric"?Mode:"graphic",ParametricBands=ParametricBand.Normalize(ParametricBands),Bands=Equalizer.Normalize(Bands),Preamp=Math.Clamp(double.IsFinite(Preamp)?Preamp:0,-20,0),AutoHeadroom=AutoHeadroom,StereoWidth=Equalizer.NormalizeWidth(StereoWidth),Source=Source??"",Description=Description??""};
}
public static class Equalizer
{
 public static readonly double[] Frequencies=[55,77,110,156,220,311,440,622,880,1250,1750,2500,3500,5000,7000,10000,14000,20000];
 public static double[] Normalize(double[]? bands)=>Enumerable.Range(0,18).Select(i=>bands is not null && i<bands.Length && double.IsFinite(bands[i])?Math.Clamp(bands[i],-20,20):0).ToArray();
 public static double NormalizeWidth(double width)=>Math.Clamp(double.IsFinite(width)?width:1,1,1.25);
 internal const string PopPrefix=BuildFlavor.Personal?"Pop · Q350 — ":"Pop · ";
 internal const string WidePrefix=BuildFlavor.Personal?"Объём · Q350 — ":"Объём · ";
 public static Dictionary<string,EqualizerPreset> BuiltIns()
 {
  var result=new Dictionary<string,EqualizerPreset>
  {
  ["Ровно"]=new(),
  // Listening starting points for Q350, not measured speaker/room correction.
  ["Pop · Q350 — драйв"]=new(){Bands=[2.4,2,1.2,0,-1,-1.2,-.8,-.4,-.2,.2,.6,1.1,1.2,1.1,1.3,1.5,1.2,.6]},
  ["Pop · Q350 — удар"]=new(){Bands=[.8,2.5,1.5,.2,-.8,-1,-.5,-.2,0,.3,.6,1,1.4,1.2,.8,.8,.5,0]},
  ["Pop · Q350 — вокал"]=new(){Bands=[2,1.5,.8,0,-.7,-.8,-.3,0,.4,.8,1.3,1.7,1,.3,.5,.7,.5,0]},
  ["Pop · Q350 — воздух"]=new(){Bands=[1.5,1.2,.5,-.3,-.8,-.8,-.4,-.2,0,.2,.5,.8,.8,.5,.8,1.5,2,1.5]},
  ["Pop · Q350 — меньше гула"]=new(){Bands=[.5,0,-1,-2,-2,-1.5,-.5,0,.2,.5,.8,1.1,1,.6,.8,1,.8,.3]},
  ["Pop · Q350 — foobar характер"]=new(){Bands=[2.5,2,1,-.3,-1.2,-1.5,-1.2,-1,-.4,.4,0,.3,1,.7,.9,1.5,1.8,1.8]},
  ["Мягкий бас"]=new(){Bands=[4,4,3,2,1,0,0,0,0,0,0,0,0,0,0,0,0,0]},
  ["Мягкие высокие"]=new(){Bands=[0,0,0,0,0,0,0,0,0,0,0,0,0,-1,-2,-3,-4,-4]},
  ["Вокал"]=new(){Bands=[-2,-2,-1,-1,0,0,1,2,3,3,3,2,1,0,-1,-1,-2,-2]},
  ["Рок"]=new(){Bands=[3,3,2,1,0,-1,-2,-2,-1,0,1,2,3,3,2,2,1,0]},
  ["Джаз"]=new(){Bands=[2,2,1,0,0,0,0,1,1,1,0,0,0,1,2,2,1,0]},
  ["Ночной"]=new(){Bands=[-4,-4,-3,-2,-1,0,0,1,2,2,1,0,-1,-2,-3,-4,-4,-4]}
  };
  foreach(var pair in result.Where(p=>p.Key.StartsWith("Pop · Q350 — ",StringComparison.Ordinal)).ToArray())
  {var wide=pair.Value.Copy();wide.StereoWidth=1.10;result[pair.Key.Replace("Pop · ","Объём · ")]=wide;}
  var scene=result["Pop · Q350 — драйв"].Copy();scene.StereoWidth=1.16;result["Объём · Q350 — сцена"]=scene;
  if(!BuildFlavor.Personal)
  {
   foreach(var pair in result.Where(p=>p.Key.Contains("Q350",StringComparison.Ordinal)).ToArray())
   {result.Remove(pair.Key);var neutral=pair.Key.Replace("Q350 — ","").Replace("foobar характер","мягкий акцент");result[neutral]=pair.Value;}
  }
  return result;
 }
 public static Dictionary<string,EqualizerPreset> Bundled()
 {
  var result=BuiltIns();foreach(var pair in SignaturePresets.All())result.Add(pair.Key,pair.Value);foreach(var pair in AuthorPresets.All())result.Add(pair.Key,pair.Value);var folder=Path.Combine(AppContext.BaseDirectory,"Presets","foobar2000");
  if(BuildFlavor.Personal && Directory.Exists(folder))foreach(var file in Directory.EnumerateFiles(folder,"*.json").OrderBy(Path.GetFileName,StringComparer.CurrentCultureIgnoreCase))
  {try{result["foobar · "+Path.GetFileNameWithoutExtension(file)]=Read(file);}catch(Exception ex){App.Log(ex);}}
  var autoEq=Path.Combine(AppContext.BaseDirectory,"Presets","AutoEq");
  if(BuildFlavor.Personal && Directory.Exists(autoEq))foreach(var file in Directory.EnumerateFiles(autoEq,"*ParametricEQ.txt").OrderBy(Path.GetFileName,StringComparer.CurrentCultureIgnoreCase))
  {try{var preset=AutoEqImport.Read(file);preset.Description=Localizer.Phrase("AutoEq · измерение oratory1990 · FiiO FT1. Отправная точка, зависит от посадки и предпочтений.","AutoEq · oratory1990 measurement · FiiO FT1. A starting point affected by fit and preference.");result["AutoEq · "+Path.GetFileNameWithoutExtension(file).Replace(" ParametricEQ","")]=preset;}catch(Exception ex){App.Log(ex);}}
  return result;
 }
 public static EqualizerPreset Read(string path)
 {
  if(Path.GetExtension(path).Equals(".txt",StringComparison.OrdinalIgnoreCase))return AutoEqImport.Read(path);
  if(Path.GetExtension(path).Equals(".feq",StringComparison.OrdinalIgnoreCase))
  {
   var lines=File.ReadAllLines(path).Where(s=>!string.IsNullOrWhiteSpace(s)).ToArray();
   if(lines.Length!=18)throw new InvalidDataException("FEQ должен содержать 18 чисел: по одному значению полосы в каждой строке.");
   var values=lines.Select(s=>double.Parse(s.Trim(),NumberStyles.Float,CultureInfo.InvariantCulture)).ToArray();
   if(values.Any(v=>!double.IsFinite(v)||v is < -20 or >20))throw new InvalidDataException("Значения FEQ должны быть в пределах −20…+20 дБ.");
   return new(){Bands=values,Source="foobar2000"};
  }
  return (JsonSerializer.Deserialize<EqualizerPreset>(File.ReadAllText(path))??throw new InvalidDataException("Пустой пресет.")).Copy();
 }
 public static void Write(string path,EqualizerPreset preset)
 {
  var normalized=preset.Copy();
  if(normalized.Mode=="parametric" && Path.GetExtension(path).Equals(".feq",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Параметрический EQ сохраняется в D’AIR Pro JSON. FEQ поддерживает только 18 фиксированных полос.");
  if(Path.GetExtension(path).Equals(".feq",StringComparison.OrdinalIgnoreCase))File.WriteAllLines(path,normalized.Bands.Select(v=>v.ToString("0.###",CultureInfo.InvariantCulture)));
  else File.WriteAllText(path,JsonSerializer.Serialize(normalized,new JsonSerializerOptions{WriteIndented=true}));
 }
}

// Double-precision peaking biquads; coefficients follow the RBJ/W3C Audio EQ Cookbook.
// https://www.w3.org/TR/audio-eq-cookbook/#peakingEQ
internal sealed class PeakFilter
{
 readonly double b0,b1,b2,a1,a2;readonly double[] z1,z2;
 public PeakFilter(int rate,int channels,double hz,double db,double q=1.4,string type="PK")
 {
  double a=Math.Pow(10,db/40),w=2*Math.PI*hz/rate,alpha=Math.Sin(w)/(2*q),cos=Math.Cos(w),den=1+alpha/a;
  if(type=="LSC")
  {
   double t=2*Math.Sqrt(a)*alpha;den=(a+1)+(a-1)*cos+t;
   b0=a*((a+1)-(a-1)*cos+t)/den;b1=2*a*((a-1)-(a+1)*cos)/den;b2=a*((a+1)-(a-1)*cos-t)/den;
   a1=-2*((a-1)+(a+1)*cos)/den;a2=((a+1)+(a-1)*cos-t)/den;
  }
  else if(type=="HSC")
  {
   double t=2*Math.Sqrt(a)*alpha;den=(a+1)-(a-1)*cos+t;
   b0=a*((a+1)+(a-1)*cos+t)/den;b1=-2*a*((a-1)+(a+1)*cos)/den;b2=a*((a+1)+(a-1)*cos-t)/den;
   a1=2*((a-1)-(a+1)*cos)/den;a2=((a+1)-(a-1)*cos-t)/den;
  }
  else if(type=="PK"){b0=(1+alpha*a)/den;b1=-2*cos/den;b2=(1-alpha*a)/den;a1=-2*cos/den;a2=(1-alpha/a)/den;}
  else throw new ArgumentException("Неизвестный тип фильтра: "+type);
  z1=new double[channels];z2=new double[channels];
 }
 public double Process(double value,int channel){double result=b0*value+z1[channel];z1[channel]=b1*value-a1*result+z2[channel];z2[channel]=b2*value-a2*result;return result;}
 public void Reset(){Array.Clear(z1);Array.Clear(z2);}
 public double Magnitude(double radians)
 {
  var z=Complex.FromPolarCoordinates(1,-radians);return ((b0+b1*z+b2*z*z)/(1+a1*z+a2*z*z)).Magnitude;
 }
}
// Boost existing side information above a gentle 180 Hz crossover. M remains unchanged.
// No synthetic reverb or inter-channel delay; mono sum is preserved before overall gain.
internal sealed class StereoExpander(int rate,double width)
{
 readonly double pole=Math.Exp(-2*Math.PI*180/rate),extra=width-1;double lowSide;
 // Conservative l-infinity gain bound of the side shelf, including its transient tail.
 public double GainBound=>1+2*pole*extra;
 public void Process(double[] frame)
 {
  double mid=(frame[0]+frame[1])*.5,side=(frame[0]-frame[1])*.5;
  lowSide=(1-pole)*side+pole*lowSide;side+=extra*(side-lowSide);
  frame[0]=mid+side;frame[1]=mid-side;
 }
 public void Reset()=>lowSide=0;
}
internal sealed class DspProvider : IWaveProvider,IDisposable
{
 readonly IWaveProvider source;readonly object gate=new(),configureGate=new(),inputGate=new();
 FirAlignedInput? firInput;float[] firBuffer=[];double[] firBands=new double[18];bool firTarget,keepPair,lastFirActive;double firMix;
 internal long FirBufferedFrames=>firInput?.BufferedFrames??0;
 internal Track? PresentedTrack{get;private set;}
 public void Dispose(){lock(inputGate){firInput?.Dispose();firInput=null;}}
readonly PcmQuantizer quantizer;readonly TruePeakMeter peakMeter;bool measureTruePeak;
 internal bool MeasureTruePeak {get{lock(gate)return measureTruePeak;}set{lock(gate){measureTruePeak=value;peakMeter.Reset();}}}
 internal double? TruePeakDb {get{lock(gate)return measureTruePeak && peakMeter.Peak>0?20*Math.Log10(peakMeter.Peak):null;}}
 int Metered(int read,byte[] buffer,int offset){if(measureTruePeak)peakMeter.Measure(buffer,offset,read,WaveFormat);return read;}
PeakFilter[] filters=[],previousFilters=[];double[] lastBands=new double[18];
 readonly double[] frameValues,previousValues;StereoExpander? stereo,previousStereo;
 bool initialized;int transitionRemaining,transitionFrames;double previousPreamp=1;
 int seekFadeRemaining,seekFadeFrames;
 readonly IReplayGainSource? replaySource;Track? replayTrack;double replayCurrent=1,replayTarget=1;int replayRemaining;
 string lastParametric="";double sleepGain=1;long sleepRemaining,sleepFrames;
 public bool SleepFadeComplete {get{lock(gate)return sleepGain==0;}}
 public void BeginSleepFade(double seconds){lock(gate){sleepFrames=sleepRemaining=Math.Max(1,(long)(WaveFormat.SampleRate*seconds));sleepGain=1;}}
 public void CancelSleepFade(){lock(gate){sleepFrames=sleepRemaining=0;sleepGain=1;}}
 bool lastEnabled,lastAuto=true;double lastPreamp,lastWidth=1;double targetVolume=1,currentVolume=1,preampGain=1;int rampRemaining;
 public WaveFormat WaveFormat=>source.WaveFormat;
 public double HeadroomDb {get;private set;}
 public long ClippedSamples {get;private set;}
 long lastClipTimestamp;
 public bool RecentClipping {get{long stamp=System.Threading.Interlocked.Read(ref lastClipTimestamp);return stamp!=0 && System.Diagnostics.Stopwatch.GetElapsedTime(stamp).TotalSeconds<3;}}
 double balanceCurrent,balanceTarget;int balanceRemaining;
 public DspProvider(IWaveProvider source,Preferences preferences){this.source=source;quantizer=new(source.WaveFormat.Channels);peakMeter=new(source.WaveFormat.Channels);replaySource=source as IReplayGainSource;if(replaySource is not null){var first=replaySource.CurrentGain;replayTrack=first.Track;replayCurrent=replayTarget=first.Gain;}frameValues=new double[source.WaveFormat.Channels];previousValues=new double[source.WaveFormat.Channels];Configure(preferences);currentVolume=targetVolume;rampRemaining=0;balanceCurrent=balanceTarget;balanceRemaining=0;initialized=true;}
 public void Configure(Preferences preferences)=>ConfigureCore(preferences,false);
 // UI updates can arrive while a render callback is blocked in source.Read.
 // Do not wait on its input lock; the player retries the latest request on Poll.
 internal bool TryConfigure(Preferences preferences)=>ConfigureCore(preferences,true);
 bool ConfigureCore(Preferences preferences,bool nonblocking)
 {
  if(nonblocking){if(!Monitor.TryEnter(configureGate))return false;}else Monitor.Enter(configureGate);
  try
  {
   double balance=WaveFormat.Channels==2?ChannelBalanceControl.Normalize(preferences.ChannelBalance):0;
   double volume=Math.Clamp(double.IsFinite(preferences.Volume)?preferences.Volume:1,0,1)*Math.Clamp(double.IsFinite(preferences.CompareGain)?preferences.CompareGain:1,0,1);

   var bands=Equalizer.Normalize(preferences.EqualizerBands);double preamp=Math.Clamp(double.IsFinite(preferences.EqualizerPreamp)?preferences.EqualizerPreamp:0,-20,0);
   var parametric=ParametricBand.Normalize(preferences.ParametricBands);string signature=preferences.EqualizerMode=="parametric"?JsonSerializer.Serialize(parametric):"";
   double width=preferences.EqualizerEnabled && WaveFormat.Channels==2?Equalizer.NormalizeWidth(preferences.EqualizerStereoWidth):1;
   bool enabled=preferences.EqualizerEnabled,auto=preferences.AutoHeadroom,parametricMode=preferences.EqualizerMode=="parametric";
   // A truly flat graphic EQ is dry. Avoid FIR float conversion and final dither
   // at unity; a deliberate A/B comparison can still keep the aligned raw pair.
   bool graphicHasGain=bands.Any(db=>Math.Abs(db)>1e-10);
   bool wantFir=enabled && !parametricMode && graphicHasGain && preferences.EqualizerEngine=="fir";bool wantPair=wantFir || enabled && !parametricMode && preferences.CompareEngines;
   if(wantPair || firInput is not null)
   {
    if(nonblocking){if(!Monitor.TryEnter(inputGate))return false;}else Monitor.Enter(inputGate);
    try{if(wantPair && firInput is null){firInput=new FirAlignedInput(source,bands);firBands=(double[])bands.Clone();}else if(firInput is not null && !firBands.SequenceEqual(bands)){firInput.Reconfigure(bands);firBands=(double[])bands.Clone();}lock(gate){firTarget=wantFir;keepPair=wantPair;if(!initialized)firMix=wantFir?1:0;}}
    finally{Monitor.Exit(inputGate);}
   }
   bool changed=lastFirActive!=(firInput is not null) || lastEnabled!=enabled || lastAuto!=auto || lastPreamp!=preamp || lastWidth!=width || !lastBands.SequenceEqual(bands) || lastParametric!=signature;
   PeakFilter[] prepared=[];StereoExpander? preparedStereo=null;double headroom=0;
   if(changed)
   {
   preparedStereo=width>1?new StereoExpander(WaveFormat.SampleRate,width):null;
   prepared=enabled?parametricMode?parametric.Where(b=>b.Enabled && Math.Abs(b.Gain)>1e-10 && b.Frequency<WaveFormat.SampleRate*.499).Select(b=>new PeakFilter(WaveFormat.SampleRate,WaveFormat.Channels,b.Frequency,b.Gain,b.Q,b.Type)).ToArray():bands.Select((db,i)=>(db,i)).Where(x=>Math.Abs(x.db)>1e-10 && Equalizer.Frequencies[x.i]<WaveFormat.SampleRate*.499).Select(x=>new PeakFilter(WaveFormat.SampleRate,WaveFormat.Channels,Equalizer.Frequencies[x.i],x.db)).ToArray():[];
   if(enabled && auto && prepared.Length>0)
   {
    double peak=1;
    foreach(double hz in Enumerable.Range(0,4097).Select(i=>Math.Exp(Math.Log(10)+i/4096d*Math.Log(WaveFormat.SampleRate*.499/10))).Concat((parametricMode?parametric.Where(b=>b.Enabled).Select(b=>b.Frequency):Equalizer.Frequencies).Where(h=>h<WaveFormat.SampleRate*.499)))
    {double magnitude=1;foreach(var filter in prepared)magnitude*=filter.Magnitude(2*Math.PI*hz/WaveFormat.SampleRate);peak=Math.Max(peak,magnitude);}
    headroom=-Math.Max(0,20*Math.Log10(peak));
    if(!parametricMode && firInput is not null)headroom=Math.Min(headroom,-Math.Max(0,bands.Max()+.1));
   }
   if(enabled && auto && preparedStereo is not null)headroom-=20*Math.Log10(preparedStereo.GainBound);
   }
   // The render callback shares only the publication lock, never the coefficient/headroom calculation.
   lock(gate)
   {
    if(balance!=balanceTarget){balanceTarget=balance;balanceRemaining=Math.Max(1,WaveFormat.SampleRate/50);}
    if(volume!=targetVolume){targetVolume=volume;rampRemaining=Math.Max(1,WaveFormat.SampleRate/50);}
    if(!changed)return true;
    lastFirActive=firInput is not null;lastParametric=signature;lastBands=bands;lastEnabled=enabled;lastAuto=auto;lastPreamp=preamp;lastWidth=width;
    previousFilters=filters;previousPreamp=preampGain;previousStereo=stereo;
    filters=prepared;stereo=preparedStereo;HeadroomDb=headroom;
   preampGain=lastEnabled?Math.Pow(10,(preamp+HeadroomDb)/20):1;peakMeter.Reset();ClippedSamples=0;System.Threading.Interlocked.Exchange(ref lastClipTimestamp,0);
   if(initialized){transitionFrames=Math.Max(1,WaveFormat.SampleRate/50);transitionRemaining=transitionFrames;}
   }
  }
  finally{Monitor.Exit(configureGate);}
  return true;
 }
 public void Reset(){lock(inputGate){if(firInput is not null){if(keepPair)firInput.Reset(firBands);else{firInput.Dispose();firInput=null;firMix=0;}}}lock(gate){peakMeter.Reset();foreach(var filter in filters)filter.Reset();foreach(var filter in previousFilters)filter.Reset();stereo?.Reset();previousStereo?.Reset();transitionRemaining=0;seekFadeRemaining=0;ClippedSamples=0;System.Threading.Interlocked.Exchange(ref lastClipTimestamp,0);}}
 // Only the first 8 ms after a discontinuous seek are attenuated. Normal unity playback stays byte-exact.
 public void FadeInAfterSeek(){lock(gate)seekFadeRemaining=seekFadeFrames=Math.Max(2,(int)Math.Round(WaveFormat.SampleRate*.008));}
 public int Read(byte[] buffer,int offset,int count)
 {
  // Disk/decoder latency must not hold the processing/settings lock.
  // The output serializes render calls; this lock protects DSP state only.
  lock(inputGate){
  int read;var activeFir=firInput;
  if(activeFir is null)read=source.Read(buffer,offset,count);else{int samples=count/WaveFormat.BlockAlign*WaveFormat.Channels;if(firBuffer.Length<samples)firBuffer=new float[samples];read=activeFir.Read(buffer,offset,count,firBuffer);}
  lock(gate)
  {
   var replaySpans=activeFir is null?replaySource?.GainSpans:activeFir.GainSpans;int replayIndex=0;if(read>0 && replaySpans?.Count>0)PresentedTrack=replaySpans[^1].Track;
   var replayFallback=replaySource?.CurrentGain??new ReplayGainSpan(0,null,1);
   bool unityReplay=replaySpans?.Count>0?replaySpans.All(s=>s.Gain==1):replayFallback.Gain==1;
   // True byte bypass: no conversion, arithmetic, dither or gain at unity with EQ off/flat.
   if(!firTarget && firMix==0 && balanceCurrent==0 && balanceTarget==0 && balanceRemaining==0 && sleepGain==1 && sleepRemaining==0 && unityReplay && replayCurrent==1 && replayRemaining==0 && filters.Length==0 && stereo is null && preampGain==1 && currentVolume==1 && targetVolume==1 && transitionRemaining==0 && seekFadeRemaining==0)return Metered(read,buffer,offset);
   long clipsBefore=ClippedSamples;
   int bytes=WaveFormat.BitsPerSample/8,channels=WaveFormat.Channels,frameSize=bytes*channels;
   for(int frame=offset;frame+frameSize<=offset+read;frame+=frameSize)
   {
    int frameIndex=(frame-offset)/frameSize;
    if(replaySpans is not null)while(replayIndex+1<replaySpans.Count && frameIndex>=replaySpans[replayIndex].EndFrame)replayIndex++;
    var replay=replaySpans?.Count>0?replaySpans[replayIndex]:replayFallback;
    if(!ReferenceEquals(replayTrack,replay.Track)){replayTrack=replay.Track;replayCurrent=replayTarget=replay.Gain;replayRemaining=0;}
    else if(replayTarget!=replay.Gain){replayTarget=replay.Gain;replayRemaining=Math.Max(1,WaveFormat.SampleRate/50);}
    if(replayRemaining>0){replayCurrent+=(replayTarget-replayCurrent)/replayRemaining;replayRemaining--;}else replayCurrent=replayTarget;
    if(!firTarget && firMix==0 && balanceCurrent==0 && balanceTarget==0 && balanceRemaining==0 && sleepGain==1 && sleepRemaining==0 && unityReplay && replayCurrent==1 && replayRemaining==0 && seekFadeRemaining==0 && filters.Length==0 && stereo is null && preampGain==1 && currentVolume==1 && targetVolume==1 && transitionRemaining==0)break;
    if(sleepRemaining>0){sleepGain=.5+.5*Math.Cos(Math.PI*(sleepFrames-sleepRemaining+1)/sleepFrames);sleepRemaining--;}
    if(balanceRemaining>0){balanceCurrent+=(balanceTarget-balanceCurrent)/balanceRemaining;balanceRemaining--;}else balanceCurrent=balanceTarget;
    if(rampRemaining>0){currentVolume+=(targetVolume-currentVolume)/rampRemaining;--rampRemaining;}else currentVolume=targetVolume;
    if(firTarget && firMix<1)firMix=Math.Min(1,firMix+1d/Math.Max(1,WaveFormat.SampleRate/20));
    else if(!firTarget && firMix>0)firMix=Math.Max(0,firMix-1d/Math.Max(1,WaveFormat.SampleRate/20));
    double blend=transitionRemaining>0?1-transitionRemaining/(double)transitionFrames:1;
    double seekGain=seekFadeRemaining>0?(.5-.5*Math.Cos(Math.PI*(seekFadeFrames-seekFadeRemaining)/(seekFadeFrames-1d))):1;
    for(int channel=0;channel<channels;channel++)
    {
     double input=Decode(buffer.AsSpan(frame+channel*bytes,bytes),WaveFormat),value=input;
     foreach(var filter in filters)value=filter.Process(value,channel);
     if(activeFir is not null && firMix>0)value+=(firBuffer[frameIndex*channels+channel]-value)*firMix;
     frameValues[channel]=value;
     if(transitionRemaining>0){double before=input;foreach(var filter in previousFilters)before=filter.Process(before,channel);if(activeFir is not null && firMix>0)before+=(firBuffer[frameIndex*channels+channel]-before)*firMix;previousValues[channel]=before;}
    }
    stereo?.Process(frameValues);if(transitionRemaining>0)previousStereo?.Process(previousValues);
    for(int channel=0;channel<channels;channel++)
    {
     var sample=buffer.AsSpan(frame+channel*bytes,bytes);double value=frameValues[channel]*preampGain;
     if(transitionRemaining>0)value=previousValues[channel]*previousPreamp*(1-blend)+value*blend;
     value*=currentVolume*seekGain*replayCurrent*sleepGain;if(channels==2)value*=channel==0?1-Math.Max(0,balanceCurrent):1+Math.Min(0,balanceCurrent);if(!double.IsFinite(value))value=0;
     if(value is >1 or < -1)ClippedSamples++;
     quantizer.Encode(sample,WaveFormat,Math.Clamp(value,-1,1),channel);
    }
    if(transitionRemaining>0)--transitionRemaining;
    if(seekFadeRemaining>0)--seekFadeRemaining;
   }
   if(ClippedSamples>clipsBefore)System.Threading.Interlocked.Exchange(ref lastClipTimestamp,System.Diagnostics.Stopwatch.GetTimestamp());
   return Metered(read,buffer,offset);
  }
  }
 }
 internal static double Decode(ReadOnlySpan<byte> sample,WaveFormat format)
 {
  if(format.Encoding==WaveFormatEncoding.IeeeFloat)return format.BitsPerSample==32?BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(sample)):BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(sample));
  return format.BitsPerSample switch{8=>(sample[0]-128)/128d,16=>BinaryPrimitives.ReadInt16LittleEndian(sample)/32768d,24=>((sample[0]|sample[1]<<8|sample[2]<<16)<<8>>8)/8388608d,32=>BinaryPrimitives.ReadInt32LittleEndian(sample)/2147483648d,_=>throw new NotSupportedException("Не поддерживается разрядность DSP.")};
 }
 internal static void Encode(Span<byte> sample,WaveFormat format,double value)
 {
  if(format.Encoding==WaveFormatEncoding.IeeeFloat){if(format.BitsPerSample==32)BinaryPrimitives.WriteInt32LittleEndian(sample,BitConverter.SingleToInt32Bits((float)value));else BinaryPrimitives.WriteInt64LittleEndian(sample,BitConverter.DoubleToInt64Bits(value));return;}
  double scale=Math.Pow(2,format.BitsPerSample-1);long integer=(long)Math.Clamp(Math.Round(value*scale,MidpointRounding.ToEven),-scale,scale-1);
  switch(format.BitsPerSample){case 8:sample[0]=(byte)(integer+128);break;case 16:BinaryPrimitives.WriteInt16LittleEndian(sample,(short)integer);break;case 24:sample[0]=(byte)integer;sample[1]=(byte)(integer>>8);sample[2]=(byte)(integer>>16);break;case 32:BinaryPrimitives.WriteInt32LittleEndian(sample,(int)integer);break;}
 }
}

