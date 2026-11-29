using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R54: the Domain Furnace's drawn arrow, remade to read like the clip's opening (Sukuna holding the fire arrow):
    /// one clean lance - orange sheath, yellow body, white-hot core - with a hot star at its head, a mantle of
    /// flame streaming back off it (flowing, not thrashing), embers drifting back and a warm aura round the hands.
    /// The two fingertips that pinch the head are blackened, as in the clip. Drawn every frame it is held.
    /// Ported 1:1 from tools/fuga_preview/fuga_proto.py (arrow_held).
    /// </summary>
    internal static class ShrineFugaArrow
    {
        private static readonly ShrineFugaFx fx=new ShrineFugaFx();
        private static readonly Vector3[] P=new Vector3[24];
        private static readonly float[] W=new float[24],Vv=new float[24];
        private static readonly Color[] Cc=new Color[24];
        private static float H(int k,int salt){return ShrineFurnaceFlow.Hash(k*7919+salt*104729);}
        private static float Smooth(float x){return ShrineDomainShared.Smooth(x);}
        private static Color C(float r,float g,float b,float a){return new Color(r,g,b,a);}

        /// <param name="front">the hand holding the head</param>
        /// <param name="nock">the drawing hand</param>
        /// <param name="charge">seconds held</param>
        /// <param name="draw">hand separation (m)</param>
        internal static void Draw(Vector3 front,Vector3 nock,Vector3 aim,float now,float charge,float draw,bool tips,Vector3 tipA,Vector3 tipB)
        {
            Camera cam=Camera.main;
            fx.Begin(cam?cam.transform.position:front);
            float grow=(.65f+.35f*Mathf.Clamp01(charge/1.2f))*(.8f+.2f*Mathf.Clamp01(draw/.5f));
            aim=aim.sqrMagnitude>1e-6f?aim.normalized:Vector3.forward;
            Vector3 up=Vector3.up-aim*Vector3.Dot(Vector3.up,aim);
            up=up.sqrMagnitude>1e-4f?up.normalized:Vector3.forward;
            Vector3 side=Vector3.Cross(aim,up);
            Vector3 shake=(up*Mathf.Sin(now*61f)+side*Mathf.Sin(now*73f+1.7f))*.004f*grow;
            Vector3 tip=front+aim*.07f+shake;
            Vector3 tail=nock+shake;
            Vector3 mid=tail+(tip-tail)*.55f;
            // aura
            fx.Billboard(ShrineFugaFx.Sky,mid,.95f*grow,0f,C(1.8f,.55f,.14f,.30f));
            fx.Billboard(ShrineFugaFx.Sky,tip,.35f*grow,0f,C(2.4f,1.6f,.7f,.45f));
            // flame mantle streaming back off the shaft
            for(int k=0;k<9;k++)
            {
                float h1=H(k,131),h2=H(k,132),h3=H(k,133);
                float u=.25f+.70f*k/8f;
                Vector3 root=tail+(tip-tail)*u;
                float th=(k%2==1?1f:-1f)*(.25f+.55f*h1);
                Vector3 n=up*Mathf.Cos(th)+side*Mathf.Sin(th);
                Vector3 sk=Vector3.Cross(aim,n);
                float L=(.32f+.40f*h2)*grow*(.55f+.6f*u);
                const int m=14;
                for(int i=0;i<m;i++)
                {
                    float s=i/(float)(m-1);
                    float fl=.028f*grow*s*Mathf.Sin(9f*s-13f*now+k*1.3f);
                    P[i]=root-aim*(L*s)+n*(L*(.22f*s+.42f*s*s))+Vector3.up*(L*.25f*s*s)+sk*fl;
                    W[i]=(.030f+.02f*h3)*grow*Mathf.Pow(1f-s,.55f)*(.8f+.2f*Mathf.Sin(s*13f-now*17f+k));
                    Cc[i]=C(Mathf.Lerp(2f,1.1f,Smooth(s/.7f)),Mathf.Lerp(1.6f,.2f,Smooth(s/.6f)),Mathf.Lerp(.7f,.05f,Smooth(s/.5f)),.92f*(1f-Smooth((s-.55f)/.45f)));
                    Vv[i]=s*1.3f-now*2.6f+k*.37f;
                }
                fx.Strip(ShrineFugaFx.Pillar,P,W,Cc,Vv,m);
            }
            // the lance: orange sheath, yellow body, white-hot core, pointed head
            const int N=16;
            for(int i=0;i<N;i++)P[i]=tail+(tip-tail)*(i/(float)(N-1));
            for(int layer=0;layer<2;layer++)
            {
                float wk=layer==0?.05f:.026f,spd=layer==0?1.8f:2.6f;
                Color col=layer==0?C(1.6f,.62f,.12f,.8f):C(2f,1.6f,.6f,.95f);
                for(int i=0;i<N;i++)
                {
                    float u=i/(float)(N-1);
                    float env=Mathf.Pow(1f-u,.45f)*Smooth(u/.08f)+.25f*Smooth(u/.08f);
                    W[i]=wk*grow*env*(.9f+.1f*Mathf.Sin(u*23f-now*19f+layer));
                    Cc[i]=col;Vv[i]=-u*1.1f+now*spd;
                }
                fx.Strip(ShrineFugaFx.Pillar,P,W,Cc,Vv,N);
            }
            for(int i=0;i<N;i++){W[i]=.010f*grow*Mathf.Pow(1f-i/(float)(N-1),.3f)+.002f;Cc[i]=C(2.6f,2.45f,2.1f,1f);Vv[i]=.5f;}
            fx.Strip(ShrineFugaFx.Core,P,W,Cc,Vv,N);
            // embers drifting back off the arrow
            const float per=.025f;
            int jn=(int)(now/per);
            for(int j=jn-40;j<=jn;j++)
            {
                float born=j*per,age=now-born;
                float life=.55f+.45f*H(j,141);
                float a=age/life;
                if(a<0f||a>=1f)continue;
                Vector3 p0=tail+(tip-tail)*H(j,142);
                Vector3 vel=-aim*(.5f+.5f*H(j,143))+up*(.25f+.35f*H(j,144))+side*((H(j,145)-.5f)*.4f);
                Vector3 p=p0+vel*age*grow;
                Color col=C(2.2f,Mathf.Lerp(1.6f,.5f,a),Mathf.Lerp(.6f,.1f,a),1f-Smooth((a-.5f)/.5f));
                fx.Axial(ShrineFugaFx.Spark,p-vel.normalized*.025f*grow,p,.0035f*grow,.0035f*grow,col,col);
            }
            // hot head and its glint
            fx.Billboard(ShrineFugaFx.Flash,tip,.16f*grow,0f,C(2.6f,2.3f,1.8f,.95f));
            fx.Billboard(ShrineFugaFx.Flare,tip,.55f*grow,now*.6f,C(2.4f,2.1f,1.6f,.55f));
            if(tips)
            {
                fx.Billboard(ShrineFugaFx.Smoke,tipA,.035f,0f,C(0f,0f,0f,.9f));
                fx.Billboard(ShrineFugaFx.Smoke,tipB,.035f,0f,C(0f,0f,0f,.9f));
            }
            fx.Draw();
        }
    }
}
