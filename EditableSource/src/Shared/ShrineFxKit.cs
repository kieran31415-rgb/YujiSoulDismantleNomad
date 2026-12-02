using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R76: the Fuga construction kit, generalised to any path - a 1:1 port of the offline preview helpers
    /// (tools/fuga_preview/bow_proto.py: basis, heat, LAYERS, bulge, tube, layered, ball, split_strip, filaments,
    /// streamers, sparks, embers). Every volume is real 3D geometry: three nested shells (outer red-orange, middle
    /// orange-yellow, white-hot core), fresnel-dense, each split into the half facing away from the eye (drawn first)
    /// and the half facing it (drawn last). Main thread only; all scratch buffers are preallocated (no per-frame
    /// allocation).
    /// </summary>
    internal static class ShrineFxKit
    {
        internal static readonly Vector3 Up=Vector3.up;

        // ---- maths (fuga_proto.py) ----------------------------------------------------------------------
        internal static float H(int k,int salt){unchecked{return ShrineFurnaceFlow.Hash(k*7919+salt*104729);}}
        internal static float Clamp01(float x){return x<0f?0f:(x>1f?1f:x);}
        internal static float Smooth(float x){x=Clamp01(x);return x*x*(3f-2f*x);}
        internal static float EaseOut(float x){x=1f-Clamp01(x);return 1f-x*x*x;}
        internal static float Lerp(float a,float b,float t){return a+(b-a)*t;}
        internal static float Sin(float x){return (float)Math.Sin(x);}
        internal static float Cos(float x){return (float)Math.Cos(x);}
        internal static Vector3 Norm(Vector3 v){float m=v.magnitude;return m>1e-9f?v/m:Vector3.zero;}

        internal static void Basis(Vector3 axis,Vector3 hint,out Vector3 up,out Vector3 side)
        {
            Vector3 r=hint;
            up=r-axis*Vector3.Dot(r,axis);
            if(up.sqrMagnitude<1e-4f){r=new Vector3(0f,0f,1f);up=r-axis*Vector3.Dot(r,axis);}
            if(up.sqrMagnitude<1e-8f){r=new Vector3(1f,0f,0f);up=r-axis*Vector3.Dot(r,axis);}
            up.Normalize();
            side=Vector3.Cross(axis,up);
        }

        /// <summary>Fuga's heat ramp (0 white-hot .. 1 dark red), HDR.</summary>
        internal static Color Heat(float a)
        {
            if(a<=0f)return new Color(1.7f,1.65f,1.45f,1f);
            if(a<=.22f)return Mix(new Color(1.7f,1.65f,1.45f,1f),new Color(1.55f,1.3f,.85f,1f),a/.22f);
            if(a<=.42f)return Mix(new Color(1.55f,1.3f,.85f,1f),new Color(1.35f,.85f,.35f,1f),(a-.22f)/.20f);
            if(a<=.62f)return Mix(new Color(1.35f,.85f,.35f,1f),new Color(1.1f,.4f,.14f,1f),(a-.42f)/.20f);
            if(a<=.84f)return Mix(new Color(1.1f,.4f,.14f,1f),new Color(.6f,.12f,.06f,1f),(a-.62f)/.22f);
            if(a<=1f)return Mix(new Color(.6f,.12f,.06f,1f),new Color(.22f,.04f,.03f,1f),(a-.84f)/.16f);
            return new Color(.22f,.04f,.03f,1f);
        }
        /// <summary>domain_proto.heat_ramp: incandescence 0 cold .. dark red .. orange .. yellow .. white-hot.</summary>
        internal static Color HeatRamp(float x)
        {
            x=Clamp01(x);
            if(x<=.12f)return Mix(new Color(0f,0f,0f,1f),new Color(.45f,.04f,.02f,1f),x/.12f);
            if(x<=.30f)return Mix(new Color(.45f,.04f,.02f,1f),new Color(1f,.22f,.05f,1f),(x-.12f)/.18f);
            if(x<=.52f)return Mix(new Color(1f,.22f,.05f,1f),new Color(1.35f,.55f,.10f,1f),(x-.30f)/.22f);
            if(x<=.74f)return Mix(new Color(1.35f,.55f,.10f,1f),new Color(1.6f,1.05f,.30f,1f),(x-.52f)/.22f);
            if(x<=.90f)return Mix(new Color(1.6f,1.05f,.30f,1f),new Color(1.9f,1.65f,.85f,1f),(x-.74f)/.16f);
            return Mix(new Color(1.9f,1.65f,.85f,1f),new Color(2.2f,2.1f,1.7f,1f),(x-.90f)/.10f);
        }
        internal static Color Mix(Color a,Color b,float t){return new Color(a.r+(b.r-a.r)*t,a.g+(b.g-a.g)*t,a.b+(b.b-a.b)*t,a.a+(b.a-a.a)*t);}
        internal static Color C4(float r,float g,float b,float a){return new Color(r,g,b,a);}

        /// <summary>Fuga's helical bulges (turbulence), rolling along the path toward its end.</summary>
        internal static float Bulge(float th,float s,float now,float seed)
        {
            return (.55f*Sin(3f*th+11f*s-now*6.5f+seed)+.30f*Sin(5f*th-17f*s-now*4.1f+2f*seed)
                +.20f*Sin(2f*th+23f*s-now*9f+3f*seed))/1.05f;
        }

        // ---- the three layers (bow_proto.LAYERS) ---------------------------------------------------------
        internal static Color LayerCentre(int layer,float u)
        {
            if(layer==0)return new Color(Lerp(1.6f,1.2f,u)*1.15f,Lerp(.64f,.26f,u)*1.15f,Lerp(.12f,.05f,u)*1.15f,1f);
            if(layer==1)return new Color(2.0f*1.1f,Lerp(1.6f,1.0f,u)*1.1f,Lerp(.65f,.25f,u)*1.1f,1f);
            return new Color(2.8f,2.6f,2.2f,1f);
        }
        private static readonly Color[] LayerEdge={new Color(1.1f,.18f,.05f,1f),new Color(1.7f,.66f,.15f,1f),new Color(2.3f,1.6f,.65f,1f)};
        private static readonly float[] LayerAmax={.85f,.80f,1.0f},LayerP={.55f,.70f,.80f},LayerFloor={.22f,.12f,.25f};
        private static readonly int[] LayerRep={2,2,1},LayerM={12,10,6};   // R78: was 24/20/10 (Quest CPU)
        internal static readonly int[] LayerBack={ShrineFugaFx.Sh2B,ShrineFugaFx.Sh1B,ShrineFugaFx.Sh0B};
        internal static readonly int[] LayerFront={ShrineFugaFx.Sh2F,ShrineFugaFx.Sh1F,ShrineFugaFx.Sh0F};

        // ---- scratch -----------------------------------------------------------------------------------------
        private const int MaxVerts=4096;
        internal static readonly Vector3[] gP=new Vector3[MaxVerts];
        internal static readonly Vector2[] gUV=new Vector2[MaxVerts];
        internal static readonly Color[] gC=new Color[MaxVerts];
        internal static readonly float[] gSide=new float[MaxVerts];
        internal static readonly List<int> idxB=new List<int>(MaxVerts*6),idxF=new List<int>(MaxVerts*6);

        /// <summary>Splits the quads of a (rows x (M+1)) vertex grid already in gP/gUV/gC/gSide into the back and front
        /// batches by the summed facing of their corners, and uploads them.</summary>
        internal static void EmitGrid(ShrineFugaFx fx,int rows,int M,int bb,int bf)
        {
            idxB.Clear();idxF.Clear();
            for(int j=0;j<rows-1;j++)
                for(int i=0;i<M;i++)
                {
                    int a0=j*(M+1)+i,a1=a0+1,b0=a0+M+1,b1=b0+1;
                    List<int> dst=gSide[a0]+gSide[a1]+gSide[b0]+gSide[b1]>0f?idxF:idxB;
                    dst.Add(a0);dst.Add(a1);dst.Add(b1);dst.Add(a0);dst.Add(b1);dst.Add(b0);
                }
            int n=rows*(M+1);
            if(idxB.Count>0)fx.Tris(bb,fx.AddVerts(bb,gP,gUV,gC,n),idxB);
            if(idxF.Count>0)fx.Tris(bf,fx.AddVerts(bf,gP,gUV,gC,n),idxF);
        }

        /// <summary>One Fuga layer round a path (bow_proto.tube).</summary>
        internal static void Tube(ShrineFugaFx fx,Vector3[] pts,float[] radii,float[] alpha,int n,int layer,float[] vs,
            float now,float seed,float turb=.22f,float[] us=null,int M=0)
        {
            if(n<2)return;
            if(M<=0)M=LayerM[layer];
            if(n*(M+1)>MaxVerts)M=MaxVerts/n-1;
            Color edge=LayerEdge[layer];float amax=LayerAmax[layer],p=LayerP[layer],floor=LayerFloor[layer];int rep=LayerRep[layer];
            Vector3 aPrev=Vector3.zero;bool have=false;int at=0;
            for(int j=0;j<n;j++)
            {
                Vector3 T=Norm(pts[Math.Min(n-1,j+1)]-pts[Math.Max(0,j-1)]);
                Vector3 a_;
                if(!have){Vector3 sd;Basis(T,Up,out a_,out sd);have=true;}
                else{a_=Norm(aPrev-T*Vector3.Dot(T,aPrev));if(a_.sqrMagnitude<.5f){Vector3 sd;Basis(T,Up,out a_,out sd);}}
                aPrev=a_;Vector3 b_=Vector3.Cross(T,a_);
                float s=j/(float)(n-1);
                Color cc=LayerCentre(layer,us!=null?us[j]:s);
                for(int i=0;i<=M;i++)
                {
                    float th=6.2832f*i/M;
                    Vector3 radial=a_*Cos(th)+b_*Sin(th);
                    Vector3 P=pts[j]+radial*(radii[j]*(1f+turb*(.5f+.7f*s)*Bulge(th,s,now,seed)));
                    Vector3 toE=Norm(fx.eye-P);
                    float sd=Vector3.Dot(radial,toE);
                    float w=Mathf.Pow(Mathf.Abs(sd),p);
                    gP[at]=P;gUV[at]=new Vector2(i/(float)M*rep,vs[j]);gSide[at]=sd;
                    gC[at]=new Color(edge.r+(cc.r-edge.r)*w,edge.g+(cc.g-edge.g)*w,edge.b+(cc.b-edge.b)*w,
                        amax*(floor+(1f-floor)*w)*alpha[j]);
                    at++;
                }
            }
            EmitGrid(fx,n,M,LayerBack[layer],LayerFront[layer]);
        }

        private static readonly float[] lR=new float[256],lV=new float[256];
        /// <summary>The full Fuga volume round a path: outer, middle (.62 radius), white-hot core (.26 radius).
        /// mScale thins the ring count (thin or distant volumes).</summary>
        internal static void Layered(ShrineFugaFx fx,Vector3[] pts,float[] radii,float[] alpha,int n,float[] vs,float now,float seed,
            float turb=.22f,float[] us=null,bool core=true,float mScale=1f)
        {
            if(n<2||n>256)return;
            int m0=mScale<1f?Math.Max(5,(int)(LayerM[0]*mScale)):0,m1=mScale<1f?Math.Max(5,(int)(LayerM[1]*mScale)):0,m2=mScale<1f?Math.Max(4,(int)(LayerM[2]*mScale)):0;
            Tube(fx,pts,radii,alpha,n,0,vs,now,seed,turb,us,m0);
            for(int j=0;j<n;j++){lR[j]=radii[j]*.62f;lV[j]=vs[j]*1.35f+.37f;}
            Tube(fx,pts,lR,alpha,n,1,lV,now,seed+1.3f,turb*.8f,us,m1);
            if(core)
            {
                for(int j=0;j<n;j++){lR[j]=radii[j]*.26f+.0015f;lV[j]=vs[j]*1.6f;}
                Tube(fx,pts,lR,alpha,n,2,lV,now,seed+2.6f,turb*.4f,us,m2);
            }
        }

        private static readonly Vector3[] bP=new Vector3[14];
        private static readonly float[] bR=new float[14],bA=new float[14],bV=new float[14];
        /// <summary>The orb: Fuga's three shells closed into a sphere.</summary>
        internal static void Ball(ShrineFugaFx fx,Vector3 c,float R,float alpha,float now,float seed)
        {
            const int n=14;
            for(int layer=0;layer<3;layer++)
            {
                float k=layer==0?1f:layer==1?.64f:.30f;
                for(int j=0;j<n;j++)
                {
                    float ph=Mathf.PI*(j+.5f)/n;
                    bP[j]=c+Up*(Cos(ph)*R*k);bR[j]=Sin(ph)*R*k;bA[j]=alpha;bV[j]=j/(float)n-now*(.9f+.4f*layer);
                }
                Tube(fx,bP,bR,bA,n,layer,bV,now,seed+layer,.25f-.07f*layer);
            }
        }

        private static readonly Color[] sCb=new Color[64],sCf=new Color[64];
        internal static void SplitStrip(ShrineFugaFx fx,Vector3[] pts,float[] sides,float[] hw,Color[] cols,float[] vs,int n)
        {
            for(int i=0;i<n;i++)
            {
                float k=Smooth((sides[i]+.15f)/.3f);
                Color a=cols[i];a.a*=(1f-k);sCb[i]=a;
                Color b=cols[i];b.a*=k;sCf[i]=b;
            }
            fx.Strip(ShrineFugaFx.FilB,pts,hw,sCb,vs,n);
            fx.Strip(ShrineFugaFx.FilF,pts,hw,sCf,vs,n);
        }

        private static readonly Vector3[] fP=new Vector3[64];
        private static readonly float[] fS=new float[64],fW=new float[64],fV=new float[64];
        private static readonly Color[] fC=new Color[64];
        /// <summary>Fuga's bright threads spiralling round a volume, racing toward the end of the path.</summary>
        internal static void Filaments(ShrineFugaFx fx,Vector3[] path,float[] rad,int n,float now,int seed,int count,float vis,
            float width=.0022f,float twist=2.2f,float speed=1f)
        {
            if(n<2||vis<=.01f)return;
            for(int k=0;k<count;k++)
            {
                float h0=H(k+seed,420),h1=H(k+seed,421),h2=H(k+seed,422),h3=H(k+seed,423),h4=H(k+seed,424);
                float per=(.9f+.7f*h0)/speed;
                float x=Frac(now/per+h1);
                float head=x*1.15f,tail=Math.Max(0f,head-(.30f+.25f*h2));
                float th0=6.2832f*h3,tw=(twist+.8f*h4)*(k%2==1?1f:-1f);
                const int m=14;
                for(int i=0;i<m;i++)
                {
                    float u=tail+(Math.Min(1f,head)-tail)*i/(m-1);
                    float f=u*(n-1);int j=Math.Min(n-2,(int)f);float t=f-j;
                    Vector3 c=path[j]*(1f-t)+path[j+1]*t;
                    Vector3 T=Norm(path[j+1]-path[j]);Vector3 a_,b_;Basis(T,Up,out a_,out b_);
                    float th=th0+tw*u*6.2832f+now*.4f;
                    Vector3 radial=a_*Cos(th)+b_*Sin(th);
                    float r=(rad[j]*(1f-t)+rad[j+1]*t)*1.06f;
                    Vector3 p=c+radial*r;
                    fP[i]=p;fS[i]=Vector3.Dot(radial,Norm(fx.eye-p));fW[i]=width;
                    float q=i/(float)(m-1);
                    float env=q*q*(1f-Smooth((q-.9f)/.1f))*Smooth(x/.1f)*(1f-Smooth((x-.85f)/.15f));
                    fC[i]=new Color(2.4f,2.0f,1.1f,.95f*env*vis);fV[i]=.5f;
                }
                SplitStrip(fx,fP,fS,fW,fC,fV,m);
            }
        }
        internal static float Frac(float v){return v-(float)Math.Floor(v);}

        // ---- streamers -----------------------------------------------------------------------------------
        /// <summary>Where streamers root. Mode 0: on a ring round a path (rope): p = path(u0+(u1-u0)r) +
        /// (up cos 50r + side sin 50r) * radius, out = that ring direction. Mode 1: on path index
        /// min(n-1, 3+int(r(n-4))), out = norm(outA + outB (r-.5)).</summary>
        internal struct Roots
        {
            internal Vector3[] path;internal int n,mode;internal float u0,u1,radius;
            internal Vector3 up,side,outA,outB;
            internal void At(float r,out Vector3 p,out Vector3 o)
            {
                if(mode==0)
                {
                    o=up*Cos(r*50f)+side*Sin(r*50f);
                    p=PathAt(path,n,u0+(u1-u0)*r)+o*radius;
                }
                else
                {
                    p=path[Math.Min(n-1,3+(int)(r*(n-4)))];
                    o=Norm(outA+outB*(r-.5f));
                }
            }
        }
        internal static Vector3 PathAt(Vector3[] pts,int n,float r)
        {
            if(n<=1)return pts[0];
            float f=Clamp01(r)*(n-1);int j=Math.Min(n-2,(int)f);float t=f-j;
            return pts[j]+(pts[j+1]-pts[j])*t;
        }

        private static readonly Vector3[] stP=new Vector3[16];
        private static readonly float[] stW=new float[16],stV=new float[16];
        private static readonly Color[] stC=new Color[16];
        private static readonly Vector3[] stVert=new Vector3[32];
        private static readonly Vector2[] stUV=new Vector2[32];
        private static readonly Color[] stCol=new Color[32];
        private static readonly List<int> stIdx=new List<int>(96);
        /// <summary>Fuga's twisting streamer bands: fire peeling off a surface, rising and curling, its face turning along it.</summary>
        internal static void Streamers(ShrineFugaFx fx,ref Roots roots,float now,int seed,int count,float vis,float length,float width,
            Vector3 drift,float rate=1f)
        {
            if(vis<=.01f)return;
            for(int k=0;k<count;k++)
            {
                float per=(.75f+.5f*H(k+seed,41))/rate;
                float x=now+H(k+seed,42)*per;
                int g=(int)Math.Floor(x/per);float a=(x-g*per)/per;
                int hk=unchecked((k+seed)*37+g*101);
                Vector3 root,outv;roots.At(H(hk,45),out root,out outv);
                Vector3 cr=Vector3.Cross(drift,outv);
                Vector3 tdir;
                if(cr.magnitude>1e-4f)tdir=cr.normalized;else{Vector3 u_;Basis(outv,Up,out u_,out tdir);}
                float L=length*(.75f+.6f*H(hk,46));
                float curl=(H(hk,47)-.5f)*2f;
                float W=width*(.7f+.6f*H(hk,48));
                float s1=EaseOut(a/.35f),s0=Smooth((a-.5f)/.5f)*.95f;
                float env=(1f-Smooth((a-.75f)/.25f))*vis*Smooth((s1-s0)/.2f);
                if(s1-s0<.03f||env<=.01f)continue;
                const int m=10;
                for(int i=0;i<m;i++)
                {
                    float s=Math.Min(1f,Math.Max(0f,s0+(s1-s0)*i/(m-1)));
                    float flut=.12f*L*Mathf.Pow(s,1.2f)*Sin(7f*s-6f*now+k);
                    stP[i]=root+outv*(L*.45f*Mathf.Pow(s,.8f))+drift*(L*(.1f*s+.9f*Mathf.Pow(s,1.4f)))+tdir*(L*(.35f*curl*s*s+.1f*Sin(3.5f*s+k)*s)+flut);
                    stW[i]=W*Mathf.Pow(Math.Max(0f,1f-s),.65f)*(.7f+.3f*Sin(s*11f-now*5f+k));
                    float sm=Smooth(s/.4f);
                    Color c=new Color(Lerp(1.9f,1.2f,sm),Lerp(.6f,.1f,sm),Lerp(.12f,.04f,s),.9f*env*(1f-Smooth((s-.7f)/.3f)));
                    if(s<.25f){float q=1f-s/.25f;c=new Color(c.r+(2.2f-c.r)*q,c.g+(1.5f-c.g)*q,c.b+(.6f-c.b)*q,c.a);}
                    stC[i]=c;stV[i]=s*2.2f-now*.8f;
                }
                for(int i=0;i<m;i++)
                {
                    Vector3 tan=Norm(stP[Math.Min(m-1,i+1)]-stP[Math.Max(0,i-1)]);
                    Vector3 a_,b_;Basis(tan,outv,out a_,out b_);
                    float ph=H(hk,49)*6.2832f+2.6f*(s0+(s1-s0)*i/(m-1))+now*1.4f;
                    Vector3 sd=(a_*Cos(ph)+b_*Sin(ph))*stW[i];
                    stVert[i*2]=stP[i]-sd;stVert[i*2+1]=stP[i]+sd;
                    stUV[i*2]=new Vector2(0f,stV[i]);stUV[i*2+1]=new Vector2(1f,stV[i]);
                    stCol[i*2]=stC[i];stCol[i*2+1]=stC[i];
                }
                stIdx.Clear();
                for(int i=0;i<m-1;i++){int a0=i*2;stIdx.Add(a0);stIdx.Add(a0+1);stIdx.Add(a0+3);stIdx.Add(a0);stIdx.Add(a0+3);stIdx.Add(a0+2);}
                fx.Tris(ShrineFugaFx.Stream,fx.AddVerts(ShrineFugaFx.Stream,stVert,stUV,stCol,m*2),stIdx);
            }
        }

        // ---- sparks and embers ---------------------------------------------------------------------------
        /// <summary>Velocity of spark j. Mode 0: orb burst, 1: rope, 2: arrowhead (frame ax=aim, ay=up, az=side),
        /// 3: domain arrow (frame ax=side, ay=up, az=aim).</summary>
        private static Vector3 SparkVel(int mode,int j,Vector3 ax,Vector3 ay,Vector3 az)
        {
            switch(mode)
            {
                case 0:return Norm(new Vector3(H(j,71)-.5f,H(j,72)-.3f,H(j,73)-.5f))*1.3f;
                case 1:return new Vector3(H(j,81)-.5f,H(j,82)*.7f,H(j,83)-.5f)*1.4f;
                case 2:return (-ax*(.4f+H(j,91))+ay*(.4f+H(j,92))+az*(H(j,93)-.5f))*.9f;
                default:
                    Vector3 l=Norm(new Vector3(H(j,3)-.5f,.5f+H(j,4),-1f-H(j,5)))*3.5f;
                    return ax*l.x+ay*l.y+az*l.z;
            }
        }
        internal static void Sparks(ShrineFugaFx fx,float now,Vector3[] origin,int on,int mode,Vector3 ax,Vector3 ay,Vector3 az,
            float rate,float vis,int seed,float scale=1f)
        {
            if(vis<=.01f)return;
            float per=1f/rate;int jn=(int)Math.Floor(now/per);
            for(int j=jn-(int)(1f*rate);j<=jn;j++)
            {
                float age=now-j*per,life=.45f+.45f*H(j,seed);
                float a=age/life;
                if(a<0f||a>=1f)continue;
                Vector3 v=SparkVel(mode,j,ax,ay,az);
                Vector3 p=PathAt(origin,on,H(j,seed+1))+v*age-Up*(.5f*age*age);
                float sp=v.magnitude;
                if(sp<1e-3f)continue;
                Vector3 d=v/sp;float L=(.006f+sp*.018f)*scale;
                Color col=Heat(.1f+.8f*a);col.r*=1.4f;col.g*=1.4f;col.b*=1.4f;col.a=(1f-Smooth((a-.6f)/.4f))*vis;
                fx.Axial(ShrineFugaFx.Spark,p-d*L,p,.0016f*scale,.0016f*scale,col,col);
            }
        }
        internal static void Embers(ShrineFugaFx fx,float now,Vector3[] origin,int on,float rate,float vis,int seed)
        {
            if(vis<=.01f)return;
            float per=1f/rate;int jn=(int)Math.Floor(now/per);
            for(int j=jn-(int)(2.2f*rate);j<=jn;j++)
            {
                float age=now-j*per,life=1.2f+1.0f*H(j,seed);
                float a=age/life;
                if(a<0f||a>=1f)continue;
                Vector3 outv=Norm(new Vector3(H(j,seed+2)-.5f,.2f,H(j,seed+3)-.5f));
                Vector3 p0=PathAt(origin,on,H(j,seed+1))+outv*.03f;
                Vector3 vel=Up*(.12f+.16f*H(j,seed+4))+outv*.05f;
                Vector3 p=p0+vel*age+Vector3.Cross(Up,outv)*(.02f*Sin(age*3f+j));
                Color col=Heat(.1f+.8f*a);col.r*=1.4f;col.g*=1.4f;col.b*=1.4f;col.a=(1f-Smooth((a-.6f)/.4f))*vis;
                Vector3 d=Norm(vel);
                fx.Axial(ShrineFugaFx.Spark,p-d*.012f,p,.0018f,.0018f,col,col);
            }
        }

        private static readonly Vector3[] two=new Vector3[2];
        /// <summary>Two-point origin line helper (returns a shared 2-element buffer).</summary>
        internal static Vector3[] Line(Vector3 a,Vector3 b){two[0]=a;two[1]=b;return two;}
    }
}
