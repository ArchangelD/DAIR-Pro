using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DAIRPro;

// Render-only adaptation of the original glass materials: contract the stroke
// around its true contour, then restore each letter's original bounds. Sample
// the original edge texture along the contour to retain the glass highlight.
internal static class FineGlass
{
 internal static BitmapSource Render(BitmapSource source,double radius,int letters,int tracking)
 {
  var bgra=source.Format==PixelFormats.Bgra32?source:new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
  int w=bgra.PixelWidth,h=bgra.PixelHeight,n=w*h;
  int ow=w+(letters-1)*tracking;
  byte[] pixels=new byte[n*4],output=new byte[ow*h*4];bgra.CopyPixels(pixels,w*4,0);
  int[] labels=new int[n];int id=0;var queue=new Queue<int>();
  int Alpha(int p)=>pixels[p*4+3];
  for(int p=0;p<n;p++){
   if(labels[p]!=0||Alpha(p)<128)continue;
   ++id;int x0=p%w,x1=x0,y0=p/w,y1=y0,count=0;
   labels[p]=id;queue.Enqueue(p);
   while(queue.Count>0){
    int i=queue.Dequeue(),x=i%w,y=i/w;count++;
    x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=Math.Max(y1,y);
    void Visit(int a){if(labels[a]==0&&Alpha(a)>=128){labels[a]=id;queue.Enqueue(a);}}
    if(x>0)Visit(i-1);if(x+1<w)Visit(i+1);if(y>0)Visit(i-w);if(y+1<h)Visit(i+w);
   }
   if(count<30)continue;
   int fw=x1-x0+1,fh=y1-y0+1;
   double r=Math.Min(radius,Math.Min(fw,fh)*.13);
   // Solid vertical I has no inner counter; narrow it symmetrically.
   double margin=fw<fh*.36?fw*.09:0;
   if(r<1)continue;
   // Nearest exterior point for every interior pixel, computed in two passes.
   int pad=(int)Math.Ceiling(r)+3,ww=fw+2*pad,hh=fh+2*pad;
   int[] nx=new int[ww*hh],ny=new int[nx.Length];
   for(int y=0;y<hh;y++)for(int x=0;x<ww;x++){
    int sx=x+x0-pad,sy=y+y0-pad,k=y*ww+x;
    bool belongs=sx>=0&&sx<w&&sy>=0&&sy<h&&labels[sy*w+sx]==id;
    nx[k]=belongs?-1:x;ny[k]=belongs?-1:y;
   }
   void Relax(int x,int y,int u,int v){
    if(u<0||u>=ww||v<0||v>=hh)return;
    int k=y*ww+x,j=v*ww+u;if(nx[j]<0)return;
    int a=nx[k],b=ny[k],c=nx[j],d=ny[j];
    int q=(x-c)*(x-c)+(y-d)*(y-d);
    if(a<0||q<(x-a)*(x-a)+(y-b)*(y-b)){nx[k]=c;ny[k]=d;}
   }
   for(int y=0;y<hh;y++)for(int x=0;x<ww;x++){Relax(x,y,x-1,y);Relax(x,y,x-1,y-1);Relax(x,y,x,y-1);Relax(x,y,x+1,y-1);}
   for(int y=hh-1;y>=0;y--)for(int x=ww-1;x>=0;x--){Relax(x,y,x+1,y);Relax(x,y,x+1,y+1);Relax(x,y,x,y+1);Relax(x,y,x-1,y+1);}
   double Sample(double xx,double yy,int channel){
    xx=Math.Clamp(xx,0,w-1);yy=Math.Clamp(yy,0,h-1);
    int ix=(int)xx,iy=(int)yy,jx=Math.Min(ix+1,w-1),jy=Math.Min(iy+1,h-1);
    double tx=xx-ix,ty=yy-iy;
    return (pixels[(iy*w+ix)*4+channel]*(1-tx)+pixels[(iy*w+jx)*4+channel]*tx)*(1-ty)+(pixels[(jy*w+ix)*4+channel]*(1-tx)+pixels[(jy*w+jx)*4+channel]*tx)*ty;
   }
   // The original glyph footprint is unchanged. The new letter holes are
   // wider, while the actual original highlights remap to the new contour.
   for(int y=Math.Max(0,y0-1);y<=Math.Min(h-1,y1+1);y++)for(int x=Math.Max(0,x0-1);x<=Math.Min(w-1,x1+1);x++){
    double sx=x0+r+(x-x0-margin)*(fw-1-2*r)/Math.Max(1,fw-1-2*margin),sy=y0+r+(y-y0)*(fh-1-2*r)/Math.Max(1,fh-1);
    int xx=Math.Clamp((int)Math.Round(sx-x0+pad),0,ww-1),yy=Math.Clamp((int)Math.Round(sy-y0+pad),0,hh-1);
    int k=yy*ww+xx;double dx=sx-x0+pad-nx[k],dy=sy-y0+pad-ny[k];
    if(nx[k]==xx&&ny[k]==yy)continue;
    double d=Math.Sqrt(dx*dx+dy*dy);
    double a=Math.Clamp(d-r-.05,0,1);if(a<=0)continue;
    // Near the new edge, map inward source points back toward original
    // glass highlights. Gradually stop shifting in the interior.
    double shift=Math.Max(0,r-1)*Math.Clamp(1-(d-r)/(r*2.7),0,1);
    double tx=sx-dx/d*shift,ty=sy-dy/d*shift;
    int glyph=Math.Clamp((int)(((x0+x1)*.5)*letters/w),0,letters-1);
    int o=(y*ow+x+glyph*tracking)*4;byte alpha=(byte)Math.Round(a*255);if(alpha<=output[o+3])continue;
    for(int c=0;c<3;c++)output[o+c]=(byte)Math.Clamp(Math.Round(Sample(tx,ty,c)),0,255);
    output[o+3]=alpha;
   }
  }
  var result=BitmapSource.Create(ow,h,bgra.DpiX,bgra.DpiY,PixelFormats.Bgra32,null,output,ow*4);result.Freeze();return result;
 }
}