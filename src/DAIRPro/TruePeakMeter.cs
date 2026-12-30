using NAudio.Wave;
namespace DAIRPro;

// Four-phase, 12-tap FIR from ITU-R BS.1770 Annex 2, Table 2.
// https://www.itu.int/rec/R-REC-BS.1770
// Always evaluates all four phases, including Hi-Res. This is an estimate,
// not a certified meter or a limiter. Measurement never modifies audio.
internal sealed class TruePeakMeter
{
 static readonly double[][] coefficients=
 [
  [.001708984375,.010986328125,-.0196533203125,.033203125,-.0594482421875,.1373291015625,.97216796875,-.102294921875,.047607421875,-.026611328125,.014892578125,-.00830078125],
  [-.0291748046875,.029296875,-.0517578125,.089111328125,-.16650390625,.465087890625,.77978515625,-.2003173828125,.1015625,-.0582275390625,.0330810546875,-.0189208984375],
  [-.0189208984375,.0330810546875,-.0582275390625,.1015625,-.2003173828125,.77978515625,.465087890625,-.16650390625,.089111328125,-.0517578125,.029296875,-.0291748046875],
  [-.00830078125,.014892578125,-.026611328125,.047607421875,-.102294921875,.97216796875,.1373291015625,-.0594482421875,.033203125,-.0196533203125,.010986328125,.001708984375]
 ];
 readonly double[][] history;readonly int[] cursors;
 internal double SamplePeak {get;private set;}
 internal double Peak {get;private set;}
 internal TruePeakMeter(int channels){history=Enumerable.Range(0,channels).Select(_=>new double[24]).ToArray();cursors=new int[channels];}
 internal void Push(double value,int channel)
 {
  if(!double.IsFinite(value))value=0;
  SamplePeak=Math.Max(SamplePeak,Math.Abs(value));Peak=Math.Max(Peak,Math.Abs(value));
  int cursor=cursors[channel];var data=history[channel];data[cursor]=data[cursor+12]=value;
  for(int phase=0;phase<4;phase++)
  {
   var c=coefficients[phase];double sum=0;for(int tap=0;tap<12;tap++)sum+=data[cursor+tap]*c[tap];
   Peak=Math.Max(Peak,Math.Abs(sum));
  }
  cursors[channel]=cursor==0?11:cursor-1;
 }
 internal void Measure(byte[] buffer,int offset,int count,WaveFormat format)
 {
  int bytes=format.BitsPerSample/8;
  for(int frame=offset;frame+format.BlockAlign<=offset+count;frame+=format.BlockAlign)
   for(int ch=0;ch<format.Channels;ch++)Push(DspProvider.Decode(buffer.AsSpan(frame+ch*bytes,bytes),format),ch);
 }
 internal void Finish(){for(int i=0;i<12;i++)for(int ch=0;ch<history.Length;ch++)Push(0,ch);}
 internal void Reset(){foreach(var channel in history)Array.Clear(channel);Array.Clear(cursors);SamplePeak=Peak=0;}
}
