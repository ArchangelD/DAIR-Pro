using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using NAudio.Wave;
namespace DAIRPro;
internal static class DspTests
{
 sealed class BytesProvider(byte[] data,WaveFormat format):IWaveProvider
 {
  int position;
  public WaveFormat WaveFormat=>format;
  public int Read(byte[] buffer,int offset,int count){int read=Math.Min(count,data.Length-position);Array.Copy(data,position,buffer,offset,read);position+=read;return read;}
 }
 static byte[] Process(byte[] source,WaveFormat format,Preferences settings,out DspProvider processor)
 {
  processor=new DspProvider(new BytesProvider(source,format),settings);var result=new byte[source.Length];int total=0,read;
  while((read=processor.Read(result,total,Math.Min(format.BlockAlign*257,result.Length-total)))>0)total+=read;
  if(total!=source.Length)throw new Exception("DSP changed length");return result;
 }
 public static void Run(string directory)
 {
  VerifyBundled(directory);
  VerifyPopPresets(directory);
  StereoTests.Run(directory);
  var rows=new List<object>();
  foreach(int bits in new[]{8,16,24,32})
  {
   var format=new WaveFormat(96000,bits,2);var raw=new byte[format.BlockAlign*513];new Random(bits).NextBytes(raw);
   var bypass=Process(raw,format,new Preferences(),out _);if(!raw.SequenceEqual(bypass))throw new Exception("DSP unity bypass mismatch "+bits);
   var flat=Process(raw,format,new Preferences{EqualizerEnabled=true},out _);if(!raw.SequenceEqual(flat))throw new Exception("DSP flat EQ mismatch "+bits);
   var half=Process(raw,format,new Preferences{Volume=.5},out _);
   for(int i=0;i<raw.Length;i+=bits/8)
   {
    var expected=new byte[bits/8];DspProvider.Encode(expected,format,DspProvider.Decode(raw.AsSpan(i,bits/8),format)*.5);
    if(Math.Abs(DspProvider.Decode(expected,format)-DspProvider.Decode(half.AsSpan(i,bits/8),format))>1.01/Math.Pow(2,bits-1))throw new Exception("DSP dither exceeds one LSB from rounded attenuation "+bits);
   }
   var mute=Process(raw,format,new Preferences{Volume=0},out _);byte silence=bits==8?(byte)128:(byte)0;if(mute.Any(b=>b!=silence))throw new Exception("DSP mute mismatch "+bits);
   rows.Add(new{bits,bypassExact=true,flatExact=true,attenuationDitherBounded=true,muteExact=true});
  }
  var floats=WaveFormat.CreateIeeeFloatWaveFormat(44100,2);byte[] floatBytes=new byte[1024];new Random(42).NextBytes(floatBytes);
  if(!Process(floatBytes,floats,new Preferences(),out _).SequenceEqual(floatBytes))throw new Exception("Float bypass mismatch");
  var rampFormat=new WaveFormat(44100,32,2);byte[] constant=new byte[44100*8];for(int i=0;i<constant.Length;i+=4)BinaryPrimitives.WriteInt32LittleEndian(constant.AsSpan(i,4),1000000000);
  var liveSettings=new Preferences();var live=new DspProvider(new BytesProvider(constant,rampFormat),liveSettings);var rampBlock=new byte[4410*8];live.Read(rampBlock,0,rampBlock.Length);liveSettings.Volume=0;live.Configure(liveSettings);live.Read(rampBlock,0,rampBlock.Length);
  int previous=int.MaxValue;for(int i=0;i<4410;i++){int value=BinaryPrimitives.ReadInt32LittleEndian(rampBlock.AsSpan(i*8,4));if(value>previous||value<0)throw new Exception("Volume ramp is not monotonic");previous=value;}if(previous!=0)throw new Exception("Volume ramp did not reach mute");
  liveSettings.Volume=1;live.Configure(liveSettings);live.Read(rampBlock,0,rampBlock.Length);live.Read(rampBlock,0,rampBlock.Length);if(!rampBlock.SequenceEqual(constant.Take(rampBlock.Length)))throw new Exception("Volume return to unity is not exact");
  liveSettings.EqualizerEnabled=true;liveSettings.EqualizerBands=Equalizer.BuiltIns()["Рок"].Bands;live.Configure(liveSettings);live.Read(rampBlock,0,rampBlock.Length);liveSettings.EqualizerEnabled=false;live.Configure(liveSettings);live.Read(rampBlock,0,rampBlock.Length);live.Read(rampBlock,0,rampBlock.Length);if(!rampBlock.SequenceEqual(constant.Take(rampBlock.Length)))throw new Exception("EQ return to bypass is not exact");
  foreach(int rate in new[]{44100,96000,192000})
  {
   var format=new WaveFormat(rate,32,2);int frames=rate/5;var raw=new byte[frames*8];
   for(int i=0;i<frames;i++)DspProvider.Encode(raw.AsSpan(i*8,4),format,.03*Math.Sin(2*Math.PI*880*i/rate));
   var gains=new double[18];gains[8]=6;
   var settings=new Preferences{EqualizerEnabled=true,EqualizerEngine="iir",EqualizerBands=gains,AutoHeadroom=false};var actual=Process(raw,format,settings,out _);
   double original=0,filtered=0;
   for(int i=frames/2;i<frames;i++)
   {double a=DspProvider.Decode(raw.AsSpan(i*8,4),format),b=DspProvider.Decode(actual.AsSpan(i*8,4),format);original+=a*a;filtered+=b*b;if(BinaryPrimitives.ReadInt32LittleEndian(actual.AsSpan(i*8+4,4))!=0)throw new Exception("EQ cross-channel leakage");}
   double measured=10*Math.Log10(filtered/original);if(Math.Abs(measured-6)>.05)throw new Exception("EQ gain mismatch: "+measured);
   settings.AutoHeadroom=true;Process(raw,format,settings,out var reserved);if(Math.Abs(reserved.HeadroomDb+6)>.05 || reserved.ClippedSamples!=0)throw new Exception("EQ headroom failed");
   settings.EqualizerEngine="fir";Process(raw,format,settings,out var firReserved);if(Math.Abs(firReserved.HeadroomDb+6.1)>.05||firReserved.ClippedSamples!=0)throw new Exception("FIR conservative headroom failed");
   rows.Add(new{rate,expectedGainDb=6,measuredGainDb=measured,stereoIndependent=true,headroomDb=reserved.HeadroomDb,firHeadroomDb=firReserved.HeadroomDb});
  }
  var values=Equalizer.BuiltIns()["Рок"].Copy();values.Preamp=-3.5;
  foreach(var ext in new[]{".feq",".json"}){var file=Path.Combine(directory,"test-preset"+ext);Equalizer.Write(file,values);var loaded=Equalizer.Read(file);if(!loaded.Bands.SequenceEqual(values.Bands)||ext==".json"&&loaded.Preamp!=values.Preamp)throw new Exception("Preset roundtrip mismatch");}
  var invalid=Path.Combine(directory,"invalid.feq");File.WriteAllLines(invalid,Enumerable.Repeat("NaN",18));try{Equalizer.Read(invalid);throw new Exception("Invalid FEQ accepted");}catch(InvalidDataException){}
  File.WriteAllText(Path.Combine(directory,"dsp-verification.json"),JsonSerializer.Serialize(new{passed=true,checks=rows,floatBypassExact=true,volumeRamp=true,returnToUnityExact=true,equalizerReturnToBypassExact=true,presetRoundtrip=true,invalidPresetRejected=true,soundPlayed=false},new JsonSerializerOptions{WriteIndented=true}));
 }
 static void VerifyPopPresets(string directory)
 {
  var presets=Equalizer.BuiltIns().Where(p=>p.Key.StartsWith(Equalizer.PopPrefix,StringComparison.Ordinal)).ToArray();
  if(presets.Length!=6)throw new Exception("Pop preset catalog incomplete");
  var export=Path.Combine(directory,"Pop-Q350");Directory.CreateDirectory(export);
  var original=BuildFlavor.Personal?Equalizer.Bundled()["foobar · Pop 3"]:null;var rows=new List<object>();
  foreach(var pair in presets)
  {
   var preset=pair.Value;
   foreach(var extension in new[]{".json",".feq"})
   {
    string path=Path.Combine(export,pair.Key.Replace(" · "," ").Replace(" — "," - ")+extension);
    Equalizer.Write(path,preset);var loaded=Equalizer.Read(path);
    if(!loaded.Bands.SequenceEqual(preset.Bands) || loaded.Preamp!=0 || !loaded.AutoHeadroom)throw new Exception("Pop export mismatch");
   }
   foreach(int rate in new[]{44100,96000,192000})
   {
    PeakFilter[] Filters(EqualizerPreset p)=>p.Bands.Select((db,i)=>(db,i)).Where(x=>x.db!=0 && Equalizer.Frequencies[x.i]<rate*.499).Select(x=>new PeakFilter(rate,2,Equalizer.Frequencies[x.i],x.db)).ToArray();
    double Response(PeakFilter[] filters,double hz)=>20*Math.Log10(filters.Aggregate(1d,(m,f)=>m*f.Magnitude(2*Math.PI*hz/rate)));
    var filters=Filters(preset);var legacy=original is null?null:Filters(original);
    double peak=Enumerable.Range(0,2049).Select(i=>Response(filters,Math.Exp(Math.Log(20)+i/2048d*Math.Log(rate*.499/20)))).Max();
    double bassPeak=Enumerable.Range(0,257).Select(i=>Response(filters,40+i/256d*80)).Max();
    double? originalBassPeak=legacy is null?null:Enumerable.Range(0,257).Select(i=>Response(legacy,40+i/256d*80)).Max();
    if(peak>8 || originalBassPeak is double legacyPeak && bassPeak>legacyPeak-4)throw new Exception("Pop curve excessive boost: "+pair.Key);
    var format=new WaveFormat(rate,32,2);int frames=rate/4;var raw=new byte[frames*8];
    // Broad multitone input exercises overlapping bands and the actual PCM pipeline.
    double[] tones=[55,110,220,440,880,2500,7000,14000];
    for(int i=0;i<frames;i++)DspProvider.Encode(raw.AsSpan(i*8,4),format,tones.Sum(hz=>.045*Math.Sin(2*Math.PI*hz*i/rate)));
    var output=Process(raw,format,new Preferences{EqualizerEnabled=true,EqualizerBands=preset.Bands,AutoHeadroom=preset.AutoHeadroom,EqualizerPreamp=preset.Preamp},out var processor);
    if(processor.ClippedSamples!=0 || Math.Abs(processor.HeadroomDb+Math.Max(0,peak))>.08)throw new Exception("Pop headroom failed: "+pair.Key);
    for(int i=0;i<frames;i++)if(BinaryPrimitives.ReadInt32LittleEndian(output.AsSpan(i*8+4,4))!=0)throw new Exception("Pop stereo leakage");
    rows.Add(new{name=pair.Key,rate,peakDb=peak,bassPeakDb=bassPeak,originalPopBassPeakDb=originalBassPeak,headroomDb=processor.HeadroomDb,multitoneNoClipping=true,stereoIndependent=true});
   }
  }
  File.WriteAllText(Path.Combine(directory,"pop-verification.json"),JsonSerializer.Serialize(new{passed=true,presetCount=presets.Length,checks=rows,exportRoundtrip=true,soundPlayed=false,scope="Numerical response, multitone PCM processing and selectable curves. No KEF/room measurement or listening comparison."},new JsonSerializerOptions{WriteIndented=true}));
 }
 static void VerifyBundled(string directory)
 {
  var root=Path.Combine(AppContext.BaseDirectory,"Presets");
  if(!BuildFlavor.Personal)
  {
   var clean=Equalizer.Bundled();
   if(clean.Count!=Equalizer.BuiltIns().Count+SignaturePresets.All().Count()+AuthorPresets.All().Count||clean.Keys.Any(k=>k.Contains("Q350")||k.StartsWith("foobar · ")||k.StartsWith("AutoEq · ")))throw new Exception("Clean preset inventory");
   if(Directory.Exists(Path.Combine(root,"foobar2000"))||Directory.Exists(Path.Combine(root,"originals"))||Directory.Exists(Path.Combine(root,"AutoEq"))||File.Exists(Path.Combine(root,"catalog.json")))throw new Exception("Unlicensed preset files packaged");
   string sample=Path.Combine(directory,"synthetic-import.feq");var fixture=clean["Ровно"].Copy();fixture.Bands[1]=1.25;Equalizer.Write(sample,fixture);
   if(!Equalizer.Read(sample).Bands.SequenceEqual(fixture.Bands))throw new Exception("User FEQ import broken");
   File.WriteAllText(Path.Combine(directory,"presets-verification.json"),JsonSerializer.Serialize(new{passed=true,cleanCount=clean.Count,signatureCount=12,noRestrictedFiles=true,importRoundtrip=true},new JsonSerializerOptions{WriteIndented=true}));return;
  }
  using var catalog=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"catalog.json")));
  var bundled=Equalizer.Bundled();var rows=new List<object>();var mapping=catalog.RootElement.GetProperty("mapping");
  foreach(var row in mapping.EnumerateArray())
  {
   string source=row.GetProperty("source").GetString()!,file=row.GetProperty("presetFile").GetString()!,name=row.GetProperty("name").GetString()!;
   var original=Equalizer.Read(Path.Combine(root,"originals",source));var converted=Equalizer.Read(Path.Combine(root,"foobar2000",file));
   if(!original.Bands.SequenceEqual(converted.Bands) || !bundled.TryGetValue(name,out var choice) || !choice.Bands.SequenceEqual(original.Bands) || choice.Preamp!=0 || !choice.AutoHeadroom || choice.StereoWidth!=1)throw new Exception("Bundled FEQ mismatch: "+source);
   rows.Add(new{source,name,bandsExact=true});
  }
  int originals=catalog.RootElement.GetProperty("originalCount").GetInt32(),unique=catalog.RootElement.GetProperty("uniqueCount").GetInt32();
  var autoFiles=Directory.GetFiles(Path.Combine(root,"AutoEq"),"*ParametricEQ.txt");
    if(autoFiles.Length==0)throw new Exception("Missing bundled AutoEq presets");
    foreach(var file in autoFiles)
    {
     var expected=AutoEqImport.Read(file);string key="AutoEq · "+Path.GetFileNameWithoutExtension(file).Replace(" ParametricEQ","");
     if(!bundled.TryGetValue(key,out var actual) || actual.Mode!=expected.Mode || actual.Preamp!=expected.Preamp || JsonSerializer.Serialize(actual.ParametricBands)!=JsonSerializer.Serialize(expected.ParametricBands))throw new Exception("Bundled AutoEq mismatch: "+file);
    }
    if(rows.Count!=originals || bundled.Keys.Count(k=>k.StartsWith("foobar · ",StringComparison.Ordinal))!=unique || bundled.Count!=Equalizer.BuiltIns().Count+SignaturePresets.All().Count()+AuthorPresets.All().Count+unique+autoFiles.Length)throw new Exception("Bundled preset count mismatch");
  if(!catalog.RootElement.GetProperty("frequencies").EnumerateArray().Select(v=>v.GetDouble()).SequenceEqual(Equalizer.Frequencies))throw new Exception("Bundled band mapping mismatch");
  File.WriteAllText(Path.Combine(directory,"presets-verification.json"),JsonSerializer.Serialize(new{passed=true,originals,unique,checks=rows,scope="All original FEQ bands compared to converted JSON and selectable catalog. Sound equivalence to foobar2000 not measured."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
