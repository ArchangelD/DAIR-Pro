using System.Diagnostics;
using System.IO;
using System.Reflection;
using NAudio.Wave.Asio;
using NAudio.CoreAudioApi;
using NAudio.Wave;
namespace DAIRPro;
public sealed record OutputDevice(string Id,string Label) { public bool IsSystemDefault {get;init;} public override string ToString()=>Label; }
public sealed class ExactWaveStream : WaveStream,IReplayGainSource,IChannelLayout
{
 WaveStream inner;readonly WaveStream original;readonly WaveFormat format;readonly object gate=new(),gainGate=new();long observedLength,observedPosition;
 DecodedTrack? queued,currentOwner;Action? switched;int mixFrames,mixedFrames;byte[] mixBuffer=[];long nextStart;readonly System.Collections.Concurrent.ConcurrentQueue<IDisposable> retired=new();
 internal Track? ReplayGainTrack;
 ReplayGainSettings replaySettings=new("off",true);readonly List<ReplayGainSpan> gainSpans=[];
 IReadOnlyList<ReplayGainSpan> IReplayGainSource.GainSpans=>gainSpans;
 ReplayGainSpan IReplayGainSource.CurrentGain {get{lock(gainGate){var track=currentOwner?.Stream.ReplayGainTrack??ReplayGainTrack;return new(0,track,ReplayGain.Resolve(track,replaySettings).Gain);}}}
 internal ReplayGainAdjustment GainAdjustment {get{lock(gainGate)return ReplayGain.Resolve(currentOwner?.Stream.ReplayGainTrack??ReplayGainTrack,replaySettings);}}
 internal void ConfigureReplayGain(Preferences p){lock(gainGate)replaySettings=ReplayGainSettings.From(p);}
 public int ChannelMask{get;}
 public ExactWaveStream(WaveStream inner){this.inner=original=inner;ChannelMask=inner is IChannelLayout layout?layout.ChannelMask:ChannelLayout.Mask(inner.WaveFormat);format=ChannelLayout.Standard(inner.WaveFormat);observedLength=inner.Length;observedPosition=inner.Position;}
 public override WaveFormat WaveFormat=>format;
 public override long Length=>Volatile.Read(ref observedLength);
 public override long Position{get=>Volatile.Read(ref observedPosition);set{lock(gate){if(mixedFrames>0){if(queued is not null)queued.Stream.Position=nextStart;mixedFrames=0;}inner.Position=Math.Clamp(value,0,Length);Volatile.Write(ref observedPosition,inner.Position);}}}
 internal string InputDiagnostics=>inner is ReadAheadWaveStream buffered?buffered.Diagnostics:inner is FlacWaveStream flac?flac.InputDiagnostics:inner is ExactWaveStream exact?exact.InputDiagnostics:"Источник: "+inner.GetType().Name;
 internal bool InputStalled=>inner is ReadAheadWaveStream buffered?buffered.IsStalled:inner is ExactWaveStream exact && exact.InputStalled;
 public bool Queue(DecodedTrack next,Action onSwitch,int overlap=0)
 {
  lock(gate){if(!SameFormat(format,next.Stream.WaveFormat) || ChannelMask!=next.Stream.ChannelMask)return false;queued?.Dispose();queued=next;switched=onSwitch;nextStart=next.Stream.Position;mixedFrames=0;mixFrames=Math.Max(0,overlap);return true;}
 }
 public void ClearQueued(){lock(gate){queued?.Dispose();queued=null;switched=null;mixFrames=mixedFrames=0;}}
 internal DecodedTrack? TakeQueued(){lock(gate){var next=queued;queued=null;switched=null;mixFrames=mixedFrames=0;return next;}}
 internal static bool SameFormat(WaveFormat a,WaveFormat b)=>a.SampleRate==b.SampleRate && a.BitsPerSample==b.BitsPerSample && a.Channels==b.Channels && a.Encoding==b.Encoding;
 public override int Read(byte[] buffer,int offset,int count)
 {
  lock(gate)
  {
   int total=0;gainSpans.Clear();
   while(total<count)
   {
    int align=format.BlockAlign;int want=count-total;
    long remaining=inner.Length-inner.Position;
    bool overlap=mixFrames>0 && queued is not null && remaining>0 && remaining<=(long)mixFrames*align && want>=align;
    if(mixFrames>0 && queued is not null && remaining>(long)mixFrames*align)want=(int)Math.Min(want,remaining-(long)mixFrames*align);
    if(overlap){
     if(mixedFrames==0)mixFrames=(int)(remaining/align);
     want=(int)Math.Min(want/align*align,remaining);
     if(mixBuffer.Length<want)mixBuffer=new byte[want];
    }
    int start=offset+total;int read=inner.Read(buffer,start,want);total+=read;Volatile.Write(ref observedPosition,inner.Position);
    if(read>0){
     var metadata=currentOwner?.Stream.ReplayGainTrack??ReplayGainTrack;
     if(overlap && read%align==0 && queued!.Stream.Read(mixBuffer,0,read)==read){
      ReplayGainSettings settings;lock(gainGate)settings=replaySettings;
      Track? following=queued.Stream.ReplayGainTrack;
      MixChoice.Blend(buffer.AsSpan(start,read),mixBuffer.AsSpan(0,read),format,mixedFrames,mixFrames,ReplayGain.Resolve(metadata,settings).Gain,ReplayGain.Resolve(following,settings).Gain);
      mixedFrames+=read/align;gainSpans.Add(new(total/align,null,1));
     }else{
      if(overlap){queued!.Stream.Position=nextStart;mixFrames=mixedFrames=0;}
      lock(gainGate)gainSpans.Add(new(total/align,metadata,ReplayGain.Resolve(metadata,replaySettings).Gain));
     }
    }
    if(read>0)continue;
    if(queued is null)break;
    // Transfer ownership; release file/cache handles off the render callback in Stop.
    if(currentOwner is not null)retired.Enqueue(currentOwner);var next=queued;queued=null;mixFrames=mixedFrames=0;inner=next.Stream;currentOwner=next;Volatile.Write(ref observedLength,inner.Length);Volatile.Write(ref observedPosition,inner.Position);
    var callback=switched;switched=null;callback?.Invoke();
   }
   return total;
  }
 }
 internal string? WavePathForAnalysis(string? initial)=>currentOwner is null?initial:currentOwner.ReusableWavePath;
 public void DisposeRetired(){while(retired.TryDequeue(out var owner))owner.Dispose();}
 protected override void Dispose(bool disposing){if(disposing){lock(gate){queued?.Dispose();queued=null;currentOwner?.Dispose();currentOwner=null;DisposeRetired();original.Dispose();}}base.Dispose(disposing);}
}
public sealed class DecodedTrack : IDisposable
{
 public ExactWaveStream Stream {get;private set;}
 internal void WarmPrefix(CancellationToken token)=>Stream=new(new PrefetchedWaveStream(Stream,token));
 internal string? ReusableWavePath {get;}
 readonly string? cache;
 ReadAheadWaveStream? readAhead;
 internal Task Closed=>readAhead?.Completion??Task.CompletedTask;
 internal Task BufferReadyAsync(CancellationToken token)=>readAhead?.PrimeAsync(token)??Task.CompletedTask;
 internal async Task BufferAsync(string path,CancellationToken token)
 {
  if(readAhead is not null)return;readAhead=new(Stream,path);Stream=new(readAhead);
  try{await readAhead.PrimeAsync(token);}catch{Dispose();throw;}
 }
 public DecodedTrack(WaveStream stream,string? cache=null){Stream=new(stream);this.cache=cache;ReusableWavePath=cache??(stream as CueSegmentStream)?.ReusableWavePath;}
 public void Dispose(){Stream.Dispose();if(cache is not null){if(readAhead is null || Closed.IsCompleted)DeleteCache();else _=Closed.ContinueWith(_=>DeleteCache(),TaskScheduler.Default);}}
 void DeleteCache(){try{File.Delete(cache!);}catch{}}
}
public static class Decoder
{
 public static string FlacPath=>Path.Combine(AppContext.BaseDirectory,"Native","flac.exe");
 public static async Task<DecodedTrack> OpenAsync(string path,CancellationToken ct)
 {
  ct.ThrowIfCancellationRequested();using var foreground=MediaWork.Foreground();var ext=Path.GetExtension(path).ToLowerInvariant();
  if(ext==".flac")
  {
   try{return await Task.Run(()=>new DecodedTrack(new FlacWaveStream(path,ct)),ct);}
   catch(FlacFallbackRequiredException){} // Unknown duration/non-byte-aligned PCM retains the verified CLI fallback.
   var folder=Path.Combine(App.DataDirectory,"Cache");Directory.CreateDirectory(folder);
   var wav=Path.Combine(folder,Guid.NewGuid().ToString("N")+".wav");
   try
   {
    var start=new ProcessStartInfo(FlacPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
    foreach(var arg in new[]{"--decode","--silent","--output-name",wav,"--",path})start.ArgumentList.Add(arg);
    using var process=Process.Start(start)??throw new IOException("Не удалось запустить декодер FLAC.");
    using var cancel=ct.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch{}});
    var errorTask=process.StandardError.ReadToEndAsync(ct);var stdout=process.StandardOutput.ReadToEndAsync(ct);
    try{await process.WaitForExitAsync(ct);}
    catch(OperationCanceledException){try{if(!process.HasExited)process.Kill(true);await process.WaitForExitAsync(CancellationToken.None);}catch{}throw;}
    var error=await errorTask;await stdout;
    ct.ThrowIfCancellationRequested();if(process.ExitCode!=0)throw new InvalidDataException("Ошибка FLAC: "+error.Trim());
    return new DecodedTrack(new WaveFileReader(wav),wav);
   }
   catch {try{File.Delete(wav);}catch{}throw;}
  }
  return await Task.Run(()=>
  {
   ct.ThrowIfCancellationRequested();WaveStream stream=ext switch {".mp3"=>Mp3Input.Open(path),".wav"=>new WaveFileReader(path),".aif" or ".aiff"=>new AiffFileReader(path),_=>new MediaFoundationReader(path)};
   if(ct.IsCancellationRequested){stream.Dispose();ct.ThrowIfCancellationRequested();}
   return new DecodedTrack(stream);
  },ct);
 }
}
public sealed partial class AudioPlayer : IDisposable
{
 internal sealed class PausableProvider : IWaveProvider,IReplayGainSource
 {
  readonly ExactWaveStream stream;readonly object gate=new();bool paused;byte[] raw=[];
  public PausableProvider(ExactWaveStream stream){this.stream=stream;WaveFormat=stream.WaveFormat.Encoding==WaveFormatEncoding.Pcm?new WaveFormat(stream.WaveFormat.SampleRate,32,stream.WaveFormat.Channels):stream.WaveFormat;}
  public WaveFormat WaveFormat{get;}
  IReadOnlyList<ReplayGainSpan> IReplayGainSource.GainSpans=>((IReplayGainSource)stream).GainSpans;
  ReplayGainSpan IReplayGainSource.CurrentGain=>((IReplayGainSource)stream).CurrentGain;
  public void Pause(bool value){lock(gate)paused=value;}
  public void Seek(TimeSpan time){lock(gate)stream.CurrentTime=time;}
  public int Read(byte[] buffer,int offset,int count)
  {
   lock(gate)
   {
    if(paused){Array.Clear(buffer,offset,count);return count;}
    int bits=stream.WaveFormat.BitsPerSample;if(bits==32)return stream.Read(buffer,offset,count);
    if(bits is not 16 and not 24)throw new NotSupportedException("ASIO PCM: поддерживаются 16, 24 и 32 бита.");
    int bytes=bits/8,needed=count/4*bytes;if(raw.Length<needed)raw=new byte[needed];int read=stream.Read(raw,0,needed);int samples=read/bytes;
    for(int i=0;i<samples;i++){int target=offset+i*4;int source=i*bytes;Array.Clear(buffer,target,4-bytes);Buffer.BlockCopy(raw,source,buffer,target+4-bytes,bytes);}
    return samples*4;
   }
  }
 }
 IWavePlayer? output;MMDevice? endpoint;DecodedTrack? decoded;PausableProvider? provider;DspProvider? dsp;ContinuousSeekProvider? seekProvider;int generation;Preferences processing=new(),savedProcessing=new();EqualizerPreset? previewEqualizer;
 EventHandler<StoppedEventArgs>? stoppedHandler;int playbackEpoch;
 (double Start,double End)? segment;
 internal (double Start,double End)? Segment=>segment;
 internal void SetSegment((double Start,double End)? value)
 {
  if(value is {} range && (!double.IsFinite(range.Start) || !double.IsFinite(range.End) || range.Start<0 || range.End-range.Start<.05 || range.End>Duration+.00001))throw new ArgumentException("Выбери фрагмент внутри трека длиной от 0,05 с.");
  segment=value;if(value is not null)CancelPreparedNext();seekProvider?.SetSegment(value);
 }
 SharedTransportProvider? sharedTransport;AsioTransportProvider? asioTransport;int activeChannelOffset;internal bool TestAsioLifecycle;string activeMode="",activeDevice="";double pausedSeek=double.NaN;
 readonly Func<string,CancellationToken,Task<DecodedTrack>> decodeTrack;
 readonly Func<IWaveProvider,IWavePlayer>? outputFactory;
 readonly bool readAheadEnabled;
 internal bool UsesTestOutput=>outputFactory is not null;
 CancellationTokenSource? nextCancellation;int nextGeneration;
 Track? preparedNextTrack;DecodedTrack? preparedNext;bool preparedGapless;MixChoice preparedMix;
 readonly System.Collections.Concurrent.ConcurrentQueue<Track> transitions=new();
 public Track? ActiveTrack {get;private set;}
 string initialSourcePath="";
 internal bool ReadsFile(string path)=>decoded is not null && (string.Equals(initialSourcePath,path,StringComparison.OrdinalIgnoreCase) || string.Equals(ActiveTrack?.Path,path,StringComparison.OrdinalIgnoreCase));
 public string? EndpointId=>endpoint?.ID;
 public event Action<Track>? TrackChanged;
 public AudioPlayer():this(Decoder.OpenAsync,null){}
 internal AudioPlayer(Func<string,CancellationToken,Task<DecodedTrack>> decodeTrack,Func<IWaveProvider,IWavePlayer>? outputFactory,Func<long>? healthClock=null,Func<Preferences,int>? channelCapacity=null,bool? readAhead=null)
 {this.decodeTrack=decodeTrack;this.outputFactory=outputFactory;this.healthClock=healthClock??(()=>Environment.TickCount64);testChannelCapacity=channelCapacity;readAheadEnabled=readAhead??outputFactory is null;}
 public bool IsPlaying=>!IsPaused && output?.PlaybackState==PlaybackState.Playing;
 public bool IsPaused {get;private set;}
 public bool HasTrack=>decoded is not null;
 internal bool HasOutput=>output is not null;
 public WaveFormat? SourceFormat=>decoded?.Stream.WaveFormat;
 public WaveFormat? OutputFormat {get;private set;}
 public string Route {get;private set;}="";
 string directNote="";
 public bool ProcessingActive=>DownmixActive || MonoStereoActive || PlaybackFormat?.Channels==2 && ChannelBalanceControl.Normalize(processing.ChannelBalance)!=0 || ReplayGainAdjustment.Gain!=1 || processing.Volume!=1 || processing.CompareGain!=1 || processing.EqualizerEnabled && (processing.EqualizerPreamp!=0 || (processing.EqualizerMode=="parametric"?ParametricBand.Normalize(processing.ParametricBands).Any(b=>b.Enabled && b.Gain!=0):Equalizer.Normalize(processing.EqualizerBands).Any(g=>g!=0)) || PlaybackFormat?.Channels==2 && Equalizer.NormalizeWidth(processing.EqualizerStereoWidth)>1);
 public string ProcessingDescription=>string.Join(" · ",new[]{(DownmixActive||MonoStereoActive)?ChannelRouting:"",PlaybackFormat?.Channels==2 && ChannelBalanceControl.Normalize(processing.ChannelBalance)!=0?"Баланс "+ChannelBalanceControl.Label(processing.ChannelBalance):"",processing.Volume!=1?$"Громкость {processing.Volume:P0}":"",processing.EqualizerEnabled?(processing.EqualizerEngine=="fir" && processing.EqualizerMode=="graphic"?"EQ · FIR":"EQ · IIR"):"",processing.EqualizerEnabled && PlaybackFormat?.Channels==2 && Equalizer.NormalizeWidth(processing.EqualizerStereoWidth)>1?$"Стерео {Equalizer.NormalizeWidth(processing.EqualizerStereoWidth):P0}":""}.Where(s=>s.Length>0)) is {Length:>0} text?text:"Выключена";
 public string SignalNote=>ProcessingActive?PlaybackProcessing+(output is WasapiOut && directNote.StartsWith("Общий")?" · обработка Windows возможна":""):directNote;
 public double HeadroomDb=>dsp?.HeadroomDb??0;
 public long ClippedSamples=>dsp?.ClippedSamples??0;
 bool truePeakEnabled;internal double? TruePeakDb=>dsp?.TruePeakDb;
 internal void EnableTruePeak(bool enabled){truePeakEnabled=enabled;if(dsp is not null)dsp.MeasureTruePeak=enabled;}
 internal object? OutputIdentity=>output;
 public bool RecentClipping=>dsp?.RecentClipping==true;
 public bool SleepFadeComplete=>dsp?.SleepFadeComplete==true;
 public void BeginSleepFade(double seconds)=>dsp?.BeginSleepFade(seconds);
 public void CancelSleepFade()=>dsp?.CancelSleepFade();
 internal ReplayGainAdjustment ReplayGainAdjustment=>decoded?.Stream.GainAdjustment??ReplayGain.Resolve(ActiveTrack,ReplayGainSettings.From(processing));
 public string PlaybackProcessing=>ReplayGain.NormalizeMode(processing.ReplayGainMode)=="off"?ProcessingDescription:ProcessingDescription=="Выключена"?ReplayGainAdjustment.Status:ProcessingDescription+" · "+ReplayGainAdjustment.Status;
 bool dspConfigurationPending;
 internal bool DspUpdatePending=>dspConfigurationPending;
 public void UpdateDsp(Preferences preferences){savedProcessing=preferences;processing=previewEqualizer is null?preferences:preferences.ForEqualizerPreview(previewEqualizer);decoded?.Stream.ConfigureReplayGain(processing);dspConfigurationPending=dsp is {} processor&&!processor.TryConfigure(processing);}
 public void PreviewEqualizer(EqualizerPreset? preset){previewEqualizer=preset?.Copy();UpdateDsp(savedProcessing);}
 internal Preferences ActualProcessing=>processing;internal WaveFormat? DspFormat=>dsp?.WaveFormat;internal string ActiveOutputMode=>activeMode;internal bool IsEqualizerPreview=>previewEqualizer is not null;
 internal string? AnalysisWavePath=>decoded?.Stream.WavePathForAnalysis(decoded.ReusableWavePath);
 public double Position{get{double pending=System.Threading.Volatile.Read(ref pausedSeek);return double.IsFinite(pending)?pending:seekProvider?.Position??decoded?.Stream.CurrentTime.TotalSeconds??0;}}
 public double Duration=>decoded?.Stream.TotalTime.TotalSeconds??0;
 internal long RenderedBytes=>output is WasapiOut wasapi?wasapi.GetPosition():0;
 public event Action<Exception?>? Ended;
 public static List<OutputDevice> Devices(string mode)
 {
  if(mode=="ASIO")return AsioOut.GetDriverNames().Select(s=>new OutputDevice(s,s)).ToList();
  using var enumerator=new MMDeviceEnumerator();var result=new List<OutputDevice>();
  string? preferred=null;try{using var endpoint=enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);preferred=endpoint.ID;}catch(System.Runtime.InteropServices.COMException){}
  var devices=enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active);
  foreach(var device in devices){using(device)result.Add(new(device.ID,device.FriendlyName){IsSystemDefault=device.ID==preferred});}
  return result;
 }
 public async Task OpenAsync(Track track,Preferences settings,CancellationToken ct,Func<double?>? initialPosition=null,bool startPaused=false)
 {
  SetSegment(null);
  if(AsioRouteMatches(settings)){await ReplaceAsioTrackAsync(track,settings,ct,initialPosition,startPaused);return;}
  if(!startPaused && SharedRouteMatches(settings)){await ReplaceSharedTrackAsync(track,settings,ct,initialPosition);return;}
  var warmed=TakePreparedNext(track);App.Trace("Open: stop previous");Stop();var stamp=generation;App.Trace("Open: decode");var candidate=warmed??await decodeTrack(track.Path,ct);
  if(ct.IsCancellationRequested || stamp!=generation){candidate.Dispose();ct.ThrowIfCancellationRequested();throw new OperationCanceledException();}
  if(warmed is null && track.CuePath is not null){try{candidate=new DecodedTrack(new CueSegmentStream(candidate,track));}catch{candidate.Dispose();throw;}}
  if(readAheadEnabled){try{await candidate.BufferAsync(track.Path,ct);if(ct.IsCancellationRequested || stamp!=generation)throw new OperationCanceledException(ct);}catch{candidate.Dispose();throw;}}
  decoded=candidate;decoded.Stream.ReplayGainTrack=track;ActiveTrack=track;initialSourcePath=track.Path;
  try
  {
   // Apply a seek requested during preparation before the output can read any PCM.
   if(initialPosition?.Invoke() is double seconds && double.IsFinite(seconds)){SetInitialPosition(decoded.Stream,seconds);if(readAheadEnabled)await candidate.BufferReadyAsync(ct);}
   ct.ThrowIfCancellationRequested();if(stamp!=generation || !ReferenceEquals(decoded,candidate))throw new OperationCanceledException();
   App.Trace("Open: build output");BuildOutput(settings);
   if(startPaused){IsPaused=true;provider?.Pause(true);seekProvider?.TransportPaused(true);sharedTransport?.SetPaused(true);asioTransport?.SetPaused(true);}
   else{App.Trace("Open: play");StartOutput();App.Trace("Open: playing");IsPaused=false;}
  }
  catch{if(ReferenceEquals(decoded,candidate))Stop();throw;}
 }
 bool SharedRouteMatches(Preferences settings)=>sharedTransport is not null && output is not null && decoded is not null && activeMode=="WASAPI Shared" && settings.Mode==activeMode && settings.Device==activeDevice && channelMode==ChannelLayout.Mode(settings.MultichannelMode);
 static void SetInitialPosition(ExactWaveStream stream,double seconds)
 {
  var format=stream.WaveFormat;long frames=stream.Length/format.BlockAlign;
  long frame=(long)Math.Round(Math.Clamp(seconds,0,Math.Max(0,frames/(double)format.SampleRate-.001))*format.SampleRate);
  stream.Position=Math.Clamp(frame,0,frames)*format.BlockAlign;
 }
 async Task ReplaceSharedTrackAsync(Track track,Preferences settings,CancellationToken ct,Func<double?>? initialPosition)
 {
  var warmed=TakePreparedNext(track);CancelPreparedNext();while(transitions.TryDequeue(out _)){}InvalidatePlayback();int stamp=++generation;
  var transport=sharedTransport!;var renderer=output!;IsPaused=true;transport.SetPaused(true);
  bool draining=renderer.PlaybackState==PlaybackState.Playing;
  DecodedTrack? candidate=warmed;
  try
  {
   try{if(draining)await transport.WaitForQuiet().WaitAsync(TimeSpan.FromMilliseconds(Math.Max(200,WasapiBuffer.DurationMilliseconds(renderer)*2+40)),ct);else transport.ForceQuiet();}
   catch(TimeoutException){transport.ForceQuiet();}
   ct.ThrowIfCancellationRequested();if(stamp!=generation)throw new OperationCanceledException();
   candidate??=await decodeTrack(track.Path,ct);
   ct.ThrowIfCancellationRequested();if(stamp!=generation)throw new OperationCanceledException();
   if(warmed is null && track.CuePath is not null)candidate=new DecodedTrack(new CueSegmentStream(candidate,track));
   if(readAheadEnabled)await candidate.BufferAsync(track.Path,ct);
   ct.ThrowIfCancellationRequested();if(stamp!=generation)throw new OperationCanceledException();
   var format=candidate.Stream.WaveFormat;
   if(format.Channels is <1 or >8 || format.Encoding is not WaveFormatEncoding.Pcm and not WaveFormatEncoding.IeeeFloat)throw new NotSupportedException("Не поддерживается декодированный формат: "+Describe(format));
   bool nextMix=ChannelLayout.Mix(settings.MultichannelMode,format.Channels,channelCapacity);var nextFormat=nextMix?MixFormat(format):format;
   candidate.Stream.ReplayGainTrack=track;
   if(initialPosition?.Invoke() is double seconds && double.IsFinite(seconds)){SetInitialPosition(candidate.Stream,seconds);if(readAheadEnabled)await candidate.BufferReadyAsync(ct);}
   ct.ThrowIfCancellationRequested();if(stamp!=generation)throw new OperationCanceledException();
   if(ExactWaveStream.SameFormat(transport.WaveFormat,nextFormat) && (nextMix || mixToStereo || candidate.Stream.ChannelMask==decoded!.Stream.ChannelMask))
   {
    var nextProcessing=previewEqualizer is null?settings:settings.ForEqualizerPreview(previewEqualizer);
    candidate.Stream.ConfigureReplayGain(nextProcessing);
    IWaveProvider input=nextMix?new StereoDownmix(candidate.Stream,candidate.Stream.ChannelMask):candidate.Stream;
    var nextDsp=new DspProvider(input,nextProcessing){MeasureTruePeak=truePeakEnabled};var nextSeek=new ContinuousSeekProvider(candidate.Stream,nextDsp);
    transport.ReplaceSource(nextSeek);var previousDsp=dsp;var previous=decoded;decoded=candidate;candidate=null;dsp=nextDsp;seekProvider=nextSeek;pausedSeek=double.NaN;
    ActiveTrack=track;initialSourcePath=track.Path;previousDsp?.Dispose();previous?.Dispose();ConfigureChannelRouting(settings,channelCapacity);UpdateDsp(settings);transport.SetPaused(false);StartOutput();
   }
   else
   {
    // Let the already rendered fade reach the endpoint before changing its PCM format.
    if(draining)await Task.Delay(TimeSpan.FromMilliseconds(WasapiBuffer.DurationMilliseconds(renderer)),ct);
    ct.ThrowIfCancellationRequested();if(stamp!=generation)throw new OperationCanceledException();
    Stop();decoded=candidate;candidate=null;ActiveTrack=track;initialSourcePath=track.Path;
    try{BuildOutput(settings);StartOutput();}catch{Stop();throw;}
   }
  }
  catch(OperationCanceledException){throw;}
  catch{if(stamp==generation)Stop();throw;}
  finally{candidate?.Dispose();}
 }
 void BuildOutput(Preferences settings)
 {
  if(decoded is null)return;
  UpdateDsp(settings);
  var format=decoded.Stream.WaveFormat;
  if(format.Channels is <1 or >8)throw new NotSupportedException("Поддерживаются записи от 1 до 8 каналов.");
  if(format.Encoding is not WaveFormatEncoding.Pcm and not WaveFormatEncoding.IeeeFloat)throw new NotSupportedException("Не поддерживается декодированный формат: "+format.Encoding);
  if(outputFactory is not null)
  {
   ConfigureChannelRouting(settings,testChannelCapacity?.Invoke(settings)??2);dsp=new DspProvider(RouteSource(decoded.Stream),processing);seekProvider=new(decoded.Stream,dsp);IWaveProvider source=seekProvider;
   if(settings.Mode=="ASIO" && TestAsioLifecycle){seekProvider=CreateAsioSource(decoded.Stream,processing,out provider,out dsp,mixToStereo,decoded.Stream.ChannelMask);source=asioTransport=new(seekProvider);}
   if(settings.Mode=="WASAPI Shared")source=sharedTransport=new(source);
   source=outputHealth=new(source,healthClock){OutputLabel=settings.Mode};
   output=outputFactory(source);OutputFormat=output.OutputWaveFormat;Route="Diagnostic output";directNote="PCM";
  }
  else if(settings.Mode=="ASIO")
  {
   App.Trace("ASIO: constructor");var asio=new AsioOut(settings.Device){ChannelOffset=settings.ChannelOffset,AutoStop=false};output=asio;App.Trace("ASIO: constructor complete");
   if(!asio.IsSampleRateSupported(format.SampleRate))throw new NotSupportedException($"ASIO-драйвер не поддерживает {format.SampleRate} Гц. Выбери другой выход или общий режим WASAPI.");
   var native=(AsioDriverExt)typeof(AsioOut).GetField("driver",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(asio)!;
   ConfigureChannelRouting(settings,native.Capabilities.NbOutputChannels-settings.ChannelOffset);format=mixToStereo?MixFormat(format):format;
   var targetType=format.Encoding==WaveFormatEncoding.Pcm?AsioSampleType.Int32LSB:AsioSampleType.Float32LSB;
   if(format.BitsPerSample is not 16 and not 24 and not 32 || format.Encoding==WaveFormatEncoding.IeeeFloat && format.BitsPerSample!=32 || settings.ChannelOffset<0 || settings.ChannelOffset+format.Channels>native.Capabilities.NbOutputChannels || native.Capabilities.OutputChannelInfos[0].type!=targetType || native.Capabilities.OutputChannelInfos.Skip(settings.ChannelOffset).Take(format.Channels).Any(c=>c.type!=targetType))
    throw new NotSupportedException("Этот ASIO-формат не поддерживает точный вывод записи. Выбери WASAPI или другой ASIO-драйвер.");
   seekProvider=CreateAsioSource(decoded.Stream,processing,out provider,out dsp,mixToStereo,decoded.Stream.ChannelMask);
   var health=outputHealth=new RenderHealthProvider(asioTransport=new(seekProvider),healthClock){DeviceSampleRate=()=>native.Capabilities.SampleRate};
   asioResetHandler=(_,_)=>health.RequestReset();asio.DriverResetRequest+=asioResetHandler;
   App.Trace("ASIO: init buffers "+Describe(format));asio.Init(health);OutputFormat=asio.OutputWaveFormat;health.Initialized();
   health.TimeoutMilliseconds=Math.Max(2000,4d*asio.PlaybackLatency/format.SampleRate*1000);App.Trace("ASIO: buffers initialized "+Describe(OutputFormat));
   var target=OutputFormat;
   bool exact=format.Encoding==WaveFormatEncoding.Pcm && target.Encoding==WaveFormatEncoding.Pcm && target.BitsPerSample>=format.BitsPerSample || format.Encoding==WaveFormatEncoding.Pcm && format.BitsPerSample<=24 && target.Encoding==WaveFormatEncoding.IeeeFloat && target.BitsPerSample==32 || format.Encoding==WaveFormatEncoding.IeeeFloat && target.Encoding==WaveFormatEncoding.IeeeFloat && target.BitsPerSample==format.BitsPerSample;
   if(!exact)throw new NotSupportedException("Формат ASIO требует уменьшения точности. Прямой вывод отменён; попробуй WASAPI Exclusive.");
   Route=asio.DriverName;directNote=target.BitsPerSample==format.BitsPerSample?"PCM без DSP":"Без DSP · формат контейнера ASIO";
  }
  else
  {
   using var enumerator=new MMDeviceEnumerator();endpoint=string.IsNullOrEmpty(settings.Device)?enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia):enumerator.GetDevice(settings.Device);
   bool exclusive=settings.Mode=="WASAPI Exclusive";
   WaveFormat mixFormat;using(var client=endpoint.AudioClient)mixFormat=client.MixFormat;
   ConfigureChannelRouting(settings,mixFormat.Channels);format=mixToStereo?MixFormat(format):format;
   int wireMask=mixToStereo?3:ChannelLayout.EndpointMask(decoded.Stream.ChannelMask,mixFormat.Channels==6?ChannelLayout.Mask(mixFormat):0,format.Channels);
   var wireFormat=format.Channels>2?ChannelLayout.Extensible(format,wireMask):format;bool widened=false;
   if(exclusive)
   {
    using var client=endpoint.AudioClient;
    (wireFormat,widened,duplicateMono)=ExclusiveFormatChoice.SelectWithMonoFallback(format,wireMask,channelCapacity,channelMode,f=>client.IsFormatSupported(AudioClientShareMode.Exclusive,f));
    if(duplicateMono){format=MonoStereoProvider.StereoFormat(format);wireMask=3;routedChannels=2;routingNote=Localizer.Phrase("Моно → два канала, частота сохранена","Mono → both channels, sample rate preserved");}
   }
   dsp=new DspProvider(RouteSource(decoded.Stream),processing);seekProvider=new(decoded.Stream,dsp);
   IWaveProvider source=seekProvider;if(!exclusive)source=sharedTransport=new(source);
   if(widened)source=new PcmIn32Provider(source,wireMask,wireFormat);
   else if(wireFormat.Encoding==WaveFormatEncoding.Extensible)source=new LayoutWaveProvider(source,wireMask);
   source=outputHealth=new(source,healthClock){OutputLabel=settings.Mode};
   var wasapi=WasapiBuffer.Create(endpoint,exclusive?AudioClientShareMode.Exclusive:AudioClientShareMode.Shared,source);output=wasapi;OutputFormat=ChannelLayout.Standard(wasapi.OutputWaveFormat);Route=endpoint.FriendlyName;
   if(exclusive && (OutputFormat.SampleRate!=format.SampleRate || OutputFormat.BitsPerSample!=(widened?32:format.BitsPerSample) || OutputFormat.Channels!=format.Channels || OutputFormat.Encoding!=format.Encoding))throw new NotSupportedException("Драйвер изменил формат. Прямой вывод отменён.");
   directNote=exclusive?(widened?$"Без DSP · {format.BitsPerSample} бит в 32-битном контейнере":"PCM без DSP"):"Общий режим · обработка Windows возможна";
  }
  dsp!.MeasureTruePeak=truePeakEnabled;activeMode=settings.Mode;activeDevice=settings.Device;activeChannelOffset=settings.ChannelOffset;seekProvider?.SetSegment(segment);
 }
 internal static ContinuousSeekProvider CreateAsioSource(ExactWaveStream stream,Preferences preferences,out PausableProvider provider,out DspProvider dsp,bool stereoMix=false,int channelMask=0)
 {
  var source=new PausableProvider(stream);provider=source;IWaveProvider routed=stereoMix?new StereoDownmix(source,channelMask==0?stream.ChannelMask:channelMask):source;dsp=new DspProvider(routed,preferences);return new(dsp,()=>stream.CurrentTime.TotalSeconds,seconds=>source.Seek(TimeSpan.FromSeconds(seconds)));
 }
 void InvalidatePlayback()
 {
  playbackEpoch++;if(output is not null && stoppedHandler is not null)output.PlaybackStopped-=stoppedHandler;stoppedHandler=null;
 }
 void ObserveOutput()
 {
  InvalidatePlayback();var stamp=playbackEpoch;var playingOutput=output!;
  if(playingOutput is not AsioOut)
  {stoppedHandler=(_,e)=>{if(stamp==playbackEpoch && ReferenceEquals(output,playingOutput) && !IsPaused)Ended?.Invoke(e.Exception??(Duration>0 && Position<Duration-.5?new IOException("Аудиовыход остановился до окончания трека. Выбери тот же выход для продолжения."):null));};playingOutput.PlaybackStopped+=stoppedHandler;}
 }
 void StartOutput()
 {
  MediaWork.Interactive();ObserveOutput();IsPaused=false;outputHealth?.Arm();if(output!.PlaybackState!=PlaybackState.Playing)output.Play();
 }
 public void Poll()
 {
  decoded?.Stream.DisposeRetired();
  while(transitions.TryPeek(out var queuedTrack)){if(dsp?.FirBufferedFrames>0 && dsp.PresentedTrack is Track presented && presented.Identity!=queuedTrack.Identity)break;if(!transitions.TryDequeue(out var track))break;ActiveTrack=track;TrackChanged?.Invoke(track);}
  if(asioTransport?.SourceEnded==true && IsPlaying){IsPaused=true;Ended?.Invoke(null);return;}
  if(output is AsioOut asio && asio.HasReachedEnd && IsPlaying){ReleaseOutput();Ended?.Invoke(null);return;}
  CheckOutputHealth();
  if(dspConfigurationPending&&dsp is {} processor)dspConfigurationPending=!processor.TryConfigure(processing);
 }
 DecodedTrack? TakePreparedNext(Track track)
 {
  if(preparedNextTrack?.Identity.Equals(track.Identity,StringComparison.OrdinalIgnoreCase)!=true)return null;
  var value=preparedNext??decoded?.Stream.TakeQueued();preparedNext=null;preparedNextTrack=null;return value;
 }
 public void CancelPreparedNext(){nextGeneration++;nextCancellation?.Cancel();nextCancellation?.Dispose();nextCancellation=null;preparedNextTrack=null;preparedNext?.Dispose();preparedNext=null;decoded?.Stream.ClearQueued();}
 public async Task PrepareNextAsync(Track? next,bool gapless=true,MixChoice mix=default)
 {
  if(next is not null && preparedNextTrack?.Identity.Equals(next.Identity,StringComparison.OrdinalIgnoreCase)==true && preparedGapless==gapless && preparedMix==mix)return;
  CancelPreparedNext();if(next is null || decoded is null)return;
  preparedNextTrack=next;preparedGapless=gapless;preparedMix=mix;nextCancellation=new();var token=nextCancellation.Token;int stamp=nextGeneration;var stream=decoded.Stream;
  DecodedTrack? candidate=null;
  try
  {
   if(next.CuePath is not null && ActiveTrack?.CuePath==next.CuePath && next.Path==initialSourcePath && decoded?.ReusableWavePath is string reuse)
    candidate=new DecodedTrack(new WaveFileReader(reuse));
   else candidate=await decodeTrack(next.Path,token);
   if(next.CuePath is not null)candidate=new DecodedTrack(new CueSegmentStream(candidate,next));
   int overlap=0;
   if(mix.Seconds>0 && ActiveTrack is {CuePath:null} outgoing && next.CuePath is null && outgoing.Identity!=next.Identity
      && ExactWaveStream.SameFormat(stream.WaveFormat,candidate.Stream.WaveFormat) && MixChoice.Supported(stream.WaveFormat)){
    overlap=mix.Frames(stream,candidate.Stream);
    if(overlap>0 && mix.Auto){
     try{overlap=await Task.Run(async()=>{using var probe=await decodeTrack(outgoing.Path,token);return MixChoice.Align(probe.Stream,candidate.Stream,overlap,token);},token);}
     catch(OperationCanceledException){throw;}
     catch(Exception ex){App.Log(ex);}
     finally{candidate.Stream.Position=0;}
    }
   }
   if(readAheadEnabled)await candidate.BufferAsync(next.Path,token);
   else await Task.Run(()=>{using var priority=MediaWork.Foreground();candidate.WarmPrefix(token);},token);
   if(token.IsCancellationRequested || stamp!=nextGeneration || decoded?.Stream!=stream)return;
   candidate.Stream.ReplayGainTrack=next;
   if((gapless || overlap>0) && stream.Queue(candidate,()=>transitions.Enqueue(next),overlap))candidate=null;
   else{preparedNext=candidate;candidate=null;}
  }
  catch(OperationCanceledException){}
  catch(Exception ex){if(stamp==nextGeneration)preparedNextTrack=null;App.Log(ex);}
  finally{candidate?.Dispose();if(stamp==nextGeneration && token.IsCancellationRequested)preparedNextTrack=null;}
 }
 public void SuspendForDeviceLoss(){IsPaused=true;ReleaseOutput();}
 public void Pause()
 {
  if(!IsPlaying)return;App.Trace("Pause: begin");IsPaused=true;if(sharedTransport is not null)sharedTransport.SetPaused(true);else if(asioTransport is not null)asioTransport.SetPaused(true);else if(output is AsioOut){provider!.Pause(true);seekProvider?.TransportPaused(true);}else ReleaseOutput();App.Trace("Pause: done");
 }
 public void Resume(Preferences p)
 {
  if(decoded is null)return;
  try{if(outputHealth?.Failure is {} failure)throw new IOException("Ошибка чтения аудио: "+failure.Message,failure);if(outputHealth?.Problem() is not null)ReleaseOutput();if(sharedTransport is not null && !SharedRouteMatches(p) || asioTransport is not null && !AsioRouteMatches(p))ReleaseOutput();if(output is null)BuildOutput(p);UpdateDsp(p);App.Trace("Resume: play");if(output is AsioOut && IsPaused)dsp?.FadeInAfterSeek();sharedTransport?.SetPaused(false);asioTransport?.SetPaused(false);provider?.Pause(false);seekProvider?.TransportPaused(false);StartOutput();App.Trace("Resume: done");IsPaused=false;}
  catch{ReleaseOutput();IsPaused=true;throw;}
 }
 public void Seek(double seconds,Preferences p)
 {
  if(decoded is null || !double.IsFinite(seconds))return;MediaWork.Interactive();bool playing=IsPlaying;
  seconds=Math.Clamp(seconds,0,Math.Max(0,Duration-.001));if(segment is {} range)seconds=Math.Clamp(seconds,range.Start,Math.Max(range.Start,range.End-1d/SourceFormat!.SampleRate));
  var pausedTransport=sharedTransport??asioTransport?.Envelope;
  if(pausedTransport is not null && (!playing || double.IsFinite(System.Threading.Volatile.Read(ref pausedSeek))))
  {
   var stream=decoded.Stream;var seek=seekProvider;var processor=dsp;double destination=seconds;pausedSeek=destination;
   pausedTransport.SetPaused(true);pausedTransport.WhenQuiet(()=>{seek?.CommitPending();stream.CurrentTime=TimeSpan.FromSeconds(destination);processor?.Reset();System.Threading.Interlocked.CompareExchange(ref pausedSeek,double.NaN,destination);});if(playing)pausedTransport.SetPaused(false);return;
  }
  if(playing && seekProvider is not null && seekProvider.TrySeek(seconds))
  {
   ObserveOutput();App.Trace("Seek: continuous "+seconds);return;
  }
  App.Trace("Seek: reposition stopped output");
  if(output is AsioOut)provider!.Pause(true);
  else if(output is not null)
  {
   // Only an already drained/stopped renderer needs restarting. Normal seeks stay continuous.
   InvalidatePlayback();try{output.Stop();}catch{ReleaseOutput();IsPaused=true;throw;}
  }
  App.Trace("Seek: position");
  seekProvider?.CommitPending();
  var position=TimeSpan.FromSeconds(seconds);if(provider is not null)provider.Seek(position);else decoded.Stream.CurrentTime=position;
  dsp?.Reset();dsp?.FadeInAfterSeek();
  if(playing)Resume(p);else IsPaused=true;
 }
 void ReleaseOutput()
 {
  generation++;pendingRecoveryConfirmation=false;InvalidatePlayback();var old=output;output=null;sharedTransport?.CancelPending();asioTransport?.Envelope.CancelPending();
  if(old is AsioOut asio && asioResetHandler is not null)asio.DriverResetRequest-=asioResetHandler;
  asioResetHandler=null;if(outputHealth is not null)lastHealthDiagnostics=outputHealth.Detail+"\n"+(decoded?.Stream.InputDiagnostics??"");outputHealth=null;
  try{App.Trace("Output: stop "+old?.GetType().Name);provider?.Pause(true);old?.Stop();seekProvider?.CommitPending();if(decoded is not null && dsp?.FirBufferedFrames is long buffered && buffered>0 && seekProvider is not null){var stream=decoded.Stream;stream.Position=Math.Max(0,stream.Position-buffered*stream.WaveFormat.BlockAlign);}double destination=System.Threading.Volatile.Read(ref pausedSeek);if(double.IsFinite(destination) && decoded is not null)decoded.Stream.CurrentTime=TimeSpan.FromSeconds(destination);}
  finally{App.Trace("Output: dispose");try{old?.Dispose();}finally{sharedTransport=null;asioTransport=null;pausedSeek=double.NaN;activeMode=activeDevice="";provider=null;seekProvider=null;dsp?.Dispose();dsp=null;dspConfigurationPending=false;endpoint?.Dispose();endpoint=null;App.Trace("Output: released");}}
 }
 public void Stop(){segment=null;CancelPreparedNext();while(transitions.TryDequeue(out _)){}ReleaseOutput();decoded?.Dispose();decoded=null;ActiveTrack=null;IsPaused=false;OutputFormat=null;Route="";directNote="";mixToStereo=duplicateMono=false;routedChannels=0;routingNote="";}
 public void Dispose()=>Stop();
 public static string Describe(WaveFormat? f)=>f is null?"—":Localizer.Language=="en"?$"{f.BitsPerSample} bit / {f.SampleRate/1000d:0.###} kHz · {f.Channels} ch.":$"{f.BitsPerSample} бит / {f.SampleRate/1000d:0.###} кГц · {f.Channels} кан.";
}
