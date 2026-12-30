using NAudio.Wave;
namespace DAIRPro;

// Same-format stereo overlap: do not touch the exact/bit-perfect output paths.
public readonly record struct MixChoice(int Seconds,bool Auto)
{
 internal static MixChoice From(Preferences p)=>p.Mode=="WASAPI Shared" && p.TrackTransition is "crossfade" or "automix"
  ?new(Math.Clamp(p.CrossfadeSeconds,1,12),p.TrackTransition=="automix"):default;
 internal static bool Supported(WaveFormat f)=>f.Channels==2 && (f.Encoding==WaveFormatEncoding.Pcm && f.BitsPerSample is 16 or 24 or 32 || f.Encoding==WaveFormatEncoding.IeeeFloat && f.BitsPerSample==32);
 internal int Frames(WaveStream a,WaveStream b)
 {
  int frame=a.WaveFormat.BlockAlign,rate=a.WaveFormat.SampleRate;
  long requested=(long)rate*Seconds;
  long available=Math.Min((a.Length-a.Position)/frame,b.Length/frame)/2;
  return available>=rate/2? (int)Math.Min(requested,available):0;
 }
 internal static void Blend(Span<byte> outgoing,ReadOnlySpan<byte> incoming,WaveFormat format,int start,int length,double outGain,double inGain)
 {
  int size=format.BitsPerSample/8,frame=format.BlockAlign;
  for(int p=0;p<outgoing.Length;p+=frame){
   double t=Math.Clamp((start+p/frame)/(double)Math.Max(1,length-1),0,1);
   double w=.5-.5*Math.Cos(Math.PI*t);
   for(int c=0;c<frame;c+=size){
    var a=outgoing.Slice(p+c,size);var b=incoming.Slice(p+c,size);
    double v=(1-w)*outGain*DspProvider.Decode(a,format)+w*inGain*DspProvider.Decode(b,format);
    DspProvider.Encode(a,format,double.IsFinite(v)?Math.Clamp(v,-1,1):0);
   }
  }
 }
 // Score alignment of transient accents in short envelopes, without changing tempo.
 // Weak or ambiguous evidence deliberately falls back to the requested overlap.
 internal static int Align(WaveStream a,WaveStream b,int nominal,CancellationToken cancel)
 {
  var f=b.WaveFormat;if(!ExactWaveStream.SameFormat(a.WaveFormat,f))return nominal;
  int hop=Math.Max(1,f.SampleRate/50),radius=25,reference=nominal/hop;
  if(reference<50)return nominal;
  int blocks=reference+radius;long tail=a.Length/f.BlockAlign;
  if(tail<(long)blocks*hop || b.Length/f.BlockAlign<(long)blocks*hop)return nominal;
  a.Position=(tail-(long)blocks*hop)*f.BlockAlign;b.Position=0;
  var left=Envelope(a,blocks,hop,cancel);var right=Envelope(b,blocks,hop,cancel);
  return AlignedFrames(left,right,hop,nominal,radius);
 }
 internal static int AlignedFrames(double[] left,double[] right,int hop,int nominal,int radius)
 {
  int reference=nominal/hop,best=reference;double top=0,baseScore=0;
  for(int length=reference-radius;length<=reference+radius;length++){
   if(length<=0 || length>left.Length || length>right.Length)continue;
   int offset=left.Length-length;double dot=0,aa=0,bb=0;int accents=0;
   for(int k=0;k<length;k++){
    double x=left[offset+k],y=right[k];dot+=x*y;aa+=x*x;bb+=y*y;if(x>.008 && y>.008)accents++;
   }
   double score=accents>=2 && aa>1e-5 && bb>1e-5 ?dot/Math.Sqrt(aa*bb):0;
   if(length==reference)baseScore=score;
   score-=.08*Math.Abs(length-reference)/Math.Max(1,radius);
   if(score>top){top=score;best=length;}
  }
  return top>=.25 && top>baseScore+.05 ? best*hop:nominal;
 }
 static double[] Envelope(WaveStream s,int blocks,int hop,CancellationToken token)
 {
  var f=s.WaveFormat;int size=f.BitsPerSample/8,frame=f.BlockAlign;
  var buffer=new byte[hop*frame];var result=new double[blocks];double prior=0;
  for(int n=0;n<blocks;n++){
   token.ThrowIfCancellationRequested();int read=0,r;
   while(read<buffer.Length && (r=s.Read(buffer,read,buffer.Length-read))>0)read+=r;
   double energy=0;int count=0;
   for(int i=0;i+frame<=read;i+=frame*4){double l=DspProvider.Decode(buffer.AsSpan(i,size),f),rgt=DspProvider.Decode(buffer.AsSpan(i+size,size),f);if(double.IsFinite(l)&&double.IsFinite(rgt)){energy+=l*l+rgt*rgt;count+=2;}}
   double now=count>0?Math.Sqrt(energy/count):0;result[n]=n==0?0:Math.Max(0,now-prior);prior=now;
  }
  return result;
 }
}