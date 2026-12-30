using NAudio.Wave;
using DairSuperEqPilot;
namespace DAIRPro;

// Read-ahead aligned to the original PCM sample index. Provides exact dry PCM,
// FIR float samples, and original replay-gain metadata for each returned frame.
internal sealed class FirAlignedInput : IDisposable
{
    readonly IWaveProvider source;
    readonly IReplayGainSource? metadata;
    readonly int channels, bytes, align;
    readonly Queue<byte> raw=new(), history=new();
    int discardFrames;
    readonly Queue<float> wet=new(), previousWet=new();
    SuperEqBank? previousFilter;int previousDiscard,fadeRemaining,fadeFrames;
    readonly float[] previousOutput;
    readonly Queue<ReplayGainSpan> gains=new();
    readonly byte[] readBuffer;
    readonly float[] monoInput, firOutput;
    SuperEqBank filter;
    bool eof;
    long timelineFrames;
    internal FirAlignedInput(IWaveProvider source, double[] bands)
    {
        this.source=source;metadata=source as IReplayGainSource;
        channels=source.WaveFormat.Channels; bytes=source.WaveFormat.BitsPerSample/8;
        align=source.WaveFormat.BlockAlign;
        readBuffer=new byte[SuperEqBank.MaxInput*align];
        monoInput=new float[SuperEqBank.MaxInput*channels];
        firOutput=new float[SuperEqBank.RequiredOutput*channels];previousOutput=new float[firOutput.Length];
        filter=new(source.WaveFormat.SampleRate,channels,bands);
    }
    internal long BufferedFrames=>System.Threading.Interlocked.Read(ref timelineFrames);
    internal List<ReplayGainSpan> GainSpans {get;}=new();
    internal int Read(byte[] buffer,int offset,int count,Span<float> output)
    {
        int wanted=count/align;
        if(output.Length<wanted*channels)throw new ArgumentException("FIR output capacity");
        while((wet.Count/channels<wanted || previousFilter is not null && previousWet.Count/channels<Math.Min(wanted,fadeRemaining)) && (!eof || filter.ProducedFrames<filter.ReceivedFrames || previousFilter is not null && previousFilter.ProducedFrames<previousFilter.ReceivedFrames))
        {
            int read=eof?0:source.Read(readBuffer,0,readBuffer.Length);
            if(read>0)
            {
                if(read%align!=0)throw new System.IO.InvalidDataException("Partial PCM frame");
                int frames=read/align;
                var spans=metadata?.GainSpans;var fallback=metadata?.CurrentGain??new ReplayGainSpan(0,null,1);
                int spanIndex=0;
                for(int f=0;f<frames;f++) {
                    if(spans is not null)while(spanIndex+1<spans.Count && f>=spans[spanIndex].EndFrame)spanIndex++;
                    gains.Enqueue(spans?.Count>0?spans[spanIndex]:fallback);
                }
                for(int i=0;i<read;i++)raw.Enqueue(readBuffer[i]);
                for(int i=0;i<frames*channels;i++)monoInput[i]=(float)DspProvider.Decode(readBuffer.AsSpan(i*bytes,bytes),source.WaveFormat);
                int produced=filter.Push(monoInput.AsSpan(0,frames*channels),firOutput);
                EnqueueWet(produced);
                if(previousFilter is not null)EnqueuePrevious(previousFilter.Push(monoInput.AsSpan(0,frames*channels),previousOutput));
            }
            else
            {
                eof=true;int produced=filter.Drain(firOutput);
                EnqueueWet(produced);
                int oldProduced=previousFilter?.Drain(previousOutput)??0;if(oldProduced>0)EnqueuePrevious(oldProduced);
                if(produced==0 && oldProduced==0)break;
            }
        }
        int n=Math.Min(wanted,wet.Count/channels);
        GainSpans.Clear();
        for(int i=0;i<n*align;i++){byte value=raw.Dequeue();buffer[offset+i]=value;history.Enqueue(value);}
        while(history.Count>8192*align)history.Dequeue();
        for(int f=0;f<n;f++){
            double blend=fadeRemaining>0?1-fadeRemaining/(double)fadeFrames:1;
            for(int c=0;c<channels;c++){float current=wet.Dequeue();if(previousFilter is not null && previousWet.Count>0)current=(float)(previousWet.Dequeue()*(1-blend)+current*blend);output[f*channels+c]=current;}
            if(fadeRemaining>0 && --fadeRemaining==0)ClearPrevious();
        }
        for(int i=0;i<n;i++)
        {
            var next=gains.Dequeue();
            if(GainSpans.Count>0 && ReferenceEquals(GainSpans[^1].Track,next.Track) && GainSpans[^1].Gain==next.Gain)GainSpans[^1]=next with{EndFrame=i+1};
            else GainSpans.Add(next with{EndFrame=i+1});
        }
        System.Threading.Interlocked.Exchange(ref timelineFrames,raw.Count/align);
        return n*align;
    }

    void EnqueueWet(int produced)
    {
        int skip=Math.Min(discardFrames,produced);
        discardFrames-=skip;
        for(int i=skip*channels;i<produced*channels;i++)wet.Enqueue(firOutput[i]);
    }
    void EnqueuePrevious(int produced)
    {
        int skip=Math.Min(previousDiscard,produced);previousDiscard-=skip;
        for(int i=skip*channels;i<produced*channels;i++)previousWet.Enqueue(previousOutput[i]);
    }
    void ClearPrevious(){previousFilter?.Dispose();previousFilter=null;previousWet.Clear();fadeRemaining=0;previousDiscard=0;}
    // Preserve pending raw frames and warm start the new filter from recent history.
    internal void Reconfigure(double[] bands)
    {
        var next=new SuperEqBank(source.WaveFormat.SampleRate,channels,bands);
        byte[] prefix=history.ToArray(), pending=raw.ToArray();
        ClearPrevious();previousFilter=filter;previousDiscard=discardFrames;foreach(float sample in wet)previousWet.Enqueue(sample);fadeRemaining=fadeFrames=Math.Max(2,source.WaveFormat.SampleRate/20);
        filter=next;wet.Clear();discardFrames=prefix.Length/align;
        void Feed(byte[] input)
        {
            for(int at=0;at<input.Length;at+=readBuffer.Length)
            {
                int n=Math.Min(readBuffer.Length,input.Length-at);
                for(int i=0;i<n/bytes;i++)monoInput[i]=(float)DspProvider.Decode(input.AsSpan(at+i*bytes,bytes),source.WaveFormat);
                EnqueueWet(filter.Push(monoInput.AsSpan(0,n/bytes),firOutput));
            }
        }
        Feed(prefix);Feed(pending);
    }

    // Only on a transport discontinuity (seek or new track).
    internal void Reset(double[] bands)
    {
        var next=new SuperEqBank(source.WaveFormat.SampleRate,channels,bands);
        ClearPrevious();filter.Dispose();filter=next;raw.Clear();wet.Clear();gains.Clear();history.Clear();GainSpans.Clear();eof=false;discardFrames=0;
        System.Threading.Interlocked.Exchange(ref timelineFrames,0);
    }
    public void Dispose(){ClearPrevious();filter.Dispose();}
}

