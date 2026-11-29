using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R54: the Domain Furnace (Fuga), remade after the Shibuya clip (Sukuna vs Mahoraga): the drawn arrow is let
    /// go, flies as a burning star with a fiery wake, and where it lands everything ignites at once (the dust of
    /// everything the domain cut down - the thermobaric blast): a white flash, a fireball dome throwing arcs of
    /// fire, lava cracks racing over the ground, then a towering pillar of white-yellow fire whose flames flow
    /// upward, with red flame ribbons peeling off it, golden light lines sweeping across a sky turned red, red
    /// rays and rising embers. At the end it all folds back into itself: the lines curve in and knot round one
    /// point, the rays close to an X, the pillar thins to a wavering red thread, a few straight lines cross at
    /// the point - and it is gone, leaving smoke.
    /// R55: the beginning and middle remade after the clip's 8.8-23s: the fire spews up and out of the impact like a
    /// fountain while the ground floods with fire, and the column is a giant flame - widest at the ground, narrowing
    /// only gently, made of eleven tongues that rise and fall back on their own rhythms while the whole mass sways
    /// back and forth and bulges roll up it. Only near the end does it calm and slim into the tall thin pillar the
    /// (unchanged) fold-in starts from.
    /// Timeline (seconds after the arrow lands): flash 0-.6, spew 0-2, flame 0-7, slimming 6.8-8.4, fold 9-11.4,
    /// smoke to 13.4. Ported 1:1 from tools/fuga_preview/fuga_proto.py (the offline preview the look was designed in).
    /// </summary>
    internal sealed class ShrineFuga
    {
        internal const float Fold=9f, EndAt=13.4f, PillarH=3f, BodyH=3.4f, SeaR=.9f;
        private readonly ShrineFugaFx fx=new ShrineFugaFx();
        private Vector3 start, epi, fwd, right, domainCentre;
        private float U, flight, startTime;
        private readonly List<Vector3[]> veinPts=new List<Vector3[]>();
        private readonly List<float> veinWidth=new List<float>(), veinDelay=new List<float>();
        private bool impacted, roarPlayed, foldPlayed;
        private GameObject lightObject; private Light light;
        private Material overlay;
        // kill wave
        private readonly List<Creature> queue=new List<Creature>();
        private readonly List<float> dist=new List<float>();
        private int next; private float nextSweep; private float waveRadius;
        private readonly List<Creature> sweep=new List<Creature>();

        internal bool Running{get;private set;}
        /// <summary>Seconds since the arrow landed (negative while it flies).</summary>
        internal float SinceImpact{get{return ShrineFocusTime.Now-startTime-flight;}}
        /// <summary>0..1 for the debris: the heat leaving the arena at the end.</summary>
        internal float Fade{get{return ShrineDomainShared.Smooth((SinceImpact-Fold)/2f);}}

        private static float H(int k,int salt){return ShrineFurnaceFlow.Hash(k*7919+salt*104729);}
        private static float Smooth(float x){return ShrineDomainShared.Smooth(x);}
        private static float EaseOut(float x){return ShrineDomainShared.EaseOutCubic(x);}
        private static float Win(float t,float a,float b,float c,float d){return Smooth((t-a)/(b-a))*(1f-Smooth((t-c)/(d-c)));}
        private static Color C(float r,float g,float b,float a){return new Color(r,g,b,a);}

        // ---- start ------------------------------------------------------------------------------------
        /// <summary>The arrow is let go at `from`, aimed along `aim`. The domain centre bounds the kill.</summary>
        internal void Begin(Vector3 centreOfDomain,Vector3 from,Vector3 aim,Creature user)
        {
            Stop();
            domainCentre=centreOfDomain;start=from;
            Camera cam=Camera.main;
            Vector3 viewer=cam?cam.transform.position:from;
            epi=Target(from,aim,viewer,user);
            Vector3 flat=epi-viewer;flat.y=0f;
            U=Mathf.Clamp(flat.magnitude,22f,100f);
            fwd=flat.sqrMagnitude>1e-6f?flat.normalized:Vector3.forward;
            right=Vector3.Cross(Vector3.up,fwd).normalized;
            flight=Mathf.Clamp(Vector3.Distance(epi,start)/70f,.45f,1.1f);
            startTime=ShrineFocusTime.Now;
            impacted=roarPlayed=foldPlayed=false;
            BuildVeins();
            Running=true;
            Flat("fuga-release.wav",.9f);
            Debug.Log("[SHRINE Fuga] arrow loosed: lands "+Vector3.Distance(viewer,epi).ToString("F1")+"m away in "+flight.ToString("F2")+"s (scale "+U.ToString("F0")+"m)");
        }

        /// <summary>Where the arrow lands: the first enemy or world surface along the aim (20m to 80% of the domain),
        /// else a point straight ahead; always brought down to the ground.</summary>
        private Vector3 Target(Vector3 from,Vector3 aim,Vector3 viewer,Creature user)
        {
            float R=ShrineDomainConfig.Radius;
            float dMin=20f,dMax=Mathf.Clamp(R*.8f,40f,140f),dDefault=Mathf.Clamp(R*.45f,35f,90f);
            aim=aim.sqrMagnitude>.01f?aim.normalized:Vector3.forward;
            Vector3 flatAim=aim;flatAim.y=0f;
            if(flatAim.sqrMagnitude<.01f)flatAim=fwdOf(viewer,from);
            flatAim.Normalize();
            float d=dDefault;
            try
            {
                RaycastHit[] hits=Physics.RaycastAll(from+aim*.6f,aim,dMax,~0,QueryTriggerInteraction.Ignore);
                float best=float.MaxValue;
                foreach(RaycastHit h in hits)
                {
                    if(!h.collider || h.distance>=best)continue;
                    Creature cr=h.collider.GetComponentInParent<Creature>();
                    if(cr){if(cr==user || cr.isPlayer)continue;}
                    else if(!ShrineCollisionResolver.IsWorld(h.collider))continue;
                    best=h.distance;
                }
                if(best<float.MaxValue)
                {
                    Vector3 p=from+aim*(best+.6f);
                    Vector3 f=p-viewer;f.y=0f;
                    d=f.magnitude;
                }
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Fuga] aim: "+e.Message);}
            d=Mathf.Clamp(d,dMin,dMax);
            Vector3 point=new Vector3(viewer.x,0f,viewer.z)+flatAim*d;
            point.y=domainCentre.y;
            try
            {
                Vector3 probe=new Vector3(point.x,domainCentre.y+40f,point.z);
                RaycastHit[] down=Physics.RaycastAll(probe,Vector3.down,90f,~0,QueryTriggerInteraction.Ignore);
                float best=float.MaxValue;
                foreach(RaycastHit h in down)
                    if(h.collider && h.distance<best && !h.collider.GetComponentInParent<Creature>() && ShrineCollisionResolver.IsWorld(h.collider)){best=h.distance;point.y=h.point.y;}
                if(best==float.MaxValue)point.y=domainCentre.y-1f;
            }
            catch(Exception){point.y=domainCentre.y-1f;}
            return point;
        }
        private static Vector3 fwdOf(Vector3 viewer,Vector3 from){Vector3 f=from-viewer;f.y=0f;return f.sqrMagnitude>1e-4f?f:Vector3.forward;}

        private void BuildVeins()
        {
            veinPts.Clear();veinWidth.Clear();veinDelay.Clear();
            for(int i=0;i<16;i++)
            {
                float yaw=(i+H(i,1)*.7f)/16f*6.2832f;
                Vector3[] pts=VeinWalk(epi,yaw,14,1.3f*U/13f,i*10+3);
                veinPts.Add(pts);veinWidth.Add(1f);veinDelay.Add(0f);
                for(int b=0;b<2;b++)
                {
                    int at=3+(int)(H(i*3+b,2)*7f);
                    float by=yaw+(.4f+.9f*H(i*3+b,4))*(H(i*3+b,5)<.5f?-1f:1f);
                    veinPts.Add(VeinWalk(pts[at],by,8,.7f*U/7f,i*10+5+b));veinWidth.Add(.6f);veinDelay.Add(at/13f*.85f);
                }
            }
        }
        private static Vector3[] VeinWalk(Vector3 from,float yaw,int n,float step,int seed)
        {
            var o=new Vector3[n];Vector3 pos=from;float h=yaw;
            for(int i=0;i<n;i++)
            {
                o[i]=pos;
                h+=(H(seed*31+i,6)-.5f)*.7f;
                pos+=new Vector3(Mathf.Sin(h),0f,Mathf.Cos(h))*step*(.75f+.5f*H(seed*31+i,7));
            }
            return o;
        }

        // ---- per frame --------------------------------------------------------------------------------
        /// <summary>Runs the sequence; returns the flash strength (0..1) for the domain's own tint.</summary>
        internal float Update()
        {
            if(!Running)return 0f;
            float t=ShrineFocusTime.Now-startTime;
            float tau=t-flight;
            if(tau>=EndAt){Stop();return 0f;}
            Camera cam=Camera.main;
            Vector3 eye=cam?cam.transform.position:start;
            if(tau>=0f && !impacted){impacted=true;Impact();}
            if(impacted)Kill(tau);
            if(!roarPlayed && tau>=.35f){roarPlayed=true;Flat("fuga-roar.wav",.75f);}
            if(!foldPlayed && tau>=Fold+.05f){foldPlayed=true;Flat("fuga-fold.wav",.9f);}
            fx.Begin(eye);
            try{Build(t,tau);}catch(Exception e){Debug.LogWarning("[SHRINE Fuga] build: "+e.Message);}
            fx.Draw();
            UpdateLight(tau);
            Color ov=Overlay(tau);
            DrawOverlay(cam,ov);
            return tau<0f?0f:Mathf.Clamp01(.88f*Mathf.Exp(-tau/.11f));
        }

        private void Build(float t,float tau)
        {
            if(tau<0f){Arrow(t);return;}
            TrailAfter(tau);
            SkyGlow(tau);
            Rays(tau);
            GroundFx(tau);
            SeaFx(tau);
            Fountain(tau);
            BodyFx(tau);
            PillarFx(tau);
            BaseFire(tau);
            Streamers(tau);
            Lines(tau);
            Fireworks(tau);
            Sparks(tau);
            FlashFx(tau);
            SmokeFx(tau);
        }

        private void Impact()
        {
            Flat("nuke-bomb.wav",1f);
            queue.Clear();dist.Clear();next=0;nextSweep=0f;
            waveRadius=ShrineDomainConfig.BlastRadius+Vector3.Distance(new Vector3(epi.x,0f,epi.z),new Vector3(domainCentre.x,0f,domainCentre.z));
            var all=new List<Creature>();
            try{all.AddRange(Creature.allActive);}catch(Exception){}
            foreach(Creature c in all)
            {
                if(!c||c.isPlayer)continue;
                if(Vector3.Distance(c.transform.position,domainCentre)>ShrineDomainConfig.BlastRadius)continue;
                float d=Vector3.Distance(c.transform.position,epi);
                int at=0;while(at<dist.Count&&dist[at]<d)at++;
                queue.Insert(at,c);dist.Insert(at,d);
            }
            Debug.Log("[SHRINE Fuga] impact: "+queue.Count+" in the blast");
        }

        /// <summary>The ignition wave rolls out from where the arrow landed; everything in the domain it reaches
        /// is set alight, killed and erased (in order of distance).</summary>
        private void Kill(float tau)
        {
            float r=waveRadius*EaseOut(tau/1.8f);
            while(next<queue.Count&&dist[next]<=r)
            {
                Creature c=queue[next++];
                if(!c)continue;
                try
                {
                    if(!c.isKilled)ShrineFurnaceBurn.Ignite(c,null,null,c.transform.position);
                    if(!c.isKilled)c.Kill();
                }
                catch(Exception e){Debug.LogWarning("[SHRINE Fuga] kill: "+e.Message);}
                ShrineDomainVanish.Begin(c);
            }
            if(Time.unscaledTime>=nextSweep && r>.5f && tau<6f)
            {
                nextSweep=Time.unscaledTime+.2f;
                sweep.Clear();
                try{sweep.AddRange(Creature.allActive);}catch(Exception){}
                foreach(Creature c in sweep)
                {
                    if(!c||c.isPlayer||ShrineDomainVanish.Handled(c))continue;
                    if((c.transform.position-epi).sqrMagnitude>r*r)continue;
                    if(Vector3.Distance(c.transform.position,domainCentre)>ShrineDomainConfig.BlastRadius)continue;
                    try{if(!c.isKilled)c.Kill();}catch(Exception){}
                    ShrineDomainVanish.Begin(c);
                }
                ShrineDomainPieces.Scan(domainCentre,ShrineDomainConfig.BlastRadius*EaseOut(tau/1.8f),true,true);
            }
        }

        private void Flat(string file,float volume)
        {
            Camera cam=Camera.main;
            ShrineSoundBank.PlayAttached(file,ShrineFurnaceSpell.ModRoot,cam?cam.transform:null,volume);
        }

        // ---- light and screen ---------------------------------------------------------------------------
        private void UpdateLight(float tau)
        {
            if(tau<0f)return;
            if(!lightObject)
            {
                lightObject=new GameObject("SHRINE Fuga light");
                light=lightObject.AddComponent<Light>();
                light.type=LightType.Point;light.shadows=LightShadows.None;
            }
            lightObject.transform.position=epi+Vector3.up*(.25f*U);
            float i=10f*Mathf.Exp(-tau/.35f)+6f*Win(tau,.1f,.6f,Fold,Fold+1.8f)*(.92f+.08f*Mathf.Sin(tau*23f));
            light.range=3.2f*U;
            light.intensity=i;
            float k=Smooth(tau/2f);
            light.color=new Color(1f,Mathf.Lerp(.85f,.55f,k),Mathf.Lerp(.6f,.2f,k));
        }

        /// <summary>Head-locked tint: the white flash on impact, then a warm lift while the pillar burns.</summary>
        private Color Overlay(float tau)
        {
            if(tau<0f)return C(1f,.9f,.7f,0f);
            float flash=.88f*Mathf.Exp(-tau/.11f);
            float lift=.28f*Win(tau,.3f,1.2f,Fold,Fold+1.6f);
            return lift>flash?C(2f,1.45f,.8f,lift):C(1f,.93f,.78f,flash);
        }
        private void DrawOverlay(Camera cam,Color col)
        {
            if(!cam || col.a<.003f)return;
            if(!overlay)
            {
                Shader s=Shader.Find("Sprites/Default");
                if(!s)return;
                overlay=new Material(s){name="SHRINE Fuga overlay",renderQueue=3990};
                overlay.mainTexture=Texture2D.whiteTexture;
            }
            overlay.color=col;
            Transform tr=cam.transform;
            Graphics.DrawMesh(ShrineDomainShared.Quad,Matrix4x4.TRS(tr.position+tr.forward*.22f,tr.rotation,Vector3.one*.9f),overlay,0);
        }

        // ---- shared shapes --------------------------------------------------------------------------------
        private static readonly Vector3[] P=new Vector3[64];
        private static readonly float[] W=new float[64],Vv=new float[64];
        private static readonly Color[] Cc=new Color[64];

        private Vector3 AxisPoint(float y,float tau)
        {
            float sway=.022f*U*(y/(PillarH*U))*Mathf.Sin(y/(.9f*U)*6.2832f-1.5f*tau)
                      +.006f*U*Mathf.Sin(y/(.55f*U)*6.2832f-2.3f*tau);
            return epi+Vector3.up*y+right*sway;
        }
        private float PillarTop(float tau){return PillarH*U*EaseOut((tau-.1f)/1.15f);}
        private float HalfWidth(float y,float tau)
        {
            float top=PillarTop(tau);
            if(top<.01f)return 0f;
            float body=.17f*U*(1f+.13f*Mathf.Sin(6.2832f*(y/(.45f*U)-.9f*tau))+.07f*Mathf.Sin(6.2832f*(y/(.17f*U)-1.7f*tau)));
            float flare=1f+1.1f*Mathf.Exp(-y/(.09f*U));
            float taper=Mathf.Pow(1f-Smooth((y-.55f*top)/(.45f*top)),.7f);
            float bulb=.55f*Mathf.Exp(-Sq((y-top)/(.12f*U)))*(1f-Smooth((tau-.7f)/.9f));
            float thin=Mathf.Lerp(1f,.10f,Smooth((tau-Fold)/1f));
            return body*(flare*taper+bulb)*thin;
        }
        private static float Sq(float x){return x*x;}
        private Vector3 FoldCentre{get{return epi+Vector3.up*(.5f*U);}}

        private static Color HeatTint(float a)
        {
            if(a<=.22f)return Color.LerpUnclamped(C(1.7f,1.65f,1.45f,1f),C(1.55f,1.3f,.85f,1f),a/.22f);
            if(a<=.42f)return Color.LerpUnclamped(C(1.55f,1.3f,.85f,1f),C(1.35f,.85f,.35f,1f),(a-.22f)/.20f);
            if(a<=.62f)return Color.LerpUnclamped(C(1.35f,.85f,.35f,1f),C(1.1f,.4f,.14f,1f),(a-.42f)/.20f);
            if(a<=.84f)return Color.LerpUnclamped(C(1.1f,.4f,.14f,1f),C(.6f,.12f,.06f,1f),(a-.62f)/.22f);
            if(a<=1f)return Color.LerpUnclamped(C(.6f,.12f,.06f,1f),C(.22f,.04f,.03f,1f),(a-.84f)/.16f);
            return C(.22f,.04f,.03f,1f);
        }

        // depth-sorted billboards and flame tongues (far first), each into its own batch
        private struct Item{internal float d,size,rot;internal Vector3 p,q;internal Color col;internal int cell,batch;internal bool tongue;}
        private readonly List<Item> items=new List<Item>(256);
        private static readonly Comparison<Item> FarFirst=(a,b)=>b.d.CompareTo(a.d);
        private void Push(int batch,Vector3 p,float size,float rot,Color col,int cell)
        {items.Add(new Item{d=(p-fx.eye).magnitude,p=p,size=size,rot=rot,col=col,cell=cell,batch=batch});}
        private void PushTongue(int batch,float d,Vector3 basePos,Vector3 tip,float hw,Color col,int cell)
        {items.Add(new Item{d=d,p=basePos,q=tip,size=hw,col=col,cell=cell,batch=batch,tongue=true});}
        private void FlushItems()
        {
            items.Sort(FarFirst);
            foreach(Item it in items)
            {
                if(it.tongue)fx.Tongue(it.batch,it.p,it.q,it.size,it.col,it.cell);
                else fx.Billboard(it.batch,it.p,it.size,it.rot,it.col,it.cell);
            }
            items.Clear();
        }

        // ---- the arrow in flight --------------------------------------------------------------------------
        private void Arrow(float t)
        {
            Vector3 d=epi+Vector3.up-start;
            Vector3 dn=d.normalized;
            Vector3 head=start+d*(t/flight);
            float distEye=(head-fx.eye).magnitude;
            float k=.2f+.012f*distEye;
            float travelled=(head-start).magnitude;
            float tr=Smooth(travelled/4f);
            fx.Billboard(ShrineFugaFx.Flare,head,3.2f*k,0f,C(2.4f,2f,1.5f,.95f));
            fx.Billboard(ShrineFugaFx.Flash,head,1.6f*k,0f,C(2f,1.2f,.45f,.8f));
            float back=Mathf.Min(travelled,10f+6f*k);
            fx.Axial(ShrineFugaFx.Trail,head-dn*back,head,.3f*k,.9f*k,C(1.2f,.25f,.06f,0f),C(1.6f,.7f,.15f,.8f*tr),-t*6f,-t*6f+1.2f);
            fx.Axial(ShrineFugaFx.Trail,head-dn*back*.6f,head,.16f*k,.30f*k,C(1.7f,1.2f,.4f,0f),C(2.2f,1.9f,1.2f,.95f*tr),-t*9f,-t*9f+1f);
            fx.Axial(ShrineFugaFx.Lines,start,head,.02f*k,.04f*k,C(1.8f,1.2f,.5f,.2f*tr),C(2.2f,1.9f,1.4f,.8f*tr));
            ReleaseBurst(t);
            Wake(t);
        }

        /// <summary>Fire blooming off the hand as the arrow leaves it.</summary>
        private void ReleaseBurst(float t)
        {
            if(t>.5f)return;
            Vector3 dn=(epi-start).normalized;
            for(int k=0;k<10;k++)
            {
                float a=t/(.25f+.2f*H(k,111));
                if(a>=1f)continue;
                Vector3 off=new Vector3(H(k,112)-.5f,H(k,113)-.3f,H(k,114)-.5f)*.5f;
                Vector3 p=start+(dn*(.4f+1.2f*H(k,115))+off)*EaseOut(a)+Vector3.up*(.3f*a);
                Color col=HeatTint(.2f+.7f*a);col.a=.9f*(1f-Smooth((a-.4f)/.6f));
                Push(ShrineFugaFx.PuffFront,p,(.18f+.22f*H(k,116))*(.5f+a),6.28f*H(k,117),col,k%4);
            }
            FlushItems();
        }

        /// <summary>Fire shed along the flight path: a puff every 1.6m, born as the head passes, gone .5s later.</summary>
        private void Wake(float t)
        {
            Vector3 d=epi+Vector3.up-start;
            float L=d.magnitude;if(L<.1f)return;
            Vector3 dn=d/L;
            float speed=L/flight;
            int n=(int)(L/1.6f);
            for(int i=2;i<n;i++)
            {
                float x=i*1.6f;
                float age=t-x/speed;
                float life=.45f+.25f*H(i,121);
                float a=age/life;
                if(a<0f||a>=1f)continue;
                Vector3 off=new Vector3(H(i,122)-.5f,H(i,123)-.5f,H(i,124)-.5f)*.5f;
                Vector3 p=start+dn*x+(off+Vector3.up*.6f)*a;
                float de=(p-fx.eye).magnitude;
                float size=(.5f+.5f*H(i,125))*(.6f+.9f*a)*(.5f+.012f*de);
                Color col=HeatTint(.15f+.8f*a);col.a=.85f*(1f-Smooth((a-.3f)/.7f));
                Push(ShrineFugaFx.PuffFront,p,size,6.28f*H(i,126),col,i%4);
            }
            FlushItems();
        }

        private void TrailAfter(float tau)
        {
            Wake(tau+flight);
            float a=.7f*(1f-Smooth(tau/.45f));
            if(a<=.01f)return;
            const float k=.6f;
            fx.Axial(ShrineFugaFx.Lines,start,epi+Vector3.up,.03f*k,.05f*k,C(1.8f,1f,.4f,.2f*a),C(2.2f,1.8f,1.2f,a));
        }

        // ---- big glows behind everything ------------------------------------------------------------------
        private void SkyGlow(float tau)
        {
            float g=Win(tau,0f,.5f,Fold+.3f,Fold+2.3f);
            if(g<=.005f)return;
            float breathe=1f+.04f*Mathf.Sin(tau*2.3f);
            fx.Billboard(ShrineFugaFx.Sky,epi+Vector3.up*(.9f*U),5.2f*U*breathe,0f,C(1.05f,.20f,.06f,.62f*g));
            fx.Billboard(ShrineFugaFx.Sky,epi+Vector3.up*(.55f*U),2.6f*U,0f,C(1.7f,.62f,.14f,.55f*g));
            fx.Billboard(ShrineFugaFx.Sky,epi+Vector3.up*(.30f*U),2.0f*U,0f,C(2.4f,1.8f,1f,.7f*g));
        }

        // ---- red rays ---------------------------------------------------------------------------------------
        private static readonly float[] RayAng={8f,-12f,22f,-28f,172f,192f,158f,205f,58f,122f,40f,140f};
        private void Rays(float tau)
        {
            Vector3 root=epi+Vector3.up*(.45f*U);
            float grow=EaseOut((tau-.5f)/1.2f);
            if(grow<=.01f)return;
            float fade=1f-Smooth((tau-Fold-1.3f)/.6f);
            if(fade<=.005f)return;
            float kf=Smooth((tau-Fold)/1.2f);
            for(int k=0;k<RayAng.Length;k++)
            {
                float a0=RayAng[k];
                float h1=H(k,11),h2=H(k,12);
                float ang=(a0+2.5f*Mathf.Sin(.35f*tau+k*1.7f))*Mathf.Deg2Rad;
                float ca=Mathf.Cos(a0*Mathf.Deg2Rad),sa=Mathf.Sin(a0*Mathf.Deg2Rad);
                float target=((ca>=0f)==(sa>=0f)?25f:-25f)*Mathf.Deg2Rad;
                if(ca<0f)target+=Mathf.PI;
                ang=Mathf.Lerp(ang,target,kf*.85f);
                Vector3 d=right*Mathf.Cos(ang)+Vector3.up*Mathf.Sin(ang);
                float L=(2f+1.8f*h1)*U*grow*Mathf.Lerp(1f,.55f,kf)*(1f-Smooth((tau-Fold-1f)/.6f));
                float w1=(.20f+.16f*h2)*U*Mathf.Lerp(1f,.18f,kf);
                float pulse=.85f+.15f*Mathf.Sin(tau*1.9f+k*2.1f);
                Vector3 end=root+d*L;
                fx.Axial(ShrineFugaFx.Ray,root,end,.012f*U,w1,C(1.35f,.11f,.05f,.42f*pulse*fade),C(1f,.06f,.03f,.42f*pulse*fade));
                fx.Axial(ShrineFugaFx.Ray,root,root+d*L*.8f,.004f*U,w1*.22f,C(1.9f,.55f,.14f,.38f*fade),C(1.6f,.3f,.08f,.38f*fade));
            }
        }

        // ---- ground: shock rings, glow, lava veins ------------------------------------------------------------
        private void GroundFx(float tau)
        {
            Vector3 e=epi+Vector3.up*.06f;
            float r1=2.8f*U*EaseOut(tau/1.3f);
            float a1=.85f*Mathf.Pow(1f-Smooth(tau/1.3f),1.2f);
            if(a1>.01f)fx.Ground(ShrineFugaFx.Ring,e,2f*r1,C(2.4f,1.4f,.55f,a1));
            float r2=1.7f*U*EaseOut(tau/2.8f);
            float a2=.5f*(1f-Smooth((tau-.2f)/2.6f));
            if(a2>.01f)fx.Ground(ShrineFugaFx.Ring,e+Vector3.up*.02f,2f*r2,C(.55f,.2f,.08f,a2),1f);
            float g=Win(tau,0f,.25f,Fold,Fold+2.2f);
            if(g>.01f)fx.Ground(ShrineFugaFx.GroundGlow,e+Vector3.up*.03f,2.4f*U,C(2.2f,.75f,.16f,.8f*g));
            float grow=EaseOut(tau/2f);
            float heat=1f-Smooth((tau-1.6f)/4f);
            float alpha=1f-Smooth((tau-5.5f)/2.5f);
            if(alpha<=.01f)return;
            for(int vi=0;vi<veinPts.Count;vi++)
            {
                Vector3[] pts=veinPts[vi];float wk=veinWidth[vi],delay=veinDelay[vi];
                float gl=Mathf.Clamp01((grow-delay)/Mathf.Max(.05f,1f-delay));
                if(gl<=.001f)continue;
                int n=pts.Length;float fp=gl*(n-1);int whole=Mathf.Min((int)fp,n-2);float fr=fp-whole;
                int m=0;
                for(int i=0;i<=whole;i++)P[m++]=pts[i]+Vector3.up*.09f;
                if(fr>.02f)P[m++]=pts[whole]+(pts[whole+1]-pts[whole])*fr+Vector3.up*.09f;
                if(m<2)continue;
                for(int pass=0;pass<2;pass++)
                {
                    bool core=pass==1;
                    for(int i=0;i<m;i++)
                    {
                        float u=i/(float)(m-1);
                        float w=wk*U*(.030f-.018f*u)*(.85f+.15f*Mathf.Sin(tau*9f+i*1.7f));
                        W[i]=w*(core?.32f:1f);
                        Cc[i]=core?C(Mathf.Lerp(1.2f,2.4f,heat),Mathf.Lerp(.25f,1.7f,heat),Mathf.Lerp(.08f,.6f,heat),.95f*alpha)
                                  :C(Mathf.Lerp(.8f,1.7f,heat),Mathf.Lerp(.08f,.42f,heat),.05f,.7f*alpha*(1f-.4f*u));
                        Vv[i]=u;
                    }
                    fx.Strip(ShrineFugaFx.Vein,P,W,Cc,Vv,m,true);
                }
            }
        }

        // ---- R55: the flame body ------------------------------------------------------------------------------
        /// <summary>0 = the giant swaying flame, 1 = the tall thin pillar the fold starts from.</summary>
        private float Morph(float tau){return Smooth((tau-(Fold-2.2f))/1.6f);}
        private float BodyHeight(float tau)
        {
            float rise=EaseOut((tau-.03f)/1f);
            float over=1f+.08f*Mathf.Sin(Mathf.Clamp01((tau-.3f)/1.2f)*Mathf.PI);
            return BodyH*U*rise*over;
        }
        private Vector3 BodyAxis(float y,float tau)
        {
            float Hc=Mathf.Max(.001f,BodyHeight(tau));
            float s=Mathf.Clamp01(y/Hc);
            float calm=1f-.7f*Morph(tau);
            float lat=calm*(.12f*U*Mathf.Pow(s,1.3f)*Mathf.Sin(2.73f*tau-6.2832f*y/(1.4f*U))
                           +.035f*U*s*Mathf.Sin(5.7f*tau-6.2832f*y/(.6f*U)+.8f));
            float dep=calm*.05f*U*Mathf.Pow(s,1.3f)*Mathf.Sin(2.1f*tau-6.2832f*y/(.8f*U)+1.3f);
            return epi+Vector3.up*y+right*lat+fwd*dep;
        }
        private float BodyWidth(float y,float tau)
        {
            float Hc=BodyHeight(tau);
            if(Hc<.01f)return 0f;
            float s=Mathf.Clamp01(y/Hc);
            float m=Morph(tau);
            float Wb=Mathf.Lerp(.42f*U,.10f*U,m)*(.85f+.15f*EaseOut(tau/1f));
            float prof=1f-.5f*s;
            float flare=1f+(.5f+.8f*(1f-Smooth(tau/1.5f)))*Mathf.Exp(-y/(.08f*U));
            float bulge=1f+.14f*Mathf.Sin(6.2832f*(y/(.55f*U)-.55f*tau))+.06f*Mathf.Sin(6.2832f*(y/(.21f*U)-1.3f*tau));
            float head=1f*Mathf.Exp(-Sq((y-Hc*.9f)/(.25f*U)))*(1f-Smooth((tau-.5f)/.9f));
            return Wb*(prof*flare*bulge+head);
        }
        /// <summary>A point on the flame's (later, the pillar's) surface at height y, facing rdir.</summary>
        private Vector3 EdgePoint(float y,float tau,Vector3 rdir,float k)
        {
            float m=Morph(tau);
            Vector3 a=BodyAxis(y,tau)+rdir*(BodyWidth(y,tau)*k);
            Vector3 b=AxisPoint(y,tau)+rdir*(HalfWidth(y,tau)*.6f);
            return a+(b-a)*m;
        }

        private static readonly int[] TongueLayer={0,0,0,0,1,1,1,1,2,2,2};
        private static readonly Color[] TongueLo={C(1.70f,.78f,.20f,.86f),C(2.00f,1.55f,.65f,.93f),C(2.40f,2.20f,1.60f,.96f)};
        private static readonly Color[] TongueHi={C(1.30f,.36f,.08f,.72f),C(1.75f,.95f,.25f,.82f),C(2.10f,1.70f,.80f,.86f)};
        private static readonly float[] LayerX={1f,.7f,.35f},LayerW={.58f,.50f,.42f},LayerH={.75f,.88f,1f};

        /// <summary>The giant flame: wide at the ground, gently narrowing, eleven tongues that rise and fall back on
        /// their own rhythms while the whole mass sways back and forth and bulges roll up it.</summary>
        private void BodyFx(float tau)
        {
            float m=Morph(tau);
            float vis=1f-m;
            if(vis<=.005f||tau<0f)return;
            float Hc=BodyHeight(tau);
            if(Hc<.05f)return;
            const int n=30;
            for(int j=0;j<TongueLayer.Length;j++)
            {
                int layer=TongueLayer[j];
                float h0=H(j,200),h1=H(j,201),h2=H(j,202),h3=H(j,203),h4=H(j,204),h5=H(j,205),h6=H(j,206),h7=H(j,207);
                float xj=(h0*2f-1f)*LayerX[layer]*(1f-m);
                float sj=LayerW[layer]*(.8f+.4f*h1);
                float per=1.3f+1.1f*h2;
                float fj=LayerH[layer]*(.85f+.15f*h3);
                float hj=Hc*fj*(.82f+.18f*Mathf.Sin(6.2832f*tau/per+6.2832f*h4));
                Vector3 depth=fwd*((1-layer)*.05f*U);
                Color lo=TongueLo[layer],hi=TongueHi[layer];
                for(int i=0;i<n;i++)
                {
                    float q=i/(float)(n-1),y=hj*q;
                    float w=BodyWidth(y,tau);
                    float own=.03f*U*q*Mathf.Sin(4f*tau*(1f+h5)-y/(.4f*U)+6.2832f*h4);
                    float fan=(xj>=0f?1f:-1f)*.30f*U*Mathf.Pow(q,2.2f)*(1f-m)*Mathf.Min(1f,Mathf.Abs(xj)*2.5f);
                    P[i]=BodyAxis(y,tau)+right*(xj*w*.62f+fan+own)+depth;
                    W[i]=w*sj*Mathf.Pow(1f-q,.55f)*(1f+.1f*Mathf.Sin(q*9f-tau*6f+j));
                    Color c=Color.LerpUnclamped(lo,hi,Smooth(q/.9f));
                    c.a*=vis*(1f-Smooth((q-.82f)/.18f))*Smooth(q/.03f+.2f);
                    Cc[i]=c;
                    Vv[i]=y/(1.1f*U*(1f+.2f*h6))-tau*(.8f+.25f*layer)+h7;
                }
                fx.Strip(ShrineFugaFx.Body,P,W,Cc,Vv,n);
            }
            // incandescent heart
            for(int i=0;i<24;i++)
            {
                float q=i/23f,y=Hc*.7f*q;
                P[i]=BodyAxis(y,tau);
                W[i]=BodyWidth(y,tau)*.42f+.004f*U;
                Cc[i]=C(2.6f,2.45f,2.1f,.75f*vis*(1f-Smooth((q-.6f)/.4f)));
                Vv[i]=q;
            }
            fx.Strip(ShrineFugaFx.BodyCore,P,W,Cc,Vv,24);
            // flame fragments tearing off the tongues and rising away
            const float per2=.05f;
            int jmax=(int)(tau/per2);
            for(int k=Mathf.Max(0,jmax-24);k<=jmax;k++)
            {
                float born=k*per2,age=tau-born;
                float life=.5f+.45f*H(k,220);
                float a=age/life;
                if(a<0f||a>=1f||born<.4f)continue;
                float Hb=BodyHeight(born);
                float y0=Hb*(.55f+.4f*H(k,221));
                float side=H(k,222)<.5f?1f:-1f;
                Vector3 p0=BodyAxis(y0,born)+right*(side*BodyWidth(y0,born)*(.3f+.5f*H(k,223)));
                Vector3 p=p0+Vector3.up*((.25f+.25f*H(k,224))*U*age)+right*(side*.08f*U*age);
                float hgt=(.10f+.10f*H(k,225))*U*(1f-.6f*a);
                Color col=HeatTint(.15f+.8f*a);col.a=.9f*(1f-Smooth((a-.5f)/.5f))*vis;
                PushTongue(ShrineFugaFx.TongueFront,(p-fx.eye).magnitude,p-Vector3.up*(hgt*.3f),p+Vector3.up*(hgt*.7f),hgt*.28f,col,k%4);
            }
            FlushItems();
        }

        // ---- R55: the spew - a fountain of fire gushing up and out, and the flood rolling over the ground --------
        private void Fountain(float tau)
        {
            if(tau>3.2f)return;
            float eD=(epi-fx.eye).magnitude;
            for(int k=0;k<36;k++)
            {
                float born=.02f+.8f*Mathf.Pow(H(k,300),1.6f);
                float age=tau-born;
                float life=1.4f+.9f*H(k,301);
                if(age<0f||age>=life)continue;
                float a=age/life;
                float az=6.2832f*H(k,302),cone=(3f+13f*H(k,303))*Mathf.Deg2Rad;
                float vup=(1.6f+1.2f*H(k,304))*U,vout=vup*Mathf.Tan(cone);
                Vector3 dh=new Vector3(Mathf.Cos(az),0f,Mathf.Sin(az));
                float g=1.4f*U;
                Vector3 p=epi+Vector3.up*(.05f*U)+Vector3.up*(vup*age-.5f*g*age*age)+dh*(vout*age);
                if(p.y<epi.y+.02f*U)continue;
                Color col=HeatTint(.05f+.85f*a);col.a=.92f*(1f-Smooth((a-.35f)/.45f));
                float d=(p-fx.eye).magnitude;
                if(k%3==0)
                {
                    float size=(.18f+.16f*H(k,305))*U*(.5f+.8f*a);
                    Push(d<eD?ShrineFugaFx.PuffFront:ShrineFugaFx.PuffBack,p,size,6.2832f*H(k,306)+a*(H(k,307)-.5f)*2f,col,k%4);
                }
                else
                {
                    Vector3 vel=(Vector3.up*(vup-g*age)+dh*vout).normalized;
                    float L=(.45f+.30f*H(k,308))*U*(1.3f-.7f*a);
                    PushTongue(ShrineFugaFx.TongueFront,d,p-vel*(L*.35f),p+vel*(L*.65f),L*.30f,col,k%4);
                }
            }
            // the rolling front of the flood, racing out over the ground
            float r=SeaR*U*EaseOut((tau-.02f)/1.3f);
            float fa=.9f*(1f-Smooth((tau-.9f)/.9f));
            if(fa>.01f)
            {
                for(int k=0;k<56;k++)
                {
                    float th=6.2832f*(k+H(k,310))/56f;
                    Vector3 p=epi+new Vector3(Mathf.Cos(th),0f,Mathf.Sin(th))*(r*(.92f+.12f*H(k,311)))+Vector3.up*((.03f+.03f*H(k,312))*U);
                    Vector3 flat=p-fx.eye;flat.y=0f;
                    float fd=flat.magnitude;
                    if(fd<.45f*U)continue;
                    float size=(.14f+.12f*H(k,313))*U*(1f+.5f*EaseOut(tau/1.3f))*Mathf.Min(1f,fd/(.9f*U));
                    Color col=HeatTint(.25f+.6f*Smooth(tau/1.6f));col.a=fa;
                    float d=(p-fx.eye).magnitude;
                    Push(d<eD?ShrineFugaFx.PuffFront:ShrineFugaFx.PuffBack,p,size,6.2832f*H(k,314),col,k%4);
                }
            }
            float gl=Win(tau,0f,.08f,.6f,2f);
            if(gl>.01f)fx.Billboard(ShrineFugaFx.Sky,epi+Vector3.up*(.25f*U),2.2f*U*(.5f+.5f*EaseOut(tau/.4f)),0f,C(2.2f,1.6f,.8f,.75f*gl));
            FlushItems();
        }

        /// <summary>The ground floods with fire from the impact outward: a burning field, densest round the base
        /// (kept clear of where you stand).</summary>
        private void SeaFx(float tau)
        {
            float R=SeaR*U;
            float eD=(epi-fx.eye).magnitude;
            for(int k=0;k<70;k++)
            {
                float r=R*Mathf.Pow(H(k,330),.8f)*.95f+.05f*R;
                float th=6.2832f*H(k,331);
                Vector3 pos=epi+new Vector3(Mathf.Cos(th),0f,Mathf.Sin(th))*r;
                Vector3 flat=pos-fx.eye;flat.y=0f;
                float fd=flat.magnitude;
                if(fd<.45f*U)continue;
                float near=Smooth((fd-.45f*U)/(.2f*U));
                float x=1f-Mathf.Pow(1f-Mathf.Min(.999f,r/R),1f/3f);
                float age=tau-(.02f+1.3f*x);
                if(age<0f)continue;
                float grow=EaseOut(age/.35f);
                float die=1f-Smooth((tau-(Fold-3f+2f*H(k,332)))/1.2f);
                if(die<=.01f)continue;
                float u=r/R;
                float big=Mathf.Pow(H(k,335),2.2f);
                float d=(pos-fx.eye).magnitude;
                float flick=.75f+.25f*Mathf.Sin(tau*(5f+4f*H(k,333))+6.2832f*H(k,334));
                float hgt=(.05f+.22f*big)*U*(1f-.45f*u)*grow*die*flick*near;
                if(hgt<.005f*U)continue;
                float w=hgt*(.9f+.4f*H(k,336));
                Vector3 tip=pos+Vector3.up*hgt+right*(.15f*hgt*Mathf.Sin(tau*3f+6.2832f*H(k,337)));
                Color col=C(Mathf.Lerp(2f,1.5f,u),Mathf.Lerp(1.4f,.55f,u),Mathf.Lerp(.5f,.12f,u),.92f);
                PushTongue(d<eD?ShrineFugaFx.TongueFront:ShrineFugaFx.TongueBack,d,pos-Vector3.up*(hgt*(.15f+.2f*H(k,338))),tip,w*.5f,col,k%4);
            }
            FlushItems();
        }

        // ---- the pillar -----------------------------------------------------------------------------------------
        private readonly float[] ys=new float[48];
        private readonly Vector3[] axis=new Vector3[48];
        private readonly float[] hwAxis=new float[48];
        private void PillarFx(float tau)
        {
            float top=PillarTop(tau);
            if(top<.05f)return;
            float vis=(1f-Smooth((tau-Fold-1f)/.8f))*Morph(tau);
            if(vis>.005f)
            {
                const int n=48;
                for(int i=0;i<n;i++)
                {
                    ys[i]=top*Mathf.Pow(i/(float)(n-1),1.15f);
                    axis[i]=AxisPoint(ys[i],tau);
                    hwAxis[i]=HalfWidth(ys[i],tau);
                }
                for(int layer=0;layer<2;layer++)
                {
                    for(int i=0;i<n;i++)
                    {
                        float u=ys[i]/Mathf.Max(.001f,top);
                        float fadeTop=1f-Smooth((u-.78f)/.22f);
                        if(layer==0)
                        {
                            Cc[i]=C(Mathf.Lerp(1.6f,1.2f,u),Mathf.Lerp(.64f,.26f,u),Mathf.Lerp(.12f,.05f,u),.78f*fadeTop*vis);
                            W[i]=hwAxis[i];Vv[i]=ys[i]/(1.7f*U)-tau*.55f;
                        }
                        else
                        {
                            Cc[i]=C(2f,Mathf.Lerp(1.6f,1f,u),Mathf.Lerp(.65f,.25f,u),.95f*fadeTop*vis);
                            W[i]=hwAxis[i]*.62f;Vv[i]=ys[i]/(1.3f*U)-tau*.95f+.37f;
                        }
                    }
                    fx.Strip(ShrineFugaFx.Pillar,axis,W,Cc,Vv,n);
                }
                // legs: the column's root splits into three streams down to the ground
                float legs=Win(tau,.25f,.8f,Fold,Fold+.9f)*Morph(tau);
                if(legs>.01f)
                {
                    Vector3 join=AxisPoint(.26f*U,tau);
                    float baseAz=Mathf.Atan2(right.z,right.x);
                    for(int k=0;k<3;k++)
                    {
                        float az=baseAz+(k*2.094f+.35f);
                        Vector3 foot=epi+new Vector3(Mathf.Cos(az),0f,Mathf.Sin(az))*(.20f*U)+Vector3.up*.05f;
                        Vector3 ctrl=foot*.35f+join*.65f-Vector3.up*(.10f*U);
                        const int m=14;
                        for(int i=0;i<m;i++)
                        {
                            float s=i/(float)(m-1);
                            P[i]=foot*((1f-s)*(1f-s))+ctrl*(2f*s*(1f-s))+join*(s*s);
                            W[i]=.045f*U*(1.3f-.5f*s)*(.85f+.15f*Mathf.Sin(tau*7f+k+s*5f));
                            Cc[i]=C(1.7f,Mathf.Lerp(.7f,1.1f,s),.2f,.8f*legs);
                            Vv[i]=s*1.2f-tau*1.3f+k*.3f;
                        }
                        fx.Strip(ShrineFugaFx.Pillar,P,W,Cc,Vv,m);
                    }
                }
                // white-hot core
                for(int i=0;i<n;i++)
                {
                    float u=ys[i]/Mathf.Max(.001f,top);
                    W[i]=hwAxis[i]*.26f+.004f*U;
                    Cc[i]=C(2.6f,2.45f,2.1f,(1f-Smooth((u-.82f)/.18f))*vis);
                    Vv[i]=u;
                }
                fx.Strip(ShrineFugaFx.Core,axis,W,Cc,Vv,n);
            }
            // after the fold the column is left as a thin wavering red thread
            float rem=Win(tau,Fold+.8f,Fold+1.2f,Fold+2.4f,Fold+3.4f);
            if(rem>.01f)
            {
                for(int i=0;i<32;i++)
                {
                    float s=i/31f,y=s*1.1f*U;
                    P[i]=epi+Vector3.up*y+right*(.035f*U*Mathf.Sin(s*9f-tau*4f)*s);
                    W[i]=.005f*U;Cc[i]=C(1.3f,.1f,.06f,.85f*rem*(1f-s*.5f));Vv[i]=s;
                }
                fx.Strip(ShrineFugaFx.Core,P,W,Cc,Vv,32);
            }
        }

        // ---- fire mass at the base -------------------------------------------------------------------------------
        private void BaseFire(float tau)
        {
            const float t0=.25f,per=.04f;
            float t1=Fold;
            int jmax=(int)((Mathf.Min(tau,t1)-t0)/per);
            for(int j=Mathf.Max(0,jmax-40);j<=jmax;j++)
            {
                float born=t0+j*per;
                float life=.85f+.55f*H(j,31);
                float a=(tau-born)/life;
                if(a<0f||a>=1f)continue;
                float az=6.2832f*H(j,32),r=.12f*U*Mathf.Sqrt(H(j,33));
                Vector3 o=new Vector3(Mathf.Cos(az),0f,Mathf.Sin(az));
                Vector3 p=epi+o*r+Vector3.up*(.02f*U)+Vector3.up*((.20f+.18f*H(j,34))*U*a)+o*(.05f*U*a);
                float size=(.07f+.07f*H(j,35))*U*(.6f+.6f*a);
                Color col=HeatTint(.15f+.75f*a);col.a=.9f*(1f-Smooth((a-.45f)/.55f))*Morph(born);
                if(col.a<=.01f)continue;
                Push(ShrineFugaFx.PuffFront,p,size,6.2832f*H(j,36)+a*(H(j,37)-.5f)*2f,col,j%4);
            }
            FlushItems();
        }

        // ---- red streamers peeling off the pillar --------------------------------------------------------------------
        private void Streamers(float tau)
        {
            float on=1f-Smooth((tau-Fold-.9f)/.5f);
            if(tau<.6f||on<=.01f)return;
            float top=PillarTop(tau);
            for(int k=0;k<10;k++)
            {
                float per=2.8f+1.6f*H(k,41);
                float x=tau-.6f+H(k,42)*per;
                if(x<0f)continue;
                int g=(int)Mathf.Floor(x/per);
                float a=(x-g*per)/per;
                int hk=k*37+g*101;
                float side=H(hk,43)<.5f?-1f:1f;
                float az=Mathf.Atan2(right.z*side,right.x*side)+(H(hk,44)-.5f)*1.6f;
                Vector3 rdir=new Vector3(Mathf.Cos(az),0f,Mathf.Sin(az));
                Vector3 tdir=Vector3.Cross(Vector3.up,rdir);
                float y0=(.12f+.80f*H(hk,45))*Mathf.Min(Mathf.Lerp(BodyHeight(tau),top,Morph(tau)),1.5f*U);
                float L=(1.2f+1f*H(hk,46))*U;
                float curl=(H(hk,47)-.5f)*2f;
                float Wd=.08f*U*(.75f+.5f*H(hk,48));
                Vector3 root=EdgePoint(y0,tau,rdir,.85f);
                float s1=EaseOut(a/.35f),s0=Smooth((a-.55f)/.45f)*.95f;
                float env=(1f-Smooth((a-.75f)/.25f))*on;
                float pull=Smooth((tau-Fold)/.9f);
                s1*=1f-pull;
                env*=Smooth((s1-s0)/.2f);
                if(s1-s0<.03f||env<=.01f)continue;
                const int m=18;
                for(int i=0;i<m;i++)
                {
                    float s=s0+(s1-s0)*i/(m-1);
                    float flut=.045f*U*Mathf.Pow(s,1.2f)*Mathf.Sin(7f*s-6f*tau+k);
                    P[i]=root+rdir*(L*.7f*Mathf.Pow(s,.8f))+Vector3.up*(L*(.05f*s+.8f*Mathf.Pow(s,1.5f)))
                        +tdir*(L*(.35f*curl*s*s+.12f*Mathf.Sin(3.5f*s+k)*s)+flut);
                    W[i]=Wd*Mathf.Pow(1f-s,.65f)*(.7f+.3f*Mathf.Sin(s*11f-tau*5f+k));
                    Color col=C(Mathf.Lerp(1.45f,1f,Smooth(s/.35f)),Mathf.Lerp(.36f,.07f,Smooth(s/.35f)),Mathf.Lerp(.07f,.03f,s),.95f*env*(1f-Smooth((s-.7f)/.3f)));
                    if(s>.6f){float d=Mathf.Lerp(1f,.55f,(s-.6f)/.4f);col.r*=d;col.g*=d;col.b*=d;}
                    Cc[i]=col;Vv[i]=s*2.2f-tau*.8f;
                }
                fx.Strip(ShrineFugaFx.Stream,P,W,Cc,Vv,m);
            }
        }

        // ---- long thin lines across the sky --------------------------------------------------------------------------
        private static readonly float[] CrossDeg={-9f,-4f,0f,5f,11f};
        private void Lines(float tau)
        {
            Vector3 cf=FoldCentre;
            float kf=Smooth((tau-Fold-.1f)/1.3f);
            float kl=Smooth((tau-Fold-1.15f)/.7f);
            float gone=1f-Smooth((tau-Fold-1.75f)/.35f);
            Vector3 fwdv=-fwd;
            int count=gone>.005f?14:0;
            for(int k=0;k<count;k++)
            {
                float h0=H(k,50),h1=H(k,51),h2=H(k,52),h3=H(k,53),h4=H(k,54),h5=H(k,55),h6=H(k,56),h7=H(k,57),h8=H(k,58),h9=H(k,59);
                float st=.9f+.09f*k;
                float dp=EaseOut((tau-st)/.7f);
                if(dp<=.01f)continue;
                // a long gentle arc lying across the view, passing through X along direction phi
                Vector3 X=epi+Vector3.up*((.3f+1.1f*h0)*U)+right*((h1-.5f)*1.4f*U);
                X+=(X-(epi+Vector3.up*(.6f*U)))*(.035f*tau);
                float phi=(h2-.5f)*130f*Mathf.Deg2Rad;
                float beta=(h3-.5f)*30f*Mathf.Deg2Rad;
                Vector3 e1=(right*Mathf.Cos(beta)+fwdv*Mathf.Sin(beta)).normalized;
                Vector3 e2=Vector3.up;
                Vector3 dirv=e1*Mathf.Cos(phi)+e2*Mathf.Sin(phi);
                Vector3 perp=e2*Mathf.Cos(phi)-e1*Mathf.Sin(phi);
                if(h4<.5f)perp=-perp;
                float R0=(1.2f+2f*h5)*U;
                float arc=(1.3f+1.6f*h6)*U;
                float sw0=arc/R0;
                Vector3 c0=X+perp*R0;
                Vector3 ex=dirv,ey=-perp;
                Vector3 centre=c0+(cf-c0)*kf;
                float R=Mathf.Lerp(R0,(.16f+.1f*h5)*U,kf)*(1f-.88f*kl);
                float sw=Mathf.Lerp(sw0,5.6f,Smooth((kf-.35f)/.65f));
                float spin=(h7<.5f?1f:-1f)*(.04f+.9f*kf)*tau*kf;
                bool yellow=h8<.78f;
                const int m=44;
                for(int i=0;i<m;i++)
                {
                    float s=i/(float)(m-1)*dp;
                    float ang=(s-.5f)*sw+spin;
                    P[i]=centre+(ey*Mathf.Cos(ang)+ex*Mathf.Sin(ang))*R;
                    float env=Mathf.Pow(Mathf.Sin(Mathf.PI*(i/(float)(m-1))),.5f);
                    W[i]=(yellow?.006f:.0035f)*U*(1f+.5f*h9)*(.4f+.6f*env);
                    float glint=.75f+.25f*Mathf.Sin(s*9f-tau*3f+k);
                    Cc[i]=yellow?C(2.1f*glint,1.55f*glint,.45f*glint,.9f*env*gone):C(2.2f*glint,2.05f*glint,1.85f*glint,.9f*env*gone);
                    Vv[i]=.5f;
                }
                fx.Strip(ShrineFugaFx.Lines,P,W,Cc,Vv,m);
            }
            // the last instant: a few straight lines cross at the centre and fold into the point
            float tx=tau-(Fold+1.65f);
            if(tx>=0f && tx<=.75f)
            {
                float reach=EaseOut(tx/.1f)*(1f-Smooth((tx-.12f)/.5f));
                for(int j=0;j<CrossDeg.Length;j++)
                {
                    float a=(CrossDeg[j]+4f)*Mathf.Deg2Rad;
                    Vector3 d=right*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a);
                    float l=(1f+.5f*H(j,60))*U*reach;
                    Vector3 o=cf+Vector3.up*((H(j,61)-.5f)*.06f*U);
                    Color col=C(2f,1.7f,.5f,.9f);
                    fx.Axial(ShrineFugaFx.Lines,o-d*l,o+d*l,.0035f*U,.0035f*U,col,col);
                }
                float pt=Smooth((tx-.4f)/.12f)*(1f-Smooth((tx-.55f)/.2f));
                if(pt>.01f)
                {
                    fx.Billboard(ShrineFugaFx.Flash,cf,.35f*U,0f,C(2.4f,2f,1.3f,.9f*pt));
                    fx.Billboard(ShrineFugaFx.Flare,cf,1.2f*U,0f,C(2.4f,2f,1.3f,.8f*pt));
                }
            }
        }

        // ---- arcs thrown out of the fireball ---------------------------------------------------------------------------
        private void Fireworks(float tau)
        {
            if(tau>3.4f)return;
            Vector3 src=epi+Vector3.up*(.06f*U);
            for(int k=0;k<28;k++)
            {
                float d=.12f*H(k,71),T=1f+.7f*H(k,72);
                float x=(tau-d)/T;
                if(x<=0f)continue;
                float fade=1f-Smooth((x-.75f)/.45f);
                if(fade<=.01f)continue;
                float az=6.2832f*(k+.6f*H(k,73))/28f;
                float R=(.55f+.8f*H(k,74))*U,Hh=(.3f+.7f*H(k,75))*U;
                Vector3 dh=new Vector3(Mathf.Sin(az),0f,Mathf.Cos(az));
                float sh=EaseOut(x),st=Mathf.Max(0f,sh-.3f);
                const int m=16;
                for(int i=0;i<m;i++)
                {
                    float s=st+(sh-st)*i/(m-1);
                    P[i]=src+dh*(R*s)+Vector3.up*(Hh*4f*s*(1f-s)*(1f-.15f*s));
                    float u=i/(float)(m-1);
                    W[i]=.006f*U*(.3f+.7f*u);
                    Cc[i]=C(Mathf.Lerp(1.5f,2.4f,u),Mathf.Lerp(.4f,2f,u),Mathf.Lerp(.08f,1f,u),u*u*fade);
                    Vv[i]=.5f;
                }
                fx.Strip(ShrineFugaFx.Lines,P,W,Cc,Vv,m);
                fx.Billboard(ShrineFugaFx.Flash,P[m-1],.05f*U,0f,C(2.4f,2f,1.2f,.9f*fade));
            }
        }

        // ---- sparks ----------------------------------------------------------------------------------------------------
        private void Sparks(float tau)
        {
            for(int k=0;k<110;k++)
            {
                float life=.9f+1.1f*H(k,81);
                float a=tau/life;
                if(a>=1f)continue;
                float az=6.2832f*H(k,82),el=(5f+80f*H(k,83))*Mathf.Deg2Rad;
                Vector3 d=new Vector3(Mathf.Cos(el)*Mathf.Sin(az),Mathf.Sin(el),Mathf.Cos(el)*Mathf.Cos(az));
                float sp=(.6f+1.2f*H(k,84))*U;const float lam=1.6f;
                float travel=(sp/lam)*(1f-Mathf.Exp(-lam*tau));
                Vector3 p=epi+Vector3.up*(.08f*U)+d*travel-Vector3.up*(.18f*U*tau*tau);
                Vector3 vel=d*sp*Mathf.Exp(-lam*tau)-Vector3.up*(.36f*U*tau);
                Spark(p,vel,a);
            }
            const float t0=.4f,per=.022f;
            float t1=Fold+1f;
            int jmax=(int)((Mathf.Min(tau,t1)-t0)/per);
            for(int j=Mathf.Max(0,jmax-130);j<=jmax;j++)
            {
                float born=t0+j*per;
                float life=1.3f+1.3f*H(j,91);
                float age=tau-born;
                float a=age/life;
                if(a<0f||a>=1f)continue;
                float y0=1.3f*U*Mathf.Pow(H(j,92),1.4f);
                float az=6.2832f*H(j,93);
                Vector3 o=new Vector3(Mathf.Cos(az),0f,Mathf.Sin(az));
                Vector3 p0=EdgePoint(y0,born,o,.5f+.7f*H(j,94));
                Vector3 vel=Vector3.up*((.18f+.25f*H(j,95))*U)+o*(.08f*U);
                Vector3 swirl=Vector3.Cross(Vector3.up,o)*(.05f*U*Mathf.Sin(age*3f+j));
                Spark(p0+vel*age+swirl,vel+swirl*2f,a);
            }
        }
        private void Spark(Vector3 p,Vector3 vel,float a)
        {
            float sp=vel.magnitude;
            if(sp<.001f)return;
            Vector3 d=vel/sp;
            float L=.012f*U+sp*.035f;
            Color col=HeatTint(.1f+.8f*a);col.r*=1.4f;col.g*=1.4f;col.b*=1.4f;col.a=1f-Smooth((a-.6f)/.4f);
            fx.Axial(ShrineFugaFx.Spark,p-d*L,p,.0035f*U,.0035f*U,col,col);
        }

        // ---- impact flash ------------------------------------------------------------------------------------------------
        private void FlashFx(float tau)
        {
            Vector3 p=epi+Vector3.up*(.15f*U);
            float a=1f-Smooth((tau-.05f)/.85f);
            if(a>.01f)fx.Billboard(ShrineFugaFx.Flash,p,2.4f*U*EaseOut(tau/.2f),0f,C(3f,2.6f,2f,.9f*a));
            float f=1f-Smooth(tau/.7f);
            if(f>.01f)fx.Billboard(ShrineFugaFx.Flare,p,4.5f*U*(.6f+.4f*EaseOut(tau/.15f)),0f,C(2.6f,2.3f,1.8f,.95f*f));
        }

        // ---- smoke ---------------------------------------------------------------------------------------------------------
        private void SmokeFx(float tau)
        {
            float s0=Fold+1.5f;
            if(tau<s0)return;
            for(int k=0;k<18;k++)
            {
                float born=s0+.9f*H(k,101);
                float age=tau-born;
                if(age<0f)continue;
                float life=2.2f+1.2f*H(k,102);
                float a=age/life;
                if(a>=1f)continue;
                float y=(.05f+.9f*H(k,103))*U;
                Vector3 p=epi+Vector3.up*(y+.12f*U*age)+right*((H(k,104)-.5f)*.4f*U+.05f*U*age);
                float size=(.25f+.25f*H(k,105))*U*(1f+.35f*age);
                Push(ShrineFugaFx.Smoke,p,size,6.28f*H(k,106)+.2f*age,C(.22f,.17f,.15f,.5f*Smooth(a/.2f)*(1f-Smooth((a-.4f)/.6f))),-1);
            }
            FlushItems();
        }

        internal void Stop()
        {
            Running=false;queue.Clear();dist.Clear();next=0;
            fx.Destroy();
            if(lightObject)UnityEngine.Object.Destroy(lightObject);
            lightObject=null;light=null;
        }
    }
}
