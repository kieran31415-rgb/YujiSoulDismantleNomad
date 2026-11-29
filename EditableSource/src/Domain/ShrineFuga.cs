using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R54: the Domain Furnace (Fuga), remade after the Shibuya clip (Sukuna vs Mahoraga): the drawn arrow is let
    /// go, flies, and where it lands everything ignites at once (the dust of everything the domain cut down - the
    /// thermobaric blast): a white flash, lava cracks racing over the ground, a towering column of fire, golden light
    /// lines sweeping across a sky turned red, red rays and rising embers. At the end it all folds back into itself:
    /// the lines curve in and knot round one point, the rays close to an X, the pillar thins to a wavering red
    /// thread, a few straight lines cross at the point - and it is gone, leaving smoke.
    /// R56: the column is one solid 3D mass instead of many flat flame sprites: three nested volumetric shells
    /// (outer red-orange, middle orange-yellow, white-hot core) whose surfaces bulge and roll upward in helical
    /// waves, densest where you look through the most fire, hotter low and redder high. It erupts with a rolling
    /// fireball head and a ring of fire racing over the ground, sways back and forth, widest at the ground and
    /// narrowing gently, with bright threads spiralling up its surface, heat rings climbing it and soft red
    /// ribbons peeling off it. Near the end it slims into the tall thin pillar the (unchanged) fold-in starts from.
    /// The arrow in flight is your own (drawn by the domain flames), with only a thin light streak behind it.
    /// Timeline (seconds after the arrow lands): flash 0-.6, eruption 0-1.8, column 0-7, slimming 6.8-8.4,
    /// R57: the thin end pillar (and its legs) drawn in the same 3D layered style as the column; shape unchanged.
    /// fold 9-11.4, smoke to 13.4. Ported 1:1 from tools/fuga_preview/fuga_proto.py (the offline preview the look
    /// was designed in).
    /// </summary>
    internal sealed class ShrineFuga
    {
        internal const float Fold=9f, EndAt=13.4f, PillarH=3f, BodyH=3.4f;
        private readonly ShrineFugaFx fx=new ShrineFugaFx();
        private Vector3 start, epi, fwd, right, domainCentre;
        private float U, flight, startTime;
        private float reach;   // R58: how far the blast reaches (the domain's radius, or 200m without a domain)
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

        /// <summary>R56: while the arrow flies - where its head is, which way it points and how far it has come (the
        /// domain flames draw your arrow there).</summary>
        internal bool InFlight(out Vector3 head,out Vector3 dir,out float travelled)
        {
            head=dir=Vector3.zero;travelled=0f;
            if(!Running)return false;
            float t=ShrineFocusTime.Now-startTime;
            if(t<0f||t>=flight)return false;
            Vector3 d=epi+Vector3.up-start;
            dir=d.sqrMagnitude>1e-6f?d.normalized:Vector3.forward;
            head=start+d*(t/flight);
            travelled=(head-start).magnitude;
            return true;
        }

        private static float H(int k,int salt){return ShrineFurnaceFlow.Hash(k*7919+salt*104729);}
        private static float Smooth(float x){return ShrineDomainShared.Smooth(x);}
        private static float EaseOut(float x){return ShrineDomainShared.EaseOutCubic(x);}
        private static float Win(float t,float a,float b,float c,float d){return Smooth((t-a)/(b-a))*(1f-Smooth((t-c)/(d-c)));}
        private static Color C(float r,float g,float b,float a){return new Color(r,g,b,a);}

        // ---- start ------------------------------------------------------------------------------------
        /// <summary>The arrow is let go at `from`, aimed along `aim`. The domain centre bounds the kill.</summary>
        internal void Begin(Vector3 centreOfDomain,Vector3 from,Vector3 aim,Creature user,float reachOverride=-1f)
        {
            Stop();
            reach=reachOverride>0f?reachOverride:ShrineDomainConfig.BlastRadius;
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

        /// <summary>R59: the arrow is a real arrow now (it flies and hits like the regular Furnace arrow): the blast begins
        /// straight away where it struck (brought down to the ground under that point).</summary>
        internal void BeginAt(Vector3 centreOfDomain,Vector3 from,Vector3 impact,Creature user,float reachOverride=-1f)
        {
            Stop();
            reach=reachOverride>0f?reachOverride:ShrineDomainConfig.BlastRadius;
            domainCentre=centreOfDomain;start=from;
            Camera cam=Camera.main;
            Vector3 viewer=cam?cam.transform.position:from;
            epi=GroundBelow(impact);
            Vector3 flat=epi-viewer;flat.y=0f;
            U=Mathf.Clamp(flat.magnitude,22f,100f);
            fwd=flat.sqrMagnitude>1e-6f?flat.normalized:Vector3.forward;
            right=Vector3.Cross(Vector3.up,fwd).normalized;
            flight=0f;
            startTime=ShrineFocusTime.Now;
            impacted=roarPlayed=foldPlayed=false;
            BuildVeins();
            Running=true;
            Debug.Log("[SHRINE Fuga] impact "+Vector3.Distance(viewer,epi).ToString("F1")+"m away (scale "+U.ToString("F0")+"m)");
        }
        /// <summary>The ground under a point (the world, never a creature); the point itself when nothing is found.</summary>
        private static Vector3 GroundBelow(Vector3 p)
        {
            try
            {
                float best=float.MaxValue;Vector3 g=p;
                foreach(RaycastHit h in Physics.RaycastAll(p+Vector3.up*1.5f,Vector3.down,120f,~0,QueryTriggerInteraction.Ignore))
                    if(h.collider && h.distance<best && !h.collider.GetComponentInParent<Creature>() && ShrineCollisionResolver.IsWorld(h.collider))
                    {best=h.distance;g=h.point;}
                return g;
            }
            catch(Exception){return p;}
        }

        /// <summary>Where the arrow lands: the first enemy or world surface along the aim (20m - or 60% of a small
        /// domain - to 80% of the domain),
        /// else a point straight ahead; always brought down to the ground.</summary>
        private Vector3 Target(Vector3 from,Vector3 aim,Vector3 viewer,Creature user)
        {
            float R=reach;
            // (R56: smaller domains - possible without conditions - keep the landing inside them.)
            float dMin=Mathf.Min(20f,R*.6f),dMax=Mathf.Clamp(R*.8f,dMin+5f,140f),dDefault=Mathf.Clamp(R*.45f,35f,90f);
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
            if(tau<0f){FlightLine(t);return;}
            TrailAfter(tau);
            SkyGlow(tau);
            Rays(tau);
            GroundFx(tau);
            Surge(tau);
            for(int k=0;k<3;k++)Shell(tau,k);
            Cap(tau);
            Halo(tau);
            Filaments(tau);
            HeatRings(tau);
            PillarFx(tau);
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
            waveRadius=reach+Vector3.Distance(new Vector3(epi.x,0f,epi.z),new Vector3(domainCentre.x,0f,domainCentre.z));
            var all=new List<Creature>();
            try{all.AddRange(Creature.allActive);}catch(Exception){}
            foreach(Creature c in all)
            {
                if(!c||c.isPlayer)continue;
                if(Vector3.Distance(c.transform.position,domainCentre)>reach)continue;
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
                    if(Vector3.Distance(c.transform.position,domainCentre)>reach)continue;
                    try{if(!c.isKilled)c.Kill();}catch(Exception){}
                    ShrineDomainVanish.Begin(c);
                }
                ShrineDomainPieces.Scan(domainCentre,reach*EaseOut(tau/1.8f),true,true);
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
            float lift=.20f*Win(tau,.3f,1.2f,Fold,Fold+1.6f);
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
        private static readonly float[] W=new float[64],Vv=new float[64],Sd=new float[64];
        private static readonly Color[] Cc=new Color[64],CcB=new Color[64],CcF=new Color[64];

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

        // depth-sorted billboards (far first)
        private struct Item{internal float d,size,rot;internal Vector3 p;internal Color col;internal int cell,batch;}
        private readonly List<Item> items=new List<Item>(64);
        private static readonly Comparison<Item> FarFirst=(a,b)=>b.d.CompareTo(a.d);
        private void Push(int batch,Vector3 p,float size,float rot,Color col,int cell)
        {items.Add(new Item{d=(p-fx.eye).magnitude,p=p,size=size,rot=rot,col=col,cell=cell,batch=batch});}
        private void FlushItems()
        {
            items.Sort(FarFirst);
            foreach(Item it in items)fx.Billboard(it.batch,it.p,it.size,it.rot,it.col,it.cell);
            items.Clear();
        }

        // ---- the arrow in flight: the domain flames draw your arrow; here only its thin light streak ----------
        private void FlightLine(float t)
        {
            Vector3 d=epi+Vector3.up-start;
            Vector3 head=start+d*(t/flight);
            float tr=Smooth((head-start).magnitude/4f);
            fx.Axial(ShrineFugaFx.Lines,start,head,.012f,.02f,C(1.8f,1f,.4f,.2f*tr),C(2.2f,1.8f,1.2f,.8f*tr));
        }

        private void TrailAfter(float tau)
        {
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
            float Wb=Mathf.Lerp(.40f*U,.10f*U,m)*(.85f+.15f*EaseOut(tau/1f));
            float prof=1f-.4f*s;
            float flare=1f+(.3f+.8f*(1f-Smooth(tau/1.5f)))*Mathf.Exp(-y/(.08f*U));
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

        // ---- R56: the column - three nested 3D shells ------------------------------------------------------------
        // Index 0 = outer (red-orange), 1 = middle (orange-yellow), 2 = core (white-hot). k = radius scale, h = height
        // scale, spin rad/s, rep = texture repeats round it, lam = texture length (U), spd = texture flow up (per s),
        // amax = densest alpha, p = falloff toward the silhouette, floor = alpha left at the silhouette.
        private static readonly float[] ShK={1.20f,.82f,.46f},ShH={1f,.92f,.80f},ShSpin={.10f,-.14f,.20f},ShRep={3f,3f,2f},
            ShLam={.9f,.7f,.55f},ShSpd={.55f,.85f,1.15f},ShAmax={.55f,.55f,.75f},ShP={.55f,.7f,.8f},ShFloor={.22f,.12f,.12f};
        private static readonly Color[] ShEdge={C(1.1f,.18f,.05f,1f),C(1.7f,.66f,.15f,1f),C(2.3f,1.6f,.65f,1f)};
        private static readonly Color[] ShCentre={C(1.8f,.72f,.18f,1f),C(2.3f,1.65f,.7f,1f),C(2.8f,2.6f,2.2f,1f)};
        private static readonly int[] ShBack={ShrineFugaFx.Sh2B,ShrineFugaFx.Sh1B,ShrineFugaFx.Sh0B};
        private static readonly int[] ShFront={ShrineFugaFx.Sh2F,ShrineFugaFx.Sh1F,ShrineFugaFx.Sh0F};
        // Helical bulges rolling round and up the column: amplitude, lobes round it, wavelength (U), speed.
        private static readonly float[] WvA={.10f,.07f,.05f,.03f},WvM={2f,3f,5f,8f},WvL={1.1f,.55f,.35f,.20f},WvO={2.2f,3.4f,4.6f,6.0f};
        private static float[] wavePhase;
        private const int SN=34,SM=30,GridMax=SN*(SM+1);
        private readonly Vector3[] gP=new Vector3[GridMax];
        private readonly Vector2[] gUV=new Vector2[GridMax];
        private readonly Color[] gC=new Color[GridMax];
        private readonly float[] gS=new float[GridMax];
        private readonly float[] ringCos=new float[SM+1],ringSin=new float[SM+1],ringTh=new float[SM+1];
        private readonly List<int> idxB=new List<int>(SN*SM*6),idxF=new List<int>(SN*SM*6);

        private float Turb(float th,float y,float tau,int si)
        {
            if(wavePhase==null)
            {
                var ph=new float[12];
                for(int s=0;s<3;s++)for(int w=0;w<4;w++)ph[s*4+w]=6.2832f*H(s*10+w,400);
                wavePhase=ph;
            }
            float d=0f;
            for(int w=0;w<4;w++)d+=WvA[w]*Mathf.Sin(WvM[w]*th+6.2832f*y/(WvL[w]*U)-WvO[w]*tau+wavePhase[si*4+w]);
            return d;
        }

        /// <summary>Hands the grid's quads to the batch for the half facing away from you and the one facing you
        /// (a quad faces you when its corners' surface directions point at your eye on average).</summary>
        private void SplitGrid(int rows,int cols,int bback,int bfront)
        {
            idxB.Clear();idxF.Clear();
            for(int j=0;j<rows-1;j++)
                for(int i=0;i<cols-1;i++)
                {
                    int a0=j*cols+i,a1=a0+1,b0=a0+cols,b1=b0+1;
                    List<int> L=gS[a0]+gS[a1]+gS[b0]+gS[b1]>0f?idxF:idxB;
                    L.Add(a0);L.Add(a1);L.Add(b1);L.Add(a0);L.Add(b1);L.Add(b0);
                }
            int n=rows*cols;
            if(idxB.Count>0)fx.Tris(bback,fx.AddVerts(bback,gP,gUV,gC,n),idxB);
            if(idxF.Count>0)fx.Tris(bfront,fx.AddVerts(bfront,gP,gUV,gC,n),idxF);
        }

        /// <summary>One shell of the column: a turbulent tube round the swaying axis, fresnel-dense (thick where you
        /// look through it, thin at its silhouette), hotter low and redder high, its texture flowing upward.</summary>
        private void Shell(float tau,int si)
        {
            float m=Morph(tau),vis=1f-Smooth((m-.4f)/.6f);
            if(vis<=.005f)return;
            float Hc=BodyHeight(tau)*ShH[si];
            if(Hc<.05f)return;
            for(int i=0;i<=SM;i++)
            {
                float th=6.2832f*i/SM+ShSpin[si]*tau;
                ringTh[i]=th;ringCos[i]=Mathf.Cos(th);ringSin[i]=Mathf.Sin(th);
            }
            Color edge=ShEdge[si],cen=ShCentre[si];
            float amax=ShAmax[si],floor=ShFloor[si],pw=ShP[si],lam=ShLam[si]*U,spd=ShSpd[si],k=ShK[si],rep=ShRep[si];
            for(int j=0;j<SN;j++)
            {
                float q=j/(float)(SN-1);
                float y=Hc*Mathf.Pow(q,1.1f);
                Vector3 ax=BodyAxis(y,tau);
                float wr=BodyWidth(y,tau)*k;
                float amp=.6f+.8f*q;
                float fade=Smooth(q/.06f)*(1f-Smooth((q-.62f)/.38f))*vis;
                float cool=Mathf.Pow(q,1.4f);
                float kg=Mathf.Pow(.62f,cool),kb=Mathf.Pow(.42f,cool);
                float vrow=y/lam-tau*spd;
                for(int i=0;i<=SM;i++)
                {
                    Vector3 radial=right*ringCos[i]+fwd*ringSin[i];
                    Vector3 p=ax+radial*(wr*(1f+amp*Turb(ringTh[i],y,tau,si)));
                    Vector3 toE=fx.eye-p;
                    float side=Vector3.Dot(radial,toE)/Mathf.Max(1e-4f,toE.magnitude);
                    float w=Mathf.Pow(Mathf.Abs(side),pw);
                    Color col=Color.LerpUnclamped(edge,cen,w);
                    col.g*=kg;col.b*=kb;
                    col.a=amax*(floor+(1f-floor)*w)*fade;
                    int g=j*(SM+1)+i;
                    gP[g]=p;gUV[g]=new Vector2(i/(float)SM*rep,vrow);gC[g]=col;gS[g]=side;
                }
            }
            SplitGrid(SN,SM+1,ShBack[si],ShFront[si]);
        }

        /// <summary>A 3D ring of fire (the eruption's head, the ground surge): fresnel-dense like the shells, rolling
        /// outward.</summary>
        private void Torus(Vector3 centre,float R,float r,Color col0,float alpha,float roll,int bback,int bfront,int nmaj,int nmin)
        {
            if(alpha<=.003f)return;
            float mx=Mathf.Max(1e-3f,Mathf.Max(col0.r,Mathf.Max(col0.g,col0.b)));
            Color edge=C(1.2f*col0.r/mx,.28f*col0.g/mx,.06f*col0.b/mx,1f);
            int cols=nmin+1;
            for(int j=0;j<=nmaj;j++)
            {
                float ph=6.2832f*j/nmaj;
                Vector3 radial=right*Mathf.Cos(ph)+fwd*Mathf.Sin(ph);
                for(int i=0;i<=nmin;i++)
                {
                    float ps=6.2832f*i/nmin;
                    Vector3 nrm=radial*Mathf.Cos(ps)+Vector3.up*Mathf.Sin(ps);
                    Vector3 p=centre+radial*R+nrm*r;
                    Vector3 toE=fx.eye-p;
                    float side=Vector3.Dot(nrm,toE)/Mathf.Max(1e-4f,toE.magnitude);
                    float w=Mathf.Pow(Mathf.Abs(side),.7f);
                    Color col=C(edge.r+(col0.r-edge.r)*w,edge.g+(col0.g-edge.g)*w,edge.b+(col0.b-edge.b)*w,alpha*(.2f+.8f*w));
                    int g=j*cols+i;
                    gP[g]=p;gUV[g]=new Vector2(ps/6.2832f*2f,ph/6.2832f*4f-roll);gC[g]=col;gS[g]=side;
                }
            }
            SplitGrid(nmaj+1,cols,bback,bfront);
        }

        /// <summary>The head of the eruption: a rolling ring of fire at the top of the rising column, curling outward.</summary>
        private void Cap(float tau)
        {
            if(tau<.03f||tau>1.8f)return;
            float yc=BodyHeight(tau)*.9f;
            float r=.16f*U*(1f+.6f*tau);
            float R=Mathf.Max(.55f*r,BodyWidth(yc,tau)*(.25f+.45f*EaseOut(tau/1.2f)));
            float a=.6f*Smooth(tau/.1f)*(1f-Smooth((tau-.7f)/.9f));
            float k=1f-.3f*Smooth(tau/1.6f);
            Torus(BodyAxis(yc,tau),R,r,C(2.3f*k,1.7f*k,.8f*k,1f),a,tau*.9f,ShrineFugaFx.Sh2B,ShrineFugaFx.Sh2F,28,12);
        }

        /// <summary>The ground floods: a rolling ring of fire racing out over the floor from the base.</summary>
        private void Surge(float tau)
        {
            if(tau<.02f||tau>2.2f)return;
            float R=.7f*U*EaseOut((tau-.02f)/1.3f);
            float r=.035f*U+.03f*U*tau;
            float a=.8f*Smooth(tau/.1f)*(1f-Smooth((tau-.4f)/1.2f));
            float k=1f-.35f*Smooth(tau/1.8f);
            Torus(epi+Vector3.up*(r*.55f),R,r,C(2.4f*k,1.5f*k,.6f*k,1f),a,tau*1.2f,ShrineFugaFx.Sh2B,ShrineFugaFx.Sh2F,40,10);
        }

        /// <summary>Light scattering round the column: a warm glow hugging its core.</summary>
        private void Halo(float tau)
        {
            float vis=1f-Morph(tau);
            float Hc=BodyHeight(tau);
            if(vis<=.005f||Hc<.05f)return;
            for(int i=0;i<5;i++)
            {
                float y=Hc*(.08f+.16f*i);
                fx.Billboard(ShrineFugaFx.Halo,BodyAxis(y,tau),3f*BodyWidth(y,tau),0f,C(2.2f,1.35f,.55f,.20f*vis));
            }
        }

        /// <summary>A point on the outer shell's (turbulent) surface, and its outward direction.</summary>
        private Vector3 Surface(float y,float th,float tau,float k,out Vector3 radial)
        {
            float Hc=Mathf.Max(.001f,BodyHeight(tau));
            float q=Mathf.Min(1f,y/Hc);
            radial=right*Mathf.Cos(th)+fwd*Mathf.Sin(th);
            float r=BodyWidth(y,tau)*k*(1f+(.6f+.8f*q)*Turb(th,y,tau,0));
            return BodyAxis(y,tau)+radial*r;
        }

        /// <summary>One line drawn twice: where it passes behind the column into the back batch, in front into the
        /// front one (Sd = how much each point faces you).</summary>
        private void SplitStrip(int n,int bback,int bfront)
        {
            for(int i=0;i<n;i++)
            {
                float k=Smooth((Sd[i]+.15f)/.3f);
                Color b=Cc[i];b.a*=1f-k;CcB[i]=b;
                Color f=Cc[i];f.a*=k;CcF[i]=f;
            }
            fx.Strip(bback,P,W,CcB,Vv,n);
            fx.Strip(bfront,P,W,CcF,Vv,n);
        }

        /// <summary>Bright threads of flame spiralling up the column's surface.</summary>
        private void Filaments(float tau)
        {
            float vis=1f-Morph(tau);
            float Hc=BodyHeight(tau);
            if(vis<=.005f||Hc<.05f||tau<.5f)return;
            const int n=26;
            for(int k=0;k<10;k++)
            {
                float h0=H(k,420),h1=H(k,421),h2=H(k,422),h3=H(k,423),h4=H(k,424);
                float per=1.6f+1.2f*h0;
                float x=tau/per+h1;x-=Mathf.Floor(x);
                float head=Hc*.85f*x,tail=Mathf.Max(0f,head-(.35f+.25f*h2)*Hc);
                float th0=6.2832f*h3,twist=1.4f+.6f*h4;
                float life=Smooth(x/.1f)*(1f-Smooth((x-.85f)/.15f));
                if(life<=.005f)continue;
                for(int i=0;i<n;i++)
                {
                    float u=i/(float)(n-1);
                    float y=tail+(head-tail)*u;
                    Vector3 radial;
                    Vector3 p=Surface(y,th0+twist*y/U+.10f*tau,tau,1.04f,out radial);
                    P[i]=p;
                    Vector3 toE=fx.eye-p;
                    Sd[i]=Vector3.Dot(radial,toE)/Mathf.Max(1e-4f,toE.magnitude);
                    W[i]=.005f*U;
                    float env=u*u*(1f-Smooth((u-.9f)/.1f))*life;
                    Cc[i]=C(2.4f,2f,1.1f,.95f*env*vis);
                    Vv[i]=.5f;
                }
                SplitStrip(n,ShrineFugaFx.FilB,ShrineFugaFx.FilF);
            }
        }

        /// <summary>Heat pulses: thin rings that climb the column and fade.</summary>
        private void HeatRings(float tau)
        {
            float vis=1f-Morph(tau);
            if(vis<=.005f||tau<.6f)return;
            const float per=.9f;
            const int n=49;
            int jmax=(int)((tau-.6f)/per);
            for(int j=Mathf.Max(0,jmax-3);j<=jmax;j++)
            {
                float age=tau-(.6f+j*per);
                if(age<0f||age>2.4f)continue;
                float a=age/2.4f;
                float y=.04f*U+.45f*U*age;
                float alpha=.85f*Mathf.Pow(1f-a,1.3f)*Smooth(age/.15f)*vis;
                for(int i=0;i<n;i++)
                {
                    Vector3 radial;
                    Vector3 p=Surface(y,6.2832f*i/(n-1),tau,1.10f,out radial);
                    P[i]=p;
                    Vector3 toE=fx.eye-p;
                    Sd[i]=Vector3.Dot(radial,toE)/Mathf.Max(1e-4f,toE.magnitude);
                    W[i]=.007f*U;
                    Cc[i]=C(2.3f,1.6f,.65f,alpha);
                    Vv[i]=.5f;
                }
                SplitStrip(n,ShrineFugaFx.FilB,ShrineFugaFx.FilF);
            }
        }

        /// <summary>R57: a 3D layered tube in the column's style round the path P[0..n) (radius W): Cc = centre colour
        /// (alpha = the ring's visibility), CcB = edge colour, Vv = texture row; fresnel-dense, split back/front.</summary>
        private void Tube(int n,float amax,float pw,float floor,float rep,int bback,int bfront,int M)
        {
            int cols=M+1;
            for(int j=0;j<n;j++)
            {
                Vector3 T=(P[Mathf.Min(n-1,j+1)]-P[Mathf.Max(0,j-1)]).normalized;
                Vector3 a=right-T*Vector3.Dot(T,right);
                if(a.sqrMagnitude<1e-6f)a=fwd-T*Vector3.Dot(T,fwd);
                a.Normalize();
                Vector3 b=Vector3.Cross(T,a);
                Color cen=Cc[j],edge=CcB[j];
                for(int i=0;i<=M;i++)
                {
                    float th=6.2832f*i/M;
                    Vector3 radial=a*Mathf.Cos(th)+b*Mathf.Sin(th);
                    Vector3 p=P[j]+radial*W[j];
                    Vector3 toE=fx.eye-p;
                    float side=Vector3.Dot(radial,toE)/Mathf.Max(1e-4f,toE.magnitude);
                    float w=Mathf.Pow(Mathf.Abs(side),pw);
                    int g=j*cols+i;
                    gP[g]=p;gUV[g]=new Vector2(i/(float)M*rep,Vv[j]);gS[g]=side;
                    gC[g]=C(edge.r+(cen.r-edge.r)*w,edge.g+(cen.g-edge.g)*w,edge.b+(cen.b-edge.b)*w,amax*(floor+(1f-floor)*w)*cen.a);
                }
            }
            SplitGrid(n,cols,bback,bfront);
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
                // R57: the same 3D layered look as the column (same shape: radius = the old half width).
                // outer layer (was the wide strip)
                for(int i=0;i<n;i++)
                {
                    float u=ys[i]/Mathf.Max(.001f,top),fadeTop=1f-Smooth((u-.78f)/.22f);
                    P[i]=axis[i];W[i]=hwAxis[i];
                    Cc[i]=C(Mathf.Lerp(1.6f,1.2f,u)*1.15f,Mathf.Lerp(.64f,.26f,u)*1.15f,Mathf.Lerp(.12f,.05f,u)*1.15f,fadeTop*vis);
                    CcB[i]=C(1.1f,.18f,.05f,1f);Vv[i]=ys[i]/(1.7f*U)-tau*.55f;
                }
                Tube(n,.85f,.55f,.22f,2f,ShrineFugaFx.Sh2B,ShrineFugaFx.Sh2F,20);
                // middle layer (was the narrow strip)
                for(int i=0;i<n;i++)
                {
                    float u=ys[i]/Mathf.Max(.001f,top),fadeTop=1f-Smooth((u-.78f)/.22f);
                    W[i]=hwAxis[i]*.62f;
                    Cc[i]=C(2f*1.1f,Mathf.Lerp(1.6f,1f,u)*1.1f,Mathf.Lerp(.65f,.25f,u)*1.1f,fadeTop*vis);
                    CcB[i]=C(1.7f,.66f,.15f,1f);Vv[i]=ys[i]/(1.3f*U)-tau*.95f+.37f;
                }
                Tube(n,.8f,.7f,.12f,2f,ShrineFugaFx.Sh1B,ShrineFugaFx.Sh1F,20);
                // white-hot core (was the core line)
                for(int i=0;i<n;i++)
                {
                    float u=ys[i]/Mathf.Max(.001f,top);
                    W[i]=hwAxis[i]*.26f+.004f*U;
                    Cc[i]=C(2.8f,2.6f,2.2f,(1f-Smooth((u-.82f)/.18f))*vis);
                    CcB[i]=C(2.3f,1.6f,.65f,1f);Vv[i]=ys[i]/U-tau*1.15f;
                }
                Tube(n,1f,.8f,.25f,1f,ShrineFugaFx.Sh0B,ShrineFugaFx.Sh0F,12);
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
                        Cc[i]=C(1.7f*1.15f,Mathf.Lerp(.7f,1.1f,s)*1.15f,.2f*1.15f,legs);
                        CcB[i]=C(1.1f,.18f,.05f,1f);
                        Vv[i]=s*1.2f-tau*1.3f+k*.3f;
                    }
                    Tube(m,.85f,.6f,.2f,2f,ShrineFugaFx.Sh1B,ShrineFugaFx.Sh1F,12);
                }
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

        // ---- red ribbons peeling off the column ------------------------------------------------------------------
        // R56: soft 3D bands (the wisp texture) whose face turns along their length, so they read as ribbons of
        // flame from any side instead of flat strips.
        private readonly List<int> ribbonIdx=new List<int>(18*6);
        private void Streamers(float tau)
        {
            float on=1f-Smooth((tau-Fold-.9f)/.5f);
            if(tau<.6f||on<=.01f)return;
            float top=PillarTop(tau);
            const int m=18;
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
                Vector3 root=EdgePoint(y0,tau,rdir,.95f);
                float s1=EaseOut(a/.35f),s0=Smooth((a-.55f)/.45f)*.95f;
                float env=(1f-Smooth((a-.75f)/.25f))*on;
                // in the fold the ribbons are drawn back into the column
                float pull=Smooth((tau-Fold)/.9f);
                s1*=1f-pull;
                env*=Smooth((s1-s0)/.2f);
                if(s1-s0<.03f||env<=.01f)continue;
                for(int i=0;i<m;i++)
                {
                    float s=s0+(s1-s0)*i/(m-1);
                    float flut=.045f*U*Mathf.Pow(s,1.2f)*Mathf.Sin(7f*s-6f*tau+k);
                    P[i]=root+rdir*(L*.7f*Mathf.Pow(s,.8f))+Vector3.up*(L*(.05f*s+.8f*Mathf.Pow(s,1.5f)))
                        +tdir*(L*(.35f*curl*s*s+.12f*Mathf.Sin(3.5f*s+k)*s)+flut);
                    W[i]=Wd*Mathf.Pow(1f-s,.65f)*(.7f+.3f*Mathf.Sin(s*11f-tau*5f+k));
                    float hs=Smooth(s/.4f);
                    Color col=C(Mathf.Lerp(1.9f,1.2f,hs),Mathf.Lerp(.6f,.1f,hs),Mathf.Lerp(.12f,.04f,s),.9f*env*(1f-Smooth((s-.7f)/.3f)));
                    if(s>.6f){float d=Mathf.Lerp(1f,.55f,(s-.6f)/.4f);col.r*=d;col.g*=d;col.b*=d;}
                    Cc[i]=col;Vv[i]=s*2.2f-tau*.8f;
                }
                // the twisting band
                float ph0=H(hk,49)*6.2832f;
                for(int i=0;i<m;i++)
                {
                    Vector3 tan=(P[Mathf.Min(m-1,i+1)]-P[Mathf.Max(0,i-1)]).normalized;
                    Vector3 sa=Vector3.Cross(tan,Vector3.up);
                    sa=sa.sqrMagnitude>1e-6f?sa.normalized:right;
                    Vector3 sb=Vector3.Cross(tan,sa);
                    float ph=ph0+2.6f*(s0+(s1-s0)*i/(m-1))+tau*1.4f;
                    Vector3 sd=(sa*Mathf.Cos(ph)+sb*Mathf.Sin(ph))*W[i];
                    gP[2*i]=P[i]-sd;gP[2*i+1]=P[i]+sd;
                    gUV[2*i]=new Vector2(0f,Vv[i]);gUV[2*i+1]=new Vector2(1f,Vv[i]);
                    gC[2*i]=Cc[i];gC[2*i+1]=Cc[i];
                }
                ribbonIdx.Clear();
                for(int i=0;i<m-1;i++)
                {
                    int a0=i*2;
                    ribbonIdx.Add(a0);ribbonIdx.Add(a0+1);ribbonIdx.Add(a0+3);ribbonIdx.Add(a0);ribbonIdx.Add(a0+3);ribbonIdx.Add(a0+2);
                }
                fx.Tris(ShrineFugaFx.Stream,fx.AddVerts(ShrineFugaFx.Stream,gP,gUV,gC,2*m),ribbonIdx);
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
