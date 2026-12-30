using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DairSuperEqPilot;

// Managed host for the replaceable upstream LGPL DLL. One independent state per channel.
// Output is already sample-aligned with input, but may be delivered in batches.
public sealed class SuperEqBank : IDisposable
{
    const int Block = 8191;
    public const int MaxInput = 4096;
    public const int RequiredOutput = MaxInput + Block + 1;
    readonly int channels, sampleRate;
    readonly double[] bands;
    readonly State[] states;
    readonly float[] mono = new float[MaxInput];
    readonly float[][] outputs;
    long received, produced;
    bool complete, disposed;

    [DllImport("SuperEQ.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern int se_abi_version();
    [DllImport("SuperEQ.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr se_create(int rate, double[] gainDb);
    [DllImport("SuperEQ.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern void se_destroy(IntPtr handle);
    [DllImport("SuperEQ.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern int se_process(State state, float[] input, int frames, [Out] float[] output, int capacity);

    sealed class State : SafeHandleZeroOrMinusOneIsInvalid
    {
        public State(IntPtr p) : base(true) { SetHandle(p); }
        protected override bool ReleaseHandle() { se_destroy(handle); return true; }
    }

    public SuperEqBank(int rate, int channels, double[] gains)
    {
        if(channels is <1 or >8 || rate is <8000 or >384000 || gains.Length != 18)
            throw new ArgumentException("Unsupported FIR parameters.");
        if(se_abi_version()!=1) throw new InvalidDataException("Incompatible SuperEQ ABI.");
        sampleRate=rate; this.channels=channels; bands=(double[])gains.Clone();
        states=new State[channels]; outputs=new float[channels][];
        try {
            for(int c=0;c<channels;c++) {
                var h=new State(se_create(rate,bands));
                if(h.IsInvalid){h.Dispose();throw new InvalidDataException("SuperEQ initialization failed.");}
                states[c]=h; outputs[c]=new float[RequiredOutput];
            }
        } catch { Dispose(); throw; }
    }

    public long ReceivedFrames => received;
    public long ProducedFrames => produced;

    // Output and input spans are interleaved, return the number of OUTPUT FRAMES.
    public int Push(ReadOnlySpan<float> input, Span<float> output)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if(complete) throw new InvalidOperationException("Stream is completed.");
        if(input.Length%channels!=0 || input.Length/channels>MaxInput)
            throw new ArgumentException("Invalid input frame count.");
        if(output.Length < RequiredOutput*channels) throw new ArgumentException("Short output buffer.");
        int frames=input.Length/channels;
        if(frames==0) return 0;
        received+=frames;
        int n=Process(input,frames,output,received-produced);
        produced+=n;
        return n;
    }

    // Zero-pad the internal FFT and return precisely the original input length.
    // Call repeatedly until 0; never emits the zero-padding itself.
    public int Drain(Span<float> output)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if(output.Length < RequiredOutput*channels) throw new ArgumentException("Short output buffer.");
        complete=true;
        if(produced==received)return 0;
        for(int i=0;i<4;i++) {
            int n=Process(ReadOnlySpan<float>.Empty,MaxInput,output,received-produced);
            if(n!=0){produced+=n;return n;}
        }
        throw new InvalidDataException("SuperEQ did not finish buffered samples.");
    }

    int Process(ReadOnlySpan<float> input,int frames,Span<float> output,long maxOutput)
    {
        int n=-1;
        for(int c=0;c<channels;c++) {
            if(input.IsEmpty) Array.Clear(mono,0,frames);
            else for(int i=0;i<frames;i++) mono[i]=input[i*channels+c];
            int actual=se_process(states[c],mono,frames,outputs[c],RequiredOutput);
            if(actual<0 || (n>=0 && actual!=n)) throw new InvalidDataException("SuperEQ channel output mismatch.");
            n=actual;
        }
        n=(int)Math.Min(n,maxOutput);
        for(int i=0;i<n;i++) for(int c=0;c<channels;c++) output[i*channels+c]=outputs[c][i];
        return n;
    }

    public void Dispose()
    {
        if(disposed)return; disposed=true;
        foreach(var state in states) state?.Dispose();
    }
}
