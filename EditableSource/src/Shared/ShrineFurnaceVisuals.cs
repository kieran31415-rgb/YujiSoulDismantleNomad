using System;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// The regular Furnace's fire, one instance per spell or launched arrow.
    /// R76: rebuilt on the Fuga renderer (ShrineFugaFx, textured, real 3D layered volumes) as a 1:1 port of the
    /// approved offline preview (ShrineFurnaceFire). The public API and every gameplay hook are unchanged; only what
    /// is drawn changed. Geometry is rebuilt each frame from the calls made this frame and drawn in LateUpdate.
    /// </summary>
    internal sealed class ShrineFurnaceVisuals : MonoBehaviour
    {
        private const int Capacity=192;
        private struct Sample { internal Vector3 p; internal float time; }
        private readonly Sample[] history=new Sample[Capacity];
        private readonly Vector3[] trailP=new Vector3[Capacity];
        private readonly float[] trailT=new float[Capacity],trailA=new float[Capacity];
        private ShrineFugaFx fx;
        private Camera viewer;
        private Vector3 normal=Vector3.up,handAcross=Vector3.right;
        private int first,count,frame=-1;
        private float lastSample=-100f;
        private bool initialized,available;
        private float readyBlend;
        private float bowStarted;
        private int lastBowFrame=-10;
        private Vector3 fingerDirection=Vector3.forward;
        private bool trailFading;
        private float trailFadeStart;
        private int ritualFrame=-10;
        private float ritualBlend;
        private int lastPillarFrame=-10,lastHandFrame=-10;
        private float handStarted;
        private bool wasCharged,wasPrimed;
        private float chargedAt=-10f,primedAt=-10f;
        private bool hadPillar;
        private ShrineHandFrame lastLower,lastUpper;
        private float arrowBorn=-1f;
        private const float TrailFadeSeconds=.75f;
        internal Vector3 ArrowUp { get { return arrowUp; } }
        internal void SetArrowUp(Vector3 up) { if(up.sqrMagnitude>.1f)arrowUp=up.normalized; }
        private Vector3 arrowUp=Vector3.up;
        private Vector3 indexTip,middleTip;
        private bool fingerAnchors;
        internal void SetFingerAnchors(Vector3 index,Vector3 middle,bool valid)
        {indexTip=index;middleTip=middle;fingerAnchors=valid;}

        internal void Initialize()
        {
            if(initialized)return;
            initialized=true;
            Shader shader=Shader.Find("Sprites/Default");
            if(!shader || !shader.isSupported)
            {Debug.LogWarning("[SHRINE Furnace] Sprites/Default unavailable; Furnace VFX disabled, gameplay preserved.");return;}
            fx=new ShrineFugaFx();
            viewer=Camera.main;available=true;
            Debug.Log("[SHRINE Furnace] R76 Fuga-kit fire renderer ready");
        }
        internal void SetHandFrame(Vector3 palmNormal,Vector3 across)
        {
            normal=palmNormal.sqrMagnitude>.1f?palmNormal.normalized:Vector3.up;
            across=Vector3.ProjectOnPlane(across,normal);
            if(across.sqrMagnitude>.01f)handAcross=across.normalized;
        }
        internal void Clear()
        {
            if(!initialized)Initialize();
            frame=Time.frameCount;
            // R78: rebuild the fire every other frame (staggered per instance) and redraw the cached meshes between.
            building=((Time.frameCount+stagger)&1)==0;
            if(!viewer)viewer=Camera.main;
            if(fx!=null&&building)fx.Begin(viewer?viewer.transform.position:transform.position+Vector3.up);
        }
        private void Begin(){if(frame!=Time.frameCount)Clear();}
        private bool building=true;
        private int stagger;
        private void Awake(){stagger=GetInstanceID()&1;}

        private ShrineHandFrame HandAt(Vector3 at)
        {
            Vector3 fingers=fingerAnchors?((indexTip+middleTip)*.5f-at):fingerDirection;
            if(fingers.sqrMagnitude>.0004f)fingerDirection=fingers.normalized;
            return new ShrineHandFrame(at,fingerDirection,normal);
        }

        // Stage 1: the skin burns through (veins), then fire pours off the hand. Timed from when the hand first lit.
        internal void HandFlame(Vector3 at,float now,float strength)
        {
            Begin();if(!available)return;
            if(lastBowFrame<Time.frameCount-1)readyBlend=0f;
            if(lastHandFrame<Time.frameCount-2)handStarted=now;
            lastHandFrame=Time.frameCount;
            // Once the ritual has begun (or the arrow is drawn) the burning hand hands its fire over.
            float rb=ritualFrame>=Time.frameCount-2?ritualBlend:0f;
            float keep=(1f-rb)*(1f-readyBlend);
            if(keep<=.01f||!building)return;
            ShrineHandFrame h=HandAt(at);
            float since=now-handStarted;
            float ign=Mathf.Clamp01(since/1.2f);
            ShrineFurnaceFire.Veins(fx,h,now,ign*keep);
            // one palm-fire pass (the preview drew two overlapping ones; R78 merges them for Quest)
            float fire=Mathf.Max(.8f*ShrineFxKit.Smooth((ign-.65f)/.35f),ShrineFxKit.Smooth((since-1f)/.3f));
            ShrineFurnaceFire.PalmFire(fx,h,now,fire*keep);
        }

        // Stages 3-5 between the palms: the fire cupped between them, pulled apart into the rope, squeezed back.
        internal void Pillar(Vector3 bottom,Vector3 top,float now,float charge,float squeeze,bool charged=false,bool primed=false)
        {
            Begin();if(!available)return;
            Vector3 delta=top-bottom;float span=delta.magnitude;
            if(lastPillarFrame<Time.frameCount-1){wasCharged=wasPrimed=false;chargedAt=primedAt=-10f;}
            lastPillarFrame=Time.frameCount;
            if(charged && !wasCharged)chargedAt=now;
            if(primed && !wasPrimed)primedAt=now;
            wasCharged=charged;wasPrimed=primed;
            ShrineHandFrame lower=HandAt(bottom);
            Vector3 down=span>.01f?-delta/span:-normal;
            ShrineHandFrame upper=new ShrineHandFrame(top,fingerDirection,down);
            lastLower=lower;lastUpper=upper;hadPillar=true;
            if(!building)return;
            float cup=1f-ShrineFxKit.Smooth((span-.13f)/.08f);
            float rope=ShrineFxKit.Smooth((span-.10f)/.08f);
            float compact=1f-ShrineFxKit.Smooth((span-.12f)/.25f);
            ShrineFurnaceFire.Cupped(fx,lower,upper,now,cup);
            ShrineFurnaceFire.Rope(fx,lower.c+lower.n*.02f,upper.c+upper.n*.02f,now,rope,compact);
            // a flash as the pillar charges and as it is compressed
            float flare=Math.Max(Flare(now,chargedAt)*.6f,Flare(now,primedAt));
            if(flare>.01f)
                fx.Billboard(ShrineFugaFx.Flash,(bottom+top)*.5f,.35f*flare,0f,new Color(2.6f,2.0f,1.2f,.4f*flare));
        }
        private static float Flare(float now,float since){return since<-5f?0f:(float)Math.Exp(-(now-since)*3.6f);}

        // Stages 6-7: fire lights on the two pointed fingertips and bursts, the filled "<" forms round them, a red
        // burning line runs back to the drawing hand at the cheek.
        internal void Bow(Vector3 front,Vector3 nock,float now,float draw,bool ready)
        {
            Begin();if(!available)return;
            Vector3 delta=front-nock;
            if(lastBowFrame<Time.frameCount-1)bowStarted=now;
            lastBowFrame=Time.frameCount;
            if(delta.sqrMagnitude<.0004f)return;
            Vector3 aim=delta.normalized;
            UpdateUp(aim);
            float target=ready?1f:Mathf.Clamp01(draw)*.65f;
            readyBlend=Mathf.MoveTowards(readyBlend,target,Time.unscaledDeltaTime*5f);
            Vector3 up=arrowUp,side=Vector3.Cross(aim,up);
            Vector3 t1,t2;
            if(fingerAnchors){t1=indexTip;t2=middleTip;}
            else{Vector3 c=front+aim*.125f;t1=c+up*.011f;t2=c-up*.011f;}
            Vector3 tips=(t1+t2)*.5f;
            // R84: the head lines up with the pointed fingers (palm -> fingertips), not the draw line
            if(fingerAnchors&&(tips-front).sqrMagnitude>.0004f){aim=(tips-front).normalized;up=Vector3.ProjectOnPlane(up,aim).normalized;side=Vector3.Cross(aim,up);}
            float form=now-bowStarted;
            if(!building)return;
            // the cupped fire it was drawn from goes out as the fingertips light
            if(hadPillar && form<.2f)ShrineFurnaceFire.Cupped(fx,lastLower,lastUpper,now,1f-ShrineFxKit.Smooth(form/.15f));
            float tipf=ShrineFxKit.Smooth(form/.25f)*(1f-ShrineFxKit.Smooth((form-.55f)/.25f));
            float burst=ShrineFxKit.Smooth((form-.35f)/.2f)*(1f-ShrineFxKit.Smooth((form-.7f)/.3f));
            float shape=ShrineFxKit.Smooth((form-.55f)/.4f);
            float lineK=ShrineFxKit.Smooth((form-.3f)/.5f);
            ShrineFurnaceFire.FingertipFire(fx,t1,t2,now,tipf);
            ShrineFurnaceFire.Burst(fx,tips,aim,now,burst);
            float beat=.5f+.5f*Mathf.Sin(now*5f);
            ShrineFurnaceFire.Head(fx,tips,aim,up,side,now,shape,1f+.03f*beat);
            ShrineFurnaceFire.RedLine(fx,tips,nock,aim,up,side,now,lineK);
        }
        private void UpdateUp(Vector3 axis)
        {
            // Parallel transport: no camera-facing flip when aiming overhead.
            Vector3 projected=Vector3.ProjectOnPlane(arrowUp,axis);
            if(projected.sqrMagnitude<.01f){Vector3 side;ShrineFxKit.Basis(axis,Vector3.up,out projected,out side);}
            arrowUp=projected.normalized;
        }

        /// <summary>The loosed arrow: the small spinning chevron with its hot streak; visible fire tip ~.35 m ahead of start.</summary>
        internal void DrawArrow(Vector3 start,Vector3 direction,float now)
        {
            Clear();if(!available)return;
            Vector3 axis=direction.normalized;UpdateUp(axis);
            if(arrowBorn<0f)arrowBorn=now;
            if(!building)return;
            Vector3 point=start+axis*.35f;
            ShrineFurnaceFire.Flight(fx,point-axis*.09f,axis,arrowUp,now,(now-arrowBorn)*10f);
        }
        internal void DrawOriginalHandTrail(Vector3 at,float now)
        {
            // Hands parted / ritual abandoned: start a fresh trail, never revive the faded one.
            if(trailFading){trailFading=false;first=count=0;ritualBlend=0f;}
            Trail(at,now,.85f,false);
        }
        // Ritual steps have begun: stop laying new trail and let the old one burn out.
        internal void FadeHandTrail(float now)
        {
            Begin();
            ritualBlend=ritualFrame>=Time.frameCount-2?Mathf.MoveTowards(ritualBlend,1f,Time.unscaledDeltaTime*2.2f):0f;
            ritualFrame=Time.frameCount;
            if(!trailFading){trailFading=true;trailFadeStart=now;}
            float k=1f-Mathf.SmoothStep(0f,1f,(now-trailFadeStart)/TrailFadeSeconds);
            if(count<2 || k<=.01f){first=count=0;return;}
            RenderTrail(now,.85f,false,k);
        }
        internal void DrawTrail(Vector3 at,float now,bool orb=true){Trail(at,now,.22f,true);}
        private Sample Get(int index){return history[(first+index)%Capacity];}
        private void Add(Vector3 p,float time)
        {
            if(count==Capacity){first=(first+1)%Capacity;count--;}
            history[(first+count)%Capacity]=new Sample{p=p,time=time};count++;
        }
        private void Trail(Vector3 at,float now,float lifetime,bool projectile)
        {
            Begin();
            while(count>0 && now-Get(0).time>=lifetime){first=(first+1)%Capacity;count--;}
            if(count==0){Add(at,now);lastSample=now;return;}
            Sample last=Get(count-1);float distance=Vector3.Distance(at,last.p);
            float dt=now-lastSample;
            // Treat discontinuous tracking as a reset, not a room-spanning ribbon.
            if(!projectile && (distance>1.5f || (dt>.001f && distance/dt>18f)))
            {first=count=0;Add(at,now);lastSample=now;return;}
            if(distance>(projectile?.08f:.035f))
            {
                int steps=Mathf.Clamp(Mathf.CeilToInt(distance/(projectile?.25f:.09f)),1,8);
                for(int s=1;s<=steps;s++)
                {float f=s/(float)steps;Add(Vector3.Lerp(last.p,at,f),Mathf.Lerp(last.time,now,f));}
                lastSample=now;
            }
            if(projectile)while(count>1 && (at-Get(0).p).sqrMagnitude>12.25f){first=(first+1)%Capacity;count--;}
            if(count<2)return;
            RenderTrail(now,lifetime,projectile,1f);
        }
        private void RenderTrail(float now,float lifetime,bool projectile,float fade)
        {
            if(!available||!building)return;
            int n=count;
            if(projectile)
            {
                // newest last; keep the most recent 64 samples
                int start=Math.Max(0,n-64),m=n-start;
                for(int i=0;i<m;i++)
                {
                    Sample s=Get(start+i);
                    trailP[i]=s.p;trailA[i]=Mathf.Clamp01(1f-(now-s.time)/lifetime)*(i/(float)Math.Max(1,m-1));
                }
                ShrineFurnaceFire.Wake(fx,trailP,trailA,m);
                return;
            }
            for(int i=0;i<n;i++){Sample s=Get(i);trailP[i]=s.p;trailT[i]=s.time;}
            ShrineFurnaceFire.Trail(fx,trailP,trailT,n,now,lifetime,fade);
        }

        private void LateUpdate()
        {
            if(!available || fx==null || frame!=Time.frameCount)return;
            try
            {
                if(!building){fx.DrawCached();return;}
                // Never a wall of fire in the player's eyes (Furnace visual setting).
                float near=Mathf.Clamp(ShrineFurnaceVisualSettings.NearEyeVisibility,20,100)*.01f;
                fx.FadeNear(.24f,near);
                fx.Draw();
            }
            catch(Exception e)
            {
                if(!loggedError){loggedError=true;Debug.LogError("[SHRINE Furnace] fire draw failed: "+e);}
            }
        }
        private bool loggedError;
        private void OnDisable()
        {
            first=count=0;lastSample=-100f;fingerAnchors=false;
            frame=-1;lastBowFrame=-10;readyBlend=0f;arrowUp=Vector3.up;
            trailFading=false;ritualFrame=lastPillarFrame=lastHandFrame=-10;ritualBlend=0f;wasCharged=wasPrimed=false;chargedAt=primedAt=-10f;
            hadPillar=false;arrowBorn=-1f;
        }
        private void OnDestroy(){if(fx!=null)fx.Destroy();}
    }
}
