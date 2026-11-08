using System;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// FUGA (v0.8.44)
    /// Tap trigger ONCE to summon: voice -> 1s -> persistent world fire.
    /// Stack opposite palms, extend pillar beyond 1m, reunite palms,
    /// press grip on the non-Fuga hand, draw that hand BACK to form arrow,
    /// RELEASE THAT GRIP to shoot. Trigger never has to be held.
    /// Deactivation of The Fallen, spell unequip, or a second tap cancels.
    /// </summary>
    public sealed class ShrineFurnaceSpell : SpellCastCharge
    {
        private enum Phase { Idle, Invocation, Fire, Column, ReadyGrip, Drawing, ArrowReady }
        internal static string ModRoot;
        private Phase phase=Phase.Idle;
        private SpellCaster caster;
        private RagdollHand lower;
        private RagdollHand upper;
        private ShrineFurnaceDriver driver;
        private ShrineFurnaceVisuals visuals;
        private ShrineFurnaceAudio audio;
        private bool triggerWasDown, gripWasDown, extended;
        private bool reportedGripFailure;
        private float ignitionTime, peakSpan;
        private Vector3 upperStart, lowerStart, arrowForward;
        private int lastFrame=-1;
        private const float TriggerThreshold=.62f;
        private const float GripThreshold=.63f;
        private const float MaximumColumnSpan=1.8f;
        private const float RequiredExtension=.64f;
        private const float ReturnDistance=.29f;
        private const float MinimumDraw=.29f;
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

        private void ResetState()
        {
            phase=Phase.Idle;
            lower=null;
            upper=null;
            triggerWasDown=false;
            gripWasDown=false;
            extended=false;
            peakSpan=0f;
            ignitionTime=0f;
        }

        private void Stop()
        {
            if(audio)audio.StopCrackle();
            if(visuals)visuals.gameObject.SetActive(false);
            ResetState();
        }

        private void StartFire(RagdollHand hand,float now)
        {
            lower=hand;upper=null;
            phase=Phase.Invocation;
            ignitionTime=now+1f;
            extended=false;peakSpan=0f;
            gripWasDown=false;
            arrowForward=GetForward();
            if(audio)audio.Fuga(hand.playerHand.transform.position);
            Debug.Log("[SHRINE] Fuga TAP: cue now, fire in one second; no trigger hold");
        }

        internal void Tick()
        {
            if(lastFrame==Time.frameCount)return;
            lastFrame=Time.frameCount;
            if(!caster || !object.ReferenceEquals(caster.spellInstance,this) ||
               !ShrineRuntime.IsActive)
            { Stop();return; }

            RagdollHand hand=caster.ragdollHand;
            if(!hand || !hand.playerHand || hand.playerHand.controlHand==null ||
               hand.grabbedHandle)
            { Stop();return; }

            bool pressed=hand.playerHand.controlHand.useAxis>=TriggerThreshold;
            bool tapped=pressed && !triggerWasDown;
            triggerWasDown=pressed;
            float now=Time.unscaledTime;
            if(tapped)
            {
                if(phase==Phase.Idle)StartFire(hand,now);
                else
                {
                    // Tap again to dismiss if not already shooting. Prevent
                    // self-retriggering while the trigger is held.
                    Debug.Log("[SHRINE] Fuga dismissed by second tap");
                    Stop();
                    triggerWasDown=pressed;
                    return;
                }
            }
            if(phase==Phase.Idle || !lower || lower!=hand)return;

            Vector3 palm=hand.playerHand.transform.position+
                hand.PalmDir.normalized*.075f;

            if(phase==Phase.Invocation)
            {
                if(now<ignitionTime)
                {
                    if(visuals)
                    {
                        float k=Mathf.Clamp01(1f-(ignitionTime-now));
                        visuals.gameObject.SetActive(true);
                        visuals.Core(palm,Mathf.Lerp(.015f,.085f,k*k),now);
                        visuals.Sparkle(palm,now,k);
                    }
                    return;
                }
                phase=Phase.Fire;
                if(visuals)visuals.gameObject.SetActive(true);
                if(audio)audio.BeginCrackle();
                Debug.Log("[SHRINE] Fuga: sustained fire ignition");
            }

            if(visuals)visuals.DrawTrail(palm,now);
            Creature user=Player.local==null?null:Player.local.creature;
            if(!user)return;
            RagdollHand other=lower==user.handLeft?user.handRight:user.handLeft;
            if(!other || !other.playerHand || other.playerHand.controlHand==null ||
               other.grabbedHandle)
            {
                if(phase==Phase.Drawing || phase==Phase.ArrowReady)
                {
                    Stop();return;
                }
                phase=Phase.Fire;
                if(visuals)visuals.Column(false,palm,palm,now);
                return;
            }
            upper=other;
            Vector3 top=upper.playerHand.transform.position;
            bool grip=ReadGrip(upper.playerHand.controlHand)>=GripThreshold;
            Vector3 between=top-palm;
            float distance=between.magnitude;
            bool up=Vector3.Dot(lower.PalmDir.normalized,Vector3.up)>.25f;
            bool down=Vector3.Dot(upper.PalmDir.normalized,Vector3.down)>.25f;
            float horizontal=Vector3.ProjectOnPlane(between,Vector3.up).magnitude;
            bool aligned=up && down && between.y>.055f &&
                distance<=MaximumColumnSpan &&
                horizontal<Mathf.Lerp(.25f,.55f,
                    Mathf.Clamp01(distance/MaximumColumnSpan));

            if(phase==Phase.Drawing || phase==Phase.ArrowReady)
            {
                if(phase==Phase.Drawing)
                {
                    if(!grip)
                    {
                        phase=Phase.ReadyGrip;
                        gripWasDown=false;
                        Debug.Log("[SHRINE] Fuga draw interrupted: re-grip to draw");
                        return;
                    }
                    // Offhand moves BACK relative to casting hand; the Fuga
                    // palm can also be physically drawn back with it.
                    Vector3 draw=top-upperStart;
                    Vector3 relativeDraw=draw-(hand.playerHand.transform.position-lowerStart);
                    Vector3 backward=-arrowForward.normalized;
                    float backwards=Mathf.Max(Vector3.Dot(draw,backward),
                        Vector3.Dot(relativeDraw,backward));
                    if(backwards>=.18f &&
                       (draw.magnitude>=MinimumDraw ||
                        relativeDraw.magnitude>=MinimumDraw))
                    {
                        phase=Phase.ArrowReady;
                        Debug.Log("[SHRINE] Fuga arrow nocked: release offhand GRIP to fire");
                    }
                }
                if(phase==Phase.ArrowReady)
                {
                    if(visuals)visuals.DrawArrow(palm,arrowForward,now);
                    if(!grip && gripWasDown)
                    {
                        Vector3 direction=arrowForward.sqrMagnitude>.5f
                            ? arrowForward.normalized : GetForward();
                        ShrineFurnaceArrow.Launch(palm+direction*.28f,direction);
                        Debug.Log("[SHRINE] Fuga fired on OFFHAND GRIP release");
                        Stop();
                        return;
                    }
                }
                gripWasDown=grip;
                return;
            }

            if(aligned)
            {
                if(visuals)visuals.Column(true,palm,top,now);
                if(distance>peakSpan)peakSpan=distance;
                if(distance>=RequiredExtension && !extended)
                {
                    extended=true;
                    Debug.Log("[SHRINE] Furnace pillar extended; reunite hands");
                }
                if(extended && distance<=ReturnDistance)
                {
                    if(phase!=Phase.ReadyGrip)
                    {
                        phase=Phase.ReadyGrip;
                        Debug.Log("[SHRINE] Furnace palms reunited; grip opposite hand to draw");
                    }
                }
                else phase=Phase.Column;
            }
            else
            {
                if(visuals)visuals.Column(false,palm,top,now);
                if(phase==Phase.ReadyGrip && distance>.42f)
                    phase=Phase.Column;
                else if(phase==Phase.Column && !extended)
                    phase=Phase.Fire;
            }

            // Only grip AFTER extension and return. Merely hovering hands
            // close together must never form the arrow.
            if(phase==Phase.ReadyGrip && extended && aligned &&
               distance<=ReturnDistance && grip && !gripWasDown)
            {
                phase=Phase.Drawing;
                upperStart=top;
                lowerStart=hand.playerHand.transform.position;
                arrowForward=GetForward();
                if(arrowForward.sqrMagnitude<.5f)
                    arrowForward=Vector3.forward;
                if(visuals)visuals.Column(false,palm,top,now);
                Debug.Log("[SHRINE] Furnace offhand GRIP latched; pull backwards");
            }
            gripWasDown=grip;
        }

        private Vector3 GetForward()
        {
            if(lower && lower.PointDir.sqrMagnitude>.5f)
            {
                Vector3 pointed=lower.PointDir.normalized;
                Vector3 view=CameraForward();
                if(Vector3.Dot(pointed,view)>.08f)return pointed;
            }
            return CameraForward();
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
