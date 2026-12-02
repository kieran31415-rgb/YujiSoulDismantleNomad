using System;
using System.Collections.Generic;
using CleaveNomad;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; Visuals &gt; Visual Intensity: Regular -&gt; Impact -&gt; High VFX.
    /// R60: everything below is drawn by the textured driver (soft layers, glow, anti-aliased ink - see ShrineVfxDriver).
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
        {get{return ShrineDismantleVisibility.VisualIntensity<=Regular?Regular:High;}}   // R51: no Impact tier (an old saved Impact means High VFX)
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

        /// <summary>A sound with no position: never louder or quieter as you move.</summary>
        private static void Flat(string file,float volume)
        {
            Camera c=Camera.main;
            ShrineSoundBank.PlayAttached(file,ShrineFurnaceSpell.ModRoot,c?c.transform:null,volume);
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
        internal static void OnStrong(CleaveHitInfo hit){OnStrong(hit,false);}
        internal static void OnStrong(CleaveHitInfo hit,bool karate)
        {
            int tier=Tier;
            if(tier==Regular || !hit.Valid || CleaveHitBus.Muted)return;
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
            // R60 (designed in tools/fuga_preview/hit_proto.py): one event, not a pile of parts - a glint laid along
            // the cut, a short flash, a few bold ink strokes (the impact frame), a slice wave running out in the
            // plane of the cut, sparks thrown both ways along it, dark droplets and a little mist, and Sukuna's
            // extra small cuts round the main one.
            Vector3 cutPlane=Vector3.Cross(line,n);
            cutPlane=cutPlane.sqrMagnitude>1e-6f?cutPlane.normalized:view;
            d.AddGlint(p+view*.03f,size*.8f,.09f,new Color(2.2f,2.3f,2.6f,.9f),line);
            d.Flash(p+view*.02f,size*.55f,.06f,new Color(1f,1f,1f,.6f));
            d.ImpactFrame(p,view,size,cleave?5:6,.075f);
            d.AddRing(p,cutPlane,.03f,size*1.5f,.015f*size/.6f,.2f,new Color(1f,1f,1f,.7f),0f);
            d.AddRing(p,cutPlane,.05f,size*1.9f,.03f*size/.6f,.28f,new Color(0f,0f,0f,.35f),.03f);
            // R61b: a Karate that lands (visible flight, no cut drawn on the body) throws no sparks or extra small
            // cuts - with no main cut beside them they showed as stray white bits.
            if(!karate)d.DirectionalSparks(p,n,line,cleave?10:14,3f,9f,Spark);
            if(body){d.BloodSpray(p,n,line,cleave?10:12);d.BloodMist(p,n,cleave?2:3);}
            if(!karate)d.Fractures(p,n,line,size,cleave?3:4,view);
            RagdollHand h=RecentCaster();
            if(h)Haptic(h,tier>=High?.7f:.5f);
        }

        /// <summary>R60 (High VFX): the cut drawn on whatever was hit, as the driver's razor cut (CleaveSlashVisuals sends it
        /// here instead of building its flat cut objects; Simple keeps the original look).</summary>
        internal static void Cut(Vector3 centre,Vector3 along,Vector3 across,float length,float core,float rim,float life,float hold,float wipe,bool sharp)
        {
            D.AddCut(centre,along,across,length,core,rim,life,hold,wipe,sharp,0f);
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
            // R60: a small glint along the cut, three ink strokes, sparks both ways along it, a few droplets.
            d.AddGlint(p+view*.02f,.2f,.07f,new Color(2.2f,2.3f,2.6f,.85f),line);
            d.ImpactFrame(p,view,.26f,3,.06f);
            d.DirectionalSparks(p,n,line,5,2f,6f,Spark);
            if(body){d.BloodSpray(p,n,line,4);d.BloodMist(p,n,1);}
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
        internal static void StrikeSound(Vector3 at){Sound("slash-heavy-low.wav",at,.8f);}   // R49: every tier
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
            // R49: back to the original after-image (karate stronger, the others faint); Visuals > Slash After-images.
            if(ShrineDismantleVisibility.AfterImages)
                d.AddLine(to-axis*length*.5f,to+axis*length*.5f,heavy?.024f:.012f,heavy?.11f:.08f,
                    new Color(0f,0f,0f,.42f),true,0f);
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
            if(ShrineDismantleVisibility.AfterImages)d.AddLine(at-axis*width*.5f,at+axis*width*.5f,.07f,.14f,new Color(0f,0f,0f,.38f),true,0f);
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
            // R47: no effects round the hand - only the big white line (ShrineWorldWarp) and the vibration.
        }
        /// <summary>The three chant beats: Scale of the Dragon, Recoil, Twin Meteors.</summary>
        internal static void WorldChant(Vector3 at,RagdollHand hand,int beat)
        {
            BothHands(Mathf.Clamp01(.5f+.15f*beat));
            Debug.Log("[SHRINE] World Cutting Slash chant "+beat+"/3: "+(beat==1?"Scale of the Dragon":beat==2?"Recoil":"Twin Meteors"));
        }
        internal static void WorldReady(Vector3 at,RagdollHand hand)
        {
            // R51: fully charged - the shaking stops (no pulse).
        }
        /// <summary>The release: no blast, no flight - the world goes quiet for an instant.</summary>
        internal static void WorldRelease(Vector3 at,Vector3 forward,Vector3 axis,RagdollHand hand)
        {
            Caster(hand);
            BothHands(1f);
            Flat("light-slash.wav",.35f);
        }
        /// <summary>The split (0.2s later): the sound of everything being cut at once.</summary>
        internal static void WorldSplit(Vector3 origin,Vector3 forward,Vector3 axis,Vector3 normal,float range,float halfAngle,RagdollHand hand)
        {
            BothHands(1f);
            // R51: flat (2D) - the same loudness wherever you stand.
            Flat("heavy-slash.wav",1f);
            Flat("slash-heavy-low.wav",1f);
            Flat("world-cutting-slash.wav",1f);   // R53: its own sound (was the nuke)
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
            // R53: nothing bursts off a creature it cuts (no ink shards, no blood mist).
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

    /// <summary>
    /// The single renderer behind ShrineVfx. Lives across levels; costs nothing while idle.
    /// R60: drawn the way the Domain Furnace is - soft textured layers instead of flat, hard-edged shapes:
    ///  smoke (rotating, noisy puffs), glow (flashes), soft lines (rings, glows), anti-aliased ink (strokes and razor
    ///  cuts), sparks (motion-stretched streaks) and glints (a four-point star laid along the cut). Bright colours glow
    ///  (brighter than white at a lower alpha, so they add light instead of covering), and no line is ever drawn
    ///  thinner than about 1.6 pixels - it fades instead - so thin cuts no longer crawl or break up in the headset.
    /// Six meshes, six draw calls at most, whatever is on screen. Purely cosmetic.
    /// Designed in the offline preview tools/fuga_preview/hit_proto.py (1:1).
    /// </summary>
    internal sealed class ShrineVfxDriver : MonoBehaviour
    {
        private struct Puff{public Vector3 p,v;public float size,grow,life,age,drag,gravity,rot,spin;public Color color;public bool smoke;}
        private struct Streak{public Vector3 p,v;public float length,width,life,age,drag,gravity;public Color color;}
        private struct Ring{public Vector3 c,n;public float r0,r1,width,life,age;public Color color;}
        private struct Line{public Vector3 a,b;public float width,life,age,grow;public Color color;public bool ink;}
        private struct Cut{public Vector3 c,d,s;public float length,core,rim,life,hold,wipe,age;public bool sharp;}
        private struct Glint{public Vector3 p,axis;public float size,life,age;public Color color;}
        private const int MaxPuffs=420,MaxStreaks=480,MaxRings=64,MaxLines=360,MaxCuts=48,MaxGlints=32;
        private const int RingSegments=48,LensSections=7,CutSections=13;
        // batches, in draw order
        private const int BSmoke=0,BGlow=1,BSoft=2,BInk=3,BSpark=4,BFlare=5,Batches=6;
        private static readonly string[] BatchTexture={"smoke","glow","line",null,"spark","flare"};
        private readonly List<Puff> puffs=new List<Puff>(128);
        private readonly List<Streak> streaks=new List<Streak>(128);
        private readonly List<Ring> rings=new List<Ring>(32);
        private readonly List<Line> lines=new List<Line>(128);
        private readonly List<Cut> cuts=new List<Cut>(16);
        private readonly List<Glint> glints=new List<Glint>(16);
        private readonly List<Ring> immediateRings=new List<Ring>(8);

        private readonly Mesh[] meshes=new Mesh[Batches];
        private readonly Material[] mats=new Material[Batches];
        private readonly List<Vector3>[] bv=new List<Vector3>[Batches];
        private readonly List<Color>[] bc=new List<Color>[Batches];
        private readonly List<Vector2>[] bu=new List<Vector2>[Batches];
        private readonly List<int>[] bt=new List<int>[Batches];
        private Vector3 eye,camRight=Vector3.right,camUp=Vector3.up;
        private float pixel=.0015f;   // the world size of one pixel, one metre away

        private void Awake()
        {
            for(int i=0;i<Batches;i++)
            {
                bv[i]=new List<Vector3>(512);bc[i]=new List<Color>(512);bu[i]=new List<Vector2>(512);bt[i]=new List<int>(768);
            }
        }
        private void OnEnable()
        {
            CleaveHitBus.StrongQueued-=ShrineVfx.OnStrong;
            CleaveHitBus.StrongQueued+=ShrineVfx.OnStrong;
        }
        private void OnDisable(){CleaveHitBus.StrongQueued-=ShrineVfx.OnStrong;}
        private void OnDestroy()
        {
            CleaveHitBus.StrongQueued-=ShrineVfx.OnStrong;
            for(int i=0;i<Batches;i++){if(meshes[i])Destroy(meshes[i]);if(mats[i])Destroy(mats[i]);}
        }

        // ---- emitters ----
        internal void AddPuff(Vector3 p,Vector3 v,float size,float grow,float life,float drag,float gravity,Color c,float delay,bool smoke=true)
        {
            if(puffs.Count>=MaxPuffs || life<=0f)return;
            puffs.Add(new Puff{p=p,v=v,size=size,grow=grow,life=life,age=-Mathf.Max(0f,delay),drag=drag,gravity=gravity,color=c,
                smoke=smoke,rot=UnityEngine.Random.value*6.2832f,spin=UnityEngine.Random.Range(-1.5f,1.5f)});
        }
        internal void Flash(Vector3 p,float size,float life,Color c){AddPuff(p,Vector3.zero,size*.5f,size*1.5f,life,0f,0f,c,0f,false);}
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
        /// <summary>A stroke from a to b. ink: a dark core with a fine light rim (the Slash Colour). grow: seconds it takes
        /// to draw itself out from a (0 = at once).</summary>
        internal void AddLine(Vector3 a,Vector3 b,float width,float life,Color col,bool ink,float delay,float grow=0f)
        {
            if(lines.Count>=MaxLines || life<=0f)return;
            lines.Add(new Line{a=a,b=b,width=width,life=life,age=-Mathf.Max(0f,delay),color=col,ink=ink,grow=grow});
        }
        /// <summary>R60: a razor cut (see DrawCut). along/across: the cut's length and width directions.</summary>
        internal void AddCut(Vector3 c,Vector3 along,Vector3 across,float length,float core,float rim,float life,float hold,float wipe,bool sharp,float delay)
        {
            if(cuts.Count>=MaxCuts || life<=0f || along.sqrMagnitude<1e-6f || across.sqrMagnitude<1e-6f)return;
            cuts.Add(new Cut{c=c,d=along.normalized,s=across.normalized,length=length,core=core,rim=rim,life=life,hold=hold,wipe=wipe,
                sharp=sharp,age=-Mathf.Max(0f,delay)});
        }
        /// <summary>R60: a four-point star glint whose long arm lies along `axis` (as seen on screen).</summary>
        internal void AddGlint(Vector3 p,float size,float life,Color col,Vector3 axis)
        {
            if(glints.Count>=MaxGlints || life<=0f)return;
            glints.Add(new Glint{p=p,size=size,life=life,age=0f,color=col,axis=axis});
        }

        // ---- composites ----
        /// <summary>Anime impact frame: bold ink strokes punching out of the hit, facing the viewer.</summary>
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
                float r0=size*UnityEngine.Random.Range(.22f,.32f),r1=r0+size*UnityEngine.Random.Range(.45f,.9f);
                AddLine(p+dir*r0,p+dir*r1,size*UnityEngine.Random.Range(.026f,.04f),life,new Color(0f,0f,0f,.95f),true,0f,.025f);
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
        /// <summary>R60: sparks thrown both ways along the cut and off the surface (not in every direction).</summary>
        internal void DirectionalSparks(Vector3 p,Vector3 n,Vector3 line,int count,float vmin,float vmax,Color c)
        {
            for(int i=0;i<count;i++)
            {
                float side=(i&1)==0?1f:-1f;
                Vector3 dir=line*side*UnityEngine.Random.Range(.55f,1f)+n*UnityEngine.Random.Range(.15f,.7f)+UnityEngine.Random.insideUnitSphere*.35f;
                if(dir.sqrMagnitude<1e-4f)dir=n;
                AddStreak(p,dir.normalized*UnityEngine.Random.Range(vmin,vmax),.04f,.009f,UnityEngine.Random.Range(.2f,.35f),3f,4f,c,0f);
            }
        }
        /// <summary>R60: dark droplets thrown off the cut, falling.</summary>
        internal void BloodSpray(Vector3 p,Vector3 n,Vector3 line,int count)
        {
            for(int i=0;i<count;i++)
            {
                Vector3 dir=n*UnityEngine.Random.Range(.6f,1.2f)+line*UnityEngine.Random.Range(-.9f,.9f)+UnityEngine.Random.insideUnitSphere*.45f;
                if(dir.sqrMagnitude<1e-4f)dir=n;
                AddStreak(p+UnityEngine.Random.insideUnitSphere*.02f,dir.normalized*UnityEngine.Random.Range(1.4f,3.8f),.03f,
                    UnityEngine.Random.Range(.012f,.022f),UnityEngine.Random.Range(.45f,.8f),.8f,9.8f,new Color(.34f,.012f,.012f,.95f),0f);
            }
        }
        internal void BloodMist(Vector3 p,Vector3 n,int count)
        {
            for(int i=0;i<count;i++)
                AddPuff(p+n*.03f+UnityEngine.Random.insideUnitSphere*.03f,n*UnityEngine.Random.Range(.4f,.9f)+UnityEngine.Random.insideUnitSphere*.35f,
                    UnityEngine.Random.Range(.04f,.07f),UnityEngine.Random.Range(.15f,.25f),UnityEngine.Random.Range(.35f,.55f),
                    3f,.6f,new Color(.30f,.015f,.015f,.4f),0f);
        }
        /// <summary>Extra short cuts round the main one (Sukuna's multiple slashes): small razor cuts, staggered.</summary>
        internal void Fractures(Vector3 p,Vector3 n,Vector3 line,float size,int count,Vector3 view)
        {
            Vector3 k=Vector3.Cross(n,line);
            for(int i=0;i<count;i++)
            {
                float ang=UnityEngine.Random.Range(-38f,38f)*Mathf.Deg2Rad;
                Vector3 dir=(line*Mathf.Cos(ang)+k*Mathf.Sin(ang)).normalized;
                Vector3 at=p+line*UnityEngine.Random.Range(-.5f,.5f)*size+UnityEngine.Random.insideUnitSphere*.04f+n*.012f;
                float len=size*UnityEngine.Random.Range(.25f,.5f);
                Vector3 s=Vector3.Cross(view,dir);
                if(s.sqrMagnitude<1e-6f)s=Vector3.Cross(n,dir);
                AddCut(at,dir,s,len,size*.016f,size*.026f,.3f,.03f,.03f,false,UnityEngine.Random.Range(.015f,.07f));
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
            eye=cam.transform.position;camRight=cam.transform.right;camUp=cam.transform.up;
            pixel=Mathf.Clamp(2f*Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad)/Mathf.Max(1,cam.pixelHeight),1f/5000f,1f/250f);
            for(int i=0;i<Batches;i++){bv[i].Clear();bc[i].Clear();bu[i].Clear();bt[i].Clear();}
            BuildPuffs();BuildStreaks();BuildRings();BuildLines();
            for(int i=0;i<cuts.Count;i++)if(cuts[i].age>=0f)DrawCut(cuts[i]);
            BuildGlints();
            immediateRings.Clear();
            if(!Materials())return;
            for(int i=0;i<Batches;i++)
            {
                if(bv[i].Count==0)continue;
                if(!meshes[i]){meshes[i]=new Mesh{name="SHRINE VFX "+i};meshes[i].MarkDynamic();}
                Mesh m=meshes[i];
                m.Clear(false);
                m.indexFormat=bv[i].Count>65000?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16;
                m.SetVertices(bv[i]);m.SetColors(bc[i]);m.SetUVs(0,bu[i]);m.SetTriangles(bt[i],0,true);
                Graphics.DrawMesh(m,Matrix4x4.identity,mats[i],0,null,0,null,false,false);
            }
        }

        private void Step(float dt)
        {
            for(int i=puffs.Count-1;i>=0;i--)
            {
                Puff q=puffs[i];q.age+=dt;
                if(q.age>=q.life){Remove(puffs,i);continue;}
                if(q.age>0f){q.v*=Mathf.Max(0f,1f-q.drag*dt);q.v+=Vector3.down*q.gravity*dt;q.p+=q.v*dt;}
                puffs[i]=q;
            }
            for(int i=streaks.Count-1;i>=0;i--)
            {
                Streak q=streaks[i];q.age+=dt;
                if(q.age>=q.life){Remove(streaks,i);continue;}
                if(q.age>0f){q.v*=Mathf.Max(0f,1f-q.drag*dt);q.v+=Vector3.down*q.gravity*dt;q.p+=q.v*dt;}
                streaks[i]=q;
            }
            for(int i=rings.Count-1;i>=0;i--){Ring q=rings[i];q.age+=dt;if(q.age>=q.life){Remove(rings,i);continue;}rings[i]=q;}
            for(int i=lines.Count-1;i>=0;i--){Line q=lines[i];q.age+=dt;if(q.age>=q.life){Remove(lines,i);continue;}lines[i]=q;}
            for(int i=cuts.Count-1;i>=0;i--){Cut q=cuts[i];q.age+=dt;if(q.age>=q.life){Remove(cuts,i);continue;}cuts[i]=q;}
            for(int i=glints.Count-1;i>=0;i--){Glint q=glints[i];q.age+=dt;if(q.age>=q.life){Remove(glints,i);continue;}glints[i]=q;}
        }
        private static void Remove<T>(List<T> list,int i)
        {
            int last=list.Count-1;
            if(i!=last)list[i]=list[last];
            list.RemoveAt(last);
        }

        private bool Materials()
        {
            if(mats[0] && mats[Batches-1])return true;
            Shader shader=Shader.Find("Sprites/Default");
            if(!shader || !shader.isSupported)return false;
            for(int i=0;i<Batches;i++)
            {
                if(mats[i])continue;
                mats[i]=new Material(shader){name="SHRINE VFX "+(BatchTexture[i]??"ink"),renderQueue=3104+i};
                mats[i].mainTexture=BatchTexture[i]==null?ShrineVfxTextures.Blade(false):ShrineFugaTextures.Get(BatchTexture[i]);
            }
            return true;
        }

        private static float Smooth(float x){x=Mathf.Clamp01(x);return x*x*(3f-2f*x);}
        private static float EaseOut(float x){x=1f-Mathf.Clamp01(x);return 1f-x*x*x;}
        /// <summary>Bright colours glow: brighter than white at a lower alpha (they add light instead of covering).</summary>
        private static Color GlowBoost(Color c)
        {
            if(.3f*c.r+.59f*c.g+.11f*c.b>.55f){c.r*=1.7f;c.g*=1.7f;c.b*=1.7f;c.a*=.62f;}
            return c;
        }
        /// <summary>Below about `px` pixels a line keeps that width and fades instead of thinning (no crawling in VR).</summary>
        private float MinWidth(float w,Vector3 at,ref Color col,float px)
        {
            float m=Vector3.Distance(at,eye)*pixel*px;
            if(w>=m)return w;
            col.a*=w/m;
            return m;
        }

        private void Quad(int b,Vector3 p0,Vector3 p1,Vector3 p2,Vector3 p3,Color col)
        {
            List<Vector3> v=bv[b];List<Color> c=bc[b];List<Vector2> u=bu[b];List<int> t=bt[b];
            int i=v.Count;
            v.Add(p0);v.Add(p1);v.Add(p2);v.Add(p3);
            c.Add(col);c.Add(col);c.Add(col);c.Add(col);
            u.Add(new Vector2(0f,0f));u.Add(new Vector2(1f,0f));u.Add(new Vector2(1f,1f));u.Add(new Vector2(0f,1f));
            t.Add(i);t.Add(i+1);t.Add(i+2);t.Add(i);t.Add(i+2);t.Add(i+3);
        }
        private void Billboard(int b,Vector3 c,float size,float rot,Color col)
        {
            float cs=Mathf.Cos(rot),sn=Mathf.Sin(rot),h=size*.5f;
            Vector3 r=(camRight*cs+camUp*sn)*h,u=(camUp*cs-camRight*sn)*h;
            Quad(b,c-r-u,c+r-u,c+r+u,c-r+u,col);
        }
        /// <summary>A quad from a to e, turned to face the eye round its own axis (u across, v along).</summary>
        private void Axial(int b,Vector3 a,Vector3 e,float w,Color col)
        {
            Vector3 d=e-a;
            Vector3 side=Vector3.Cross(d,eye-(a+e)*.5f);
            if(side.sqrMagnitude<1e-12f)return;
            side=side.normalized*(w*.5f);
            Quad(b,a-side,a+side,e+side,e-side,col);
        }
        /// <summary>A stroke from a to e facing the eye, tapered to points at both ends.</summary>
        private void Lens(int b,Vector3 a,Vector3 e,float w,Color col)
        {
            Vector3 d=e-a;
            if(d.sqrMagnitude<1e-10f)return;
            Vector3 m=(a+e)*.5f;
            w=MinWidth(w,m,ref col,1.6f);
            if(col.a<.003f)return;
            Vector3 side=Vector3.Cross(d,eye-m);
            if(side.sqrMagnitude<1e-14f)return;
            side.Normalize();
            List<Vector3> v=bv[b];List<Color> c=bc[b];List<Vector2> u=bu[b];List<int> t=bt[b];
            int baseIndex=v.Count;
            for(int i=0;i<LensSections;i++)
            {
                float s=i/(float)(LensSections-1);
                float hw=w*.5f*Mathf.Pow(Mathf.Max(0f,Mathf.Sin(Mathf.PI*s)),.85f);
                Vector3 p=a+d*s;
                v.Add(p-side*hw);v.Add(p+side*hw);
                c.Add(col);c.Add(col);
                u.Add(new Vector2(0f,s));u.Add(new Vector2(1f,s));
            }
            for(int i=0;i<LensSections-1;i++)
            {
                int q=baseIndex+i*2;
                t.Add(q);t.Add(q+1);t.Add(q+3);t.Add(q);t.Add(q+3);t.Add(q+2);
            }
        }
        /// <summary>A circle of radius r round c in the plane with normal n, drawn as a ribbon turned to face the eye
        /// (R60: a flat band thinned to broken dots when the circle was seen edge-on).</summary>
        private void RingStrip(Vector3 c,Vector3 n,float r,float w,Color col)
        {
            if(r<=0f || w<=0f)return;
            w=MinWidth(w,c,ref col,1.6f);
            if(col.a<.003f)return;
            Vector3 u=Vector3.Cross(n,Vector3.up);
            if(u.sqrMagnitude<1e-4f)u=Vector3.Cross(n,Vector3.right);
            u.Normalize();
            Vector3 v=Vector3.Cross(n,u).normalized;
            List<Vector3> V=bv[BSoft];List<Color> C=bc[BSoft];List<Vector2> U=bu[BSoft];List<int> T=bt[BSoft];
            int b=V.Count;
            float hw=w*.5f;
            for(int k=0;k<=RingSegments;k++)
            {
                float a=k*Mathf.PI*2f/RingSegments,ca=Mathf.Cos(a),sa=Mathf.Sin(a);
                Vector3 d=u*ca+v*sa,tan=v*ca-u*sa;
                Vector3 p=c+d*r;
                Vector3 side=Vector3.Cross(tan,eye-p);
                side=side.sqrMagnitude>1e-12f?side.normalized*hw:d*hw;
                V.Add(p-side);V.Add(p+side);
                C.Add(col);C.Add(col);
                float s=k/(float)RingSegments;
                U.Add(new Vector2(0f,s));U.Add(new Vector2(1f,s));
                if(k>0)
                {
                    int j=b+(k-1)*2;
                    T.Add(j);T.Add(j+2);T.Add(j+1);
                    T.Add(j+1);T.Add(j+2);T.Add(j+3);
                }
            }
        }

        private void BuildPuffs()
        {
            for(int i=0;i<puffs.Count;i++)
            {
                Puff q=puffs[i];
                if(q.age<0f)continue;
                float t=q.age/q.life;
                if(q.smoke)
                {
                    Color c=q.color;
                    float k=1f-.35f*t;c.r*=k;c.g*=k;c.b*=k;
                    c.a=q.color.a*Smooth(q.age/.06f)*Mathf.Pow(1f-t,1.2f);
                    if(c.a<.003f)continue;
                    Billboard(BSmoke,q.p,q.size+q.grow*EaseOut(t),q.rot+q.spin*q.age,c);
                }
                else
                {
                    float a=Mathf.Clamp01(q.age/.012f)*Mathf.Pow(1f-t,1.4f);
                    Color c=GlowBoost(q.color);c.a*=a;
                    if(c.a<.003f)continue;
                    Billboard(BGlow,q.p,q.size+q.grow*t,0f,c);
                }
            }
        }
        private void BuildStreaks()
        {
            for(int i=0;i<streaks.Count;i++)
            {
                Streak q=streaks[i];
                if(q.age<0f)continue;
                float t=q.age/q.life;
                Color c=GlowBoost(q.color);c.a*=Mathf.Pow(1f-t,1.2f);
                if(c.a<.003f)continue;
                float speed=q.v.magnitude;
                Vector3 dir=speed>1e-4f?q.v/speed:Vector3.up;
                float len=Mathf.Max(q.length,speed*.03f);   // motion-stretched
                float w=MinWidth(q.width,q.p,ref c,2.2f);
                Axial(BSpark,q.p-dir*len,q.p,w,c);
            }
        }
        private void BuildRings()
        {
            for(int i=0;i<rings.Count;i++)
            {
                Ring q=rings[i];
                if(q.age<0f)continue;
                float t=q.age/q.life;
                Color c=GlowBoost(q.color);c.a*=Mathf.Pow(1f-t,1.5f);
                if(c.a<.003f)continue;
                RingStrip(q.c,q.n,Mathf.Lerp(q.r0,q.r1,EaseOut(t)),q.width*(1f-.6f*t),c);
            }
            for(int i=0;i<immediateRings.Count;i++)
            {
                Ring q=immediateRings[i];
                RingStrip(q.c,q.n,q.r0,q.width,GlowBoost(q.color));
            }
        }
        private void BuildLines()
        {
            for(int i=0;i<lines.Count;i++)
            {
                Line q=lines[i];
                if(q.age<0f)continue;
                float t=q.age/q.life;
                float env=Mathf.Clamp01(q.age/.02f)*(1f-t)*(1f-t);
                if(env<.003f)continue;
                Vector3 b=q.grow>0f?Vector3.LerpUnclamped(q.a,q.b,EaseOut(q.age/q.grow)):q.b;
                if(q.ink)
                {
                    Color rim=ShrineDismantleVisibility.Rim(new Color(.95f,.96f,1f,.7f*env*(q.color.a/.95f)));
                    Color core=ShrineDismantleVisibility.Core(new Color(q.color.r,q.color.g,q.color.b,Mathf.Min(1f,q.color.a*1.05f)*env));
                    Lens(BInk,q.a,b,q.width*1.18f,rim);
                    Lens(BInk,q.a,b,q.width,core);
                }
                else
                {
                    Color c=GlowBoost(q.color);c.a*=env;
                    Lens(BSoft,q.a,b,q.width,c);
                }
            }
        }
        private void BuildGlints()
        {
            for(int i=0;i<glints.Count;i++)
            {
                Glint q=glints[i];
                float t=q.age/q.life;
                Color c=q.color;c.a*=EaseOut(q.age/.03f)*Mathf.Pow(1f-t,1.6f);
                if(c.a<.003f)continue;
                // the long arm along the cut, as it looks on screen
                float rot=Mathf.Atan2(Vector3.Dot(q.axis,camUp),Vector3.Dot(q.axis,camRight));
                Billboard(BFlare,q.p,q.size*(.75f+.5f*EaseOut(t)),rot,c);
            }
        }

        /// <summary>
        /// R60: the razor cut (Slash Colour default: a black core with a fine silver edge). It draws itself across in a
        /// blink behind a white-hot point, is white-hot along its whole length for an instant and cools to ink, glowing
        /// softly; after its hold it thins and fades exactly as before (same life and hold as the old flat cut).
        /// </summary>
        private void DrawCut(Cut q)
        {
            float age=q.age;
            float reveal=q.wipe>0f?EaseOut(age/q.wipe):1f;
            float t=age<=q.hold?0f:Mathf.Clamp01((age-q.hold)/Mathf.Max(.001f,q.life-q.hold));
            float fade=(1f-t)*(1f-t);
            float L=q.length*(1f-.08f*t),Wk=1f-.6f*t;
            float hot=1f-Smooth(age/.11f);   // white-hot at the instant of the cut, cooling to ink
            Color glow=ShrineDismantleVisibility.Rim(new Color(1.25f,1.35f,1.65f,(.16f+.22f*hot)*fade*(1f-.5f*t)));
            Color rim=ShrineDismantleVisibility.Rim(new Color(.82f,.87f,.95f,.7f*fade));
            Color ink=ShrineDismantleVisibility.Core(new Color(.008f,.009f,.014f,1f));
            Color white=ShrineDismantleVisibility.Core(new Color(2.5f,2.6f,2.9f,1f));
            Color core=Color.LerpUnclamped(ink,white,hot);core.a=.96f*fade;
            CutLayer(BSoft,q,L,reveal,q.rim*3.4f*Wk,glow);
            CutLayer(BInk,q,L,reveal,q.rim*Wk,rim);
            CutLayer(BInk,q,L,reveal,q.core*Wk,core);
            if(reveal<.999f)
            {
                // the white-hot point drawing the cut
                Vector3 head=q.c+q.d*(-.5f*L+L*reveal);
                Color g=new Color(2.4f,2.5f,2.8f,.8f);
                float rot=Mathf.Atan2(Vector3.Dot(q.d,camUp),Vector3.Dot(q.d,camRight));
                Billboard(BFlare,head,Mathf.Max(.06f,q.rim*3.5f),rot,g);
            }
        }
        private void CutLayer(int b,Cut q,float L,float reveal,float width,Color col)
        {
            width=MinWidth(width,q.c,ref col,1.6f);
            if(col.a<.003f)return;
            List<Vector3> v=bv[b];List<Color> c=bc[b];List<Vector2> u=bu[b];List<int> t=bt[b];
            int baseIndex=v.Count;
            float x0=-.5f*L;
            for(int i=0;i<CutSections;i++)
            {
                float tt=i/(float)(CutSections-1)*reveal;
                float head=reveal>=.999f?1f:Smooth((reveal-tt)/.12f);
                float pr=(q.sharp?Mathf.Pow(Mathf.Max(0f,1f-Mathf.Abs(2f*tt-1f)),.8f):Mathf.Pow(Mathf.Max(0f,Mathf.Sin(Mathf.PI*tt)),.85f))*head;
                float tilt=.045f*Mathf.Sin(tt*Mathf.PI*1.45f);
                float up=.5f*width*pr*(1f+tilt),lo=.5f*width*pr*(1f-tilt*.65f);
                Vector3 p=q.c+q.d*(x0+L*tt);
                v.Add(p-q.s*lo);v.Add(p+q.s*up);
                c.Add(col);c.Add(col);
                u.Add(new Vector2(0f,tt));u.Add(new Vector2(1f,tt));
            }
            for(int i=0;i<CutSections-1;i++)
            {
                int j=baseIndex+i*2;
                t.Add(j);t.Add(j+1);t.Add(j+3);t.Add(j);t.Add(j+3);t.Add(j+2);
            }
        }
    }

    /// <summary>R60: small textures made in code: the blade profile (a flat core with soft, anti-aliased edges) and a soft
    /// glow profile, across U (for the VFX driver's strips) or across V (for the razor meshes, whose V runs across).</summary>
    internal static class ShrineVfxTextures
    {
        private static Texture2D bladeU,bladeV,glowV;
        internal static Texture2D Blade(bool acrossV)
        {
            if(acrossV){if(!bladeV)bladeV=Make(true,false);return bladeV;}
            if(!bladeU)bladeU=Make(false,false);return bladeU;
        }
        internal static Texture2D GlowAcrossV(){if(!glowV)glowV=Make(true,true);return glowV;}
        private static Texture2D glowU;
        internal static Texture2D GlowAcrossU(){if(!glowU)glowU=Make(false,true);return glowU;}
        private static Texture2D Make(bool acrossV,bool glow)
        {
            const int N=64,M=4;
            int w=acrossV?M:N,h=acrossV?N:M;
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,true){name="SHRINE VFX "+(glow?"glow":"blade")+(acrossV?" V":" U"),
                wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            var px=new Color32[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                float s=((acrossV?y:x)+.5f)/N;
                float d=Mathf.Abs(2f*s-1f);
                float a;
                if(glow)a=Mathf.Exp(-d*d*5f)*(1f-d);
                else{float e=Mathf.Clamp01((d-.62f)/.38f);a=1f-e*e*(3f-2f*e);}
                px[y*w+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(255f*Mathf.Clamp01(a)));
            }
            tex.SetPixels32(px);tex.Apply(true,true);
            return tex;
        }
    }
}
