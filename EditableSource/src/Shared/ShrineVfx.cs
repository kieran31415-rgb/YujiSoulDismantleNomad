using System;
using System.Collections.Generic;
using CleaveNomad;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; Visuals &gt; Visual Intensity: Regular -&gt; Impact -&gt; High VFX.
    ///  Regular  - the original look; nothing here draws (except the small functional cues: the Combined Shrine
    ///             switch and the Karate hand sign forming, which every tier shows).
    ///  Impact   - heavier hits: ink impact frames, shockwave rings, dust and chips on walls, a low thump on big
    ///             hits and much stronger controller rumble on every cast and hit.
    ///  High VFX - Impact plus sparks, blood mist, extra fracture cuts, launch flashes and pressure rings,
    ///             after-images on flying slashes, a brighter web and fiercer fire.
    /// One driver renders every effect in two dynamic meshes (soft puffs, hard lines/rings): two draw calls,
    /// whatever is on screen. Purely cosmetic: no effect touches damage, hit checks or physics.
    /// </summary>
    internal static class ShrineVfx
    {
        internal const int Regular=0,Impact=1,High=2;
        internal static int Tier
        {get{return Mathf.Clamp(ShrineDismantleVisibility.VisualIntensity,Regular,High);}}
        internal static bool IsImpact{get{return Tier>=Impact;}}
        internal static bool IsHigh{get{return Tier>=High;}}
        /// <summary>A size factor for the current tier (Regular is always 1).</summary>
        internal static float Scale(float impact,float high){int t=Tier;return t>=High?high:t>=Impact?impact:1f;}

        private static ShrineVfxDriver driver;
        internal static void EnsureDriver()
        {
            if(driver)return;
            GameObject g=new GameObject("SHRINE VFX");
            UnityEngine.Object.DontDestroyOnLoad(g);
            driver=g.AddComponent<ShrineVfxDriver>();
        }
        private static ShrineVfxDriver D{get{EnsureDriver();return driver;}}

        // ---- feel: haptics and sound ---------------------------------------------------------------
        private static RagdollHand lastCaster;private static float lastCastAt=-10f;
        /// <summary>Remembers the hand that is casting, so hits can rumble the right controller.</summary>
        internal static void Caster(RagdollHand hand){if(hand){lastCaster=hand;lastCastAt=Time.unscaledTime;}}
        private static RagdollHand RecentCaster(){return Time.unscaledTime-lastCastAt<2.5f?lastCaster:null;}
        internal static void Haptic(RagdollHand hand,float strength)
        {
            try
            {
                if(hand && hand.playerHand && hand.playerHand.controlHand!=null)
                    hand.playerHand.controlHand.HapticShort(Mathf.Clamp01(strength));
            }
            catch(Exception){}
        }
        private static readonly float[] nextBuzz=new float[2];
        private static void HapticThrottled(RagdollHand hand,float strength,float spacing)
        {
            if(!hand)return;
            int i=hand.side==Side.Left?0:1;
            if(Time.unscaledTime<nextBuzz[i])return;
            nextBuzz[i]=Time.unscaledTime+spacing;
            Haptic(hand,strength);
        }
        private static void BothHands(float strength)
        {
            Creature me=Player.local?Player.local.creature:null;
            if(!me)return;
            Haptic(me.handLeft,strength);Haptic(me.handRight,strength);
        }
        private static readonly Queue<float> voices=new Queue<float>();
        /// <summary>Extra impact sounds, capped at five overlapping so a barrage never stacks into noise.</summary>
        private static void Sound(string file,Vector3 at,float volume)
        {
            float now=Time.unscaledTime;
            while(voices.Count>0 && now-voices.Peek()>.25f)voices.Dequeue();
            if(voices.Count>=5)return;
            voices.Enqueue(now);
            ShrineSoundBank.Play(file,ShrineFurnaceSpell.ModRoot,at,volume);
        }

        private static Vector3 Eye{get{Camera c=Camera.main;return c?c.transform.position:Vector3.zero;}}
        private static Vector3 ViewNormal(Vector3 at,Vector3 fallback)
        {
            Camera c=Camera.main;
            Vector3 v=c?c.transform.position-at:fallback;
            return v.sqrMagnitude>1e-4f?v.normalized:(fallback.sqrMagnitude>1e-4f?fallback.normalized:Vector3.up);
        }
        private static readonly Color White=new Color(1f,1f,1f,.9f);
        private static readonly Color Spark=new Color(.93f,.96f,1f,1f);
        private static readonly Color Ember=new Color(1f,.62f,.18f,1f);

        // ---- hits ----------------------------------------------------------------------------------
        /// <summary>Every strong hit (Dismantle strong/grip/karate/hand sign, Cleave, piece cuts): via CleaveHitBus.</summary>
        private static int lastStrongId;private static float lastStrongAt=-10f;
        internal static void OnStrong(CleaveHitInfo hit)
        {
            int tier=Tier;
            if(tier==Regular || !hit.Valid)return;
            // One hit, one burst: a lethal hit can announce itself twice in the same instant.
            int id=hit.creature?hit.creature.GetInstanceID():(hit.collider?hit.collider.GetInstanceID():0);
            float now=Time.unscaledTime;
            if(id!=0 && id==lastStrongId && now-lastStrongAt<.06f)return;
            lastStrongId=id;lastStrongAt=now;
            bool cleave=hit.visualLengthMultiplier<=1.01f;
            bool body=hit.creature;
            Vector3 p=hit.position;
            Vector3 n=hit.outward.sqrMagnitude>.01f?hit.outward.normalized:Vector3.up;
            Vector3 line=hit.surfaceLine.sqrMagnitude>.01f?hit.surfaceLine.normalized:Vector3.right;
            float size=cleave?.42f:Mathf.Lerp(.5f,.95f,Mathf.InverseLerp(1f,4.5f,hit.visualLengthMultiplier));
            ShrineVfxDriver d=D;
            Vector3 view=ViewNormal(p,n);
            d.ImpactFrame(p,view,size,tier>=High?14:9,.09f);
            d.AddRing(p,view,.04f,size*1.1f,.032f,.2f,White,0f);
            if(tier>=High)
            {
                d.AddRing(p,view,.06f,size*1.7f,.05f,.3f,new Color(0f,0f,0f,.55f),.03f);
                d.Flash(p,size*.85f,.08f,new Color(1f,1f,1f,.85f));
                d.Sparks(p,n,line,cleave?10:14,3f,7.5f,Spark);
                if(body)d.BloodMist(p,n,cleave?7:9);
                d.Fractures(p,n,line,size,cleave?3:5);
            }
            RagdollHand h=RecentCaster();
            if(h)Haptic(h,tier>=High?.7f:.5f);
            Sound("impact-thump.wav",p,tier>=High?1f:.8f);
        }

        /// <summary>A Weak Dismantle (barrage) slash landing on a body.</summary>
        internal static void WeakHit(Vector3 p,Vector3 n,Vector3 line,bool body)
        {
            int tier=Tier;
            if(tier==Regular)return;
            if(n.sqrMagnitude<.01f)n=Vector3.up;
            if(line.sqrMagnitude<.01f)line=Vector3.right;
            n.Normalize();line.Normalize();
            ShrineVfxDriver d=D;
            Vector3 view=ViewNormal(p,n);
            d.ImpactFrame(p,view,.26f,tier>=High?7:5,.06f);
            if(tier>=High)
            {
                d.AddRing(p,view,.02f,.3f,.018f,.14f,new Color(1f,1f,1f,.7f),0f);
                d.Sparks(p,n,line,5,2f,5f,Spark);
                if(body)d.BloodMist(p,n,3);
            }
            HapticThrottled(RecentCaster(),tier>=High?.22f:.16f,.06f);
        }

        /// <summary>A Dismantle hitting a wall or the floor.</summary>
        internal static void SurfaceCut(Vector3 p,Vector3 n,Vector3 axis,float length)
        {
            int tier=Tier;
            if(tier==Regular)return;
            if(n.sqrMagnitude<.01f)n=Vector3.up;
            n.Normalize();
            axis=Vector3.ProjectOnPlane(axis,n);
            if(axis.sqrMagnitude<.01f)axis=Vector3.Cross(n,Vector3.up);
            if(axis.sqrMagnitude<.01f)axis=Vector3.Cross(n,Vector3.right);
            axis.Normalize();
            ShrineVfxDriver d=D;
            d.Dust(p,n,axis,length,tier>=High?12:5);
            d.Chips(p,n,tier>=High?8:4);
            if(tier>=High)
            {
                d.Sparks(p,n,axis,6,2f,6f,new Color(1f,.9f,.72f,1f));
                d.AddRing(p,n,.05f,Mathf.Max(.4f,length*.45f),.05f,.35f,new Color(.5f,.46f,.4f,.45f),0f);
            }
        }

        // ---- casts ---------------------------------------------------------------------------------
        /// <summary>A Dismantle slash leaving the hand (weak barrage shot or karate chop).</summary>
        /// <summary>R46: the heavy slash sound, played where a karate or hand-sign slash strikes (not at launch).</summary>
        internal static void StrikeSound(Vector3 at){if(Tier>=Impact)Sound("slash-heavy-low.wav",at,.8f);}
        internal static void Launch(Vector3 at,Vector3 forward,bool heavy,RagdollHand hand)
        {
            Caster(hand);
            int tier=Tier;
            if(tier==Regular)return;
            if(heavy)Haptic(hand,tier>=High?.8f:.65f);
            else HapticThrottled(hand,tier>=High?.2f:.15f,.05f);
            if(tier<High || forward.sqrMagnitude<.01f)return;
            forward.Normalize();
            ShrineVfxDriver d=D;
            if(ShrineDismantleVisibility.HandShockwave)
            {
                d.Flash(at,heavy?.36f:.14f,heavy?.09f:.06f,new Color(1f,1f,1f,.8f));
                d.AddRing(at,forward,.04f,heavy?1.3f:.3f,heavy?.05f:.016f,heavy?.24f:.13f,new Color(1f,1f,1f,.55f),0f);
            }
            int n=heavy?8:2;
            for(int i=0;i<n;i++)
            {
                Vector3 v=(forward+UnityEngine.Random.insideUnitSphere*.18f).normalized*UnityEngine.Random.Range(9f,15f);
                d.AddStreak(at,v,UnityEngine.Random.Range(.25f,.5f),heavy?.01f:.006f,UnityEngine.Random.Range(.1f,.18f),1f,0f,Spark,0f);
            }
        }

        private static int flightTick;
        /// <summary>High VFX: after-images and shed sparks behind a visible flying slash (once per move step).</summary>
        internal static void Flight(Vector3 from,Vector3 to,Vector3 axis,float length,bool heavy)
        {
            if(!IsHigh || axis.sqrMagnitude<.01f)return;
            axis.Normalize();
            ShrineVfxDriver d=D;
            // R46: the karate after-image on every flying Dismantle, and stronger (Visuals > Slash After-images).
            if(ShrineDismantleVisibility.AfterImages)
            {
                d.AddLine(to-axis*length*.5f,to+axis*length*.5f,heavy?.03f:.022f,heavy?.16f:.14f,
                    new Color(0f,0f,0f,.55f),true,0f);
                Vector3 trail=from-to;
                if(trail.sqrMagnitude>1e-4f)
                    d.AddLine(from-axis*length*.47f,from+axis*length*.47f,heavy?.022f:.016f,heavy?.22f:.18f,
                        new Color(0f,0f,0f,.3f),true,.03f);
            }
            if((++flightTick&(heavy?1:3))!=0)return;
            Vector3 back=from-to;
            Vector3 v=(back.sqrMagnitude>1e-4f?back.normalized*2f:Vector3.zero)+UnityEngine.Random.insideUnitSphere*1.4f;
            d.AddStreak(to+axis*UnityEngine.Random.Range(-.5f,.5f)*length,v,.07f,.006f,.22f,1.5f,1f,Spark,0f);
        }

        // ---- Karate hand sign ------------------------------------------------------------------------
        private static float nextSignTick;
        /// <summary>Every tier: the sign charging (hand held still). progress 0..1.</summary>
        internal static void SignCharge(Vector3 at,Vector3 facing,float progress,RagdollHand hand)
        {
            progress=Mathf.Clamp01(progress);
            ShrineVfxDriver d=D;
            Vector3 n=facing.sqrMagnitude>.01f?facing.normalized:ViewNormal(at,Vector3.up);
            // R33: no rings round the hand while it forms; the pose and the rumble show the charge.
            if(Time.unscaledTime>=nextSignTick)
            {
                nextSignTick=Time.unscaledTime+.12f;
                Haptic(hand,.05f+.25f*progress);
                if(IsHigh)
                    for(int i=0;i<2;i++)
                    {
                        Vector3 from=at+UnityEngine.Random.onUnitSphere*.28f;
                        d.AddStreak(from,(at-from)*3.2f,.05f,.004f,.25f,0f,0f,Spark,0f);
                    }
            }
        }
        /// <summary>Every tier: the formed sign held, waiting to be released (a steady ring at the pinch).</summary>
        internal static void SignArmed(Vector3 at,Vector3 facing)
        {
            ShrineVfxDriver d=D;
            Vector3 n=facing.sqrMagnitude>.01f?facing.normalized:ViewNormal(at,Vector3.up);
            if(IsHigh && UnityEngine.Random.value<.15f)
                d.AddStreak(at+UnityEngine.Random.onUnitSphere*.06f,UnityEngine.Random.onUnitSphere*.8f,.03f,.003f,.2f,1f,0f,Spark,0f);
        }
        /// <summary>Every tier: the sign has formed and is ready to fire.</summary>
        internal static void SignFormed(Vector3 at,RagdollHand hand)
        {
            Haptic(hand,1f);
            ShrineVfxDriver d=D;
            Vector3 view=ViewNormal(at,Vector3.up);
            if(IsImpact)Sound("impact-thump.wav",at,.45f);
            if(IsHigh){d.Flash(at,.3f,.08f,White);d.Sparks(at,view,Vector3.up,8,1.5f,4f,Spark);}
        }
        /// <summary>The 25m hand-sign slash leaving.</summary>
        internal static void SignLaunch(Vector3 at,Vector3 forward,Vector3 axis,RagdollHand hand)
        {
            Caster(hand);
            Haptic(hand,1f);
            int tier=Tier;
            if(tier==Regular)return;
            BothHands(.6f);
            Sound("impact-thump.wav",at,.9f);
            if(tier<High)return;
            ShrineVfxDriver d=D;
            if(ShrineDismantleVisibility.HandShockwave)
            {
                d.Flash(at,1.2f,.12f,new Color(1f,1f,1f,.85f));
                d.AddRing(at,forward,.2f,4.5f,.08f,.35f,new Color(1f,1f,1f,.6f),0f);
                d.AddRing(at,forward,.3f,6f,.12f,.45f,new Color(0f,0f,0f,.45f),.04f);
            }
            for(int i=0;i<16;i++)
            {
                Vector3 side=axis*UnityEngine.Random.Range(-3f,3f);   // R46: the sign is half the size
                d.AddStreak(at+side,forward*UnityEngine.Random.Range(14f,22f)+UnityEngine.Random.insideUnitSphere*2f,
                    UnityEngine.Random.Range(.4f,.9f),.012f,UnityEngine.Random.Range(.15f,.28f),.6f,0f,Spark,0f);
            }
        }

        private static float nextSignTrail;
        /// <summary>High VFX: ghost lines and a spray of sparks behind the flying hand-sign slash.</summary>
        internal static void SignTrail(Vector3 at,Vector3 axis,float width,Vector3 forward)
        {
            if(!IsHigh || Time.unscaledTime<nextSignTrail)return;
            nextSignTrail=Time.unscaledTime+.03f;
            ShrineVfxDriver d=D;
            if(ShrineDismantleVisibility.AfterImages)d.AddLine(at-axis*width*.5f,at+axis*width*.5f,.09f,.2f,new Color(0f,0f,0f,.5f),true,0f);
            for(int i=0;i<3;i++)
                d.AddStreak(at+axis*UnityEngine.Random.Range(-.5f,.5f)*width,-forward*UnityEngine.Random.Range(2f,5f)+
                    UnityEngine.Random.insideUnitSphere*1.5f,.12f,.008f,.3f,1.2f,1f,Spark,0f);
        }

        // ---- World Cutting Slash (R46) --------------------------------------------------------------------
        /// <summary>The cut line a charged sign will take: along the flat of the hand (or level).</summary>
        private static Vector3 AimLine(RagdollHand hand)
        {
            Camera cam=Camera.main;
            Vector3 f=cam?cam.transform.forward:Vector3.forward;
            Vector3 a=Vector3.zero;
            if(ShrineAppearanceSettings.AimHandSign && hand)a=Vector3.ProjectOnPlane(Vector3.Cross(hand.PalmDir,f),f);
            if(a.sqrMagnitude<.04f)a=Vector3.Cross(Vector3.up,f);
            return a.sqrMagnitude>1e-4f?a.normalized:Vector3.right;
        }
        private static void Crack(ShrineVfxDriver d,Vector3 from,Vector3 dir,float length,float width,float life,float delay)
        {
            // A jagged three-segment crack: space itself splitting.
            Vector3 side=Vector3.Cross(dir,ViewNormal(from,Vector3.up));
            if(side.sqrMagnitude<1e-4f)side=Vector3.up;
            side.Normalize();
            Vector3 p=from;
            for(int i=0;i<3;i++)
            {
                Vector3 q=p+dir*(length/3f)+side*UnityEngine.Random.Range(-.35f,.35f)*(length/3f);
                d.AddLine(p,q,width*(1f-.25f*i),life,new Color(0f,0f,0f,.95f),true,delay+i*.015f);
                p=q;
            }
        }
        /// <summary>Every tier: the second charge (2.5s to 5s). over 0..1; ready once 5s is reached.</summary>
        private static float nextWorldTick;
        internal static void WorldCharge(Vector3 at,RagdollHand hand,float over,bool ready)
        {
            ShrineVfxDriver d=D;
            if(ready)
            {
                // The cut it will make, flickering through the hand.
                Vector3 line=AimLine(hand);
                float len=.35f+UnityEngine.Random.value*.2f;
                d.AddLine(at-line*len,at+line*len,.004f,.05f,new Color(1f,1f,1f,.95f),false,0f);
            }
            if(Time.unscaledTime<nextWorldTick)return;
            nextWorldTick=Time.unscaledTime+Mathf.Lerp(.09f,.03f,over);
            int n=IsHigh?1+Mathf.RoundToInt(3f*over):1;
            for(int i=0;i<n;i++)
            {
                Vector3 dir=UnityEngine.Random.onUnitSphere;
                float r=.05f+.22f*over;
                Crack(d,at+dir*UnityEngine.Random.Range(.02f,r),UnityEngine.Random.onUnitSphere,.06f+.18f*over,.006f+.006f*over,.12f,0f);
            }
            if(IsHigh && UnityEngine.Random.value<.5f)
                d.AddStreak(at+UnityEngine.Random.onUnitSphere*.1f,UnityEngine.Random.onUnitSphere*Mathf.Lerp(1f,4f,over),.08f,.004f,.18f,1f,0f,Spark,0f);
        }
        /// <summary>The three chant beats: Scale of the Dragon, Recoil, Twin Meteors.</summary>
        internal static void WorldChant(Vector3 at,RagdollHand hand,int beat)
        {
            BothHands(Mathf.Clamp01(.5f+.15f*beat));
            Sound("impact-thump.wav",at,Mathf.Clamp01(.35f+.2f*beat));
            if(!IsImpact)return;
            ShrineVfxDriver d=D;
            Vector3 view=ViewNormal(at,Vector3.up);
            d.AddRing(at,view,.02f,.2f+.15f*beat,.02f+.008f*beat,.35f,new Color(0f,0f,0f,.75f),0f);
            if(IsHigh){d.Flash(at,.12f+.06f*beat,.06f,White);d.Sparks(at,view,Vector3.up,4+4*beat,1f,3f+beat,Spark);}
            Debug.Log("[SHRINE] World Cutting Slash chant "+beat+"/3: "+(beat==1?"Scale of the Dragon":beat==2?"Recoil":"Twin Meteors"));
        }
        internal static void WorldReady(Vector3 at,RagdollHand hand)
        {
            BothHands(1f);
            Sound("impact-thump.wav",at,1f);
            ShrineVfxDriver d=D;
            Vector3 view=ViewNormal(at,Vector3.up);
            d.AddRing(at,view,.05f,.6f,.04f,.4f,new Color(1f,1f,1f,.8f),0f);
            d.AddRing(at,view,.08f,.9f,.06f,.5f,new Color(0f,0f,0f,.7f),.05f);
            for(int i=0;i<8;i++)Crack(d,at,UnityEngine.Random.onUnitSphere,.35f,.01f,.3f,0f);
        }
        /// <summary>The release: no blast, no flight - the world goes quiet for an instant.</summary>
        internal static void WorldRelease(Vector3 at,Vector3 forward,Vector3 axis,RagdollHand hand)
        {
            Caster(hand);
            Haptic(hand,.15f);
            Sound("light-slash.wav",at,.35f);
        }
        /// <summary>The split (0.2s later): the sound of everything being cut at once.</summary>
        internal static void WorldSplit(Vector3 origin,Vector3 forward,Vector3 axis,Vector3 normal,float range,float halfAngle,RagdollHand hand)
        {
            BothHands(1f);
            Vector3 front=origin+forward*3f;
            Sound("heavy-slash.wav",front,1f);
            Sound("slash-heavy-low.wav",front,1f);
            Sound("nuke-bomb.wav",origin+forward*20f,.5f);
            Sound("impact-thump.wav",front,1f);
            if(!IsImpact)return;
            ShrineVfxDriver d=D;
            // A pressure wave running out along the cut plane itself.
            d.AddRing(origin+forward*2f,normal,.5f,range*.5f,.35f,.9f,new Color(1f,1f,1f,.55f),0f);
            d.AddRing(origin+forward*2f,normal,.5f,range*.35f,.6f,1.1f,new Color(0f,0f,0f,.45f),.06f);
            if(!IsHigh)return;
            d.Flash(origin+forward*2.5f,3f,.07f,new Color(1f,1f,1f,.35f));
            for(int i=0;i<40;i++)
            {
                float a=UnityEngine.Random.Range(-halfAngle,halfAngle)*Mathf.Deg2Rad;
                Vector3 dir=forward*Mathf.Cos(a)+axis*Mathf.Sin(a);
                Vector3 p=origin+dir*UnityEngine.Random.Range(3f,35f);
                d.AddStreak(p,dir*UnityEngine.Random.Range(25f,45f)+normal*UnityEngine.Random.Range(-1.5f,1.5f),UnityEngine.Random.Range(.8f,1.6f),.01f,UnityEngine.Random.Range(.15f,.3f),.4f,0f,Spark,0f);
            }
        }
        /// <summary>Where the cut crosses a surface.</summary>
        internal static void WorldScar(Vector3 p,Vector3 n,Vector3 line,float span)
        {
            int tier=Tier;
            if(tier==Regular)return;
            ShrineVfxDriver d=D;
            d.Dust(p,n,line,span,tier>=High?10:4);
            d.Chips(p,n,tier>=High?6:3);
            if(tier>=High)d.Sparks(p,n,line,5,2f,7f,new Color(1f,.9f,.72f,1f));
        }
        /// <summary>A creature cut by it.</summary>
        internal static void WorldHit(Vector3 p,Vector3 outward,Vector3 line)
        {
            int tier=Tier;
            if(tier==Regular)return;
            ShrineVfxDriver d=D;
            d.ImpactFrame(p,ViewNormal(p,outward),1.2f,10,.18f);
            if(tier>=High)d.BloodMist(p,outward,14);
        }
        private static float nextWorldCrack;
        /// <summary>Cracks running off the torn line through the air for a moment.</summary>
        internal static void WorldCracks(List<Vector3> at,Vector3 normal,float since)
        {
            if(Time.unscaledTime<nextWorldCrack)return;
            nextWorldCrack=Time.unscaledTime+.04f;
            ShrineVfxDriver d=D;
            int n=IsHigh?4:2;
            for(int i=0;i<n;i++)
            {
                Vector3 p=at[UnityEngine.Random.Range(0,at.Count)];
                float dist=Vector3.Distance(p,Eye);
                float s=Mathf.Clamp(dist/12f,.4f,6f)*(1f-since/.6f);
                Vector3 dir=(normal*(UnityEngine.Random.value<.5f?1f:-1f)+UnityEngine.Random.insideUnitSphere*.6f).normalized;
                Crack(d,p,dir,UnityEngine.Random.Range(.4f,1.4f)*s,.02f*s,.25f,0f);
            }
        }

        // ---- Strong Cleave (R46) ----------------------------------------------------------------------------
        private static float nextStrongCleaveTick;
        /// <summary>Holding someone for the Strong Cleave: grow 0..1 from 0.5s to 3s.</summary>
        internal static void StrongCleaveCharge(Vector3 at,RagdollHand hand,float grow,bool ready)
        {
            if(!IsImpact || Time.unscaledTime<nextStrongCleaveTick)return;
            nextStrongCleaveTick=Time.unscaledTime+Mathf.Lerp(.12f,.04f,grow);
            ShrineVfxDriver d=D;
            if(IsHigh)
                for(int i=0;i<1+Mathf.RoundToInt(2f*grow);i++)
                {
                    Vector3 from=at+UnityEngine.Random.onUnitSphere*(.08f+.12f*grow);
                    d.AddStreak(from,(at-from)*Mathf.Lerp(2f,6f,grow),.05f,.004f,.18f,0f,0f,Spark,0f);
                }
            if(ready)d.ImmediateRing(at,ViewNormal(at,Vector3.up),.07f+.01f*Mathf.Sin(Time.unscaledTime*40f),.008f,new Color(0f,0f,0f,.85f));
        }
        internal static void StrongCleaveReady(Vector3 at,RagdollHand hand)
        {
            Haptic(hand,1f);
            Sound("impact-thump.wav",at,.6f);
            if(!IsImpact)return;
            ShrineVfxDriver d=D;
            Vector3 view=ViewNormal(at,Vector3.up);
            d.AddRing(at,view,.03f,.35f,.025f,.3f,new Color(0f,0f,0f,.8f),0f);
            if(IsHigh)d.Flash(at,.15f,.06f,White);
        }
        internal static void StrongCleaveFire(Vector3 at,Vector3 travel,Vector3 line,RagdollHand hand)
        {
            Caster(hand);
            BothHands(1f);
            Sound("heavy-slash.wav",at,1f);
            Sound("impact-thump.wav",at,1f);
            if(!IsImpact)return;
            ShrineVfxDriver d=D;
            d.ImpactFrame(at,ViewNormal(at,travel),1.6f,12,.2f);
            if(IsHigh && ShrineDismantleVisibility.HandShockwave)
            {
                d.Flash(at,.8f,.1f,new Color(1f,1f,1f,.8f));
                d.AddRing(at,travel,.2f,3.5f,.08f,.35f,new Color(1f,1f,1f,.6f),0f);
            }
        }

        // ---- Spiderweb -------------------------------------------------------------------------------
        /// <summary>The web completing (turning black): a ground shockwave across the whole web.</summary>
        internal static void WebFire(Vector3 centre,float radius)
        {
            int tier=Tier;
            if(tier==Regular)return;
            BothHands(tier>=High?.85f:.7f);
            Sound("impact-thump.wav",centre,1f);
            ShrineVfxDriver d=D;
            Vector3 c=centre+Vector3.up*.03f;
            d.AddRing(c,Vector3.up,.3f,radius*1.05f,.22f,.5f,new Color(0f,0f,0f,.6f),0f);
            int dust=tier>=High?36:12;
            for(int i=0;i<dust;i++)
            {
                float a=UnityEngine.Random.value*Mathf.PI*2f,r=radius*Mathf.Sqrt(UnityEngine.Random.value);
                Vector3 at=centre+new Vector3(Mathf.Cos(a),0f,Mathf.Sin(a))*r;
                d.AddPuff(at,Vector3.up*UnityEngine.Random.Range(.4f,1.2f)+UnityEngine.Random.insideUnitSphere*.4f,
                    UnityEngine.Random.Range(.15f,.3f),UnityEngine.Random.Range(.6f,1.2f),UnityEngine.Random.Range(.8f,1.4f),
                    1.6f,-.2f,new Color(.47f,.43f,.38f,.4f),r/Mathf.Max(1f,radius)*.25f);
            }
            if(tier<High)return;
            d.AddRing(c,Vector3.up,.2f,radius*1.12f,.08f,.42f,new Color(1f,1f,1f,.7f),.05f);
            d.Flash(centre+Vector3.up*.2f,1.4f,.12f,new Color(1f,1f,1f,.75f));
            for(int i=0;i<24;i++)
            {
                float a=UnityEngine.Random.value*Mathf.PI*2f,r=radius*UnityEngine.Random.Range(.15f,1f);
                Vector3 at=centre+new Vector3(Mathf.Cos(a),0f,Mathf.Sin(a))*r;
                d.AddStreak(at,(Vector3.up*UnityEngine.Random.Range(3f,6f)+UnityEngine.Random.insideUnitSphere*1.5f),
                    .07f,.025f,UnityEngine.Random.Range(.6f,1f),.4f,9.8f,new Color(.18f,.16f,.14f,.95f),r/Mathf.Max(1f,radius)*.25f);
            }
        }
        /// <summary>High VFX: a spark at a web thread's drawing tip while the web charges.</summary>
        internal static void WebTip(Vector3 tip)
        {
            if(!IsHigh || UnityEngine.Random.value>.35f)return;
            D.AddStreak(tip+Vector3.up*.02f,Vector3.up*UnityEngine.Random.Range(.6f,1.4f)+UnityEngine.Random.insideUnitSphere*.6f,
                .06f,.005f,.25f,1f,3f,Spark,0f);
        }
        /// <summary>High VFX: a scissor snipping (Cleave preview, scissor web, Yuji Cleave).</summary>
        internal static void Snip(Vector3 at,Vector3 n)
        {
            if(!IsHigh || UnityEngine.Random.value>.5f)return;
            Vector3 v=(n.sqrMagnitude>.01f?n.normalized:Vector3.up)*1.2f+UnityEngine.Random.insideUnitSphere*.8f;
            D.AddStreak(at,v,.04f,.004f,.18f,2f,2f,Spark,0f);
        }

        // ---- Furnace -------------------------------------------------------------------------------
        internal static void FireLaunch(Vector3 at,Vector3 forward)
        {
            int tier=Tier;
            if(tier==Regular)return;
            BothHands(tier>=High?.9f:.75f);
            if(tier<High)return;
            ShrineVfxDriver d=D;
            if(forward.sqrMagnitude<.01f)return;
            forward.Normalize();
            if(ShrineDismantleVisibility.HandShockwave)
            {
                d.Flash(at,.55f,.1f,new Color(1f,.6f,.2f,.85f));
                d.AddRing(at,forward,.05f,.9f,.04f,.22f,new Color(1f,.55f,.15f,.6f),0f);
            }
            for(int i=0;i<8;i++)
                d.AddStreak(at,(-forward+UnityEngine.Random.insideUnitSphere*.6f)*UnityEngine.Random.Range(2f,4f),
                    .06f,.006f,.4f,1.5f,-1f,Ember,0f);
        }
        /// <summary>The Furnace arrow striking (a body or the world).</summary>
        internal static void FireBurst(Vector3 at,Vector3 forward)
        {
            int tier=Tier;
            if(tier==Regular)return;
            ShrineVfxDriver d=D;
            Vector3 view=ViewNormal(at,-forward);
            d.Flash(at,tier>=High?1.6f:1.1f,.12f,new Color(1f,.58f,.16f,.9f));
            d.AddRing(at,view,.1f,tier>=High?3.5f:2.6f,.12f,.35f,new Color(1f,.5f,.12f,.6f),0f);
            int embers=tier>=High?34:12;
            for(int i=0;i<embers;i++)
                d.AddStreak(at,UnityEngine.Random.onUnitSphere*UnityEngine.Random.Range(4f,9f),.08f,.008f,
                    UnityEngine.Random.Range(.5f,.9f),1.8f,-1.5f,Ember,0f);
            if(tier>=High)
            {
                d.AddRing(at,Vector3.up,.2f,4.5f,.25f,.6f,new Color(.15f,.12f,.1f,.45f),.06f);
                for(int i=0;i<10;i++)
                    d.AddPuff(at+UnityEngine.Random.insideUnitSphere*.4f,Vector3.up*UnityEngine.Random.Range(.6f,1.4f)+UnityEngine.Random.insideUnitSphere*.5f,
                        .3f,1.2f,UnityEngine.Random.Range(1f,1.6f),1.2f,-.3f,new Color(.16f,.14f,.13f,.45f),.05f);
            }
            RagdollHand h=RecentCaster();
            if(h)Haptic(h,.5f);
            Sound("impact-thump.wav",at,1f);
        }

        // ---- Combined Shrine -------------------------------------------------------------------------
        /// <summary>Every tier: the hand switched between Dismantle and Cleave.</summary>
        internal static void Swap(RagdollHand hand,bool toCleave)
        {
            Haptic(hand,.45f);
            if(!hand)return;
            Vector3 palm=ShrineDomainShared.Palm(hand);
            Vector3 n=hand.PalmDir.sqrMagnitude>.01f?hand.PalmDir.normalized:ViewNormal(palm,Vector3.up);
            ShrineVfxDriver d=D;
            // Cleave: a white ring; Dismantle: a black one.
            d.AddRing(palm,n,.03f,.17f,.012f,.22f,toCleave?new Color(1f,1f,1f,.85f):new Color(0f,0f,0f,.85f),0f);
            d.AddRing(palm,n,.03f,.13f,.005f,.18f,toCleave?new Color(0f,0f,0f,.6f):new Color(1f,1f,1f,.6f),.02f);
            if(IsHigh)d.Sparks(palm,n,hand.PointDir,6,1f,2.5f,Spark);
        }
    }

    /// <summary>The single renderer behind ShrineVfx. Lives across levels; costs nothing while idle.</summary>
    internal sealed class ShrineVfxDriver : MonoBehaviour
    {
        private struct Puff{public Vector3 p,v;public float size,grow,life,age,drag,gravity;public Color color;}
        private struct Streak{public Vector3 p,v;public float length,width,life,age,drag,gravity;public Color color;}
        private struct Ring{public Vector3 c,n;public float r0,r1,width,life,age;public Color color;}
        private struct Line{public Vector3 a,b;public float width,life,age;public Color color;public bool ink;}
        private const int MaxPuffs=420,MaxStreaks=480,MaxRings=64,MaxLines=360,RingSegments=28;
        private readonly List<Puff> puffs=new List<Puff>(128);
        private readonly List<Streak> streaks=new List<Streak>(128);
        private readonly List<Ring> rings=new List<Ring>(32);
        private readonly List<Line> lines=new List<Line>(128);
        private readonly List<Ring> immediateRings=new List<Ring>(8);

        private Mesh softMesh,hardMesh;
        private Material softMat,hardMat;
        private readonly List<Vector3> sv=new List<Vector3>(2048),hv=new List<Vector3>(4096);
        private readonly List<Color> sc=new List<Color>(2048),hc=new List<Color>(4096);
        private readonly List<Vector2> su=new List<Vector2>(2048);
        private readonly List<int> st=new List<int>(3072),ht=new List<int>(6144);

        private void OnEnable()
        {
            CleaveHitBus.StrongQueued-=ShrineVfx.OnStrong;
            CleaveHitBus.StrongQueued+=ShrineVfx.OnStrong;
        }
        private void OnDisable(){CleaveHitBus.StrongQueued-=ShrineVfx.OnStrong;}
        private void OnDestroy()
        {
            CleaveHitBus.StrongQueued-=ShrineVfx.OnStrong;
            if(softMesh)Destroy(softMesh);if(hardMesh)Destroy(hardMesh);
            if(softMat)Destroy(softMat);if(hardMat)Destroy(hardMat);
        }

        // ---- emitters ----
        internal void AddPuff(Vector3 p,Vector3 v,float size,float grow,float life,float drag,float gravity,Color c,float delay)
        {
            if(puffs.Count>=MaxPuffs || life<=0f)return;
            puffs.Add(new Puff{p=p,v=v,size=size,grow=grow,life=life,age=-Mathf.Max(0f,delay),drag=drag,gravity=gravity,color=c});
        }
        internal void Flash(Vector3 p,float size,float life,Color c){AddPuff(p,Vector3.zero,size*.5f,size*1.5f,life,0f,0f,c,0f);}
        internal void AddStreak(Vector3 p,Vector3 v,float length,float width,float life,float drag,float gravity,Color c,float delay)
        {
            if(streaks.Count>=MaxStreaks || life<=0f)return;
            streaks.Add(new Streak{p=p,v=v,length=length,width=width,life=life,age=-Mathf.Max(0f,delay),drag=drag,gravity=gravity,color=c});
        }
        internal void AddRing(Vector3 c,Vector3 n,float r0,float r1,float width,float life,Color col,float delay)
        {
            if(rings.Count>=MaxRings || life<=0f || n.sqrMagnitude<1e-4f)return;
            rings.Add(new Ring{c=c,n=n.normalized,r0=r0,r1=r1,width=width,life=life,age=-Mathf.Max(0f,delay),color=col});
        }
        internal void ImmediateRing(Vector3 c,Vector3 n,float r,float width,Color col)
        {
            if(immediateRings.Count>=16 || n.sqrMagnitude<1e-4f)return;
            immediateRings.Add(new Ring{c=c,n=n.normalized,r0=r,r1=r,width=width,life=1f,age=0f,color=col});
        }
        internal void AddLine(Vector3 a,Vector3 b,float width,float life,Color col,bool ink,float delay)
        {
            if(lines.Count>=MaxLines || life<=0f)return;
            lines.Add(new Line{a=a,b=b,width=width,life=life,age=-Mathf.Max(0f,delay),color=col,ink=ink});
        }

        // ---- composites ----
        /// <summary>Anime impact frame: ink spikes bursting out of the hit, facing the viewer.</summary>
        internal void ImpactFrame(Vector3 p,Vector3 view,float size,int spikes,float life)
        {
            Vector3 u=Vector3.Cross(view,Vector3.up);
            if(u.sqrMagnitude<1e-4f)u=Vector3.Cross(view,Vector3.right);
            u.Normalize();
            Vector3 w=Vector3.Cross(view,u).normalized;
            float offset=UnityEngine.Random.value*Mathf.PI*2f;
            for(int k=0;k<spikes;k++)
            {
                float a=offset+(k+UnityEngine.Random.Range(-.3f,.3f))*Mathf.PI*2f/spikes;
                Vector3 dir=u*Mathf.Cos(a)+w*Mathf.Sin(a);
                float r0=size*UnityEngine.Random.Range(.12f,.25f),r1=r0+size*UnityEngine.Random.Range(.45f,1f);
                AddLine(p+dir*r0,p+dir*r1,size*UnityEngine.Random.Range(.018f,.034f),life,new Color(0f,0f,0f,.95f),true,0f);
            }
        }
        internal void Sparks(Vector3 p,Vector3 n,Vector3 line,int count,float vmin,float vmax,Color c)
        {
            for(int i=0;i<count;i++)
            {
                Vector3 dir=line*UnityEngine.Random.Range(-1f,1f)+n*UnityEngine.Random.Range(.2f,1f)+UnityEngine.Random.insideUnitSphere*.5f;
                if(dir.sqrMagnitude<1e-4f)dir=n;
                AddStreak(p,dir.normalized*UnityEngine.Random.Range(vmin,vmax),UnityEngine.Random.Range(.06f,.16f),.007f,
                    UnityEngine.Random.Range(.22f,.42f),2.5f,5f,c,0f);
            }
        }
        internal void BloodMist(Vector3 p,Vector3 n,int count)
        {
            for(int i=0;i<count;i++)
                AddPuff(p+UnityEngine.Random.insideUnitSphere*.03f,n*UnityEngine.Random.Range(.3f,1.1f)+UnityEngine.Random.insideUnitSphere*.6f,
                    UnityEngine.Random.Range(.04f,.08f),UnityEngine.Random.Range(.15f,.3f),UnityEngine.Random.Range(.35f,.6f),
                    3f,1.2f,new Color(.42f,.02f,.02f,.55f),0f);
        }
        /// <summary>Extra short cuts scattered round the main one (Sukuna's multiple slashes).</summary>
        internal void Fractures(Vector3 p,Vector3 n,Vector3 line,float size,int count)
        {
            for(int i=0;i<count;i++)
            {
                Vector3 dir=Quaternion.AngleAxis(UnityEngine.Random.Range(-40f,40f),n)*line;
                Vector3 at=p+line*UnityEngine.Random.Range(-.5f,.5f)*size+UnityEngine.Random.insideUnitSphere*.04f+n*.01f;
                float len=size*UnityEngine.Random.Range(.25f,.55f);
                AddLine(at-dir*len*.5f,at+dir*len*.5f,size*.02f,.3f,new Color(0f,0f,0f,.95f),true,UnityEngine.Random.Range(0f,.06f));
            }
        }
        internal void Dust(Vector3 p,Vector3 n,Vector3 axis,float length,int count)
        {
            for(int i=0;i<count;i++)
            {
                Vector3 at=p+axis*UnityEngine.Random.Range(-.5f,.5f)*length;
                AddPuff(at,n*UnityEngine.Random.Range(.3f,.9f)+UnityEngine.Random.insideUnitSphere*.35f,
                    UnityEngine.Random.Range(.08f,.16f),UnityEngine.Random.Range(.35f,.7f),UnityEngine.Random.Range(.6f,1.1f),
                    2.2f,-.15f,new Color(.48f,.44f,.39f,.42f),0f);
            }
        }
        internal void Chips(Vector3 p,Vector3 n,int count)
        {
            for(int i=0;i<count;i++)
            {
                Vector3 v=(n*UnityEngine.Random.Range(.6f,1.2f)+UnityEngine.Random.insideUnitSphere*.7f);
                if(v.sqrMagnitude<1e-4f)v=n;
                AddStreak(p,v.normalized*UnityEngine.Random.Range(2.5f,5.5f),.05f,.02f,UnityEngine.Random.Range(.4f,.8f),.6f,9.8f,
                    new Color(.2f,.18f,.16f,.95f),0f);
            }
        }

        // ---- simulation and drawing ----
        private void LateUpdate()
        {
            float dt=Mathf.Clamp(ShrineFocusTime.Delta,0f,.05f);
            Step(dt);
            Camera cam=Camera.main;
            if(!cam){immediateRings.Clear();return;}
            Vector3 eye=cam.transform.position,right=cam.transform.right,up=cam.transform.up;
            BuildSoft(right,up);
            BuildHard(eye);
            immediateRings.Clear();
        }

        private void Step(float dt)
        {
            for(int i=puffs.Count-1;i>=0;i--)
            {
                Puff q=puffs[i];q.age+=dt;
                if(q.age>=q.life){Remove(puffs,i);continue;}
                if(q.age>0f)
                {
                    q.v*=Mathf.Max(0f,1f-q.drag*dt);q.v+=Vector3.down*q.gravity*dt;q.p+=q.v*dt;
                }
                puffs[i]=q;
            }
            for(int i=streaks.Count-1;i>=0;i--)
            {
                Streak q=streaks[i];q.age+=dt;
                if(q.age>=q.life){Remove(streaks,i);continue;}
                if(q.age>0f)
                {
                    q.v*=Mathf.Max(0f,1f-q.drag*dt);q.v+=Vector3.down*q.gravity*dt;q.p+=q.v*dt;
                }
                streaks[i]=q;
            }
            for(int i=rings.Count-1;i>=0;i--)
            {
                Ring q=rings[i];q.age+=dt;
                if(q.age>=q.life){Remove(rings,i);continue;}
                rings[i]=q;
            }
            for(int i=lines.Count-1;i>=0;i--)
            {
                Line q=lines[i];q.age+=dt;
                if(q.age>=q.life){Remove(lines,i);continue;}
                lines[i]=q;
            }
        }
        private static void Remove<T>(List<T> list,int i)
        {
            int last=list.Count-1;
            if(i!=last)list[i]=list[last];
            list.RemoveAt(last);
        }

        private bool Materials()
        {
            if(softMat && hardMat)return true;
            Shader shader=Shader.Find("Sprites/Default");
            if(!shader || !shader.isSupported)return false;
            if(!softMat){softMat=new Material(shader){name="SHRINE VFX soft",renderQueue=3105};softMat.mainTexture=ShrineDomainShared.Radial;}
            if(!hardMat){hardMat=new Material(shader){name="SHRINE VFX ink",renderQueue=3110};hardMat.mainTexture=Texture2D.whiteTexture;}
            return softMat && hardMat;
        }

        private void BuildSoft(Vector3 right,Vector3 up)
        {
            sv.Clear();sc.Clear();su.Clear();st.Clear();
            for(int i=0;i<puffs.Count;i++)
            {
                Puff q=puffs[i];
                if(q.age<0f)continue;
                float t=q.age/q.life;
                float alpha=q.color.a*Mathf.Clamp01(q.age/.012f)*Mathf.Pow(1f-t,1.4f);
                if(alpha<.003f)continue;
                float s=(q.size+q.grow*t)*.5f;
                Color c=q.color;c.a=alpha;
                Vector3 r=right*s,u=up*s;
                int b=sv.Count;
                sv.Add(q.p-r-u);sv.Add(q.p+r-u);sv.Add(q.p+r+u);sv.Add(q.p-r+u);
                sc.Add(c);sc.Add(c);sc.Add(c);sc.Add(c);
                su.Add(new Vector2(0f,0f));su.Add(new Vector2(1f,0f));su.Add(new Vector2(1f,1f));su.Add(new Vector2(0f,1f));
                st.Add(b);st.Add(b+1);st.Add(b+2);st.Add(b);st.Add(b+2);st.Add(b+3);
            }
            if(sv.Count==0 || !Materials())return;
            if(!softMesh){softMesh=new Mesh{name="SHRINE VFX soft"};softMesh.MarkDynamic();}
            softMesh.Clear(false);
            softMesh.indexFormat=sv.Count>65000?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16;
            softMesh.SetVertices(sv);softMesh.SetColors(sc);softMesh.SetUVs(0,su);softMesh.SetTriangles(st,0,true);
            Graphics.DrawMesh(softMesh,Matrix4x4.identity,softMat,0);
        }

        private void BuildHard(Vector3 eye)
        {
            hv.Clear();hc.Clear();ht.Clear();
            for(int i=0;i<streaks.Count;i++)
            {
                Streak q=streaks[i];
                if(q.age<0f)continue;
                float t=q.age/q.life;
                Color c=q.color;c.a*=1f-t;
                if(c.a<.003f)continue;
                Vector3 dir=q.v.sqrMagnitude>1e-4f?q.v.normalized:Vector3.up;
                Quad(q.p,q.p-dir*q.length,q.width,c,eye);
            }
            for(int i=0;i<rings.Count;i++)
            {
                Ring q=rings[i];
                if(q.age<0f)continue;
                float t=q.age/q.life;
                float e=1f-(1f-t)*(1f-t)*(1f-t);
                Color c=q.color;c.a*=Mathf.Pow(1f-t,1.5f);
                if(c.a<.003f)continue;
                RingStrip(q.c,q.n,Mathf.Lerp(q.r0,q.r1,e),q.width*(1f-.6f*t),c);
            }
            for(int i=0;i<immediateRings.Count;i++)
            {
                Ring q=immediateRings[i];
                RingStrip(q.c,q.n,q.r0,q.width,q.color);
            }
            for(int i=0;i<lines.Count;i++)
            {
                Line q=lines[i];
                if(q.age<0f)continue;
                float t=q.age/q.life;
                float env=Mathf.Clamp01(q.age/.02f)*(1f-t)*(1f-t);
                if(env<.003f)continue;
                if(q.ink)
                {
                    Color rim=ShrineDismantleVisibility.Rim(new Color(.95f,.96f,1f,.85f*env*(q.color.a/.95f)));
                    Color core=ShrineDismantleVisibility.Core(new Color(q.color.r,q.color.g,q.color.b,q.color.a*env));
                    Quad(q.a,q.b,q.width*1.9f,rim,eye);
                    Quad(q.a,q.b,q.width,core,eye);
                }
                else
                {
                    Color c=q.color;c.a*=env;
                    Quad(q.a,q.b,q.width,c,eye);
                }
            }
            if(hv.Count==0 || !Materials())return;
            if(!hardMesh){hardMesh=new Mesh{name="SHRINE VFX ink"};hardMesh.MarkDynamic();}
            hardMesh.Clear(false);
            hardMesh.indexFormat=hv.Count>65000?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16;
            hardMesh.SetVertices(hv);hardMesh.SetColors(hc);hardMesh.SetTriangles(ht,0,true);
            Graphics.DrawMesh(hardMesh,Matrix4x4.identity,hardMat,0);
        }

        /// <summary>A flat strip from a to b facing the eye, tapered to points at both ends.</summary>
        private void Quad(Vector3 a,Vector3 b,float w,Color col,Vector3 eye)
        {
            Vector3 dir=b-a;
            if(dir.sqrMagnitude<1e-8f)return;
            Vector3 side=Vector3.Cross(dir,eye-(a+b)*.5f);
            if(side.sqrMagnitude<1e-10f)return;
            side=side.normalized*w*.5f;
            Vector3 m=(a+b)*.5f;
            int i=hv.Count;
            // a, mid+side, b, mid-side: a lens that reads as a blade stroke.
            hv.Add(a);hv.Add(m+side);hv.Add(b);hv.Add(m-side);
            hc.Add(col);hc.Add(col);hc.Add(col);hc.Add(col);
            ht.Add(i);ht.Add(i+1);ht.Add(i+2);ht.Add(i);ht.Add(i+2);ht.Add(i+3);
        }
        private void RingStrip(Vector3 c,Vector3 n,float r,float w,Color col)
        {
            if(r<=0f || w<=0f)return;
            Vector3 u=Vector3.Cross(n,Vector3.up);
            if(u.sqrMagnitude<1e-4f)u=Vector3.Cross(n,Vector3.right);
            u.Normalize();
            Vector3 v=Vector3.Cross(n,u).normalized;
            float inner=Mathf.Max(0f,r-w*.5f),outer=r+w*.5f;
            int b=hv.Count;
            for(int k=0;k<=RingSegments;k++)
            {
                float a=k*Mathf.PI*2f/RingSegments;
                Vector3 d=u*Mathf.Cos(a)+v*Mathf.Sin(a);
                hv.Add(c+d*inner);hv.Add(c+d*outer);
                hc.Add(col);hc.Add(col);
                if(k>0)
                {
                    int j=b+(k-1)*2;
                    ht.Add(j);ht.Add(j+2);ht.Add(j+1);
                    ht.Add(j+1);ht.Add(j+2);ht.Add(j+3);
                }
            }
        }
    }
}
