using System;
using UnityEngine;
using static ShrineNomad.ShrineFxKit;

namespace ShrineNomad
{
    /// <summary>A hand frame: c = palm centre, f = finger direction, n = palm normal (out of the palm), s = across.</summary>
    internal struct ShrineHandFrame
    {
        internal Vector3 c,f,n,s;
        internal ShrineHandFrame(Vector3 centre,Vector3 fingers,Vector3 normal)
        {
            f=Norm(fingers);if(f.sqrMagnitude<.5f)f=Vector3.forward;
            n=normal-f*Vector3.Dot(normal,f);
            if(n.sqrMagnitude<1e-6f){Vector3 u_,s_;Basis(f,Vector3.up,out u_,out s_);n=u_;}
            n.Normalize();c=centre;s=Vector3.Cross(n,f);
        }
        /// <summary>A point on the back of the hand / fingers: u 0 wrist .. 1 fingertips, v -1..1 across.</summary>
        internal Vector3 Back(float u,float v){return c-f*.06f+f*(u*.19f)+s*(v*.042f*(1f-.25f*u))-n*.016f;}
    }

    /// <summary>
    /// R76: the regular Furnace charge, a 1:1 port of the approved offline preview (tools/fuga_preview/furnace_proto.py,
    /// Furnace_charge_preview_v9 + the R76 head): burning veins, palm fire, the hand trail, the fire cupped between the
    /// palms, the rope, the fingertip fire and burst, the filled "<" head round the pointed fingers, the red line to the
    /// cheek, and the loosed arrow. Every piece is built with the Fuga kit (ShrineFxKit) - real 3D layered volumes.
    /// </summary>
    internal static class ShrineFurnaceFire
    {
        private static readonly Vector3[] P=new Vector3[64],P2=new Vector3[64];
        private static readonly float[] R=new float[64],A=new float[64],Vs=new float[64],U=new float[64],R2=new float[64];
        private static readonly Color[] Cl=new Color[64];
        private static readonly float[] Hw=new float[64];

        private static readonly float[] SpotU={.55f,.55f,.55f,.55f,.72f,.72f,.72f,.35f,.35f,.86f,.86f,.86f,.88f,.20f};
        private static readonly float[] SpotV={-.75f,-.25f,.25f,.75f,-.5f,0f,.5f,-.4f,.35f,-.75f,-.25f,.25f,.75f,0f};

        // ================================================================ stage 1: burning veins
        internal static void Veins(ShrineFugaFx fx,ShrineHandFrame h,float now,float k)
        {
            if(k<=.01f)return;
            for(int i=0;i<SpotU.Length;i++)
            {
                float born=H(i,11)*.55f;
                float g=Smooth((k-born)/.35f);
                if(g<=.01f)continue;
                Vector3 d=Norm(h.f*(H(i,12)-.3f)+h.s*(H(i,13)-.5f));
                const int n=6;
                float flick=.85f+.15f*Sin(now*13f+i*2f);
                for(int j=0;j<n;j++)
                {
                    float q=(j/(float)(n-1)-.5f)*.045f*(.5f+g);
                    P[j]=h.Back(SpotU[i],SpotV[i])+d*q+h.s*(.004f*Sin(j*2f+i+now*4f))-h.n*.004f;
                    R2[j]=(.010f+.010f*g)*Mathf.Pow(Sin(Mathf.PI*(j+.5f)/n),.6f);
                    R[j]=R2[j]*flick;A[j]=g;Vs[j]=j*.3f-now*2f;
                }
                Tube(fx,P,R,A,n,0,Vs,now,200+i,.35f,null,7);
                for(int j=0;j<n;j++){R[j]=R2[j]*.6f;Vs[j]=j*.3f-now*2.6f;}
                Tube(fx,P,R,A,n,1,Vs,now,220+i,.3f,null,5);
                if(g>.5f)
                {
                    for(int j=0;j<n;j++){R[j]=R2[j]*.3f;Vs[j]=j*.3f-now*3f;}
                    Tube(fx,P,R,A,n,2,Vs,now,240+i,.1f,null,4);
                }
            }
            // red flecks flicking off
            const float per=1f/30f;int jn=(int)Math.Floor(now/per);
            for(int j=jn-18;j<=jn;j++)
            {
                float age=now-j*per,a=age/.6f;
                if(a<0f||a>=1f)continue;
                Vector3 p0=h.Back(.3f+.6f*H(j,21),(H(j,22)-.5f)*1.6f);
                Vector3 p=p0+(-h.n*.25f+Vector3.up*.35f+h.s*((H(j,23)-.5f)*.4f))*(age*(.6f+.6f*H(j,24)));
                float sz=.004f+.004f*H(j,25);
                Color col=C4(2.2f,.35f,.08f,(1f-a)*Math.Min(1f,k*2f));
                fx.Axial(ShrineFugaFx.Spark,p,p+Norm(Vector3.up-h.n)*sz*2f,sz,sz*.5f,col,col);
            }
        }

        /// <summary>The burning hand: fire pouring off the back of the hand and fingers and rising.</summary>
        internal static void PalmFire(ShrineFugaFx fx,ShrineHandFrame h,float now,float k)
        {
            if(k<=.01f)return;
            for(int i=0;i<6;i++)
            {
                float h1=H(i,31),h2=H(i,32);
                float per=.6f+.3f*h1,life=Frac(now/per+h2);
                Vector3 root=h.Back(.25f+.7f*((i+.5f)/6f),(h1-.5f)*1.4f);
                Vector3 o=Norm(-h.n*.5f+Vector3.up+h.f*((h2-.5f)*.4f));
                float ln=(.07f+.07f*h2)*k*(.7f+.5f*Sin(Mathf.PI*life));
                const int n=8;
                float lifeA=Smooth(life/.12f)*(1f-Smooth((life-.8f)/.2f));
                for(int j=0;j<n;j++)
                {
                    float s=j/(float)(n-1);
                    P[j]=root+o*(ln*s)+h.s*(.012f*Sin(s*6f-now*7f+i))+Vector3.up*(ln*.3f*s*s);
                    U[j]=s;R[j]=(.020f*Mathf.Pow(1f-s,1.1f)+.002f)*k;
                    A[j]=(1f-Smooth((s-.7f)/.3f))*lifeA;Vs[j]=-s*2f+now*2.2f+i;
                }
                Layered(fx,P,R,A,n,Vs,now,300+i,.3f,U,i%2==0);
            }
            fx.Billboard(ShrineFugaFx.GroundGlow,h.c-h.n*.02f+Vector3.up*.04f,.35f*k,0f,C4(1.8f,.55f,.14f,.26f*k));
            Embers(fx,now,Line(h.Back(.3f,-.5f),h.Back(.9f,.5f)),2,14f,k,330);
        }

        // ================================================================ stage 2: the hand trail
        private static readonly Vector3[] tRs=new Vector3[24],tSm=new Vector3[24];
        private static readonly float[] tRt=new float[24];
        /// <summary>The hand trail along stored samples (oldest first): one smooth stream of fire, hottest and thickest at
        /// the hand, living licks rooted on the samples. life = 0.85 s, fade = ritual burn-out (0..1).</summary>
        internal static void Trail(ShrineFugaFx fx,Vector3[] sp,float[] st,int count,float now,float lifetime,float fade)
        {
            if(count<2||fade<=.01f)return;
            int n=count;
            // newest first: index i of the reversed list is sp[count-1-i]
            int m=Math.Min(16,n);
            for(int i=0;i<m;i++)
            {
                float f=i/(float)(m-1)*(n-1);int k=(int)f;float tt=f-k;
                if(k>=n-1){tRs[i]=sp[0];tRt[i]=st[0];}
                else
                {
                    Vector3 a=sp[count-1-k],b=sp[count-2-k];
                    tRs[i]=a+(b-a)*tt;tRt[i]=st[count-1-k]+(st[count-2-k]-st[count-1-k])*tt;
                }
            }
            tSm[0]=tRs[0];tSm[m-1]=tRs[m-1];
            for(int i=1;i<m-1;i++)tSm[i]=(tRs[i-1]+tRs[i]*2f+tRs[i+1])/4f;
            for(int i=0;i<m;i++)
            {
                float u=i/(float)(m-1);
                float life=Clamp01(1f-(now-tRt[i])/lifetime);
                R[i]=(.042f*Mathf.Pow(1f-u,.7f)*(.55f+.45f*Smooth(u/.08f))+.004f)*(.45f+.55f*fade);
                A[i]=fade*Mathf.Pow(life,.75f);Vs[i]=u*2.2f-now*2f;U[i]=u;
            }
            Layered(fx,tSm,R,A,m,Vs,now,400,.22f,U);
            Filaments(fx,tSm,R,m,now,420,3,fade,.0018f,.8f,2.2f);
            // living licks rooted on the samples (one every ~0.3 s of trail), the last three
            int found=0;
            for(int i=count-1;i>=1&&found<3;i--)
            {
                if((int)(st[i-1]*3.4f)==(int)(st[i]*3.4f))continue;
                found++;
                Vector3 p=sp[i];float tt=st[i];
                float life=Clamp01(1f-(now-tt)/lifetime)*fade;
                if(life<=.02f)continue;
                float seed=tt*3.7f;
                Vector3 d=Norm(new Vector3(Sin(seed)*.35f,1f,Cos(seed)*.30f));
                float ln=.32f*(.5f+.5f*life)*.40f;
                const int lm=8;
                for(int j=0;j<lm;j++)
                {
                    float s=j/(float)(lm-1);
                    P[j]=p+d*(ln*s)+new Vector3(Sin(s*5f-now*6f+seed),0f,Cos(s*4f-now*5f+seed))*(.02f*s);
                    U[j]=s;R2[j]=.018f*life*Mathf.Pow(1f-s,1.1f)+.002f;A[j]=(1f-Smooth((s-.7f)/.3f))*life;Vs[j]=-s*2f+now*2.4f+seed;
                }
                Layered(fx,P,R2,A,lm,Vs,now,450+i,.3f,U,false);
            }
            Embers(fx,now,sp,count,10f,fade,470);
        }

        // ================================================================ stages 3-5: cupped fire, the rope
        /// <summary>The fire held between the open lower palm and the hand cupped over it: a short turbulent column, licks
        /// curling out between the upper hand's fingers.</summary>
        internal static void Cupped(ShrineFugaFx fx,ShrineHandFrame lower,ShrineHandFrame upper,float now,float k)
        {
            if(k<=.01f)return;
            Vector3 a=lower.c+lower.n*.012f,b=upper.c+upper.n*.012f,d=b-a;
            const int n=10;
            for(int i=0;i<n;i++)
            {
                float s=i/(float)(n-1);
                P2[i]=a+d*s+new Vector3(Sin(s*4f-now*4f),0f,Cos(s*3f-now*3.4f))*.008f;
                U[i]=s;R[i]=(.040f+.012f*Sin(Mathf.PI*s))*k;A[i]=k;Vs[i]=-s*1.5f+now*2.2f;
            }
            Layered(fx,P2,R,A,n,Vs,now,95,.38f,U);
            for(int i=0;i<6;i++)
            {
                float h1=H(i,41),h2=H(i,42);
                float per=.5f+.3f*h1,life=Frac(now/per+h2);
                float ang=6.2832f*i/6f+.3f*h1;
                Vector3 o=Norm(upper.s*Cos(ang)+upper.f*Sin(ang));
                Vector3 root=PathAt(P2,n,.55f+.4f*h2)+o*.03f;
                float ln=(.05f+.05f*h1)*k*(.7f+.5f*Sin(Mathf.PI*life));
                float lifeA=Smooth(life/.12f)*(1f-Smooth((life-.8f)/.2f));
                const int m=7;
                for(int j=0;j<m;j++)
                {
                    float s=j/(float)(m-1);
                    P[j]=root+o*(ln*s)+Vector3.up*(ln*.7f*s*s)+o*(.01f*Sin(s*6f-now*7f+i));
                    U[j]=s;R2[j]=(.016f*Mathf.Pow(1f-s,1.1f)+.002f)*k;A[j]=(1f-Smooth((s-.7f)/.3f))*lifeA;Vs[j]=-s*2f+now*2.6f+i;
                }
                Layered(fx,P,R2,A,m,Vs,now,960+i,.3f,U,false);
            }
            fx.Billboard(ShrineFugaFx.GroundGlow,(a+b)*.5f,.45f*k,0f,C4(1.9f,.6f,.15f,.32f*k));
            Embers(fx,now,P2,n,16f,k,980);
        }

        private static readonly Vector3[] braid=new Vector3[24];
        private static readonly float[] braidR=new float[24],braidV=new float[24];
        /// <summary>The twisting rope of fire between the palms: a thick braided column, flames peeling off.</summary>
        internal static void Rope(ShrineFugaFx fx,Vector3 a,Vector3 b,float now,float k,float compact)
        {
            if(k<=.01f)return;
            Vector3 d=b-a;float L=d.magnitude;
            if(L<.02f)return;
            Vector3 ax=d/L,up_,side_;Basis(ax,new Vector3(1f,0f,0f),out up_,out side_);
            float belly=Lerp(.040f,.075f,compact);
            const int n=16;
            for(int i=0;i<n;i++)
            {
                float s=i/(float)(n-1);
                P2[i]=a+d*s+(up_*Sin(s*5f-now*4f)+side_*Cos(s*4f-now*3.3f))*(.012f*Sin(Mathf.PI*s));
                U[i]=s;R[i]=belly*(.45f+.55f*Mathf.Pow(Math.Max(0f,Sin(Mathf.PI*s)),.7f))*k;A[i]=k;Vs[i]=s*L*2.5f-now*1.8f;
            }
            Layered(fx,P2,R,A,n,Vs,now,4f,.30f,U);
            for(int si=0;si<3;si++)
            {
                for(int i=0;i<n;i++)
                {
                    float u=i/(float)(n-1);
                    float th=si*2.094f+u*9f*(si%2==1?1f:-1f)+now*3f;
                    braid[i]=P2[i]+(up_*Cos(th)+side_*Sin(th))*(R[i]*.9f);
                    braidR[i]=R[i]*.32f+.003f;braidV[i]=u*3f-now*3f;
                }
                Tube(fx,braid,braidR,A,n,1,braidV,now,20+si,.2f,U,5);
            }
            Filaments(fx,P2,R,n,now,30,4,k,.0022f,1.6f,1.6f);
            Roots roots=new Roots{path=P2,n=n,mode=0,u0=.15f,u1=.85f,radius=belly*.8f,up=up_,side=side_};
            Streamers(fx,ref roots,now,60,5,k,.14f,.02f,Vector3.up);
            fx.Billboard(ShrineFugaFx.GroundGlow,PathAt(P2,n,.25f),.40f*k,0f,C4(1.8f,.55f,.14f,.22f*k));
            fx.Billboard(ShrineFugaFx.GroundGlow,PathAt(P2,n,.5f),.40f*k,0f,C4(1.8f,.55f,.14f,.22f*k));
            fx.Billboard(ShrineFugaFx.GroundGlow,PathAt(P2,n,.75f),.40f*k,0f,C4(1.8f,.55f,.14f,.22f*k));
            Sparks(fx,now,P2,n,1,Vector3.zero,Vector3.zero,Vector3.zero,40f,k,800);
        }

        // ================================================================ stages 6-7: the draw, the held head
        internal static void FingertipFire(ShrineFugaFx fx,Vector3 t1,Vector3 t2,float now,float k)
        {
            if(k<=.01f)return;
            for(int j=0;j<2;j++)
            {
                Vector3 tp=j==0?t1:t2;
                const int n=8;
                for(int i=0;i<n;i++)
                {
                    float s=i/(float)(n-1);
                    P[i]=tp+Vector3.up*(.13f*s*k)+Vector3.right*(.01f*Sin(s*5f-now*6f+j));
                    U[i]=s;R[i]=(.024f*Mathf.Pow(1f-s,.9f)+.003f)*k;A[i]=1f-Smooth((s-.7f)/.3f);Vs[i]=-s*2f+now*2.6f+j;
                }
                Layered(fx,P,R,A,n,Vs,now,50+j,.3f,U);
            }
        }

        internal static void Burst(ShrineFugaFx fx,Vector3 tips,Vector3 aim,float now,float burst)
        {
            if(burst<=.01f)return;
            Ball(fx,tips+aim*.06f,.07f*burst,burst,now,60f);
            fx.Billboard(ShrineFugaFx.Flash,tips+aim*.05f,.35f*burst,0f,C4(2.6f,2.0f,1.2f,.4f*burst));
        }

        // Measured over every held frame of the reference (13.2-15.4 s): a solid red-orange body, yellow flame bands
        // toward the back round the fingers, white-hot only on the drawn leading edges, the point and the fingers.
        private static readonly Color[] HeadCentre={C4(1.30f,.44f,.11f,1f),C4(1.60f,.92f,.26f,1f),C4(2.2f,1.85f,1.1f,1f)};
        private static readonly Color[] HeadEdge={C4(.85f,.15f,.05f,1f),C4(1.35f,.52f,.12f,1f),C4(1.8f,1.2f,.45f,1f)};
        private static readonly float[] HeadAmax={.93f,.80f,.70f},HeadP={.45f,.55f,.70f},HeadFloor={.85f,.55f,.40f};
        private static readonly float[] HeadKy={1f,.84f,.60f},HeadKz={1f,.82f,.58f};
        private static readonly Vector3[] edgeTop=new Vector3[64],edgeBot=new Vector3[64];

        private static void Outline(float t,float now,float k,float breathe,out float top,out float bot)
        {
            float tc=Math.Min(t,1f);
            float lobe=.09f*Sin(t*13f-now*7.5f)+.05f*Sin(t*23f-now*11f+1.3f);
            float lob=1f+lobe*Smooth((t-.18f)/.3f);
            top=(.17f*Mathf.Pow(tc,1.25f)+.03f*tc)*breathe*(.8f+.2f*k)*lob;
            bot=-(.135f*Mathf.Pow(tc,1.15f)+.03f*Sin(Mathf.PI*tc)*tc)*breathe*(.8f+.2f*k)*(1f+(lobe*.8f)*Smooth((t-.25f)/.3f));
            if(t>1f)
            {
                float e=t-1f;
                top+=(.035f*e+.01f*e*e)*breathe;bot-=(.025f*e+.008f*e*e)*breathe;
            }
        }

        /// <summary>The filled arrowhead "&lt;" round the two pointed fingers (furnace_proto.head, R76): point 0.14 m ahead
        /// of the fingertips, a thick lens of fire with flowing lobed edges, a shallow notch with the fingers inside the
        /// fire, the upper arm sweeping up and back. wings/domain: the Domain Furnace's arms streaming on past the hand.
        /// Returns the point.</summary>
        internal static Vector3 Head(ShrineFugaFx fx,Vector3 tips,Vector3 aim,Vector3 up,Vector3 side,float now,float k,float breathe,
            float wings=0f,bool domain=false)
        {
            Vector3 Pt=tips+aim*.14f;
            if(k<=.01f)return Pt;
            float LEN=.23f*(.75f+.25f*k);
            float TT=1f+wings;
            int K=14+(int)(8f*wings);const int M=14;
            Vector3 eye=fx.eye;
            for(int layer=0;layer<3;layer++)
            {
                float ky=HeadKy[layer],kz=HeadKz[layer];
                Color hc=HeadCentre[layer],he=HeadEdge[layer];float amax=HeadAmax[layer],p=HeadP[layer],floor=HeadFloor[layer];
                int rep=layer==2?1:2;int at=0;
                for(int j=0;j<K;j++)
                {
                    float t=j/(float)(K-1)*TT;
                    float top,bot;Outline(t,now,k,breathe,out top,out bot);
                    if(!domain){float hh=(top-bot)*.5f;top=hh;bot=-hh;}   // R83: symmetric regular head
                    float mid=(top+bot)*.5f,half=(top-bot)*.5f*ky+.002f;
                    float tm=Math.Min(t,1f);
                    float thk=(.030f*Mathf.Pow(tm,.55f)+.003f)*kz*breathe*(1f+2.2f*Math.Max(0f,t-1f));
                    float lw=layer==0?1f:(layer==1?Smooth((t-.15f)/.45f):Smooth((t-.45f)/.45f));
                    float aRow=amax*k*lw*(1f-.35f*Smooth((tm-.85f)/.15f));
                    float wingE=t>1f?(t-1f)/Math.Max(1e-3f,wings):0f;
                    float notchK=Smooth((tm-.45f)/.55f);
                    float tm3=tm*tm*tm;
                    for(int i=0;i<=M;i++)
                    {
                        float th=6.2832f*i/M;
                        float cs=Cos(th),sn=Sin(th);
                        float rag=1f+.05f*Sin(th*7f+t*9f-now*6f+layer)*t;
                        float oc=1f-cs*cs;
                        float notch=.30f*oc*oc*notchK;
                        float sw=Smooth((cs+.3f)/1.3f);float sweep=sw*sw*tm3;
                        Vector3 Pp=Pt-aim*(LEN*t*(1f-notch))-aim*(.05f*sweep)+up*(mid+half*cs*rag+(domain?.07f*sweep:0f))+side*(thk*sn);
                        Vector3 nrm=Norm(up*(cs*thk)+side*(sn*half));
                        float sd=Vector3.Dot(nrm,Norm(eye-Pp));float w=Mathf.Pow(Mathf.Abs(sd),p);
                        float a=aRow*(floor+(1f-floor)*w);
                        if(t>1f)a*=Smooth((Mathf.Abs(cs)-.45f)/.3f)*(1f-Smooth((wingE-.55f)/.45f));
                        gP[at]=Pp;gSide[at]=sd;gUV[at]=new Vector2(i/(float)M*rep,t*1.4f+now*2f);
                        gC[at]=new Color(he.r+(hc.r-he.r)*w,he.g+(hc.g-he.g)*w,he.b+(hc.b-he.b)*w,a);
                        at++;
                    }
                    if(layer==0){Vector3 c0=Pt-aim*(LEN*t);edgeTop[j]=c0+up*top;edgeBot[j]=c0+up*bot;}
                }
                EmitGrid(fx,K,M,LayerBack[layer],LayerFront[layer]);
            }
            if(!domain)
            {
                for(int j=0;j<K;j++){Hw[j]=.0018f;Cl[j]=C4(2.8f,2.5f,1.9f,.85f*k);Vs[j]=.5f;}
                fx.Strip(ShrineFugaFx.Core,edgeTop,Hw,Cl,Vs,K);
                fx.Strip(ShrineFugaFx.Core,edgeBot,Hw,Cl,Vs,K);
                fx.Billboard(ShrineFugaFx.Flare,Pt,.05f*k,now*.8f,C4(2.6f,2.2f,1.6f,.6f*k));
            }
            // orange flow bands running back over both faces
            for(int fs=-1;fs<=1;fs+=2)
                for(int b=0;b<4;b++)
                {
                    float yb=-.6f+.4f*b;const int n=12;
                    for(int j=0;j<n;j++)
                    {
                        float t=.12f+.85f*j/(n-1);
                        float top,bot;Outline(t,now,k,breathe,out top,out bot);
                        if(!domain){float hh=(top-bot)*.5f;top=hh;bot=-hh;}
                        float y=(top+bot)*.5f+(top-bot)*.5f*(yb+.12f*Sin(t*9f-now*5f+b));
                        float thk=(.030f*Mathf.Pow(t,.55f)+.003f)*breathe;
                        P[j]=Pt-aim*(LEN*t)+up*y+side*(fs*thk*1.02f);
                        Cl[j]=C4(1.75f,1.05f,.30f,.70f*k*Sin(Mathf.PI*j/(n-1))*Smooth((t-.1f)/.4f));
                        Hw[j]=.0045f;Vs[j]=.5f;
                    }
                    fx.Strip(fs>0?ShrineFugaFx.Lines:ShrineFugaFx.FilB,P,Hw,Cl,Vs,n);
                }
            fx.Billboard(ShrineFugaFx.GroundGlow,tips+aim*.05f,.7f*k,0f,C4(1.9f,.8f,.25f,.36f*k));
            fx.Billboard(ShrineFugaFx.Halo,tips,.30f*k,0f,C4(2.4f,1.9f,1.0f,.45f*k));
            Sparks(fx,now,Line(Pt,Pt-aim*LEN),2,2,aim,up,side,30f,k,900);
            Embers(fx,now,Line(tips-up*.125f,tips+up*.125f),2,16f,k,950);
            return Pt;
        }

        /// <summary>The red burning line from the fingers back to the drawing hand at the cheek, a small flame at the pinch.</summary>
        internal static void RedLine(ShrineFugaFx fx,Vector3 tips,Vector3 nock,Vector3 aim,Vector3 up,Vector3 side,float now,float k)
        {
            if(k<=.01f)return;
            const int n=12;
            for(int i=0;i<n;i++)
            {
                float s=i/(float)(n-1);
                P[i]=tips+(nock-tips)*(s*k)+(up*Sin(s*9f-now*14f)+side*Cos(s*7f-now*11f))*(.0025f*Sin(Mathf.PI*s));
                R2[i]=.007f+.0015f*Sin(i*1.3f-now*9f);A[i]=k;Vs[i]=s*2.5f-now*3f;
            }
            for(int i=0;i<n;i++)R[i]=R2[i]*1.6f;
            Tube(fx,P,R,A,n,0,Vs,now,32,.35f,null,7);
            Tube(fx,P,R2,A,n,1,Vs,now,33,.3f,null,6);
            for(int i=0;i<n;i++)R[i]=R2[i]*.4f;
            Tube(fx,P,R,A,n,2,Vs,now,34,.1f,null,4);
            // the pinch flame at the drawing hand - never a flame in the player's face
            float near=Smooth(((nock-fx.eye).magnitude-.18f)/.12f);
            const int m=7;
            for(int j=0;j<m;j++)
            {
                float s=j/(float)(m-1);
                P2[j]=nock+Vector3.up*(.045f*s)+aim*(.015f*s)+side*(.006f*Sin(s*6f-now*8f));
                U[j]=s;R[j]=(.011f*(1f-s)+.002f)*k;A[j]=(1f-Smooth((s-.7f)/.3f))*k*near;Vs[j]=-s*2f+now*3f;
            }
            Layered(fx,P2,R,A,m,Vs,now,35,.3f,U);
            fx.Billboard(ShrineFugaFx.GroundGlow,nock,.2f*k,0f,C4(1.8f,.55f,.14f,.25f*k));
        }

        /// <summary>Loosed: a small chevron spinning as it flies, a hot streak behind it. p = the chevron's centre.</summary>
        internal static void Flight(ShrineFugaFx fx,Vector3 p,Vector3 aim,Vector3 up,float now,float roll)
        {
            Vector3 side=Vector3.Cross(aim,up);
            Vector3 u2=up*Cos(roll)+side*Sin(roll);
            Vector3 s2=Vector3.Cross(aim,u2);
            Head(fx,p-aim*.05f,aim,u2,s2,now,1f,.55f);
            const int n=12;
            for(int i=0;i<n;i++)
            {
                float q=i/(float)(n-1);
                P[i]=p-aim*(.6f*q);Hw[i]=.004f*(1f-q);Cl[i]=C4(2.6f,2.0f,1.1f,.9f*(1f-q));Vs[i]=.5f;
            }
            fx.Strip(ShrineFugaFx.Core,P,Hw,Cl,Vs,n);
            for(int i=0;i<n;i++){float q=i/(float)(n-1);Hw[i]=.02f*(1f-q);Cl[i]=C4(2.0f,.7f,.2f,.35f*(1f-q));}
            fx.Strip(ShrineFugaFx.Halo,P,Hw,Cl,Vs,n);
        }

        /// <summary>The loosed arrow's wake along its recent path (newest last): the same core + halo streak.</summary>
        internal static void Wake(ShrineFugaFx fx,Vector3[] pts,float[] alpha,int n)
        {
            if(n<2)return;
            n=Math.Min(n,64);
            for(int i=0;i<n;i++){float q=alpha[i];Hw[i]=.004f*q;Cl[i]=C4(2.6f,2.0f,1.1f,.8f*q);Vs[i]=.5f;}
            fx.Strip(ShrineFugaFx.Core,pts,Hw,Cl,Vs,n);
            for(int i=0;i<n;i++){float q=alpha[i];Hw[i]=.02f*q;Cl[i]=C4(2.0f,.7f,.2f,.3f*q);}
            fx.Strip(ShrineFugaFx.Halo,pts,Hw,Cl,Vs,n);
        }
    }
}
