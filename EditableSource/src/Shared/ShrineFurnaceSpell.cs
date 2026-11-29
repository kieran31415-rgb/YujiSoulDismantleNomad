using System;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// FUGA (v0.8.50) - Sukuna's bow.
    /// 1. Tap trigger ONCE: voice cue, fire lights in that palm after ~1s.
    /// 2. Stack the other hand ABOVE the fire hand. A thin flame line joins
    ///    the hands; pull them 64cm+ apart to charge it (pulse), then bring
    ///    them back within ~29cm to compress it into a bright orb (pulse).
    /// 3. Squeeze GRIP on the other hand and pull it back toward you like a
    ///    bowstring. A flame arrow runs from that hand to the Fuga hand with
    ///    a fire limb and string; it locks (pulse) once drawn 30cm+ back.
    /// 4. RELEASE the grip: the arrow flies along the line from your drawing
    ///    hand through your Fuga hand. Tap the trigger again to cancel.
    /// Palm orientation is no longer a gate: only hand positions matter.
    ///
    /// SIMPLISTIC FURNACE (BOOK > Furnace Functionality, default ON): steps 1-2 are skipped. The ready,
    /// compressed fire appears on the Furnace hand at a trigger tap; grip it with the other hand (within
    /// ~45cm), pull back and let go (steps 3-4). Tap again to light the next one; a tap while lit puts it out.
    /// WITHOUT CONDITIONS: no Cleave/Dismantle marks needed and no attacker limit (Binding Vow or not).
    /// </summary>
    public sealed class ShrineFurnaceSpell : SpellCastCharge
    {
        private enum Phase { Idle, Invocation, Burning, Drawing, Ready }
        internal static string ModRoot;
        private Phase phase=Phase.Idle;
        private static ShrineFurnaceSpell chargeOwner;
        private SpellCaster caster;
        private RagdollHand lower;
        private RagdollHand upper;
        private ShrineFurnaceDriver driver;
        private ShrineFurnaceVisuals visuals;
        private ShrineFurnaceAudio audio;
        private ShrineFurnaceArmedPose castingPose, pullingPose;
        private bool triggerWasDown, gripDown, charged, primed;
        private bool reportedGripFailure;
        private float ignitionTime, peakSpan, lastStacked, nextDrawPulse;
        private bool connectorTouched;
        private int lastFrame=-1;
        // Simplistic Furnace: the fire is up and ready on `lower` (no ritual), waiting for the draw.
        private bool simpleReady, simpleDismissed;
        private float simpleRearmAt;
        private const float SimpleGrabReach=.45f;
        private const float SimpleRearmDelay=.6f;
        private const float TriggerThreshold=.62f;
        private const float GripOn=.55f, GripOff=.38f;
        private const float RequiredExtension=.64f;
        private const float ReturnDistance=.29f;
        private const float MinimumDraw=.30f;
        private const float StackGrace=.45f;
        private static readonly BindingFlags InputFlags=
            BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;

        public override void Load(SpellCaster sc)
        {
            base.Load(sc);
            caster=sc;
            if(driver)UnityEngine.Object.Destroy(driver);
            if(visuals)UnityEngine.Object.Destroy(visuals.gameObject);
            if(audio)UnityEngine.Object.Destroy(audio.gameObject);
            ResetState();
            lastFrame=-1;
            simpleDismissed=false;simpleRearmAt=0f;
            if(!sc)return;
            driver=sc.gameObject.AddComponent<ShrineFurnaceDriver>();
            driver.spell=this;
            GameObject fx=new GameObject("SHRINE Furnace persistent flame");
            visuals=fx.AddComponent<ShrineFurnaceVisuals>();
            visuals.Initialize();
            fx.SetActive(false);
            GameObject sound=new GameObject("SHRINE Furnace sound");
            audio=sound.AddComponent<ShrineFurnaceAudio>();
            audio.Initialize(ModRoot);
        }
        public override void Fire(bool active) { }
        public override void FireAxis(float axis) { }
        public override void UpdateCaster() { Tick(); }

        // A Furnace ritual in progress (from the cue until the arrow is fired or it's cancelled): telekinesis is
        // off on BOTH hands for that time.
        private static readonly System.Collections.Generic.HashSet<ShrineFurnaceSpell> rituals=new System.Collections.Generic.HashSet<ShrineFurnaceSpell>();
        internal static bool RitualActive{get{rituals.RemoveWhere(r=>r==null||r.phase==Phase.Idle||r.caster==null);return rituals.Count>0;}}
        private void ResetState()
        {
            if(ReferenceEquals(chargeOwner,this))chargeOwner=null;
            rituals.Remove(this);
            phase=Phase.Idle;
            simpleReady=false;
            lower=null;
            upper=null;
            triggerWasDown=false;
            gripDown=false;
            charged=false;
            primed=false;
            peakSpan=0f;
            ignitionTime=0f;
            lastStacked=-100f;
        }

        private void Stop()
        {
            ReleaseArmedHands();
            if(audio)audio.StopCrackle();
            if(visuals){visuals.Clear();visuals.gameObject.SetActive(false);}
            ResetState();
        }

        private static void Pulse(RagdollHand hand,float strength)
        {
            try
            {
                if(hand && hand.playerHand && hand.playerHand.controlHand!=null)
                    hand.playerHand.controlHand.HapticShort(strength);
            }
            catch(Exception){}
        }

        private void StartFire(RagdollHand hand,float now)
        {
            if(ShrineFurnaceArrow.Live || (chargeOwner!=null && !ReferenceEquals(chargeOwner,this)))return;
            chargeOwner=this;
            lower=hand;upper=null;
            phase=Phase.Invocation;
            rituals.Add(this);
            ignitionTime=now+1f;
            charged=false;primed=false;peakSpan=0f;connectorTouched=false;
            gripDown=false;
            lastStacked=-100f;
            if(audio)audio.Fuga(PalmCentre(hand));
            Pulse(hand,.25f);
            Debug.Log("[SHRINE] Fuga TAP: cue now, fire in one second");
        }

        /// <summary>Simplistic Furnace: the fire appears already compressed and ready on this hand.</summary>
        private void StartReady(RagdollHand hand,float now)
        {
            if(ShrineFurnaceArrow.Live || (chargeOwner!=null && !ReferenceEquals(chargeOwner,this)))return;
            chargeOwner=this;
            lower=hand;upper=null;
            phase=Phase.Burning;
            simpleReady=true;
            // Not a "ritual" yet (telekinesis stays on) until the other hand grips the fire.
            ignitionTime=now;
            charged=true;primed=true;peakSpan=RequiredExtension;connectorTouched=true;
            gripDown=false;
            lastStacked=now;
            if(audio){audio.Fuga(PalmCentre(hand));audio.BeginCrackle();}
            Pulse(hand,.35f);
            Debug.Log("[SHRINE] Simplistic Furnace: ready fire on the "+hand.side+" hand; grip it with the other hand and pull back");
        }

        /// <summary>Furnace may be lit now: Without Conditions, or the marks and (Binding Vow) attacker rule.</summary>
        private static bool ConditionsMet(bool unconditional)
        {
            if(unconditional)return true;
            if(ShrineBindingVows.FurnaceTradeOff && ShrineFurnaceEngagementGate.TooManyAttackers())return false;
            return ShrineFurnaceMarks.Satisfied();
        }

        internal void Tick()
        {
            if(lastFrame==Time.frameCount)return;
            lastFrame=Time.frameCount;
            if(!caster || !object.ReferenceEquals(caster.spellInstance,this) ||
               !ShrineRuntime.FurnaceOn)
            { Stop();return; }
            // Inside the Malevolent Shrine the regular Furnace is disabled; the domain
            // drives its own two-handed Furnace using these spell instances' triggers.
            if(ShrineDomainController.Active){Stop();return;}
            // R58: Sandbox > Domain Furnace Without Conditions: Furnace on both hands is the Domain Furnace (anywhere),
            // so the regular Furnace stands aside instead of lighting/dismissing a fire on each hand.
            ShrineDomainController.Ensure();
            if(ShrineDomainController.FurnaceClaimed){Stop();return;}

            RagdollHand hand=caster.ragdollHand;
            if(!hand || !hand.playerHand || hand.playerHand.controlHand==null ||
               hand.grabbedHandle || ShrineInputGuard.Blocked(hand))
            { Stop();return; }

            bool pressed=hand.playerHand.controlHand.useAxis>=TriggerThreshold;
            bool tapped=pressed && !triggerWasDown;
            triggerWasDown=pressed;
            float now=Time.unscaledTime;
            // BOOK > Furnace Functionality > Without Conditions lifts both rules below.
            bool unconditional=ShrineFurnaceSettings.Unconditional;
            bool simplistic=ShrineFurnaceSettings.Simplistic;
            // Switching Simplistic Furnace mid-ritual: start over in the chosen style.
            if(phase!=Phase.Idle && simpleReady!=simplistic && phase==Phase.Burning){Stop();triggerWasDown=pressed;return;}
            // Multiple living NPCs actively targeting the player forbid a
            // new Furnace ritual AND cancel any ritual already in progress.
            // Neutral proximity is not enough to trigger the restriction.
            if(!unconditional && ShrineBindingVows.FurnaceTradeOff &&
                (tapped || phase!=Phase.Idle) &&
                ShrineFurnaceEngagementGate.TooManyAttackers())
            {
                Debug.Log("[SHRINE] Furnace blocked/cancelled: two or more " +
                    "living enemies actively target the player");
                Stop();triggerWasDown=pressed;return;
            }
            // Furnace needs enemies already hit by both Cleave and Dismantle.
            if(tapped && phase==Phase.Idle && !unconditional && !ShrineFurnaceMarks.Satisfied())
            {
                Debug.Log("[SHRINE] Furnace needs a Cleave and a Dismantle landed in the last 30s"+
                    (ShrineBindingVows.FurnaceTradeOff?", with at most one hostile within 30m":""));
                triggerWasDown=pressed;return;
            }
            if(tapped)
            {
                if(phase==Phase.Idle)
                {
                    simpleDismissed=false;
                    if(simplistic)StartReady(hand,now);
                    else StartFire(hand,now);
                }
                else
                {
                    Debug.Log("[SHRINE] Fuga dismissed by second tap");
                    Stop();
                    // Simplistic: stays out until the next tap relights it.
                    if(simplistic)simpleDismissed=true;
                    triggerWasDown=pressed;
                    return;
                }
            }
            // R34: Simplistic Furnace no longer lights by itself; a trigger tap (above) lights the ready fire.
            if(phase==Phase.Idle || !lower || lower!=hand)return;
            if(!visuals)return;

            Vector3 palm=PalmCentre(hand);
            visuals.Clear();
            visuals.gameObject.SetActive(true);
            // Visual-only palm frame; collider origin and every gesture gate stay unchanged.
            visuals.SetHandFrame(hand.PalmDir,hand.transform.right);
            ShrineFurnaceAnchors.Apply(visuals,hand,palm);

            if(phase==Phase.Invocation)
            {
                if(now<ignitionTime)
                {
                    float k=Mathf.Clamp01(1f-(ignitionTime-now));
                    visuals.HandFlame(palm,now,.25f+.75f*k*k);
                    return;
                }
                phase=Phase.Burning;
                if(audio)audio.BeginCrackle();
                Pulse(hand,.35f);
                Debug.Log("[SHRINE] Fuga: fire lit");
            }

            visuals.HandFlame(palm,now,1f);
            // v0.8.41-44 persistent world-space ribbon rooted at the true palm.
            if(connectorTouched || phase==Phase.Drawing || phase==Phase.Ready)
                visuals.FadeHandTrail(now);
            else visuals.DrawOriginalHandTrail(palm,now);
            Creature user=Player.local==null?null:Player.local.creature;
            if(!user)return;
            RagdollHand other=lower==user.handLeft?user.handRight:user.handLeft;
            if(!other || !other.playerHand || other.playerHand.controlHand==null ||
               other.grabbedHandle)
            {
                if(phase==Phase.Drawing || phase==Phase.Ready)
                {
                    if(simpleReady){ReturnToReady(now);return;}
                    Stop();return;
                }
                if(simpleReady){DrawReadyFire(hand,palm,now);return;}
                charged=false;primed=false;
                return;
            }
            upper=other;
            Vector3 top=PalmCentre(upper);
            if(phase==Phase.Drawing || phase==Phase.Ready)
                top=upper.grip ? upper.grip.position : upper.playerHand.transform.position;
            // The drawing-hand grip is the bow nock. Rotating that palm must
            // not move the nock to a different face of its collider.
            float gripValue=ReadGrip(upper.playerHand.controlHand);
            bool grip=gripDown ? gripValue>=GripOff : gripValue>=GripOn;
            bool gripPressedNow=grip && !gripDown;
            Vector3 between=top-palm;
            float span=between.magnitude;
            Vector3 cameraForward=CameraForward();

            if(phase==Phase.Drawing || phase==Phase.Ready)
            {
                if(!grip)
                {
                    ReleaseArmedHands();
                    if(phase==Phase.Ready)
                    {
                        Vector3 direction=FurnaceAimedDirection(palm,top);
                        ShrineFurnaceArrow.Launch(palm-direction*.19f,direction,visuals.ArrowUp);
                        ShrineVfx.FireLaunch(palm,direction);
                        Pulse(hand,.5f);Pulse(upper,.5f);
                        Debug.Log("[SHRINE] Fuga fired along draw line");
                        // Simplistic: the next ready fire relights by itself shortly after.
                        if(simpleReady)simpleRearmAt=now+SimpleRearmDelay;
                        Stop();
                        return;
                    }
                    // Let go too early: back to the compressed orb.
                    if(simpleReady){ReturnToReady(now);return;}
                    phase=Phase.Burning;
                    gripDown=false;
                    lastStacked=now;
                    return;
                }
                Vector3 axis=(palm-top);
                axis=axis.sqrMagnitude>.0004f?axis.normalized:cameraForward;
                bool behind=Vector3.Dot(top-palm,cameraForward)<-.10f;
                bool aimed=Vector3.Dot(axis,cameraForward)>.30f;
                bool ready=span>=MinimumDraw && behind && aimed;
                if(ready && phase==Phase.Drawing)
                {
                    phase=Phase.Ready;
                    Pulse(hand,.45f);Pulse(upper,.45f);
                    Debug.Log("[SHRINE] Fuga arrow drawn: release grip to fire");
                }
                else if(!ready && phase==Phase.Ready)
                {
                    phase=Phase.Drawing;
                    ReleaseArmedHands();
                }
                if(phase==Phase.Ready)RequestArmedHands(lower,upper);
                if(now>=nextDrawPulse && !ready)
                {
                    nextDrawPulse=now+.12f;
                    Pulse(upper,Mathf.Clamp01(span/MinimumDraw)*.18f);
                }
                visuals.Bow(palm,top,now,span/MinimumDraw,phase==Phase.Ready);
                gripDown=grip;
                return;
            }

            // Simplistic Furnace: no pillar gestures. Gripping the ready fire with the other hand
            // (within reach) starts the draw directly.
            if(simpleReady)
            {
                DrawReadyFire(hand,palm,now);
                if(gripPressedNow && Vector3.Distance(top,palm)<=SimpleGrabReach)
                {
                    phase=Phase.Drawing;
                    rituals.Add(this);
                    nextDrawPulse=0f;
                    Pulse(upper,.3f);
                    Debug.Log("[SHRINE] Simplistic Furnace: fire gripped; pull back like a bowstring");
                }
                gripDown=grip;
                return;
            }
            // The non-Furnace palm must first physically PRESS the flame
            // palm; being vertically aligned across the room never starts
            // the pillar. Once touched, extending hands charges the bow.
            float horizontal=Vector3.ProjectOnPlane(between,Vector3.up).magnitude;
            if(!connectorTouched && span<=.16f && horizontal<=.13f)
            {
                connectorTouched=true;
                Debug.Log("[SHRINE] Furnace connector physically touched at "+span.ToString("F2")+"m");
            }
            bool stackedNow=connectorTouched && span<=1.9f &&
                horizontal<Mathf.Max(.30f,span*.45f);
            if(stackedNow)lastStacked=now;
            bool stacked=stackedNow || now-lastStacked<StackGrace;

            if(stacked)
            {
                if(span>peakSpan)peakSpan=span;
                if(!charged && span>=RequiredExtension)
                {
                    charged=true;
                    Pulse(hand,.4f);Pulse(upper,.4f);
                    Debug.Log("[SHRINE] Fuga pillar charged; bring hands together");
                }
                if(charged && !primed && span<=ReturnDistance)
                {
                    primed=true;
                    Pulse(hand,.4f);Pulse(upper,.4f);
                    Debug.Log("[SHRINE] Fuga compressed; grip to draw");
                }
                float charge01=Mathf.Clamp01(peakSpan/RequiredExtension);
                float squeeze=primed?1f:Mathf.Clamp01(1f-(span-.10f)/.37f);
                visuals.Pillar(palm,top,now,charge01,squeeze,charged,primed);
            }
            else
            {
                // Hands parted for good: pillar collapses, start over.
                charged=false;primed=false;peakSpan=0f;connectorTouched=false;
            }

            if(primed && gripPressedNow && span<=ReturnDistance+.14f)
            {
                phase=Phase.Drawing;
                nextDrawPulse=0f;
                Debug.Log("[SHRINE] Fuga grip latched; pull back like a bowstring");
            }
            gripDown=grip;
        }

        /// <summary>Simplistic Furnace: the compact, primed fire sitting on the Furnace palm.</summary>
        private void DrawReadyFire(RagdollHand hand,Vector3 palm,float now)
        {
            Vector3 up=hand.PalmDir.sqrMagnitude>.2f?hand.PalmDir.normalized:hand.transform.up;
            visuals.Pillar(palm,palm+up*.11f,now,1f,1f,true,true);
        }
        /// <summary>Simplistic Furnace: the draw was let go early (or the drawing hand got busy): back to the ready fire.</summary>
        private void ReturnToReady(float now)
        {
            ReleaseArmedHands();
            rituals.Remove(this);
            phase=Phase.Burning;
            gripDown=false;
            lastStacked=now;
        }

        // A real bow aims from the DRAWING hand through the front hand.
        // Never replace that line with the camera gaze: it made the arrow
        // seem to fire from the wrong place, even when drawn correctly.
        private static Vector3 FurnaceAimedDirection(Vector3 flamePalm,Vector3 drawHand)
        {
            Vector3 direction=flamePalm-drawHand;
            if(direction.sqrMagnitude<.0004f)direction=CameraForward();
            direction.Normalize();
            Debug.Log("[SHRINE] Furnace physical BOW aim="+direction.ToString("F2")+
                " hand-separation="+Vector3.Distance(flamePalm,drawHand).ToString("F2"));
            return direction;
        }

        // Quest's PlayerHand/controller transform can be located around the
        // THUMB. The skinned hand's actual palm collider is our physical
        // anchor for ignition, trail, BOTH pillar endpoints and compression.
        private static Vector3 PalmCentre(RagdollHand hand)
        {
            if(!hand)return Vector3.zero;
            Vector3 middle=hand.palmCollider ? hand.palmCollider.bounds.center :
                hand.transform.position;
            // PalmDir is the FRONT/inside face normal used for palm-up gestures.
            // Using its negative placed the fire behind the knuckles on Quest.
            Vector3 outward=hand.PalmDir;
            if(outward.sqrMagnitude<.2f)outward=hand.transform.up;
            outward.Normalize();
            if(hand.palmCollider)
            {
                // ClosestPoint probes the outer face even when the palm rotates.
                Vector3 surface=hand.palmCollider.ClosestPoint(middle+outward*.20f);
                if((surface-middle).sqrMagnitude>.000025f &&
                   Vector3.Dot(surface-middle,outward)>0f)
                    middle=surface;
                else middle+=outward*.025f;
            }
            // 1cm above the front palm surface: no floating fire behind the hand.
            return middle+outward*.010f;
        }

        private void RequestArmedHands(RagdollHand front,RagdollHand drawing)
        {
            if(front)
            {
                if(!castingPose)castingPose=front.GetComponent<ShrineFurnaceArmedPose>();
                if(!castingPose)castingPose=front.gameObject.AddComponent<ShrineFurnaceArmedPose>();
                castingPose.Request(front,false);
            }
            if(drawing)
            {
                if(!pullingPose)pullingPose=drawing.GetComponent<ShrineFurnaceArmedPose>();
                if(!pullingPose)pullingPose=drawing.gameObject.AddComponent<ShrineFurnaceArmedPose>();
                pullingPose.Request(drawing,true);
            }
        }
        private void ReleaseArmedHands()
        {
            if(castingPose)castingPose.Release();
            if(pullingPose)pullingPose.Release();
        }

        private static Vector3 CameraForward()
        {
            Camera cam=Camera.main;
            return cam?cam.transform.forward:Vector3.forward;
        }
        private float ReadGrip(object controller)
        {
            if(controller==null)return 0f;
            try
            {
                for(Type t=controller.GetType();t!=null;t=t.BaseType)
                {
                    foreach(string name in new[]{"gripAxis","grabAxis","grip",
                        "gripValue","grabValue","gripPressed","grabPressed"})
                    {
                        FieldInfo f=t.GetField(name,InputFlags);
                        object v=f!=null?f.GetValue(controller):null;
                        if(v==null)
                        {
                            PropertyInfo p=t.GetProperty(name,InputFlags);
                            if(p!=null && p.GetIndexParameters().Length==0)
                                v=p.GetValue(controller,null);
                        }
                        if(v is float)return (float)v;
                        if(v is bool)return (bool)v?1f:0f;
                        if(v is double)return (float)(double)v;
                    }
                }
            }
            catch(Exception e)
            {
                if(!reportedGripFailure)
                {
                    reportedGripFailure=true;
                    Debug.LogWarning("[SHRINE] Furnace offhand grip read: "+
                        e.GetBaseException().Message);
                }
            }
            return 0f;
        }

        public override void Unload()
        {
            Stop();
            if(driver)UnityEngine.Object.Destroy(driver);
            if(visuals)UnityEngine.Object.Destroy(visuals.gameObject);
            if(audio)UnityEngine.Object.Destroy(audio.gameObject);
            driver=null;visuals=null;audio=null;caster=null;
            base.Unload();
        }
    }

    public sealed class ShrineFurnaceDriver : MonoBehaviour
    {
        internal ShrineFurnaceSpell spell;
        private void Update(){if(spell!=null)spell.Tick();}
    }
}
