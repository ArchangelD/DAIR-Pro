using NAudio.Wave;
namespace DAIRPro;

// Shared-mode playback remains active while paused, but consumes no music once
// its short envelope reaches zero. Stable playback is a byte-for-byte pass-through.
internal sealed class SharedTransportProvider : IWaveProvider
{
 readonly object gate=new();IWaveProvider source;readonly int fadeFrames;
 double gain,startGain,target=1;int remaining;
 TaskCompletionSource? quiet;Action? whenQuiet;bool resumeAfterAction;
 internal SharedTransportProvider(IWaveProvider source,bool fadeIn=true)
 {this.source=source;WaveFormat=source.WaveFormat;fadeFrames=Math.Max(2,(int)Math.Round(WaveFormat.SampleRate*.008));remaining=fadeIn?fadeFrames:0;if(!fadeIn)gain=startGain=1;}
 public WaveFormat WaveFormat{get;}
 void Ramp(double value){startGain=gain;target=value;remaining=fadeFrames;}
 internal void SetPaused(bool paused)
 {
  lock(gate)
  {
   if(!paused && whenQuiet is not null && target==0){resumeAfterAction=true;return;}
   if(paused)resumeAfterAction=false;
   double value=paused?0:1;if(target!=value)Ramp(value);
   if(gain==0 && value==0)CompleteQuiet();
  }
 }
 internal Task WaitForQuiet()
 {lock(gate){if(gain==0 && target==0)return Task.CompletedTask;quiet??=new(TaskCreationOptions.RunContinuationsAsynchronously);return quiet.Task;}}
 internal void ForceQuiet()
 {lock(gate){gain=startGain=target=0;remaining=0;CompleteQuiet();}}
 internal void CancelPending()
 {lock(gate){whenQuiet=null;resumeAfterAction=false;quiet?.TrySetCanceled();quiet=null;}}
 internal void ReplaceSource(IWaveProvider next)
 {
  lock(gate)
  {
   if(gain!=0 || target!=0)throw new InvalidOperationException("Shared source can only change during silence.");
   if(!ExactWaveStream.SameFormat(WaveFormat,next.WaveFormat))throw new InvalidOperationException("Shared source format changed.");
   source=next;
  }
 }
 internal void WhenQuiet(Action action)
 {lock(gate){whenQuiet=action;if(gain==0 && target==0)CompleteQuiet();}}
 void CompleteQuiet()
 {
  quiet?.TrySetResult();quiet=null;
  var action=whenQuiet;whenQuiet=null;action?.Invoke();
  if(resumeAfterAction){resumeAfterAction=false;Ramp(1);}
 }
 void Silence(byte[] buffer,int offset,int count)
 {
  if(WaveFormat.Encoding==WaveFormatEncoding.Pcm && WaveFormat.BitsPerSample==8)Array.Fill(buffer,(byte)128,offset,count);
  else Array.Clear(buffer,offset,count);
 }
 public int Read(byte[] buffer,int offset,int count)
 {
  lock(gate)
  {
   int align=WaveFormat.BlockAlign,bytes=WaveFormat.BitsPerSample/8,total=0;count-=count%align;
   while(total<count)
   {
    if(gain==0 && target==0){Silence(buffer,offset+total,count-total);return count;}
    if(remaining==0)return total+source.Read(buffer,offset+total,count-total);
    int size=Math.Min(count-total,remaining*align),read=source.Read(buffer,offset+total,size);
    // A requested pause must not signal EOF before its render buffer becomes silent.
    if(read<size && target==0){Silence(buffer,offset+total+read,size-read);read=size;}
    for(int frame=0;frame<read;frame+=align)
    {
     double progress=(fadeFrames-remaining)/(fadeFrames-1d);
     gain=startGain+(target-startGain)*(.5-.5*Math.Cos(Math.PI*progress));
     for(int channel=0;channel<WaveFormat.Channels;channel++)
     {
      var sample=buffer.AsSpan(offset+total+frame+channel*bytes,bytes);
      DspProvider.Encode(sample,WaveFormat,DspProvider.Decode(sample,WaveFormat)*gain);
     }
     if(--remaining==0){gain=target;if(gain==0)CompleteQuiet();}
    }
    total+=read;if(read<size)return total;
   }
   return total;
  }
 }
}
