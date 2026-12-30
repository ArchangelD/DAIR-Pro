using System.IO;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;
internal static class StereoTests
{
 sealed class MemoryProvider(byte[] data,WaveFormat format):IWaveProvider
 {
  public int Position {get;set;}
  public WaveFormat WaveFormat=>format;
  public int Read(byte[] buffer,int offset,int count){int read=Math.Min(count,data.Length-Position);Array.Copy(data,Position,buffer,offset,read);Position+=read;return read;}
 }
 static byte[] Process(byte[] data,WaveFormat format,Preferences preferences,out DspProvider processor)
 {
  processor=new(new MemoryProvider(data,format),preferences);var result=new byte[data.Length];int total=0;
  while(total<result.Length){int read=processor.Read(result,total,Math.Min(format.BlockAlign*257,result.Length-total));if(read==0)throw new Exception("Stereo changed PCM length");total+=read;}
  return result;
 }
 static void Assert(bool condition,string message){if(!condition)throw new Exception(message);}
 static bool WithinQuantization(byte[] a,byte[] b,WaveFormat f)
 {
  int bytes=f.BitsPerSample/8;double tolerance=f.Encoding==WaveFormatEncoding.IeeeFloat?0:2/Math.Pow(2,f.BitsPerSample-1);
  for(int i=0;i<a.Length;i+=bytes)if(Math.Abs(DspProvider.Decode(a.AsSpan(i,bytes),f)-DspProvider.Decode(b.AsSpan(i,bytes),f))>tolerance)return false;
  return true;
 }
 static void VerifyFlatFirBypass(string directory)
 {
  var rows=new List<object>();
  foreach(int rate in new[]{44100,48000,96000,192000})
  foreach(int channels in new[]{1,2,6})
  foreach(var format in new[]{new WaveFormat(rate,16,channels),new WaveFormat(rate,24,channels),new WaveFormat(rate,32,channels),WaveFormat.CreateIeeeFloatWaveFormat(rate,channels)})
  {
   int frames=257*3+13,bytes=format.BitsPerSample/8;var raw=new byte[frames*format.BlockAlign];
   for(int f=0;f<frames;f++)for(int c=0;c<channels;c++)DspProvider.Encode(raw.AsSpan(f*format.BlockAlign+c*bytes,bytes),format,.2*Math.Sin(2*Math.PI*(170+c*161)*f/rate));
   foreach(string engine in new[]{"fir","iir"})foreach(double width in new[]{0d,1d})
   {
    var p=new Preferences{EqualizerEnabled=true,EqualizerEngine=engine,EqualizerStereoWidth=width,Volume=1};
    byte[] actual=Process(raw,format,p,out var processor);using(processor)
    {
     Assert(actual.SequenceEqual(raw),$"Flat unity must preserve every PCM byte: {rate}/{channels}/{format.BitsPerSample}/{engine}/{width}");
     Assert(processor.FirBufferedFrames==0&&processor.HeadroomDb==0,$"Flat unity must have no read-ahead or headroom: {rate}/{channels}/{engine}/{width}");
    }
   }
   var compare=new Preferences{EqualizerEnabled=true,EqualizerEngine="fir",CompareEngines=true,Volume=1};
   var dry=Process(raw,format,compare,out var cmp);using(cmp)Assert(dry.SequenceEqual(raw),"Flat A/B alignment preserves dry PCM"); 
   var off=new Preferences{EqualizerEnabled=false,EqualizerEngine="fir",EqualizerStereoWidth=1.25,Volume=1};
   var noEq=Process(raw,format,off,out var disabled);using(disabled)Assert(noEq.SequenceEqual(raw),"EQ master off bypass unchanged");
   if(channels==2)
   {
    var widened=Process(raw,format,new(){EqualizerEnabled=true,EqualizerEngine="fir",EqualizerStereoWidth=1.25,AutoHeadroom=false},out var stereoDsp);
    using(stereoDsp)Assert(!widened.SequenceEqual(raw)&&widened.Length==raw.Length&&stereoDsp.FirBufferedFrames==0,"Width 125% with flat FIR must remain active without convolution");
   }
   var attenuated=Process(raw,format,new(){EqualizerEnabled=true,EqualizerEngine="fir",EqualizerPreamp=-6,Volume=1,AutoHeadroom=false},out var preampDsp);
   using(preampDsp)Assert(!attenuated.SequenceEqual(raw)&&attenuated.Length==raw.Length&&preampDsp.FirBufferedFrames==0,"Nonunity preamp is not bypassed");
   var quiet=Process(raw,format,new(){EqualizerEnabled=true,EqualizerEngine="fir",Volume=.5},out var volumeDsp);
   using(volumeDsp)Assert(!quiet.SequenceEqual(raw)&&quiet.Length==raw.Length&&volumeDsp.FirBufferedFrames==0,"Nonunity volume is not bypassed");
   rows.Add(new{rate,channels,bits=format.BitsPerSample,encoding=format.Encoding.ToString(),width0ClampUnity=true,width100Exact=true,flatABExact=true,eqOffExact=true,width125Active=channels==2,preampActive=true,volumeActive=true});
  }
  var f32=new WaveFormat(48000,32,2);int length=48000*3,align=f32.BlockAlign;var input=new byte[length*align];
  for(int n=0;n<length;n++){DspProvider.Encode(input.AsSpan(n*align,4),f32,.14*Math.Sin(2*Math.PI*880*n/48000));DspProvider.Encode(input.AsSpan(n*align+4,4),f32,-.1*Math.Sin(2*Math.PI*220*n/48000));}
  using(var fade=new DspProvider(new MemoryProvider(input,f32),new Preferences{EqualizerEnabled=true,EqualizerEngine="fir",Volume=1})){
   fade.FadeInAfterSeek();var buf=new byte[4800*align];Assert(fade.Read(buf,0,buf.Length)==buf.Length,"seek envelope frame count");int warm=(int)Math.Round(f32.SampleRate*.008)*align;
   Assert(buf.AsSpan(warm).SequenceEqual(input.AsSpan(warm,buf.Length-warm)),"flat FIR seek fade ends in byte-exact PCM");
  }
  var livePref=new Preferences{EqualizerEnabled=true,EqualizerEngine="fir",Volume=1,AutoHeadroom=false};livePref.EqualizerBands[9]=6;
  using var live=new DspProvider(new MemoryProvider(input,f32),livePref);var output=new byte[input.Length];int pos=0;
  void Consume(int frames){int want=frames*align;while(want>0){int read=live.Read(output,pos,Math.Min(want,257*align));Assert(read>0,"Live flatten unexpectedly dropped PCM");pos+=read;want-=read;}}
  Consume(48000);Assert(!output.AsSpan(0,pos).SequenceEqual(input.AsSpan(0,pos)),"Active FIR before flatten changes samples");
  livePref.EqualizerBands[9]=0;live.Configure(livePref);Consume(4800);int dryStart=pos;Consume(48000-4800);Assert(output.AsSpan(dryStart,pos-dryStart).SequenceEqual(input.AsSpan(dryStart,pos-dryStart)),"Live FIR flatten after documented ramp must be aligned byte-exact");
  livePref.EqualizerBands[9]=-4;live.Configure(livePref);Consume(length-pos/align);Assert(pos==input.Length&&live.Read(new byte[align],0,align)==0,"FIR flatten/re-enable preserves full PCM stream length");
  Assert(!output.AsSpan(pos-4800*align,4800*align).SequenceEqual(input.AsSpan(pos-4800*align,4800*align)),"Re-enabled nonflat FIR still changes samples");
  File.WriteAllText(Path.Combine(directory,"flat-fir-bypass-verification.json"),JsonSerializer.Serialize(new{passed=true,rows,formats=rows.Count,liveFlatExact=true,reEnabledNonflat=true,noFrameLoss=true,soundPlayed=false},new JsonSerializerOptions{WriteIndented=true}));
 }

 public static void Run(string directory)
 {
  VerifyFlatFirBypass(directory);
  var rows=new List<object>();
  foreach(int rate in new[]{44100,96000,192000})
  foreach(var format in new[]{new WaveFormat(rate,16,2),new WaveFormat(rate,24,2),new WaveFormat(rate,32,2),WaveFormat.CreateIeeeFloatWaveFormat(rate,2)})
  {
   int bytes=format.BitsPerSample/8,frames=rate/5;var raw=new byte[frames*format.BlockAlign];
   double tolerance=format.Encoding==WaveFormatEncoding.IeeeFloat?2e-7:4/Math.Pow(2,format.BitsPerSample-1);
   for(int i=0;i<frames;i++)
   {
    double mid=.2*Math.Sin(2*Math.PI*880*i/rate),side=.1*Math.Sin(2*Math.PI*5000*i/rate);
    DspProvider.Encode(raw.AsSpan(i*format.BlockAlign,bytes),format,mid+side);DspProvider.Encode(raw.AsSpan(i*format.BlockAlign+bytes,bytes),format,mid-side);
   }
   var flat=new Preferences{EqualizerEnabled=true};Assert(Process(raw,format,flat,out _).SequenceEqual(raw),"Stereo 100% not exact bypass");
   var disabled=new Preferences{EqualizerEnabled=false,EqualizerStereoWidth=1.25};Assert(Process(raw,format,disabled,out _).SequenceEqual(raw),"Disabled widening changed PCM");
   var settings=new Preferences{EqualizerEnabled=true,EqualizerStereoWidth=1.25,AutoHeadroom=false};
   var wide=Process(raw,format,settings,out _);double monoError=0;
   for(int i=0;i<frames;i++)
   {
    double Sum(byte[] data)=>DspProvider.Decode(data.AsSpan(i*format.BlockAlign,bytes),format)+DspProvider.Decode(data.AsSpan(i*format.BlockAlign+bytes,bytes),format);
    monoError=Math.Max(monoError,Math.Abs(Sum(raw)-Sum(wide)));
   }
   Assert(monoError<=tolerance,"Widening changed mono sum");
   // The widener must not fabricate ambience. Independent final dither may
   // differ by one LSB on integer channels without changing their signal.
   var centre=(byte[])raw.Clone();for(int i=0;i<frames;i++)Array.Copy(centre,i*format.BlockAlign,centre,i*format.BlockAlign+bytes,bytes);
   Assert(WithinQuantization(Process(centre,format,settings,out _),centre,format),"Centred mono signal changed beyond final dither");
   var monoFormat=new WaveFormat(rate,format.BitsPerSample,1);if(format.Encoding==WaveFormatEncoding.IeeeFloat)monoFormat=WaveFormat.CreateIeeeFloatWaveFormat(rate,1);
   var mono=new byte[frames*bytes];for(int i=0;i<frames;i++)Array.Copy(raw,i*format.BlockAlign,mono,i*bytes,bytes);
   settings.AutoHeadroom=true;Assert(Process(mono,monoFormat,settings,out var monoDsp).SequenceEqual(mono) && monoDsp.HeadroomDb==0,"Mono file widened or attenuated");
   // Full-scale polarity reversals exercise the side-filter tail and gain reserve.
   var peaks=new byte[raw.Length];for(int i=0;i<frames;i++)
   {double value=i%101<50?.999:-.999;DspProvider.Encode(peaks.AsSpan(i*format.BlockAlign,bytes),format,value);DspProvider.Encode(peaks.AsSpan(i*format.BlockAlign+bytes,bytes),format,-value);}
   Process(peaks,format,settings,out var reserved);Assert(reserved.ClippedSamples==0 && reserved.HeadroomDb<0,"Stereo transient headroom failed");
   rows.Add(new{rate,bits=format.BitsPerSample,encoding=format.Encoding.ToString(),monoSumMaxError=monoError,centredSignalWithinDither=true,monoFileExact=true,width100BypassExact=true,disabledBypassExact=true,headroomDb=reserved.HeadroomDb,fullScalePolarityReversalsNoClipping=true});
  }
  var response=new List<object>();
  foreach(int rate in new[]{44100,96000,192000})foreach(double hz in new[]{40d,5000d})
  {
   var format=new WaveFormat(rate,32,2);int frames=rate/5;var raw=new byte[frames*8];
   for(int i=0;i<frames;i++){double side=.2*Math.Sin(2*Math.PI*hz*i/rate);DspProvider.Encode(raw.AsSpan(i*8,4),format,side);DspProvider.Encode(raw.AsSpan(i*8+4,4),format,-side);}
   var wide=Process(raw,format,new(){EqualizerEnabled=true,EqualizerStereoWidth=1.25,AutoHeadroom=false},out _);double before=0,after=0;
   for(int i=frames/2;i<frames;i++){double a=DspProvider.Decode(raw.AsSpan(i*8,4),format),b=DspProvider.Decode(wide.AsSpan(i*8,4),format);before+=a*a;after+=b*b;}
   double gain=Math.Sqrt(after/before);Assert(hz==40?gain<1.03:gain>1.23 && gain<1.251,"Stereo bass/high-frequency shelf response failed");response.Add(new{rate,hz,sideGain=gain});
  }
  var liveFormat=new WaveFormat(44100,32,2);var constant=new byte[liveFormat.AverageBytesPerSecond];
  for(int i=0;i<constant.Length;i+=8){DspProvider.Encode(constant.AsSpan(i,4),liveFormat,.2);DspProvider.Encode(constant.AsSpan(i+4,4),liveFormat,-.1);}
  var liveSettings=new Preferences{EqualizerEnabled=true,EqualizerStereoWidth=1.25,AutoHeadroom=false};var memory=new MemoryProvider(constant,liveFormat);var live=new DspProvider(memory,liveSettings);var block=new byte[4410*8];live.Read(block,0,block.Length);
  memory.Position=0;live.Reset();var reset=new byte[block.Length];live.Read(reset,0,reset.Length);
  var fresh=Process(constant.Take(block.Length).ToArray(),liveFormat,liveSettings,out _);Assert(WithinQuantization(reset,fresh,liveFormat),"Stereo seek/reset retained old filter state beyond independent dither");
  liveSettings.EqualizerStereoWidth=1;live.Configure(liveSettings);live.Read(block,0,block.Length);live.Read(block,0,block.Length);Assert(block.SequenceEqual(constant.Take(block.Length)),"Live width change did not return to exact bypass");
  liveSettings.EqualizerStereoWidth=1.25;live.Configure(liveSettings);live.Read(block,0,block.Length);liveSettings.EqualizerEnabled=false;live.Configure(liveSettings);live.Read(block,0,block.Length);live.Read(block,0,block.Length);Assert(block.SequenceEqual(constant.Take(block.Length)),"EQ master off did not bypass width");
  var legacy=Path.Combine(directory,"legacy-preset.json");File.WriteAllText(legacy,"{\"Bands\":[],\"Preamp\":0}");Assert(Equalizer.Read(legacy).StereoWidth==1,"Legacy preset must use original stereo");
  Assert(Equalizer.NormalizeWidth(double.NaN)==1 && Equalizer.NormalizeWidth(999)==1.25 && Equalizer.NormalizeWidth(-1)==1,"Stereo width bounds failed");
  var folder=Path.Combine(directory,"Stereo-Q350");Directory.CreateDirectory(folder);int exported=0;var presetChecks=new List<object>();
  foreach(var pair in Equalizer.BuiltIns().Where(p=>p.Key.StartsWith(Equalizer.WidePrefix,StringComparison.Ordinal)))
  {
   var file=Path.Combine(folder,pair.Key.Replace(" · "," ").Replace(" — "," - ")+".json");Equalizer.Write(file,pair.Value);var loaded=Equalizer.Read(file);
   Assert(loaded.StereoWidth==pair.Value.StereoWidth && loaded.Bands.SequenceEqual(pair.Value.Bands) && loaded.AutoHeadroom,"Stereo preset roundtrip failed");exported++;
   foreach(int rate in new[]{44100,96000,192000})
   {
    var format=new WaveFormat(rate,32,2);int frames=rate/5;var raw=new byte[frames*8];
    for(int i=0;i<frames;i++)
    {double mid=.1*Math.Sin(2*Math.PI*55*i/rate)+.05*Math.Sin(2*Math.PI*880*i/rate),side=.05*Math.Sin(2*Math.PI*2500*i/rate)+.02*Math.Sin(2*Math.PI*7000*i/rate);DspProvider.Encode(raw.AsSpan(i*8,4),format,mid+side);DspProvider.Encode(raw.AsSpan(i*8+4,4),format,mid-side);}
    var prefs=new Preferences{EqualizerEnabled=true,EqualizerBands=pair.Value.Bands,EqualizerStereoWidth=pair.Value.StereoWidth,EqualizerPreamp=pair.Value.Preamp,AutoHeadroom=pair.Value.AutoHeadroom};
    var wide=Process(raw,format,prefs,out var wideDsp);prefs.EqualizerStereoWidth=1;var standard=Process(raw,format,prefs,out var standardDsp);
    double gain=Math.Pow(10,(wideDsp.HeadroomDb-standardDsp.HeadroomDb)/20),error=0;
    for(int i=0;i<frames;i++)
    {double Sum(byte[] data)=>DspProvider.Decode(data.AsSpan(i*8,4),format)+DspProvider.Decode(data.AsSpan(i*8+4,4),format);error=Math.Max(error,Math.Abs(Sum(wide)/gain-Sum(standard)));}
    Assert(wideDsp.ClippedSamples==0 && error<1e-8,"Combined EQ/stereo preset failed: "+pair.Key);
    presetChecks.Add(new{name=pair.Key,rate,headroomDb=wideDsp.HeadroomDb,multitoneNoClipping=true,monoSumGainCompensatedMaxError=error});
   }
  }
  Assert(exported==7,"Stereo preset catalog incomplete");
  File.WriteAllText(Path.Combine(directory,"stereo-verification.json"),JsonSerializer.Serialize(new{passed=true,checks=rows,response,presetChecks,resetWithinDither=true,liveReturnToBypassExact=true,masterOffBypassExact=true,legacyCompatible=true,presetCount=exported,presetRoundtrip=true,soundPlayed=false,scope="Numerical PCM/DSP tests; no listening comparison, room measurement or foobar2000 equivalence claim."},new JsonSerializerOptions{WriteIndented=true}));
 }
}

