// Minimal rasterizer emulating Unity Sprites/Default on an LDR target:
//   c = tex(uv) * vcolor (vcolor may be HDR); c.rgb *= c.a; out = sat(c.rgb) + dst * (1 - sat(c.a))
// World triangles are opaque, z-tested and z-written. FX triangles are z-tested only, drawn in order.
#include <stdio.h>
#include <stdlib.h>
#include <math.h>
#include <string.h>
typedef struct { int w,h,wu,wv; float *px; } Tex;
static float sat(float v){return v<0?0:(v>1?1:v);}
static void sample(Tex*t,float u,float v,float*o){
  if(!t->px){o[0]=o[1]=o[2]=o[3]=1;return;}
  float x=u*t->w-.5f,y=v*t->h-.5f;
  int x0=(int)floorf(x),y0=(int)floorf(y);float fx=x-x0,fy=y-y0;
  float acc[4]={0,0,0,0};
  for(int j=0;j<2;j++)for(int i=0;i<2;i++){
    int xi=x0+i,yi=y0+j;
    if(t->wu){xi%=t->w;if(xi<0)xi+=t->w;}else{xi=xi<0?0:(xi>=t->w?t->w-1:xi);}
    if(t->wv){yi%=t->h;if(yi<0)yi+=t->h;}else{yi=yi<0?0:(yi>=t->h?t->h-1:yi);}
    float wgt=(i?fx:1-fx)*(j?fy:1-fy);float*p=t->px+((size_t)yi*t->w+xi)*4;
    for(int k=0;k<4;k++)acc[k]+=p[k]*wgt;}
  memcpy(o,acc,sizeof acc);
}
int main(int argc,char**argv){
  FILE*f=fopen(argv[1],"rb");if(!f)return 1;
  int W,H;fread(&W,4,1,f);fread(&H,4,1,f);
  float*fb=malloc(sizeof(float)*W*H*3);fread(fb,4,W*H*3,f);   // background (sky)
  float*zb=malloc(sizeof(float)*W*H);for(int i=0;i<W*H;i++)zb[i]=1e30f;
  int nt;fread(&nt,4,1,f);Tex*tx=calloc(nt>0?nt:1,sizeof(Tex));
  for(int i=0;i<nt;i++){fread(&tx[i].w,4,1,f);fread(&tx[i].h,4,1,f);fread(&tx[i].wu,4,1,f);fread(&tx[i].wv,4,1,f);
    size_t n=(size_t)tx[i].w*tx[i].h*4;if(n){tx[i].px=malloc(n*4);fread(tx[i].px,4,n,f);}}
  int nw;fread(&nw,4,1,f);
  // world: per vertex x,y,z(view depth),invw,r,g,b
  for(int t=0;t<nw;t++){float v[3][7];fread(v,4,21,f);
    float minx=fminf(v[0][0],fminf(v[1][0],v[2][0])),maxx=fmaxf(v[0][0],fmaxf(v[1][0],v[2][0]));
    float miny=fminf(v[0][1],fminf(v[1][1],v[2][1])),maxy=fmaxf(v[0][1],fmaxf(v[1][1],v[2][1]));
    int x0=(int)fmaxf(0,floorf(minx)),x1=(int)fminf(W-1,ceilf(maxx)),y0=(int)fmaxf(0,floorf(miny)),y1=(int)fminf(H-1,ceilf(maxy));
    float area=(v[1][0]-v[0][0])*(v[2][1]-v[0][1])-(v[2][0]-v[0][0])*(v[1][1]-v[0][1]);if(fabsf(area)<1e-9f)continue;
    for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){float px=x+.5f,py=y+.5f;
      float w0=((v[1][0]-px)*(v[2][1]-py)-(v[2][0]-px)*(v[1][1]-py))/area;
      float w1=((v[2][0]-px)*(v[0][1]-py)-(v[0][0]-px)*(v[2][1]-py))/area;float w2=1-w0-w1;
      if(w0<0||w1<0||w2<0)continue;
      float iw=w0*v[0][3]+w1*v[1][3]+w2*v[2][3];float z=1.0f/iw;
      int idx=y*W+x;if(z>=zb[idx])continue;zb[idx]=z;
      for(int k=0;k<3;k++)fb[idx*3+k]=(w0*v[0][4+k]*v[0][3]+w1*v[1][4+k]*v[1][3]+w2*v[2][4+k]*v[2][3])*z;}}
  int nf;fread(&nf,4,1,f);
  // fx: tex id, then per vertex x,y,z,invw,u,v,r,g,b,a
  for(int t=0;t<nf;t++){int ti;fread(&ti,4,1,f);float v[3][10];fread(v,4,30,f);
    Tex*T=(ti>=0&&ti<nt)?&tx[ti]:NULL;
    float minx=fminf(v[0][0],fminf(v[1][0],v[2][0])),maxx=fmaxf(v[0][0],fmaxf(v[1][0],v[2][0]));
    float miny=fminf(v[0][1],fminf(v[1][1],v[2][1])),maxy=fmaxf(v[0][1],fmaxf(v[1][1],v[2][1]));
    int x0=(int)fmaxf(0,floorf(minx)),x1=(int)fminf(W-1,ceilf(maxx)),y0=(int)fmaxf(0,floorf(miny)),y1=(int)fminf(H-1,ceilf(maxy));
    float area=(v[1][0]-v[0][0])*(v[2][1]-v[0][1])-(v[2][0]-v[0][0])*(v[1][1]-v[0][1]);if(fabsf(area)<1e-9f)continue;
    for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){float px=x+.5f,py=y+.5f;
      float w0=((v[1][0]-px)*(v[2][1]-py)-(v[2][0]-px)*(v[1][1]-py))/area;
      float w1=((v[2][0]-px)*(v[0][1]-py)-(v[0][0]-px)*(v[2][1]-py))/area;float w2=1-w0-w1;
      if(w0<0||w1<0||w2<0)continue;
      float iw=w0*v[0][3]+w1*v[1][3]+w2*v[2][3];float z=1.0f/iw;
      int idx=y*W+x;if(z>=zb[idx])continue;
      float a[6];for(int k=0;k<6;k++)a[k]=(w0*v[0][4+k]*v[0][3]+w1*v[1][4+k]*v[1][3]+w2*v[2][4+k]*v[2][3])*z;
      float tc[4];if(T)sample(T,a[0],a[1],tc);else{tc[0]=tc[1]=tc[2]=tc[3]=1;}
      float A=tc[3]*a[5];float r=tc[0]*a[2]*A,g=tc[1]*a[3]*A,b=tc[2]*a[4]*A;float As=sat(A);
      fb[idx*3]=sat(r)+fb[idx*3]*(1-As);fb[idx*3+1]=sat(g)+fb[idx*3+1]*(1-As);fb[idx*3+2]=sat(b)+fb[idx*3+2]*(1-As);}}
  FILE*o=fopen(argv[2],"wb");fwrite(fb,4,W*H*3,o);fclose(o);return 0;}
