using System.IO;
using NAudio.Wave;
namespace DAIRPro;

// The driver always receives a complete buffer, including at EOF and while a
// replacement decoder is preparing. Only the UI thread reports musical EOF.
internal sealed class AsioTransportProvider : IWaveProvider
{
 readonly object gate=new();readonly SharedTransportProvider envelope;int ended;
 internal AsioTransportProvider(IWaveProvider source){envelope=new(source,fadeIn:false);}
 internal SharedTransportProvider Envelope=>envelope;
 public WaveFormat WaveFormat=>envelope.WaveFormat;
 internal bool SourceEnded=>Volatile.Read(ref ended)!=0;
 internal void SetPaused(bool value){lock(gate){if(!value)Volatile.Write(ref ended,0);envelope.SetPaused(value);}}
 internal void ReplaceSource(IWaveProvider next){lock(gate){envelope.ReplaceSource(next);Volatile.Write(ref ended,0);}}
 public int Read(byte[] buffer,int offset,int count)
 {
  lock(gate)
  {
   int read=envelope.Read(buffer,offset,count);
   if(read<count){Array.Clear(buffer,offset+read,count-read);envelope.ForceQuiet();Volatile.Write(ref ended,1);}
   return count;
  }
 }
}

public sealed partial class AudioPlayer
{
 bool AsioRouteMatches(Preferences settings)=>asioTransport is not null && decoded is not null && output?.PlaybackState==PlaybackState.Playing && activeMode=="ASIO" && settings.Mode==activeMode && settings.Device==activeDevice && settings.ChannelOffset==activeChannelOffset && channelMode==ChannelLayout.Mode(settings.MultichannelMode) && outputHealth?.Problem() is null;
 async Task ReplaceAsioTrackAsync(Track track,Preferences settings,CancellationToken ct,Func<double?>? initialPosition,bool startPaused)
 {
  ct.ThrowIfCancellationRequested();var warmed=TakePreparedNext(track);CancelPreparedNext();while(transitions.TryDequeue(out _)){}InvalidatePlayback();int stamp=++generation;
  var transport=asioTransport!;var renderer=output!;IsPaused=true;transport.SetPaused(true);DecodedTrack? candidate=warmed;
  try
  {
   try{await transport.Envelope.WaitForQuiet().WaitAsync(TimeSpan.FromMilliseconds(250),ct);}
   catch(TimeoutException){transport.Envelope.ForceQuiet();}
   ct.ThrowIfCancellationRequested();if(stamp!=generation)throw new OperationCanceledException();
   candidate??=await decodeTrack(track.Path,ct);
   ct.ThrowIfCancellationRequested();if(stamp!=generation)throw new OperationCanceledException();
   if(warmed is null && track.CuePath is not null)candidate=new(new CueSegmentStream(candidate,track));
   if(readAheadEnabled)await candidate.BufferAsync(track.Path,ct);
   ct.ThrowIfCancellationRequested();if(stamp!=generation)throw new OperationCanceledException();
   var raw=candidate.Stream.WaveFormat;
   if(raw.Channels is <1 or >8 || raw.Encoding is not WaveFormatEncoding.Pcm and not WaveFormatEncoding.IeeeFloat || raw.BitsPerSample is not 16 and not 24 and not 32 || raw.Encoding==WaveFormatEncoding.IeeeFloat && raw.BitsPerSample!=32)throw new NotSupportedException("Не поддерживается декодированный формат: "+Describe(raw));
   bool nextMix=ChannelLayout.Mix(settings.MultichannelMode,raw.Channels,channelCapacity);
   // ASIO's integer container is always PCM32: 16/24/32-bit files can share it
   // without reducing precision or resampling. Float stays a distinct format.
   WaveFormat wire=raw.Encoding==WaveFormatEncoding.Pcm?new WaveFormat(raw.SampleRate,32,nextMix?2:raw.Channels):WaveFormat.CreateIeeeFloatWaveFormat(raw.SampleRate,nextMix?2:raw.Channels);
   candidate.Stream.ReplayGainTrack=track;
   if(initialPosition?.Invoke() is double seconds && double.IsFinite(seconds)){SetInitialPosition(candidate.Stream,seconds);if(readAheadEnabled)await candidate.BufferReadyAsync(ct);}
   ct.ThrowIfCancellationRequested();if(stamp!=generation)throw new OperationCanceledException();
   if(AsioRouteMatches(settings) && ReferenceEquals(transport,asioTransport) && ExactWaveStream.SameFormat(transport.WaveFormat,wire) && (nextMix || mixToStereo || candidate.Stream.ChannelMask==decoded!.Stream.ChannelMask))
   {
    var nextProcessing=previewEqualizer is null?settings:settings.ForEqualizerPreview(previewEqualizer);candidate.Stream.ConfigureReplayGain(nextProcessing);
    var nextSeek=CreateAsioSource(candidate.Stream,nextProcessing,out var nextProvider,out var nextDsp,nextMix,candidate.Stream.ChannelMask);nextDsp.MeasureTruePeak=truePeakEnabled;
    transport.ReplaceSource(nextSeek);var previous=decoded;decoded=candidate;candidate=null;provider=nextProvider;dsp=nextDsp;seekProvider=nextSeek;pausedSeek=double.NaN;
    ActiveTrack=track;initialSourcePath=track.Path;previous?.Dispose();ConfigureChannelRouting(settings,channelCapacity);UpdateDsp(settings);seekProvider.SetSegment(segment);
    if(startPaused){IsPaused=true;}else{transport.SetPaused(false);StartOutput();}
   }
   else
   {
    // A different rate, channel map/container, route or unhealthy driver requires
    // the normal exact-format initialization. Never resample just to reuse ASIO.
    Stop();decoded=candidate;candidate=null;ActiveTrack=track;initialSourcePath=track.Path;
    try{BuildOutput(settings);if(startPaused){IsPaused=true;provider?.Pause(true);seekProvider?.TransportPaused(true);asioTransport?.SetPaused(true);sharedTransport?.SetPaused(true);}else StartOutput();}catch{Stop();throw;}
   }
  }
  catch(OperationCanceledException){throw;}
  catch{if(stamp==generation)Stop();throw;}
  finally{candidate?.Dispose();}
 }
}
