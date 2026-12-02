using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using static ShrineNomad.ShrineFxKit;

namespace ShrineNomad
{
    /// <summary>
    /// Domain Furnace fire. R76: a 1:1 port of the approved offline previews onto the Fuga renderer (ShrineFugaFx):
    ///  - the ritual (tools/fuga_preview/domain_ritual3.py): irregular heat marks that spread palm-first, stretch along
    ///    the fingers and turn white-hot; flame sheaths up every finger; the heated air as soft onion-shell volumes
    ///    (round each hand, a column over the chest, a bright foot and a tall plume round you, wider the further your
    ///    arms are apart) with a clear zone round your eyes;
    ///  - the arrow (domain_arrow2.py): the regular Furnace head scaled 7x as one continuous volume whose arms stream on
    ///    past you as wings, broad tongues peeling off both edges, a burning shaft from your cheek to the front fingers,
    ///    a soft hot point, and a clear window along your line of sight.
    /// </summary>
    internal sealed class ShrineDomainFlames : MonoBehaviour
    {
        private ShrineFugaFx fx;
        private int frame=-1;

        internal static ShrineDomainFlames Create()
        {
            GameObject go=new GameObject("SHRINE domain flames");
            ShrineDomainFlames f=go.AddComponent<ShrineDomainFlames>();
            f.fx=new ShrineFugaFx();
            return f;
        }
        private bool building=true;
        internal void Begin()
        {
            if(fx==null||frame==Time.frameCount)return;
            frame=Time.frameCount;
            // R78: rebuilt every other frame, the cached meshes redrawn in between (half the CPU cost on Quest)
            building=(Time.frameCount&1)==0;
            if(!building)return;
            Camera cam=Camera.main;
            fx.Begin(cam?cam.transform.position:transform.position);
        }
        private void Ensure(){if(frame!=Time.frameCount)Begin();}

        internal static bool FingerTip(RagdollHand.Finger f,Vector3 palm,out Vector3 tip,out Vector3 dir)
        {
            tip=palm;dir=Vector3.up;
            if(f==null||f.distal==null||f.intermediate==null||!f.distal.mesh||!f.intermediate.mesh)return false;
            Vector3 bone=f.distal.mesh.position;
            Vector3 d=bone-f.intermediate.mesh.position;
            if(d.sqrMagnitude<.000001f||(bone-palm).sqrMagnitude>.0625f)return false;
            dir=d.normalized;tip=bone+dir*.016f;
            return true;
        }

        // ================================================================ the hands
        // index, middle, ring, little, thumb: last-segment length and bone radius (domain_ritual3.FING)
        private static readonly float[] TipLen={.022f,.024f,.022f,.020f,.027f},FingerRad={.0098f,.0102f,.0098f,.0088f,.0115f};
        private readonly Vector3[,] segA=new Vector3[5,3],segB=new Vector3[5,3];
        private readonly bool[] hasFinger=new bool[5];

        private bool Bones(RagdollHand hand,Vector3 palm)
        {
            RagdollHand.Finger[] all={hand.fingerIndex,hand.fingerMiddle,hand.fingerRing,hand.fingerLittle,hand.fingerThumb};
            bool any=false;
            for(int i=0;i<5;i++)
            {
                hasFinger[i]=false;
                RagdollHand.Finger f=all[i];
                if(f==null||f.proximal==null||f.intermediate==null||f.distal==null||!f.proximal.mesh||!f.intermediate.mesh||!f.distal.mesh)continue;
                Vector3 p0=f.proximal.mesh.position,p1=f.intermediate.mesh.position,p2=f.distal.mesh.position;
                if((p2-palm).sqrMagnitude>.0625f||(p1-p0).sqrMagnitude<1e-8f||(p2-p1).sqrMagnitude<1e-8f)continue;
                Vector3 p3=p2+(p2-p1).normalized*TipLen[i];
                segA[i,0]=p0;segB[i,0]=p1;segA[i,1]=p1;segB[i,1]=p2;segA[i,2]=p2;segB[i,2]=p3;
                hasFinger[i]=true;any=true;
            }
            return any;
        }

        private static readonly Vector3[] fanP=new Vector3[13];
        private static readonly Vector2[] fanUV=new Vector2[13];
        private static readonly Color[] fanC=new Color[13];
        private static readonly System.Collections.Generic.List<int> fanIdx=new System.Collections.Generic.List<int>(36);
        /// <summary>An irregular rounded mark lying on a surface: 12-vertex fan, radius jittered per vertex.</summary>
        private void Blob(Vector3 c,Vector3 nrm,Vector3 along,float ra,float rb,int seed,Color cc,Color ce,float alpha,float wob)
        {
            if(alpha<.01f)return;
            Vector3 side=Vector3.Cross(nrm,along);const int m=12;
            fanP[0]=c;fanUV[0]=new Vector2(.5f,.5f);cc.a=alpha;fanC[0]=cc;
            for(int q=0;q<m;q++)
            {
                float th=6.2832f*q/m;
                float j=1f+wob*(H(seed*13+q,3)-.5f)*2f*(.6f+.4f*Sin(th*2f+seed));
                fanP[1+q]=c+along*(Cos(th)*ra*j)+side*(Sin(th)*rb*j);fanUV[1+q]=new Vector2(.5f,.5f);
                Color e=ce;e.a=alpha*.92f;fanC[1+q]=e;
            }
            if(fanIdx.Count==0)for(int q=0;q<m;q++){fanIdx.Add(0);fanIdx.Add(1+q);fanIdx.Add(1+(q+1)%m);}
            fx.Tris(ShrineFugaFx.Flake,fx.AddVerts(ShrineFugaFx.Flake,fanP,fanUV,fanC,m+1),fanIdx);
        }

        private void Mark(Vector3 c,Vector3 n,Vector3 along,float r0,float order,float fin,bool palmMark,int seed,float pk,float hk,float hot,float band)
        {
            float g=Smooth((pk-.05f-.55f*order)/.3f);           // palm row first, fingers after
            if(g<=0f)return;
            float speck=Smooth(g/.35f);
            float r=r0*(.25f+.75f*Smooth((g-.2f)/.8f))*(1f+.5f*Smooth((pk-.5f)/.5f)*(palmMark?1f:0f));
            float length=r*(1f+(palmMark?0f:band*fin));       // finger marks stretch along the finger
            Color cc=new Color(.78f*(1f-hot)+2.2f*hot,.04f*(1f-hot)+1.8f*hot,.04f*(1f-hot)+.9f*hot,1f);
            Color ce=new Color(.92f*(1f-hot)+1.9f*hot,.14f*(1f-hot)+1.1f*hot,.06f*(1f-hot)+.35f*hot,1f);
            for(int sd=1;sd>=-1;sd-=2)
            {
                Vector3 nn=n*sd;
                Vector3 at=c+nn*(palmMark?.0165f:.0105f);
                // orange bleed round the mark: the heat spreading into the skin
                Blob(at-nn*.0005f,nn,along,length*1.45f,r*1.45f,seed+7,new Color(1.2f,.40f,.10f,1f),new Color(1.05f,.30f,.08f,1f),
                    .26f*speck*(1f-.5f*hot),.30f);
                Blob(at,nn,along,length,r,seed,cc,ce,.95f*speck,.24f);
            }
            if(hot>.05f&&palmMark)fx.Billboard(ShrineFugaFx.Flash,c+n*.015f,.05f*hot+.02f,0f,new Color(2.2f,1.7f,.7f,.65f*hot));
        }

        private static readonly Vector3[] sh=new Vector3[6];
        private static readonly float[] shR=new float[6],shA=new float[6],shV=new float[6];

        /// <summary>The ritual on one hand. palm 0..1 = both Furnaces held (marks spread, palm row first); heat 0..1 = the
        /// T-pose heating (marks stretch along the fingers then turn white-hot, flame sheaths every finger).</summary>
        internal void PalmHeat(RagdollHand hand,float now,float palm,float heat)
        {
            if(fx==null||!hand||palm<=.01f)return;
            Ensure();
            if(!building)return;
            try
            {
                Vector3 pc=ShrineDomainShared.Palm(hand);
                Vector3 n=hand.PalmDir;if(n.sqrMagnitude<.2f)n=hand.transform.up;n.Normalize();
                Vector3 f=hand.PointDir;if(f.sqrMagnitude<.2f)f=hand.transform.forward;
                f=Norm(f-n*Vector3.Dot(f,n));
                if(!Bones(hand,pc))return;
                // across, toward the index side
                Vector3 x=hasFinger[0]&&hasFinger[3]?segA[0,0]-segA[3,0]:hand.transform.right;
                x=Norm(x-n*Vector3.Dot(x,n)-f*Vector3.Dot(x,f));if(x.sqrMagnitude<.5f)x=Vector3.Cross(n,f);
                bool rightHand=hand.side.ToString()=="Right";int sd=rightHand?100:200,s=rightHand?1:-1;
                float pk=palm,hk=heat;
                // R78: the hands brighten while held FORWARD (reference: spots spread over the palms and fingers, the
                // fingers outline in flame and the hands glow, all before the arms open); opening the arms then drives
                // the heated air (and keeps the hands at full heat).
                float hot=Math.Max(Smooth((pk-.6f)/.4f),Smooth(hk/.3f)),band=Smooth((pk-.35f)/.4f)*(1f-.7f*hot);
                // a loose row of 4 blotches across the base of the fingers, 2 at the heel
                for(int q=0;q<4;q++)
                {
                    float jx=(H(sd+q,1)-.5f)*.006f,jf=(H(sd+q,2)-.5f)*.008f;
                    Mark(pc+f*(.032f+jf)+x*(.030f-q*.02f+jx),n,f,.0085f+.004f*H(sd+q,3),0f,0f,true,sd+q,pk,hk,hot,band);
                }
                for(int q=0;q<2;q++)
                    Mark(pc-f*(.016f+.006f*H(sd+9+q,2))+x*(.013f-q*.026f),n,f,.009f+.003f*H(sd+9+q,3),.1f,0f,true,sd+9+q,pk,hk,hot,band);
                // one on the first segment of each long finger (index/middle also the second), one on the thumb
                for(int i=0;i<4;i++)
                {
                    if(!hasFinger[i])continue;
                    for(int j=0;j<(i<2?2:1);j++)
                    {
                        Vector3 a=segA[i,j],b=segB[i,j];Vector3 al=Norm(b-a);
                        float r=FingerRad[i]*(1f-.1f*j);
                        float u=.45f+.15f*(H(sd+20+i*3+j,1)-.5f);
                        float fin=(b-a).magnitude*.30f/(r*.7f);
                        Mark(a+(b-a)*u,n,al,r*(.62f+.12f*H(sd+20+i,2)),.45f+.2f*j,fin,false,sd+20+i*3+j,pk,hk,hot,band);
                    }
                }
                if(hasFinger[4])
                {
                    Vector3 a=segA[4,1],b=segB[4,1];
                    Mark((a+b)*.5f,n,Norm(b-a),FingerRad[4]*.9f*.6f,.6f,1.2f,false,sd+40,pk,hk,hot,band);
                }
                // flame sheath licking up every finger (heat stage)
                float fl=Math.Max(.75f*Smooth((pk-.65f)/.35f),Smooth((hk-.05f)/.4f));
                if(fl>.01f)
                {
                    for(int i=0;i<5;i++)
                    {
                        if(!hasFinger[i])continue;
                        float r0=FingerRad[i],r1=r0*.9f,r2=r0*.8f;
                        sh[0]=segA[i,0];sh[1]=segB[i,0];sh[2]=segB[i,1];sh[3]=segB[i,2];
                        Vector3 up_=Norm(Norm(sh[3]-sh[2])*.4f+Vector3.up*.6f);
                        float ext=(.012f+.02f*fl)*(1f+.3f*Sin(now*7f+i*1.7f));
                        sh[4]=sh[3]+up_*(ext*.5f);sh[5]=sh[3]+up_*ext;
                        float k=(.6f+.4f*fl)*1.75f;
                        shR[0]=r0*1.9f*k;shR[1]=r0*1.8f*k;shR[2]=r1*1.75f*k;shR[3]=r2*1.7f*k;shR[4]=r2*1.7f*1.5f*fl;shR[5]=r2*1.7f*.9f*fl;
                        for(int j=0;j<4;j++)shA[j]=fl*.7f;shA[4]=fl*.45f;shA[5]=0f;
                        for(int j=0;j<6;j++)shV[j]=j/5f*1.4f-now*2.2f;
                        Layered(fx,sh,shR,shA,6,shV,now,31+i+s*7,.55f,null,false);
                    }
                    // flame along the palm's edges rising off the heel of the hand
                    for(int e=-1;e<=1;e+=2)
                    {
                        sh[0]=pc-f*.05f+x*(.045f*e);sh[1]=pc+f*.04f+x*(.05f*e);sh[2]=sh[1]+Vector3.up*(.05f*fl);
                        shR[0]=.012f*fl;shR[1]=.014f*fl;shR[2]=.002f;shA[0]=shA[1]=fl*.8f;shA[2]=0f;shV[0]=0f;shV[1]=.5f;shV[2]=1f;
                        Layered(fx,sh,shR,shA,3,shV,now,60+e+s*3,.5f);
                    }
                    Color g=HeatRamp(.75f);
                    fx.Billboard(ShrineFugaFx.GroundGlow,pc+n*.02f+f*.03f,.35f+.25f*fl,0f,new Color(g.r*.7f,g.g*.45f,g.b*.3f,.55f*fl));
                }
            }
            catch(Exception e){LogOnce("palm heat",e);}
        }

        // ================================================================ the heated air
        // R78, re-analysed from the reference (wide shot, arms out): the heat is not a standing shell but a churning
        // mass of billows - lobes boil out of the body, swell, roll outward along the arms' line and upward, cool from
        // yellow-white through orange to dark red and break apart, while new ones keep erupting at the base (bright
        // core low round the body). Built from 3D billows: each a lumpy low-poly ellipsoid, only its half facing you
        // drawn (no wall in your face from inside one), dense at its centre and soft at its rim.
        private const int PR=6,PS=9;   // billow rings x segments
        private static readonly List<int> puffIdx=new List<int>(PR*PS*6);

        private void Billow(Vector3 c,float r,float ry,Color core,Color edge,float alpha,float seed,float now)
        {
            if(alpha<=.01f||r<=.001f)return;
            Vector3 eye=fx.eye;int at=0;
            for(int j=0;j<=PR;j++)
            {
                float ph=Mathf.PI*j/PR,sp=Sin(ph),cp=Cos(ph);
                for(int i=0;i<=PS;i++)
                {
                    float th=6.2832f*i/PS;
                    Vector3 d=new Vector3(sp*Cos(th),cp,sp*Sin(th));
                    float k=1f+.24f*Bulge(th,ph*.32f,now*.7f,seed);
                    Vector3 P=c+new Vector3(d.x*r*k,d.y*ry*k,d.z*r*k);
                    Vector3 to=eye-P;float de=to.magnitude+1e-5f;
                    float w=Vector3.Dot(d,to/de);
                    float wa=w<0f?0f:w;
                    gP[at]=P;gSide[at]=w;gUV[at]=new Vector2(.5f,.5f);
                    Color col=Mix(edge,core,Mathf.Pow(wa,.8f));
                    col.a=alpha*(.12f+.88f*Mathf.Pow(wa,1.4f))*Smooth((de-.45f)/1.2f);
                    gC[at]=col;at++;
                }
            }
            puffIdx.Clear();
            for(int j=0;j<PR;j++)
                for(int i=0;i<PS;i++)
                {
                    int a0=j*(PS+1)+i,a1=a0+1,b0=a0+PS+1,b1=b0+1;
                    if(gSide[a0]+gSide[a1]+gSide[b0]+gSide[b1]<=0f)continue;   // only the half facing you
                    puffIdx.Add(a0);puffIdx.Add(a1);puffIdx.Add(b1);puffIdx.Add(a0);puffIdx.Add(b1);puffIdx.Add(b0);
                }
            if(puffIdx.Count>0)fx.Tris(ShrineFugaFx.AirF0,fx.AddVerts(ShrineFugaFx.AirF0,gP,gUV,gC,(PR+1)*(PS+1)),puffIdx);
        }

        private static Color AgeCore(float a)
        {
            if(a<.25f)return Mix(C4(2.1f,1.8f,.9f,1f),C4(1.9f,.95f,.25f,1f),a/.25f);
            if(a<.6f)return Mix(C4(1.9f,.95f,.25f,1f),C4(1.5f,.35f,.08f,1f),(a-.25f)/.35f);
            return Mix(C4(1.5f,.35f,.08f,1f),C4(.7f,.07f,.05f,1f),(a-.6f)/.4f);
        }

        // what the air was last drawn from, so it can linger and fade once the arrow forms
        private Creature airUser;private RagdollHand airL,airR;private float airPalm,airHeat,airFade;private int airFrame=-10;

        /// <summary>The heated air for this frame (once per frame, both hands). palm/heat as PalmHeat.</summary>
        internal void HeatAir(Creature user,RagdollHand L,RagdollHand R,float now,float palm,float heat)
        {
            if(fx==null||!user||!L||!R)return;
            Ensure();
            airUser=user;airL=L;airR=R;airPalm=palm;airHeat=heat;airFade=1f;airFrame=Time.frameCount;
            if(building)DrawAir(now,1f);
        }
        private const int HandBillows=5,WideBillows=34;
        private void DrawAir(float now,float fade)
        {
            try
            {
                float pk=airPalm,hk=airHeat;
                if(pk<=0f||!airUser||!airL||!airR)return;
                Vector3 pl=ShrineDomainShared.Palm(airL),pr=ShrineDomainShared.Palm(airR);
                float span=Mathf.Sqrt(Clamp01(Vector3.Distance(pl,pr)/1.05f));
                Camera cam=Camera.main;
                Vector3 fwd=cam?cam.transform.forward:airUser.transform.forward;fwd.y=0f;
                if(fwd.sqrMagnitude<1e-4f)fwd=airUser.transform.forward;fwd.y=0f;fwd=Norm(fwd);if(fwd.sqrMagnitude<.5f)fwd=Vector3.forward;
                Vector3 right=Vector3.Cross(Vector3.up,fwd);
                Vector3 feet=airUser.transform.position;
                // 1) heat forming off the hands held forward: small billows boiling up off each hand
                float k1=Smooth((pk-.3f)/.5f)*(1f-.6f*Smooth(hk/.5f))*fade;
                if(k1>.01f)
                    for(int h=0;h<2;h++)
                    {
                        Vector3 p=h==0?pl:pr;RagdollHand hand=h==0?airL:airR;
                        Vector3 n=hand.PalmDir;if(n.sqrMagnitude<.2f)n=fwd;n.Normalize();
                        for(int j=0;j<HandBillows;j++)
                        {
                            const float life=1.1f;
                            float ph=H(j+h*20,61)*life,clock=now+ph;int cyc=Mathf.FloorToInt(clock/life);float a=(clock-cyc*life)/life;
                            int hk2=unchecked(j*131+h*977+cyc*7);
                            Vector3 side=new Vector3(H(hk2,2)-.5f,0f,H(hk2,3)-.5f)*.08f;
                            Vector3 c=p+n*(.03f+.05f*a)+Vector3.up*(.32f*Mathf.Pow(a,1.2f))+side*a;
                            float r=.025f+.075f*Mathf.Sqrt(a);
                            float env=Smooth(a/.15f)*(1f-Smooth((a-.5f)/.5f));
                            Billow(c,r,r*1.15f,AgeCore(.15f+.6f*a),C4(1.1f,.22f,.07f,1f),.38f*k1*env,hk2,now);
                        }
                    }
                // 2) the wide mass once the arms open: billows erupting round the body, rolling outward along the arms'
                //    line and upward, wider and taller the further apart the arms are
                if(hk>.02f)
                {
                    float g=Smooth(hk/.2f)*fade;
                    float Hd=.9f+5.5f*Mathf.Pow(hk,1.15f);
                    float Rw=Hd*(.45f+.55f*span*(.5f+.5f*hk));
                    for(int j=0;j<WideBillows;j++)
                    {
                        float life=2.6f+1.0f*H(j,71);
                        float ph=H(j,72)*life,clock=now+ph;int cyc=Mathf.FloorToInt(clock/life);float a=(clock-cyc*life)/life;
                        int hk2=unchecked(j*131+cyc*7+5);
                        float th=6.2832f*H(hk2,1);
                        Vector3 dir=Norm(right*(Cos(th)*(1f+1.2f*span))+fwd*(Sin(th)*.7f));
                        float outD=Rw*EaseOut(a)*(.45f+.55f*H(hk2,2));
                        float up=.35f+.9f*H(hk2,3)+Hd*.55f*Mathf.Pow(a,1.3f)*(.5f+.6f*H(hk2,4));
                        Vector3 c=feet+dir*(.2f+outD)+Vector3.up*up;
                        float r=(.22f+Rw*.30f*Mathf.Sqrt(a))*(.7f+.6f*H(hk2,5));
                        float env=Smooth(a/.1f)*(1f-Smooth((a-.55f)/.45f));
                        Color core=AgeCore(a),edge=new Color(core.r*.75f,core.g*.35f,core.b*.4f,1f);
                        Billow(c,r,r*(.8f+.3f*H(hk2,6)),core,edge,.5f*g*env,hk2,now);
                    }
                }
            }
            catch(Exception e){LogOnce("heated air",e);}
        }

        // ================================================================ the arrow
        private const float S=7f;
        private const int Tongues=8;   // per edge (R78: was 14)
        private readonly int[] markWin=new int[ShrineFugaFx.Count],markHead=new int[ShrineFugaFx.Count];
        private static readonly Vector3[] tp=new Vector3[8],shaft=new Vector3[14];
        private static readonly float[] tr=new float[8],ta=new float[8],tv=new float[8],tu=new float[8],sr=new float[14],sa=new float[14],sv=new float[14];

        private static Vector3 Edge(Vector3 front,Vector3 aim,Vector3 up,float u,int sgn)
        {
            float tt=u*2.8f,tc=Math.Min(tt,1f),e=Math.Max(0f,tt-1f);
            float y=sgn>0?.17f*Mathf.Pow(tc,1.25f)+.03f*tc+.10f*e+.05f*e*e
                         :-(.135f*Mathf.Pow(tc,1.15f)+.03f*Sin(Mathf.PI*tc)*tc+.07f*e+.03f*e*e);
            return front+aim*((.14f-.23f*tt)*S)+up*(y*S);
        }

        private void ArrowBody(Vector3 front,Vector3 aim,Vector3 nock,bool hasNock,float now,float k,float draw)
        {
            if(k<=.01f)return;
            Vector3 up,side;Basis(aim,Vector3.up,out up,out side);
            Vector3 SIDE=Vector3.Cross(up,aim);
            Vector3 eye=fx.eye;
            fx.Mark(markWin);
            // ONE continuous volume: the regular head (three nested layers, back/front split, flow into the point, lobed
            // edges) built at 1/7 round the fingertips with the eye mapped into that space, then scaled 7x - its two arms
            // run on past you as wings.
            fx.eye=front+(eye-front)/S;
            fx.Mark(markHead);
            ShrineFurnaceFire.Head(fx,front,aim,up,-SIDE,now,k,1f+.05f*Sin(now*9f),1.8f,true);
            fx.eye=eye;
            for(int b=0;b<ShrineFugaFx.Count;b++)
            {
                var vv=fx.Vertices(b);
                for(int i=markHead[b];i<vv.Count;i++)vv[i]=front+(vv[i]-front)*S;
            }
            // broad flame tongues peeling off both edges, curling back and out
            for(int sgn=1;sgn>=-1;sgn-=2)
                for(int i=0;i<Tongues;i++)
                {
                    float per=.9f+.5f*H(i+sgn*50,1),life=Frac(now/per+H(i+sgn*50,2));
                    float u=.12f+.8f*(i+H(i,3))/Tongues;
                    Vector3 root=Edge(front,aim,up,u,sgn);
                    Vector3 o=Norm(up*(sgn*.55f)-aim*.7f+SIDE*((H(i,4)-.5f)*.8f));
                    float ln=(.5f+.7f*H(i,5))*(.6f+.6f*Sin(Mathf.PI*life))*k;
                    float lifeA=Smooth(life/.15f)*(1f-Smooth((life-.75f)/.25f));
                    float w=k*(.7f+.3f*H(i,6))*1.25f;   // fewer, broader (R78)
                    for(int j=0;j<8;j++)
                    {
                        float q=j/7f;
                        tp[j]=root+o*(ln*q)+up*(sgn*ln*.25f*q*q)+SIDE*(.08f*Sin(q*5f-now*6f+i));
                        tu[j]=q;tr[j]=(.16f*Mathf.Pow(1f-q,.9f)+.01f)*w;ta[j]=(1f-Smooth((q-.6f)/.4f))*lifeA;tv[j]=-q*2f+now*2.2f+i;
                    }
                    Layered(fx,tp,tr,ta,8,tv,now,300+i+sgn*40,.45f,tu,false,.6f);
                }
            // the burning shaft from your cheek to the front fingers, thin at your cheek, thick where it meets the head
            if(hasNock)
            {
                const int n=14;
                for(int j=0;j<n;j++)
                {
                    float u=j/(float)(n-1);
                    Vector3 p=nock+(front-nock)*(u*draw);
                    shaft[j]=p+up*(.03f*Sin(u*7f-now*11f)*Sin(Mathf.PI*u))+SIDE*(.025f*Cos(u*5f-now*9f)*Sin(Mathf.PI*u));
                    sr[j]=(.014f+.14f*Mathf.Pow(u,1.1f))*k;sa[j]=k;sv[j]=u*2.5f-now*3f;
                }
                Layered(fx,shaft,sr,sa,n,sv,now,61f,.4f);
                Roots roots=new Roots{path=shaft,n=n,mode=1,outA=up,outB=SIDE};
                Streamers(fx,ref roots,now,640,6,k,.35f,.05f,Norm(up*.8f-aim*.4f),1.4f);
            }
            // the point: a soft hot heart where the fire converges (no star flare)
            fx.Billboard(ShrineFugaFx.Flash,front+aim*1f+up*.05f,.9f*k,0f,new Color(1.9f,1.5f,.8f,.55f*k));
            Color g=HeatRamp(.8f);
            bool fp=((hasNock?nock:front)-eye).magnitude<1f;
            fx.Billboard(ShrineFugaFx.GroundGlow,front+aim*.4f+up*.1f,(fp?1.5f:5f)*k,0f,new Color(g.r*.5f,g.g*.35f,g.b*.25f,(fp?.15f:.4f)*k));
            Sparks(fx,now,Line(front-up*1.2f,front+aim*.6f+up*1.2f),2,3,SIDE,up,aim,40f,k,81,10f);
            ViewWindow(eye,aim);
        }

        /// <summary>R78: the arrow lies along your line of sight, so the preview's sight-line window hid nearly all of it
        /// in VR. Now only fire right at your face thins (within ~1.4 m), nothing along the aim is cut away.</summary>
        private void ViewWindow(Vector3 eye,Vector3 aim)
        {
            for(int b=0;b<ShrineFugaFx.Count;b++)
            {
                var vv=fx.Vertices(b);var cc=fx.Colors(b);
                for(int i=markWin[b];i<vv.Count;i++)
                {
                    float d2=(vv[i]-eye).sqrMagnitude;
                    if(d2>=1.96f)continue;
                    float f=.2f+.8f*Smooth((Mathf.Sqrt(d2)-.35f)/1.05f);
                    Color c=cc[i];c.a*=f;cc[i]=c;
                }
            }
        }

        /// <summary>a = FRONT palm (holds the arrow), b = DRAW palm, charge = seconds held.</summary>
        internal void FireArrow(Vector3 a,Vector3 b,Vector3 aim,float now,float charge,float draw,RagdollHand frontHand=null)
        {
            if(fx==null)return;
            Ensure();
            if(!building)return;
            try
            {
                Vector3 iTip,mTip,d;Vector3 tips=a+aim*.1f;
                if(frontHand && frontHand.fingerIndex!=null && frontHand.fingerMiddle!=null &&
                   FingerTip(frontHand.fingerIndex,a,out iTip,out d) && FingerTip(frontHand.fingerMiddle,a,out mTip,out d))tips=(iTip+mTip)*.5f;
                float k=Smooth(charge/1.4f);
                ArrowBody(tips,aim.sqrMagnitude>1e-6f?aim.normalized:Vector3.forward,b,true,now,k,k);
            }
            catch(Exception e){LogOnce("arrow",e);}
        }

        /// <summary>The loosed Domain Furnace arrow, point at `tip`.</summary>
        internal void FlyingArrow(Vector3 tip,Vector3 axis,float travelled,float now)
        {
            if(fx==null)return;
            Ensure();
            if(!building)return;
            try
            {
                axis=axis.sqrMagnitude>1e-6f?axis.normalized:Vector3.forward;
                ArrowBody(tip-axis*(.14f*S),axis,tip,false,now,1f,1f);
            }
            catch(Exception e){LogOnce("flying arrow",e);}
        }

        private bool logged;
        private void LogOnce(string what,Exception e)
        {if(!logged){logged=true;Debug.LogError("[SHRINE Domain] "+what+" fire failed: "+e);}}

        private void LateUpdate()
        {
            if(fx==null||frame!=Time.frameCount)return;
            try
            {
                // the heated air lingers and fades once you stop feeding it (the arrow forms)
                if(airFrame!=Time.frameCount&&airFade>0f)
                {
                    airFade=Math.Max(0f,airFade-Time.unscaledDeltaTime/1.5f);
                    if(airFade>0f&&building)DrawAir(ShrineFocusTime.Now,airFade);
                }
                if(building)fx.Draw();else fx.DrawCached();
            }
            catch(Exception e){LogOnce("draw",e);}
        }
        private void OnDestroy(){if(fx!=null)fx.Destroy();}
    }
}
