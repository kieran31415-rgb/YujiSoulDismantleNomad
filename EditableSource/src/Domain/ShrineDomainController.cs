using System;
using System.Collections.Generic;
using CleaveNomad;
using ThunderRoad;
using ThunderRoad.Skill.SpellPower;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// MALEVOLENT SHRINE. Singleton ticker (DontDestroyOnLoad) created when a
    /// Dismantle spell loads.
    ///
    /// Activation: both Dismantles equipped, both triggers held, hands close for 0.5s.
    /// Timeline: 0s shrine rises + air slashes; 5s debris rises; T-pose with a
    /// spell-trigger Furnace in each hand heats the debris (5s sustained); pull the hands
    /// together to form the violent arrow; release = blast, domain ends. 20s active limit.
    /// Damage: 1-4% max HP/s plus 15-50 HP/s (linear in fingers), ~9.5 skin-deep wounds/s,
    /// and deaths are erased into bits.
    /// </summary>
    public sealed class ShrineDomainController : MonoBehaviour
    {
        private enum State { Idle, Intro, Active, Retained, Blast, Ending }
        private static ShrineDomainController instance;
        internal static bool InDomain { get { return instance!=null && instance.state!=State.Idle; } }
        /// <summary>Both Dismantles held together in the domain sign while the domain runs:
        /// full slash density and +25% flat damage.</summary>
        internal static bool SignHeld { get; private set; }
        /// <summary>The open domain's floor debris has risen (needed by the Shrine Furnace).</summary>
        internal static bool DebrisPresent { get { return InDomain && (!DebrisDomain || instance.debris.ValidCount>0); } }
        /// <summary>Only an open domain of 100m+ raises debris; other domains count as having it.</summary>
        internal static bool DebrisDomain { get { return !ShrineDomainConfig.Closed && ShrineDomainConfig.Radius>=100f; } }
        /// <summary>0 clears the domain cooldown; otherwise blocks a new domain for that many seconds.</summary>
        internal static void SetCooldown(float seconds)
        {
            if(instance!=null)instance.cooldownUntil=seconds<=0f?0f:ShrineNomad.ShrineFocusTime.Now+seconds;
        }
        private State state=State.Idle;
        private readonly ShrineClosedSpace closedSpace=new ShrineClosedSpace();
        private readonly ShrineDomainModel model=new ShrineDomainModel();
        private readonly ShrineDomainSlashField slashes=new ShrineDomainSlashField();
        private readonly ShrineDomainDebris debris=new ShrineDomainDebris();
        // R54: the Domain Furnace (Fuga) sequence: arrow flight, ignition, pillar, fold-in.
        private readonly ShrineFuga fuga=new ShrineFuga();
        private Vector3 lastArrowTip,lastArrowAim;
        private readonly ShrineDomainAura aura=new ShrineDomainAura();
        private ShrineDomainFlames flames;
        private Vector3 centre,shrineCentre;
        private Creature domainOwner;
        private float startTime,blastStart,endStart,heatTimer,palmTimer,arrowSince,sealSince=-1f,cooldownUntil;
        private bool arrowHeld,arrowReadyPulse,arrowDrawnPulse,furnaceLeftHeld,furnaceRightHeld;
        private float tickAcc,nextSlashAudio;
        private float retentionDeadline;
        private bool domainExpired;
        private readonly Dictionary<Creature,float> woundDebt=new Dictionary<Creature,float>();
        private readonly Dictionary<Creature,Collider[]> colliderCache=new Dictionary<Creature,Collider[]>();
        private readonly List<Creature> scratch=new List<Creature>();

        internal static bool Active{get{return instance!=null && instance.state!=State.Idle;}}

        /// <summary>Called by Dismantle.Load. Creates the singleton and preloads assets.</summary>
        internal static void Ensure()
        {
            if(instance)return;
            GameObject go=new GameObject("SHRINE Malevolent Shrine controller");
            DontDestroyOnLoad(go);
            instance=go.AddComponent<ShrineDomainController>();
            ShrineDomainModel.Preload(ShrineFurnaceSpell.ModRoot);
            instance.slashes.Build();
            instance.flames=ShrineDomainFlames.Create();
            DontDestroyOnLoad(instance.flames.gameObject);
        }

        /// <summary>Suppress the regular two-handed Dismantle barrage during a
        /// close-held domain seal or an active domain. The source spell requests the
        /// visible seal finger pose after resetting its ordinary cast state.</summary>
        internal static bool SuppressDismantle(RagdollHand hand)
        {
            if(!instance)return false;
            // Only the opening itself locks Dismantle. While the domain runs every move works normally;
            // only two Dismantles pulled together (the activation gesture) become the hand sign.
            if(instance.state==State.Intro)return true;
            Creature user=Player.local?Player.local.creature:null;
            if(!user||!hand)return false;
            float together=ShrineDomainConfig.TogetherDistance*(instance.state==State.Idle?1f:1.5f);
            return instance.DismantleBoth(user)&&
                   Vector3.Distance(ShrineDomainShared.Palm(user.handLeft),ShrineDomainShared.Palm(user.handRight))<=together;
        }

        // ---------- input helpers ----------
        private static float Trigger(RagdollHand h)
        {
            return h&&h.playerHand!=null&&h.playerHand.controlHand!=null&&!h.grabbedHandle&&!ShrineInputGuard.Blocked(h)?
                h.playerHand.controlHand.useAxis:0f;
        }
        private bool DismantleBoth(Creature user)
        {
            RagdollHand l=user.handLeft,r=user.handRight;
            if(!l||!r||l.caster==null||r.caster==null)return false;
            return ShrineRuntime.IsActive&&l.caster.spellInstance is ShrineDismantleSpell&&
                   r.caster.spellInstance is ShrineDismantleSpell&&
                   Trigger(l)>=ShrineDomainConfig.SpellTrigger&&Trigger(r)>=ShrineDomainConfig.SpellTrigger;
        }
        private static void KeepIndexOpen(RagdollHand hand)
        {
            if(!hand||!hand.poser||hand.grabbedHandle)return;
            ShrineFurnaceIndexOpenPose pose=hand.GetComponent<ShrineFurnaceIndexOpenPose>();
            if(!pose)pose=hand.gameObject.AddComponent<ShrineFurnaceIndexOpenPose>();
            pose.Request(hand);
        }

        private static bool FurnaceHeld(RagdollHand h,bool already)
        {
            if(!h||h.caster==null||!(h.caster.spellInstance is ShrineFurnaceSpell))return false;
            return Trigger(h)>=(already?.42f:ShrineDomainConfig.FurnaceTrigger);
        }
        private static bool TPose(Creature user,Vector3 pl,Vector3 pr)
        {
            if(Vector3.Distance(pl,pr)<ShrineDomainConfig.TPoseSpan)return false;
            Camera cam=Camera.main;if(!cam)return false;
            Vector3 head=cam.transform.position;
            Vector3 right=Vector3.ProjectOnPlane(cam.transform.right,Vector3.up);
            if(right.sqrMagnitude<.01f)return false;right.Normalize();
            // Arms out to the sides near shoulder height. Palm orientation is irrelevant.
            float yl=pl.y-head.y,yr=pr.y-head.y;
            if(yl<-.80f||yl>.30f||yr<-.80f||yr>.30f||Mathf.Abs(yl-yr)>.38f)return false;
            return Vector3.Dot(pl-head,-right)>.30f&&Vector3.Dot(pr-head,right)>.30f;
        }
        private static void Haptic(RagdollHand h,float s)
        {
            try{if(h&&h.playerHand!=null&&h.playerHand.controlHand!=null)h.playerHand.controlHand.HapticShort(s);}
            catch(Exception){}
        }

        // ---------- lifecycle ----------
        private void Update()
        {
            ShrineDomainVanish.Update();
            ShrineDomainPieces.ContinuePending();
            Creature user=Player.local?Player.local.creature:null;
            if(state==State.Idle){IdleTick(user);return;}
            if(state==State.Intro){IntroTick(user);return;}
            if(!user||user.isKilled||user!=domainOwner||!ShrineRuntime.IsActive){End();return;}
            float t=ShrineNomad.ShrineFocusTime.Now-startTime;
            SignHeld=state!=State.Idle && DismantleBoth(user) &&
                Vector3.Distance(ShrineDomainShared.Palm(user.handLeft),ShrineDomainShared.Palm(user.handRight))<=ShrineDomainConfig.TogetherDistance*1.5f;
            slashes.SetCentre(centre);
            if(flames)flames.Begin();
            switch(state)
            {
                case State.Active:ActiveTick(user,t);break;
                case State.Retained:ActiveTick(user,t);break;
                case State.Blast:BlastTick(t);break;
                case State.Ending:EndingTick(t);break;
            }
            float auraLevel=state==State.Blast?1f-Mathf.Clamp01((ShrineNomad.ShrineFocusTime.Now-blastStart)/1.2f):
                state==State.Ending?1f-Mathf.Clamp01((ShrineNomad.ShrineFocusTime.Now-endStart)/ShrineDomainConfig.EndFadeSeconds):1f;
            aura.Draw(auraLevel);
        }

        private void IdleTick(Creature user)
        {
            if(SoloTick(user))return;
            if(!user||ShrineNomad.ShrineFocusTime.Now<cooldownUntil){sealSince=-1f;return;}
            if(!DismantleBoth(user)){sealSince=-1f;return;}
            float sep=Vector3.Distance(ShrineDomainShared.Palm(user.handLeft),ShrineDomainShared.Palm(user.handRight));
            // Trigger + close hands is the entire domain seal: no Furnace-style
            // spread-and-close prerequisite. Any interruption restarts the hold.
            if(sep>ShrineDomainConfig.TogetherDistance){sealSince=-1f;return;}
            float now=ShrineNomad.ShrineFocusTime.Now;
            if(sealSince<0f)sealSince=now;
            else if(now-sealSince>=ShrineDomainConfig.DomainSealHold)
            {sealSince=-1f;Begin(user);}
        }

        private void Begin(Creature user)
        {
            ShrineDomainModel.Preload(ShrineFurnaceSpell.ModRoot);
            ShrineDomainVanish.Clear();woundDebt.Clear();colliderCache.Clear();
            domainOwner=user;
            centre=user.transform.position;
            ShrineDomainConfig.Closed=ShrineDomainSettings.Closed;
            ShrineDomainConfig.SelectedRadius=Mathf.Clamp(ShrineDomainSettings.OpenRadius,30,200);
            ShrineRestoration.NoteDomain();
            Camera cam=Camera.main;
            introLook=cam?Vector3.ProjectOnPlane(cam.transform.forward,Vector3.up):user.transform.forward;
            if(introLook.sqrMagnitude<.01f)introLook=user.transform.forward;introLook.Normalize();
            Locomotion loco=Player.local?Player.local.locomotion:null;
            introAirborne=!ShrineDomainConfig.Closed && loco && !loco.isGrounded;
            placement=ShrineDomainConfig.Closed?ShrineDomainSettings.Behind:ShrineDomainSettings.Resolve(introAirborne,ShrineDomainConfig.Radius);
            domainExpired=false;heatTimer=0f;palmTimer=0f;arrowHeld=false;arrowReadyPulse=false;tickAcc=0f;
            introStart=Time.unscaledTime;introEstablished=false;vortexBegun=false;
            state=State.Intro;
            SetIntroSlow(true);
            // Frozen (and carried) unless the shrine simply rises behind you on the ground.
            // Never moved, never teleported: when the shrine forms under you (mouth / roof) you are only
            // held still (no gravity) until it is solid under your feet.
            if(placement!=ShrineDomainSettings.Behind)Hold(true);
            // "Ryouiki Tenkai" is spoken as the domain starts forming (timings unchanged).
            if(voice)Destroy(voice);
            if(ShrineVoiceSettings.DomainExpansion)
                voice=ShrineSoundBank.PlayAttached(VoiceSound,ShrineFurnaceSpell.ModRoot,cam?cam.transform:null,1f);
            if(!ShrineDomainConfig.Closed)
            {
                // Open: the ink erupts from behind the head right away; the shrine is placed now.
                Vector3 head=cam?cam.transform.position:user.transform.position+Vector3.up*1.6f;
                intro.BeginInk(head,introLook);
                Establish(user);
            }
            Haptic(user.handLeft,1f);Haptic(user.handRight,1f);
            Debug.Log("[SHRINE Domain] Expansion begins ("+(ShrineDomainConfig.Closed?"closed":"open "+ShrineDomainConfig.Radius.ToString("F0")+"m, shrine x"+ShrineDomainConfig.ModelScale.ToString("F2"))+
                ", world at 1%, placement "+(placement==ShrineDomainSettings.OnTop?"on top":placement==ShrineDomainSettings.InMouth?"in mouth":"behind")+
                (introAirborne?", cast in the air":"")+")");
        }

        /// <summary>Places the shrine (and, closed, moves everyone into the chamber).</summary>
        private bool Establish(Creature user)
        {
            introEstablished=true;
            if(ShrineDomainConfig.Closed && !closedSpace.Begin(user,ref centre)){state=State.Idle;EndIntro();return false;}
            Vector3 fwd=introLook;
            Vector3 feet=Player.local&&Player.local.locomotion?Player.local.locomotion.transform.position:user.transform.position;
            float yaw;
            PhysicMaterial groundMaterial=null;
            standLocal=ShrineDomainModel.StandLocal(placement==ShrineDomainSettings.OnTop);
            if(placement==ShrineDomainSettings.Behind)
            {
                shrineCentre=centre-fwd*(ShrineDomainConfig.Closed?9f:ShrineDomainConfig.ShrineForwardOffset);
                Vector3 toPlayer=centre-shrineCentre;toPlayer.y=0;
                yaw=toPlayer.sqrMagnitude>.01f?Mathf.Atan2(toPlayer.x,toPlayer.z)*Mathf.Rad2Deg:0f;
                // Stand it on the floor behind you.
                float groundY=centre.y;
                Vector3 probe=new Vector3(shrineCentre.x,groundY+12f,shrineCentre.z);
                RaycastHit[] hs=ShrineDomainConfig.Closed?new RaycastHit[0]:Physics.RaycastAll(probe,Vector3.down,40f,~0,QueryTriggerInteraction.Ignore);
                float best=float.MaxValue;
                foreach(RaycastHit h in hs)
                    if(ShrineCollisionResolver.IsWorld(h.collider)&&h.normal.y>.6f&&
                       Mathf.Abs(h.point.y-groundY)<=6f&&Mathf.Abs(h.point.y-groundY)<best)
                    {best=Mathf.Abs(h.point.y-groundY);groundY=h.point.y;groundMaterial=h.collider.sharedMaterial;}
                shrineCentre.y=groundY;
            }
            else
            {
                // Its front faces where you look, placed so the stand point (front roof / front lower lip)
                // ends exactly at your feet where you are now. The shrine comes to you; you do not move.
                yaw=Mathf.Atan2(fwd.x,fwd.z)*Mathf.Rad2Deg;
                shrineCentre=ShrineDomainModel.GroundFor(feet,yaw,standLocal);
                // Floats with the stand point at your feet (you don't move) unless that would sink it into the
                // floor: then it stands on the floor and carries you up to its roof / lip as it rises.
                carried=false;
                // Probe from above the whole shrine (a probe starting at your feet began INSIDE uphill ground
                // and missed, leaving the shrine buried). Highest world floor under its centre wins.
                float top=feet.y+ShrineDomainModel.ModelHeight*ShrineDomainConfig.ModelScale+5f;
                float floorY=float.NegativeInfinity;
                foreach(RaycastHit h in Physics.RaycastAll(new Vector3(shrineCentre.x,top,shrineCentre.z),Vector3.down,top-feet.y+400f,~0,QueryTriggerInteraction.Ignore))
                {
                    if(!h.collider || h.normal.y<.5f || !ShrineCollisionResolver.IsWorld(h.collider))continue;
                    if(h.collider.GetComponentInParent<Creature>())continue;
                    if(h.point.y>floorY){floorY=h.point.y;groundMaterial=h.collider.sharedMaterial;}
                }
                float floatBase=shrineCentre.y;
                if(floorY>float.NegativeInfinity && shrineCentre.y<floorY){shrineCentre.y=floorY;carried=true;}
                Debug.Log("[SHRINE Domain] Placement: floor y="+(floorY>float.NegativeInfinity?floorY.ToString("F2"):"none")+
                    ", float base y="+floatBase.ToString("F2")+", carried="+carried);
            }
            slashes.SetShrine(shrineCentre);
            model.Spawn(shrineCentre,yaw,ShrineDomainConfig.Closed,placement==ShrineDomainSettings.InMouth);
            if(placement!=ShrineDomainSettings.Behind)model.AddStandPad(standLocal,null);
            if(!groundMaterial)
                foreach(RaycastHit h in Physics.RaycastAll(centre+Vector3.up,Vector3.down,4f,~0,QueryTriggerInteraction.Ignore))
                    if(h.collider && h.collider.sharedMaterial){groundMaterial=h.collider.sharedMaterial;break;}
            model.SetPhysicMaterial(groundMaterial);
            // Open: the shrine lives on the void layer while the cameras show only the void.
            if(!ShrineDomainConfig.Closed)model.SetLayer(ShrineDomainIntroFx.VoidLayer);
            if(!ShrineDomainConfig.Closed && ShrineDomainConfig.Radius>=100f)
            {
                // Debris rises from the real floor, even when the domain was cast in the air.
                float floorY=centre.y;RaycastHit fh;
                if(Physics.Raycast(feet+Vector3.up*.2f,Vector3.down,out fh,300f,~0,QueryTriggerInteraction.Ignore)&&
                   ShrineCollisionResolver.IsWorld(fh.collider))floorY=fh.point.y;
                Vector3 debrisCentre=new Vector3(centre.x,floorY,centre.z);
                debris.Begin(debrisCentre,floorY,shrineCentre,ShrineModelFootprint());
            }
            return true;
        }

        // ---------- domain expansion (real time, world at 1%) ----------
        // Open:   ink 0-1.3 | void from 1.0 | vortex 1.3-2.6 | shrine rises/mouth/skulls 2.0-4.6 | world returns 4.8
        // Closed: black sphere closes round you 0-2.0 | into the chamber, it opens out as the sphere fades 2.0-3.0 |
        //         vortex 3.0 | shrine 3.7-6.3
        private readonly ShrineDomainIntroFx intro=new ShrineDomainIntroFx();
        private static readonly object IntroSlowKey=new object();
        private float introStart;
        private GameObject voice;
        internal const string VoiceSound="domain-expansion.wav";
        private bool introEstablished,introAirborne,carried,vortexBegun;
        private int placement;private Vector3 standLocal;
        private Vector3 introLook;
        private void IntroTick(Creature user)
        {
            float e=Time.unscaledTime-introStart,now=Time.unscaledTime;
            int voidLayer=ShrineDomainIntroFx.VoidLayer;
            bool closed=ShrineDomainConfig.Closed;
            float shrineStart,shrineLen=2.6f,vortexStart,vortexLen=1.3f;
            if(!closed)
            {
                intro.DrawInk(Mathf.Clamp01(e/1.3f)*(e<1.6f?1f:0f),now,e<1f?0:voidLayer);
                if(e>=1f && !intro.VoidOn)intro.EnterVoid();
                vortexStart=1.3f;shrineStart=2.0f;
            }
            else
            {
                // Closed: no ink. A black sphere closes round you (0-2.0s): it starts as a band at eye level
                // and grows up and down until it seals overhead and at your feet. Sealed, you are moved into
                // the chamber, which opens out as the sphere fades (2.0-3.0s); then the vortex and shrine.
                Camera cam=Camera.main;
                Vector3 head=cam?cam.transform.position:user.transform.position+Vector3.up*1.6f;
                float encR,encFloor;Enclosure(head,out encR,out encFloor);
                intro.DrawEnclosure(e/2.0f,Mathf.Clamp01((e-2.0f)/1.0f),head,encR,encFloor,0);
                if(!introEstablished)
                {
                    if(e<2.0f)return;
                    if(!Establish(user))return;
                }
                closedSpace.SetExpand((e-2.0f)/1.0f);
                vortexStart=3.0f;shrineStart=3.7f;
            }
            if(e>=vortexStart-.01f && !vortexBegun){vortexBegun=true;intro.BeginVortex(shrineCentre,ShrineDomainModel.Footprint*1.1f);}
            if(vortexBegun)intro.DrawVortex((e-vortexStart)/vortexLen,now,closed?0:voidLayer);
            if(e>=shrineStart)model.TickIntro((e-shrineStart)/shrineLen);
            else model.TickIntro(0f);
            if(held)
            {
                KeepStill();
                // Ground cast: lifted by the rising shrine (only ever upward), staying on its stand point.
                Vector3 sp;
                if(carried && placement!=ShrineDomainSettings.Behind && introEstablished && model.WorldPoint(standLocal,out sp))
                    CarryTo(sp+Vector3.up*.06f,false);
            }
            if(e<shrineStart+shrineLen+.2f)return;
            EndIntro();
            startTime=ShrineNomad.ShrineFocusTime.Now;
            state=State.Active;
            aura.Begin(shrineCentre,ShrineDomainModel.Footprint);
            Debug.Log("[SHRINE Domain] Malevolent Shrine activated at "+centre.ToString("F1")+
                " fingers="+ShrineIncarnationProgress.Fingers+" pct/s="+ShrineDomainConfig.PercentPerSecond.ToString("F3")+
                " flat/s="+ShrineDomainConfig.FlatPerSecond.ToString("F1"));
        }
        private static readonly object HoldKey=new object();
        private bool held;
        /// <summary>Gravity off and motion stopped through the game's own physics modifier; never moves you.</summary>
        private void Hold(bool on)
        {
            Locomotion loco=Player.local?Player.local.locomotion:null;
            if(!loco)return;
            try
            {
                if(on){loco.SetPhysicModifier(HoldKey,0f);held=true;KeepStill();}
                else if(held){loco.RemovePhysicModifier(HoldKey);held=false;}
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Domain] hold: "+e.Message);held=false;}
        }
        private void CarryTo(Vector3 target,bool force)
        {
            Locomotion loco=Player.local?Player.local.locomotion:null;
            Rigidbody rb=loco&&loco.physicBody!=null?loco.physicBody.rigidBody:null;
            if(!rb)return;
            if(force||target.y>rb.position.y+.001f)
            {
                rb.position=new Vector3(target.x,Mathf.Max(target.y,force?target.y:rb.position.y),target.z);
                rb.velocity=Vector3.zero;
            }
        }
        private void KeepStill()
        {
            Locomotion loco=Player.local?Player.local.locomotion:null;
            Rigidbody rb=loco&&loco.physicBody!=null?loco.physicBody.rigidBody:null;
            if(rb && !rb.isKinematic)rb.velocity=Vector3.zero;
        }
        private void EndIntro()
        {
            SetIntroSlow(false);
            intro.ExitVoid();
            model.FinishIntro();
            if(ShrineDomainConfig.Closed)closedSpace.SetExpand(1f);
            Physics.SyncTransforms();
            Vector3 fin;
            if(held && carried && placement!=ShrineDomainSettings.Behind && model.WorldPoint(standLocal,out fin))
            {CarryTo(fin+Vector3.up*.06f,true);Physics.SyncTransforms();}
            Hold(false);
        }
        /// <summary>
        /// The closed domain's black sphere, fitted to where you stand. In the air nothing is inside its 6m, so it
        /// seals cleanly; on the ground, bumps, slopes and steps rose through its flat underside and nearby walls
        /// showed inside it (R38 test 6). So: the underside sits on the HIGHEST floor under the sphere (up to knee
        /// height, so tables don't count), and the radius shrinks to stay inside nearby walls. Re-measured at most
        /// every 0.25s.
        /// </summary>
        private float encAt=-1f,encRadius=6f,encFloorY;
        private void Enclosure(Vector3 head,out float radius,out float floorY)
        {
            if(Time.unscaledTime-encAt<.25f && encAt>=0f){radius=encRadius;floorY=encFloorY;return;}
            encAt=Time.unscaledTime;
            float feet=FeetY(head),floor=feet;
            float r=6f;
            int mask=Physics.DefaultRaycastLayers;
            // Walls: horizontal rays at chest and knee height.
            for(int i=0;i<16;i++)
            {
                Vector3 dir=Quaternion.Euler(0f,i*22.5f,0f)*Vector3.forward;
                foreach(float hgt in new[]{.5f,1.2f})
                {
                    RaycastHit hit;
                    Vector3 from=new Vector3(head.x,feet+hgt,head.z);
                    if(Physics.Raycast(from,dir,out hit,6.5f,mask,QueryTriggerInteraction.Ignore) && ShrineCollisionResolver.IsWorld(hit.collider))
                        r=Mathf.Min(r,hit.distance-.25f);
                }
            }
            r=Mathf.Clamp(r,2.2f,6f);
            // Floor: highest ground under the sphere, but nothing above knee height.
            for(int ring=0;ring<4;ring++)
                for(int i=0;i<10;i++)
                {
                    float rr=r*(ring+1)/4f*.98f;
                    Vector3 dir=Quaternion.Euler(0f,i*36f+ring*9f,0f)*Vector3.forward;
                    Vector3 from=new Vector3(head.x,feet+.6f,head.z)+dir*rr;
                    RaycastHit hit;
                    if(Physics.Raycast(from,Vector3.down,out hit,3f,mask,QueryTriggerInteraction.Ignore) && ShrineCollisionResolver.IsWorld(hit.collider)
                       && hit.point.y>floor && hit.point.y<feet+.45f)floor=hit.point.y;
                }
            encRadius=radius=r;encFloorY=floorY=floor;
        }

        private static float FeetY(Vector3 head)
        {
            Locomotion loco=Player.local?Player.local.locomotion:null;
            return loco?loco.transform.position.y:head.y-1.6f;
        }
        private void SetIntroSlow(bool on)
        {
            try
            {
                Creature c=Player.local?Player.local.creature:null;
                SpellPowerSlowTime power=c!=null&&c.mana!=null?c.mana.GetPowerSlowTime():null;
                if(power==null)return;
                if(on)power.AddHandler(IntroSlowKey,.01f,false,false);
                else power.RemoveHandler(IntroSlowKey);
            }
            catch(Exception ex){Debug.LogWarning("[SHRINE Domain] Intro time: "+ex.Message);}
        }
        private static float ShrineModelFootprint(){return ShrineDomainModel.Footprint*1.05f;}

        private void ActiveTick(Creature user,float t)
        {
            float dt=ShrineNomad.ShrineFocusTime.Delta;
            if(state==State.Active && Time.unscaledTime>=nextSlashAudio)
            {
                nextSlashAudio=Time.unscaledTime+.18f;
                Camera ear=Camera.main;
                Vector3 sound=ear?ear.transform.position:centre;
                Vector3 delta=sound-centre;delta.y=0f;
                if(delta.sqrMagnitude<ShrineDomainConfig.Radius*ShrineDomainConfig.Radius)
                    CleaveV1Cosmetics.PlayMinorCut(sound+UnityEngine.Random.onUnitSphere*3f,.22f);
            }
            if(ShrineDomainConfig.Closed || ShrineDomainConfig.Radius<100f)
            {
                if(t>=ShrineDomainConfig.Duration){state=State.Ending;endStart=ShrineFocusTime.Now;endVortex=endInk=false;return;}
                if(ShrineDomainConfig.Closed)closedSpace.Tick(t);
                slashes.Draw(t,1f);model.Tick(t,0f,0f);DomainDamage(dt);
                // R56: Sandbox > Domain Furnace Without Conditions - the Domain Furnace works in this domain too.
                if(ShrineFurnaceSettings.DomainWithoutConditions)
                {
                    RagdollHand eL=user.handLeft,eR=user.handRight;
                    furnaceLeftHeld=FurnaceHeld(eL,furnaceLeftHeld);furnaceRightHeld=FurnaceHeld(eR,furnaceRightHeld);
                    Vector3 epl=ShrineDomainShared.Palm(eL),epr=ShrineDomainShared.Palm(eR);
                    EasyFurnace(user,eL,eR,epl,epr,Vector3.Distance(epl,epr),furnaceLeftHeld&&furnaceRightHeld,dt,false);
                }
                return;
            }
            if(state==State.Retained && Time.unscaledTime>=retentionDeadline){End();return;}
            if(t<ShrineDomainConfig.DebrisStartAt)debris.ResolveStep(64);
            else debris.ResolveStep(64);

            RagdollHand L=user.handLeft,R=user.handRight;
            // R56: Sandbox > Domain Furnace Without Conditions (default on): no Binding Vow, hits, debris heating,
            // T-pose or full draw - hold Furnace in both hands, bring them together, let go.
            bool easy=ShrineFurnaceSettings.DomainWithoutConditions;
            // Furnace Trade Off OFF: the Domain Furnace does not work at all (unless without conditions).
            bool furnaceReady=easy||(ShrineBindingVows.FurnaceTradeOff&&ShrineFurnaceMarks.Satisfied());
            furnaceLeftHeld=furnaceReady&&FurnaceHeld(L,furnaceLeftHeld);
            furnaceRightHeld=furnaceReady&&FurnaceHeld(R,furnaceRightHeld);
            bool both=furnaceLeftHeld&&furnaceRightHeld;
            if(state==State.Retained && (!ShrineRuntime.IsActive || (!both && !arrowHeld))){End();return;}
            Vector3 pl=ShrineDomainShared.Palm(L),pr=ShrineDomainShared.Palm(R);
            float sep=Vector3.Distance(pl,pr);
            float heat=Mathf.Clamp01(heatTimer/ShrineDomainConfig.HeatSeconds);

            if(easy)
            {
                // R58: two Furnaces at once = everything already ignited (palms burning, debris heated).
                if(both||arrowHeld)heatTimer=ShrineDomainConfig.HeatSeconds;
                heat=Mathf.Clamp01(heatTimer/ShrineDomainConfig.HeatSeconds);
                if(EasyFurnace(user,L,R,pl,pr,sep,both,dt,false))return;
            }
            else
            {
            // Stage 1: Furnace held in both hands. The palms glow, then catch fire like Sukuna's.
            // Holding both keeps it building; letting go of either cools it quickly.
            if(both&&!arrowHeld)palmTimer=Mathf.Min(ShrineDomainConfig.PalmHeatSeconds,palmTimer+dt);
            else if(!arrowHeld)palmTimer=Mathf.Max(0f,palmTimer-dt*2.5f);
            float palm=Mathf.Clamp01(palmTimer/ShrineDomainConfig.PalmHeatSeconds);

            // The game curls the casting index finger while its spell button is
            // held. During debris-Furnace's initial palm-heating stage, keep
            // only that finger extended; leave all other controller poses alone.
            if(both&&!arrowHeld)
            {
                KeepIndexOpen(L);
                KeepIndexOpen(R);
            }

            if(!arrowHeld)
            {
                // Stage 2: arms far apart (T-pose) with the palms burning heats the debris.
                bool posed=both&&palm>=1f&&t>=ShrineDomainConfig.DebrisStartAt&&TPose(user,pl,pr);
                if(heatTimer<ShrineDomainConfig.HeatSeconds)
                {
                    // Heating needs the pose held; losing it cools slowly rather than resetting.
                    if(posed)heatTimer+=dt;else heatTimer=Mathf.Max(0f,heatTimer-dt*.5f);
                }
                heat=Mathf.Clamp01(heatTimer/ShrineDomainConfig.HeatSeconds);
                bool ready=heatTimer>=ShrineDomainConfig.HeatSeconds&&debris.HeatAverage>.97f;
                if(ready&&!arrowReadyPulse){arrowReadyPulse=true;Haptic(L,.8f);Haptic(R,.8f);}
                if(posed)
                {
                    Haptic(L,.04f+.12f*heat);Haptic(R,.04f+.12f*heat);
                }
                else if(both&&palm<1f)
                {
                    Haptic(L,.02f+.08f*palm);Haptic(R,.02f+.08f*palm);
                }
                if(flames&&palm>0f)
                {
                    flames.PalmHeat(L,ShrineNomad.ShrineFocusTime.Now,palm,heat);flames.PalmHeat(R,ShrineNomad.ShrineFocusTime.Now,palm,heat);flames.HeatAir(user,L,R,ShrineNomad.ShrineFocusTime.Now,palm,heat);
                }
                // Pull the hands together once everything is ignited (or at once, without conditions): the arrow forms.
                if((ready||easy)&&both&&sep<ShrineDomainConfig.ArrowTogether)
                {arrowHeld=true;arrowDrawnPulse=false;arrowSince=ShrineNomad.ShrineFocusTime.Now;Haptic(L,1f);Haptic(R,1f);}
            }
            else if(ArrowTick(user,L,R,pl,pr,both,false)){Loosed(user);return;}
            }

            // Hard time limit.
            if(t>=ShrineDomainConfig.Duration && state==State.Active)
            {
                if(both && (palmTimer>0f || arrowHeld))
                {
                    domainExpired=true;state=State.Retained;
                    retentionDeadline=Time.unscaledTime+40f;
                    model.Despawn();woundDebt.Clear();colliderCache.Clear();
                }
                else {state=State.Ending;endStart=ShrineFocusTime.Now;endVortex=endInk=false;return;}
            }
            if(state==State.Retained)
            {
                debris.Update(t,heat,-1f,0f,centre);
                debris.DrawTint(1f,heat,0f);
                return;
            }

            float fadeIn=1f;
            slashes.Draw(t,fadeIn);
            model.Tick(t,heat*.35f,0f);
            debris.Update(t,heat,-1f,0f,centre);
            debris.DrawTint(Mathf.Clamp01(t/1.5f),heat,0f);
            DomainDamage(dt);
        }

        // ---------- R59: the formed arrow works like the regular Furnace arrow ----------
        // Grip with either hand (that hand becomes the drawing hand) and pull back like a bowstring; once drawn
        // (30cm), letting go of the Grip fires it along the draw line - from the drawing hand through the front hand.
        // Letting go of the Grip earlier puts it back to the held arrow. It then flies as a real arrow (the regular
        // Furnace's speed and hit detection) until it strikes an enemy or the world - and the blast starts THERE.
        private const float GripOn=.55f,GripOff=.38f,ArrowSpeed=36f,ArrowLife=6f,ArrowHead=.35f,ArrowNpcRadius=.39f,ArrowWorldRadius=.075f;
        private RagdollHand drawHand;
        private bool arrowFlying,flySolo;
        private Vector3 flyPos,flyDir,flyOrigin,flyCentre;
        private float flyBorn,flyScale;

        /// <summary>Holds, draws and looses the formed arrow. Returns true once loosed.</summary>
        private bool ArrowTick(Creature user,RagdollHand L,RagdollHand R,Vector3 pl,Vector3 pr,bool both,bool solo)
        {
            float now=ShrineNomad.ShrineFocusTime.Now;
            float sep=Vector3.Distance(pl,pr);
            if(!drawHand)
            {
                if(Grip(L)>=GripOn)drawHand=L;else if(Grip(R)>=GripOn)drawHand=R;
                if(drawHand)Haptic(drawHand,.35f);
            }
            else if(Grip(drawHand)<GripOff)
            {
                RagdollHand dh=drawHand;drawHand=null;
                if(sep>=ShrineDomainConfig.ArrowDrawn)
                {
                    RagdollHand fh=dh==L?R:L;
                    Vector3 frontPalm=fh==L?pl:pr,nockPalm=dh==L?pl:pr;
                    Vector3 dir=frontPalm-nockPalm;
                    Camera c=Camera.main;
                    if(dir.sqrMagnitude<.0004f)dir=c?c.transform.forward:user.transform.forward;
                    dir.Normalize();
                    LaunchArrow(user,frontPalm-dir*.19f,dir,solo);
                    Haptic(L,1f);Haptic(R,1f);
                    return true;
                }
                // let go too early: back to the held arrow
            }
            Camera cam=Camera.main;
            Vector3 look=cam?cam.transform.forward:user.transform.forward;
            Vector3 head=cam?cam.transform.position:user.transform.position;
            RagdollHand front;Vector3 fp,np;
            if(drawHand){front=drawHand==L?R:L;fp=front==L?pl:pr;np=drawHand==L?pl:pr;}
            else
            {
                // Not drawn yet: letting go of both Triggers puts the arrow out.
                if(!both){arrowHeld=false;return false;}
                bool leftFront=Vector3.Dot(pl-head,look)>=Vector3.Dot(pr-head,look);
                front=leftFront?L:R;fp=leftFront?pl:pr;np=leftFront?pr:pl;
            }
            Vector3 drawn=fp-np;
            Vector3 aim=drawn.magnitude>.12f?drawn.normalized:look;
            bool full=drawHand && sep>=ShrineDomainConfig.ArrowDrawn;
            if(full&&!arrowDrawnPulse){arrowDrawnPulse=true;Haptic(L,.8f);Haptic(R,.8f);}
            if(!full)arrowDrawnPulse=false;
            lastArrowTip=fp+aim*.07f;lastArrowAim=aim;
            if(flames)flames.FireArrow(fp,np,aim,now,now-arrowSince,sep,front);
            Haptic(L,.12f+(full?.2f:0f));Haptic(R,.12f+(full?.2f:0f));
            return false;
        }

        private void LaunchArrow(Creature user,Vector3 from,Vector3 dir,bool solo)
        {
            arrowHeld=false;drawHand=null;
            arrowFlying=true;flySolo=solo;
            flyPos=flyOrigin=from;flyDir=dir;flyBorn=ShrineNomad.ShrineFocusTime.Now;
            flyScale=Mathf.Max(.5f,ShrineIncarnationProgress.Spell*ShrineIncarnationProgress.CtOutput);
            flyCentre=solo?user.transform.position:centre;
            Camera cam=Camera.main;
            ShrineSoundBank.PlayAttached("fuga-release.wav",ShrineFurnaceSpell.ModRoot,cam?cam.transform:null,.9f);
            ShrineVfx.FireLaunch(from,dir);
            Debug.Log("[SHRINE Fuga] arrow loosed along the draw line "+dir.ToString("F2")+(solo?" (no domain)":""));
        }

        /// <summary>One frame of the arrow's flight (the regular Furnace arrow's sweep). Returns true once it has landed
        /// and the blast has begun.</summary>
        private bool FlyArrow(Creature user)
        {
            float now=ShrineNomad.ShrineFocusTime.Now;
            float dist=ArrowSpeed*flyScale*Mathf.Clamp(ShrineNomad.ShrineFocusTime.Delta,0f,.065f);
            Vector3 at=flyPos;bool landed=now-flyBorn>ArrowLife;
            if(!landed && dist>0f)
            {
                Vector3 start=flyPos+flyDir*ArrowHead;
                ShrineCollisionResolver.Hit hit=ShrineCollisionResolver.Trace(start,flyDir,dist,ArrowNpcRadius,ArrowWorldRadius,false);
                if(hit.kind==ShrineCollisionResolver.Kind.Creature){at=hit.point;landed=true;}
                else if(hit.kind==ShrineCollisionResolver.Kind.World || hit.kind==ShrineCollisionResolver.Kind.Overflow)
                {at=start+flyDir*Mathf.Max(0f,hit.distance);landed=true;}
                else flyPos+=flyDir*dist;
            }
            if(!landed)
            {
                if(flames)flames.FlyingArrow(flyPos+flyDir*ArrowHead,flyDir,(flyPos-flyOrigin).magnitude,now);
                return false;
            }
            arrowFlying=false;
            Debug.Log("[SHRINE Fuga] arrow landed "+Vector3.Distance(flyOrigin,at).ToString("F1")+"m away");
            fuga.BeginAt(flyCentre,flyOrigin,at,user,flySolo?200f:-1f);
            if(flySolo)soloRunning=true;
            return true;
        }

        /// <summary>R56/R58: Sandbox &gt; Domain Furnace Without Conditions - in any domain, or (solo) with no domain at all.
        /// Furnace in both hands with both Triggers held is at once the fully ignited state (palms burning); bring the
        /// hands together and the arrow forms; then it is drawn and loosed like the regular Furnace arrow (ArrowTick).
        /// Returns true once loosed.</summary>
        private bool EasyFurnace(Creature user,RagdollHand L,RagdollHand R,Vector3 pl,Vector3 pr,float sep,bool both,float dt,bool solo)
        {
            float now=ShrineNomad.ShrineFocusTime.Now;
            if(!arrowHeld)
            {
                drawHand=null;
                if(both)palmTimer=ShrineDomainConfig.PalmHeatSeconds;
                else palmTimer=Mathf.Max(0f,palmTimer-dt*2.5f);
                float palm=Mathf.Clamp01(palmTimer/ShrineDomainConfig.PalmHeatSeconds);
                if(both){KeepIndexOpen(L);KeepIndexOpen(R);Haptic(L,.1f);Haptic(R,.1f);}
                if(flames&&palm>0f){flames.PalmHeat(L,now,palm,1f);flames.PalmHeat(R,now,palm,1f);flames.HeatAir(user,L,R,now,palm,1f);}
                if(both&&sep<ShrineDomainConfig.ArrowTogether)
                {arrowHeld=true;arrowDrawnPulse=false;arrowSince=now;Haptic(L,1f);Haptic(R,1f);}
                return false;
            }
            if(!GriplessArrow(user,L,R,pl,pr,both,solo))return false;
            if(!solo)Loosed(user);
            return true;
        }

        /// <summary>R61 (Without Conditions): no Grip - keep both Triggers held, pull one hand back like a bow (the hand
        /// further back is the drawing hand) and let go of a Trigger: once drawn 30cm it fires along the draw line,
        /// from the drawing hand through the front hand; let go before that and the arrow goes out. The arrow flies
        /// and lands as before. Returns true once loosed.</summary>
        private bool GriplessArrow(Creature user,RagdollHand L,RagdollHand R,Vector3 pl,Vector3 pr,bool both,bool solo)
        {
            float now=ShrineNomad.ShrineFocusTime.Now;
            float sep=Vector3.Distance(pl,pr);
            Camera cam=Camera.main;
            Vector3 look=cam?cam.transform.forward:user.transform.forward;
            Vector3 head=cam?cam.transform.position:user.transform.position;
            bool leftFront=Vector3.Dot(pl-head,look)>=Vector3.Dot(pr-head,look);
            RagdollHand front=leftFront?L:R;
            Vector3 fp=leftFront?pl:pr,np=leftFront?pr:pl;
            bool full=sep>=ShrineDomainConfig.ArrowDrawn;
            if(!both)
            {
                drawHand=null;
                if(!full){arrowHeld=false;return false;}   // not drawn: the arrow goes out
                Vector3 dir=fp-np;
                if(dir.sqrMagnitude<.0004f)dir=look;
                dir.Normalize();
                LaunchArrow(user,fp-dir*.19f,dir,solo);
                Haptic(L,1f);Haptic(R,1f);
                return true;
            }
            Vector3 drawn=fp-np;
            Vector3 aim=drawn.magnitude>.12f?drawn.normalized:look;
            if(full&&!arrowDrawnPulse){arrowDrawnPulse=true;Haptic(L,.8f);Haptic(R,.8f);}
            if(!full)arrowDrawnPulse=false;
            lastArrowTip=fp+aim*.07f;lastArrowAim=aim;
            if(flames)flames.FireArrow(fp,np,aim,now,now-arrowSince,sep,front);
            Haptic(L,.12f+(full?.2f:0f));Haptic(R,.12f+(full?.2f:0f));
            return false;
        }
        private static float Grip(RagdollHand h)
        {
            return h&&h.playerHand!=null&&h.playerHand.controlHand!=null?h.playerHand.controlHand.gripAxis:0f;
        }
        private static bool HasFurnace(RagdollHand h){return h&&h.caster!=null&&h.caster.spellInstance is ShrineFurnaceSpell;}

        // ---------- R58: the Domain Furnace without a domain (Without Conditions on) ----------
        private bool soloActive,soloRunning;
        /// <summary>The two-handed Domain Furnace has the Furnace spells: the regular Furnace stands aside.</summary>
        internal static bool FurnaceClaimed
        {
            get
            {
                if(instance!=null && (instance.soloRunning || (instance.arrowFlying && instance.flySolo)))return true;
                if(!ShrineFurnaceSettings.DomainWithoutConditions)return false;
                Creature u=Player.local?Player.local.creature:null;
                return u && HasFurnace(u.handLeft) && HasFurnace(u.handRight);
            }
        }
        /// <summary>Outside a domain: flies the arrow and runs the blast once loosed, or the two-hand gesture while
        /// Furnace is on both hands. Returns true while it owns the frame.</summary>
        private bool SoloTick(Creature user)
        {
            if(arrowFlying && flySolo)
            {
                if(flames)flames.Begin();
                if(user)FlyArrow(user);else arrowFlying=false;
                return true;
            }
            if(soloRunning)
            {
                if(flames)flames.Begin();
                fuga.Update();
                if(!fuga.Running){soloRunning=false;arrowHeld=false;palmTimer=0f;Debug.Log("[SHRINE Fuga] blast over (no domain)");}
                return true;
            }
            bool on=user && ShrineFurnaceSettings.DomainWithoutConditions && ShrineRuntime.IsActive &&
                    HasFurnace(user.handLeft) && HasFurnace(user.handRight);
            if(!on)
            {
                if(soloActive){soloActive=false;arrowHeld=false;drawHand=null;palmTimer=0f;furnaceLeftHeld=furnaceRightHeld=false;}
                return false;
            }
            if(!soloActive){soloActive=true;arrowHeld=false;drawHand=null;palmTimer=0f;}
            if(flames)flames.Begin();
            RagdollHand L=user.handLeft,R=user.handRight;
            furnaceLeftHeld=FurnaceHeld(L,furnaceLeftHeld);furnaceRightHeld=FurnaceHeld(R,furnaceRightHeld);
            Vector3 pl=ShrineDomainShared.Palm(L),pr=ShrineDomainShared.Palm(R);
            if(EasyFurnace(user,L,R,pl,pr,Vector3.Distance(pl,pr),furnaceLeftHeld&&furnaceRightHeld,ShrineNomad.ShrineFocusTime.Delta,true))
            {soloActive=false;ShrineDomainVanish.Clear();}
            return true;
        }

        /// <summary>The arrow has left the hand inside the domain: the domain holds (Blast) while it flies.</summary>
        private void Loosed(Creature user)
        {
            arrowHeld=false;
            blastStart=ShrineNomad.ShrineFocusTime.Now;state=State.Blast;
            Debug.Log("[SHRINE Domain] Furnace ignition released: the arrow is loosed");
        }

        private void BlastTick(float t)
        {
            if(ShrineDomainConfig.Closed)closedSpace.Tick(t);
            if(arrowFlying)
            {
                // The domain holds until it lands.
                FlyArrow(domainOwner);
                if(!domainExpired){slashes.Draw(t,1f);model.Tick(t,0f,0f);}
                debris.Update(t,1f,-1f,0f,centre);
                return;
            }
            fuga.Update();
            float b=fuga.SinceImpact;
            float hit=Mathf.Max(0f,b);
            // Slashes are consumed by the flash immediately.
            if(!domainExpired)slashes.Draw(t,b<0f?1f:Mathf.Clamp01(1f-hit/.35f));
            if(!domainExpired)model.Tick(t,Mathf.Clamp01(hit/1f),Mathf.Clamp01((hit-1.8f)/1.4f));
            debris.Update(t,1f,b<0f?-1f:hit,fuga.Fade,centre);
            if(!fuga.Running)End();
        }

        private bool endVortex,endInk;
        private void EndingTick(float t)
        {
            float e=(ShrineNomad.ShrineFocusTime.Now-endStart)/ShrineDomainConfig.EndFadeSeconds;
            if(e>=1f){End();return;}
            slashes.Draw(t,1f-e);
            // The opening played backwards: skulls/horns sink back, the jaw gapes then shuts, the shrine
            // sinks into the ground; then the vortex unwinds and the ink pulls back to your head.
            float s=e*ShrineDomainConfig.EndFadeSeconds,now=Time.unscaledTime;
            model.TickIntro(Mathf.Clamp01(1f-s/2.6f));
            if(ShrineDomainConfig.Closed)closedSpace.SetExpand(1f-Mathf.Clamp01((s-2.0f)/1.0f));
            if(s>=1.6f)
            {
                if(!endVortex){endVortex=true;intro.BeginVortex(shrineCentre,ShrineDomainModel.Footprint*1.1f);}
                intro.DrawVortex(1f-Mathf.Clamp01((s-1.6f)/1.3f),now,0);
            }
            // Closed: the black shell seals back round you before the chamber lets go.
            if(ShrineDomainConfig.Closed && s>=1.6f)
            {
                Camera cam=Camera.main;
                Vector3 head=cam?cam.transform.position:centre+Vector3.up*1.6f;
                float encR,encFloor;Enclosure(head,out encR,out encFloor);
                intro.DrawEnclosure(Mathf.Clamp01((s-1.6f)/1.1f),0f,head,encR,encFloor,0);
            }
            if(!ShrineDomainConfig.Closed && s>=2.3f)
            {
                if(!endInk)
                {
                    endInk=true;
                    Camera cam=Camera.main;
                    Vector3 head=cam?cam.transform.position:centre+Vector3.up*1.6f;
                    intro.BeginInk(head,cam?Vector3.ProjectOnPlane(cam.transform.forward,Vector3.up).normalized:introLook);
                }
                intro.DrawInk(1f-Mathf.Clamp01((s-2.3f)/.7f),now,0);
            }
            debris.Update(t,Mathf.Clamp01(heatTimer/ShrineDomainConfig.HeatSeconds)*(1f-e),-1f,e,centre);
            debris.DrawTint(1f-e,0f,0f);
        }

        private void End()
        {
            if(state==State.Intro){EndIntro();if(voice)Destroy(voice);voice=null;}
            model.Despawn();debris.Destroy();fuga.Stop();closedSpace.End();aura.End();
            woundDebt.Clear();colliderCache.Clear();
            state=State.Idle;SignHeld=false;
            cooldownUntil=ShrineNomad.ShrineFocusTime.Now+ShrineDomainConfig.Cooldown;sealSince=-1f;
            // Any domain ending locks Shrine/Furnace/Cleave out of the wheel for 20s.
            ShrineRestoration.NoteDomain();
            ShrineDomainLockout.Begin();
            arrowHeld=false;drawHand=null;if(!flySolo)arrowFlying=false;
            Debug.Log("[SHRINE Domain] Domain ended");
        }

        // ---------- damage / wounds ----------
        private void DomainDamage(float dt)
        {
            ShrineDomainPieces.Scan(centre,ShrineDomainConfig.Radius);
            tickAcc+=dt;
            if(tickAcc<ShrineDomainConfig.TickInterval)return;
            float step=tickAcc;tickAcc=0f;
            float pct=ShrineDomainConfig.PercentPerSecond,flat=ShrineDomainConfig.FlatPerSecond*(SignHeld?1.25f:1f);
            scratch.Clear();
            try{scratch.AddRange(Creature.allActive);}catch(Exception){return;}
            int woundsLeft=ShrineDomainConfig.MaxWoundsPerTick;
            float r2=ShrineDomainConfig.Radius*ShrineDomainConfig.Radius;
            foreach(Creature c in scratch)
            {
                if(!c||c.isPlayer)continue;
                if((c.transform.position-centre).sqrMagnitude>r2)continue;
                if(c.isKilled)
                {
                    // Anything that dies inside the domain, from any cause, is erased.
                    if(!ShrineDomainVanish.Handled(c))ShrineDomainVanish.Begin(c);
                    continue;
                }
                float hp=(pct*Mathf.Max(1f,c.maxHealth)+flat)*step;
                ShrineTechniqueDamage.Domain(c,hp);
                ShrineFurnaceMarks.MarkDomain(c);
                if(c.isKilled){ShrineDomainVanish.Begin(c);continue;}
                // ~9.5 skin-deep flesh wounds per second per creature.
                float debt;woundDebt.TryGetValue(c,out debt);
                debt+=ShrineDomainConfig.WoundsPerSecondPerCreature*step;
                Collider[] cols;
                // Mesh reconstruction and equipment can replace collider ownership.
                cols=c.GetComponentsInChildren<Collider>(false);
                while(debt>=1f&&woundsLeft>0)
                {
                    debt-=1f;woundsLeft--;
                    bool marked=false;
                    try{marked=ShrineDismantleBarrage.TryLightSlash(c,cols,true);}
                    catch(Exception e){Debug.LogWarning("[SHRINE Domain] Wound: "+e.Message);}
                    if(!marked){debt+=1f;break;} // retry on a later tick; do not silently lose the wound
                }
                woundDebt[c]=Mathf.Min(debt,3f);
            }
        }

        private void OnDestroy()
        {
            closedSpace.End();ShrineDomainPieces.Clear();
            if(instance==this)instance=null;
            if(state==State.Intro)EndIntro();
            intro.Destroy();
            slashes.Destroy();model.Despawn();debris.Destroy();
            ShrineDomainShared.DestroyMaterials();
        }
    }
}
