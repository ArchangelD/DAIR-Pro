using NAudio.Wave;
namespace DAIRPro;

// Reposition inside the render callback, keeping WASAPI and Bluetooth running.
// The existing endpoint buffer drains normally; only 8 ms on either side of the cut are faded.
internal sealed class ContinuousSeekProvider : IWaveProvider
{
 readonly DspProvider dsp;readonly Func<double> getPosition;readonly Action<double> seek;
 internal ContinuousSeekProvider(ExactWaveStream stream,DspProvider dsp):this(dsp,()=>stream.CurrentTime.TotalSeconds,seconds=>stream.CurrentTime=TimeSpan.FromSeconds(seconds)){}
 internal ContinuousSeekProvider(DspProvider dsp,Func<double> getPosition,Action<double> seek){this.dsp=dsp;this.getPosition=()=>Math.Max(0,getPosition()-dsp.FirBufferedFrames/(double)dsp.WaveFormat.SampleRate);this.seek=seek;fadeFrames=Math.Max(2,(int)Math.Round(dsp.WaveFormat.SampleRate*.008));}
 readonly object gate=new();double observedPosition;
 readonly int fadeFrames;
 double? target;int fadeRemaining;bool drained;
 (double Start,double End)? segment;bool transportPaused,segmentSeek;
 internal void TransportPaused(bool value){lock(gate)transportPaused=value;}
 internal void SetSegment((double Start,double End)? value)
 {
  lock(gate)
  {
   if(segmentSeek){target=null;fadeRemaining=0;segmentSeek=false;}
   segment=value;if(value is not { } range)return;
   if(target is double requested)target=Math.Clamp(requested,range.Start,range.End-1d/WaveFormat.SampleRate);
   double position=getPosition();if(drained || position<range.Start || position>=range.End){target=range.Start;fadeRemaining=fadeFrames;drained=false;segmentSeek=true;}
  }
 }
 public WaveFormat WaveFormat=>dsp.WaveFormat;
 public double Position {get{if(!Monitor.TryEnter(gate))return Volatile.Read(ref observedPosition);try{double value=target??getPosition();Volatile.Write(ref observedPosition,value);return value;}finally{Monitor.Exit(gate);}}}
 public bool TrySeek(double seconds)
 {
  lock(gate)
  {
   if(drained)return false;
   target=segment is {} range?Math.Clamp(seconds,range.Start,Math.Max(range.Start,range.End-1d/WaveFormat.SampleRate)):seconds;segmentSeek=false;
   // Rapid clicks replace the destination without extending an ongoing fade-out.
   if(fadeRemaining==0)fadeRemaining=fadeFrames;
   return true;
  }
 }
 public void CommitPending()
 {
  lock(gate)
  {
   if(target is not double seconds)return;
   seek(seconds);target=null;fadeRemaining=0;drained=false;segmentSeek=false;
   dsp.Reset();dsp.FadeInAfterSeek();
  }
 }
 public int Read(byte[] buffer,int offset,int count)
 {
  lock(gate)
  {
   int total=0,align=WaveFormat.BlockAlign,bytes=WaveFormat.BitsPerSample/8;
   count-=count%align;
   while(total<count)
   {
    if(target is null)
    {
     if(segment is {} range && !transportPaused)
     {
      int rate=WaveFormat.SampleRate;long remaining=(long)Math.Round(range.End*rate)-(long)Math.Round(getPosition()*rate);
      if(remaining<=0){seek(range.Start);dsp.Reset();dsp.FadeInAfterSeek();drained=false;continue;}
      long frames=remaining>fadeFrames?remaining-fadeFrames:remaining;
      int loopBytes=(int)Math.Min(count-total,frames*align);int loopRead=dsp.Read(buffer,offset+total,loopBytes);
      if(loopRead==0)throw new System.IO.InvalidDataException("Повтор фрагмента: аудио закончилось раньше выбранной границы.");
      if(remaining<=fadeFrames)
       for(int frame=0;frame<loopRead;frame+=align)
       {
        double gain=.5-.5*Math.Cos(Math.PI*Math.Clamp((remaining-frame/align-1d)/(fadeFrames-1),0,1));
        for(int channel=0;channel<WaveFormat.Channels;channel++)
        {var sample=buffer.AsSpan(offset+total+frame+channel*bytes,bytes);DspProvider.Encode(sample,WaveFormat,DspProvider.Decode(sample,WaveFormat)*gain);}
       }
      total+=loopRead;continue;
     }
     int read=dsp.Read(buffer,offset+total,count-total);drained=read==0;return total+read;
    }
    int size=Math.Min(count-total,fadeRemaining*align);
    long segmentRemaining=long.MaxValue;
    if(segment is {} bounds && !segmentSeek && getPosition()>=bounds.Start)segmentRemaining=Math.Max(0,(long)Math.Round(bounds.End*WaveFormat.SampleRate)-(long)Math.Round(getPosition()*WaveFormat.SampleRate));
    int oldSize=(int)Math.Min(size,segmentRemaining>int.MaxValue?size:segmentRemaining*align);
    int readOld=oldSize>0?dsp.Read(buffer,offset+total,oldSize):0;
    // Reaching the old end must not stop the renderer while a seek is pending.
    for(int frame=0;frame<size;frame+=align)
    {
     double gain=.5-.5*Math.Cos(Math.PI*(fadeRemaining-1d)/(fadeFrames-1));
     if(segmentRemaining<fadeFrames)gain=Math.Min(gain,.5-.5*Math.Cos(Math.PI*Math.Clamp((segmentRemaining-frame/align-1d)/(fadeFrames-1),0,1)));
     for(int channel=0;channel<WaveFormat.Channels;channel++)
     {
      var sample=buffer.AsSpan(offset+total+frame+channel*bytes,bytes);
      double value=frame<readOld?DspProvider.Decode(sample,WaveFormat):0;
      DspProvider.Encode(sample,WaveFormat,value*gain);
     }
     --fadeRemaining;
    }
    total+=size;
    if(fadeRemaining==0)CommitPending();
   }
   return total;
  }
 }
}
