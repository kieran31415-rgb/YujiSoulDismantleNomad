using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>The flame arrow (domain Furnace design), shared by the domain Furnace (1.5x) and the
    /// regular Furnace bow (0.8x): a burning lance from the drawing hand to a small head pinched on the
    /// index and middle fingertips (blackened), flame spikes, a fiery tail and tongues streaming back.</summary>
    internal static class ShrineFlameArrow
    {
        private const int Samples=12;
        private static readonly Vector3[] sp=new Vector3[16];
        private static readonly float[] sw=new float[16],sc=new float[16];
        private static readonly Color[] scol=new Color[16];
        /// <param name="flight">R34: the launched arrow - a slender, needle-pointed lance with its fire swept back,
        /// instead of the bunched-up held arrow (shorter spikes, thin streaming tongues, small tail).</param>
        internal static void Build(ShrineFurnaceGeometry geo,Vector3 a,Vector3 b,Vector3 aim,float now,float charge,float draw,bool fingers,Vector3 iTip,Vector3 mTip,float scale,
            bool flight=false)
        {
            float grow=(.85f+Mathf.Clamp01(charge/1.5f)*.75f)*(.8f+.4f*Mathf.Clamp01(draw/.6f))*scale;
            Vector3 mid=a;
            Vector3 shake=new Vector3(Mathf.Sin(now*61f),Mathf.Sin(now*73f+1.7f),Mathf.Sin(now*67f+.4f))*.010f*grow;
            mid+=shake;
            aim=aim.sqrMagnitude<.01f?Vector3.forward:aim.normalized;
            Vector3 up=Vector3.Cross(Vector3.Cross(aim,Vector3.up),aim);
            if(up.sqrMagnitude<.01f)up=Vector3.up;
            up.Normalize();
            // Held like the reference: a small head pinched on the index and middle fingertips,
            // the burning shaft running back to the drawing hand.
            Vector3 tipPoint=mid+aim*.10f;
            if(fingers)tipPoint=(iTip+mTip)*.5f+aim*.02f;
            else{iTip=mTip=tipPoint;}
            Vector3 tip=tipPoint;
            Vector3 tail=b+shake;
            float length=Mathf.Max(.3f,Vector3.Distance(tail,tip));
            Vector3 toEye=geo.hasEye?(geo.eye-mid):up;
            Vector3 side=Vector3.Cross(aim,toEye);
            if(side.sqrMagnitude<.0001f)side=Vector3.Cross(aim,up);
            side.Normalize();
            const int N=16;
            // Outer red glow, then the pale core on top: the same lance, two widths.
            for(int pass=0;pass<2;pass++)
            {
                bool core=pass==1;
                for(int i=0;i<N;i++)
                {
                    float u=i/(float)(N-1);
                    float wobble=core?0f:.012f*Mathf.Sin(u*17f-now*13f);
                    sp[i]=Vector3.Lerp(tail,tip,u)+up*wobble;
                    // Long sharp taper toward the head, soft tail at the hands.
                    float env=flight ? Mathf.Pow(Mathf.Clamp01(1f-u),.85f)*Mathf.Clamp01(u/.2f)
                                     : Mathf.Pow(Mathf.Clamp01(1f-u),.55f)*Mathf.Clamp01(u/.06f);
                    sw[i]=(core?(flight?.016f:.022f):(flight?.05f:.075f))*grow*env*(.85f+.15f*Mathf.Sin(u*31f-now*17f));
                    Color col=ShrineFurnaceFlow.Heat(core?1f-.15f*u:.34f+.25f*(1f-u),core?1.25f:1f);
                    col.a=core?1f:.55f*(1f-.4f*u);
                    scol[i]=col;sc[i]=core?1f:.35f;
                }
                geo.Strip(sp,sw,scol,sc,N,side);
            }
            // Flame spikes standing up off the shaft, strongest toward the middle, as in the clip.
            int spikes=flight?4:6;
            // In flight the spikes lie swept back along the shaft (pointy), not standing up off it.
            Vector3 upSpike=flight?(up-aim*1.3f).normalized:up,downSpike=flight?(-up-aim*1.3f).normalized:-up;
            float spikeLen=flight?.55f:1f;
            for(int k=0;k<spikes;k++)
            {
                float u=.14f+.70f*(k/(float)(spikes-1));
                Vector3 root=Vector3.Lerp(tail,tip,u);
                float r=ShrineFurnaceFlow.Hash(k*31+5);
                ShrineFurnaceFlow.Tongue(geo,root,upSpike,(.30f+.32f*r)*grow*(1f-.35f*u)*spikeLen,.045f*scale*(flight?.7f:1f),.42f+.2f*r,r,k*2.3f,now,.04f,.05f,(r-.5f)*.1f,.5f,1f,1.25f,Samples);
                ShrineFurnaceFlow.Tongue(geo,root,downSpike,(.14f+.16f*r)*grow*spikeLen,.030f*scale*(flight?.7f:1f),.5f+.2f*r,r+.4f,k*2.3f+9f,now,.03f,.0f,(r-.5f)*.1f,.5f,.8f,1.1f,Samples-2);
            }
            // Head and tail.
            ShrineFurnaceFlow.Orb(geo,tip,aim,now,(flight?.022f:.035f)*grow,1f,.5f+.5f*Mathf.Sin(now*23f),1.3f,Samples,geo.eye);
            if(fingers)
            {
                foreach(Vector3 f in new[]{iTip,mTip})
                {
                    geo.Disc(f-aim*.004f,aim,.012f,Color.black,new Color(.05f,.02f,.01f,1f),.95f);
                    geo.Disc(f-aim*.016f,aim,.011f,Color.black,new Color(.05f,.02f,.01f,1f),.85f);
                }
            }
            ShrineFurnaceFlow.Orb(geo,tail,aim,now,(flight?.04f:.09f)*grow,.9f,.3f,1.2f,Samples,geo.eye);
            // No cords: the arrow sits in the front hand and the other hand is simply drawn back.
            // The mess: loose tongues thrown off in every direction, biased forward.
            int loose=flight?6:12;
            for(int k=0;k<loose;k++)
            {
                float h1=ShrineFurnaceFlow.Hash(k*17+3),h2=ShrineFurnaceFlow.Hash(k*29+7),h3=ShrineFurnaceFlow.Hash(k*43+11);
                Vector3 wild=new Vector3(h1-.5f,h2-.35f,h3-.5f)*2f;
                // In flight: thin tongues streaming straight back off the rear half, not a cloud round it.
                Vector3 dir=(wild*(flight?.2f:.6f)-aim*(.9f+h1)).normalized;   // streaming back off the arrow
                Vector3 root=Vector3.Lerp(tail,tip,flight?h3*.5f:h3)+wild*(flight?.02f:.05f);
                ShrineFurnaceFlow.Tongue(geo,root,dir,(.40f+1.0f*h2)*grow*(flight?.8f:1f),(.045f*scale+.04f*h1*scale)*(flight?.55f:1f),
                    .30f+.45f*h3,h2,k*1.9f+h1,now,.24f+.2f*h3,.18f*h2,(h1-.5f)*.7f,.55f,1f,1.2f,Samples-2);
            }
            ShrineFurnaceFlow.Wake(geo,tip,aim,up,now,1.3f*grow,1f,1.2f,7);
        }

    }
}
