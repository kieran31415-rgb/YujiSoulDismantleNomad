using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Furnace: trigger -> Fuga cue -> one-second ignition -> persistent
    /// hand-drawn fire -> second palm-down hand compresses the fire into a
    /// pillar -> draw that hand backwards to forge an arrow -> release the
    /// original trigger to fire. No domain dependencies or external prefabs.
    /// </summary>
    public sealed class ShrineFurnaceSpell : SpellCastCharge
    {
        private enum Phase { Idle, Invocation, Fire, Primed, Arrow }
        internal static string ModRoot;
        private Phase phase;
        private SpellCaster caster;
        private RagdollHand lower;
        private RagdollHand upper;
        private ShrineFurnaceDriver driver;
        private ShrineFurnaceVisuals visuals;
        private ShrineFurnaceAudio audio;
        private bool down;
        private float ignitionTime;
        private Vector3 primedAt, lastForward;
        private int lastFrame=-1;
        private const float Trigger=0.62f;

        public override void Load(SpellCaster sc)
        {
            base.Load(sc);
            caster=sc;
            if(driver)UnityEngine.Object.Destroy(driver);
            if(visuals)UnityEngine.Object.Destroy(visuals.gameObject);
            if(audio)UnityEngine.Object.Destroy(audio.gameObject);
            phase=Phase.Idle; down=false; lastFrame=-1;
            if(!sc)return;
            driver=sc.gameObject.AddComponent<ShrineFurnaceDriver>();
            driver.spell=this;
            GameObject fx=new GameObject("SHRINE Furnace flame trail");
            visuals=fx.AddComponent<ShrineFurnaceVisuals>();
            visuals.Initialize();
            fx.SetActive(false);
            GameObject sound=new GameObject("SHRINE Furnace audio");
            audio=sound.AddComponent<ShrineFurnaceAudio>();
            audio.Initialize(ModRoot);
        }

        public override void Fire(bool active) {}
        public override void FireAxis(float axis) {}
        public override void UpdateCaster() { Tick(); }

        internal void Tick()
        {
            if(lastFrame==Time.frameCount)return;
            lastFrame=Time.frameCount;
            if(caster==null || !Object.ReferenceEquals(caster.spellInstance,this) ||
               !ShrineRuntime.CanWeak)
            {
                Cancel();
                return;
            }
            RagdollHand hand=caster.ragdollHand;
            if(!hand || !hand.playerHand ||
               hand.playerHand.controlHand==null || hand.grabbedHandle)
            {
                Cancel();
                return;
            }
            float axis=hand.playerHand.controlHand.useAxis;
            bool pressed=axis>=Trigger;
            float now=Time.unscaledTime;
            if(pressed && !down && phase==Phase.Idle)
            {
                lower=hand;upper=null;phase=Phase.Invocation;
                ignitionTime=now+1.0f;
                lastForward=hand.PointDir.sqrMagnitude>.1f
                    ? hand.PointDir.normalized : CameraForward();
                if(audio)audio.Fuga(hand.playerHand.transform.position);
                Debug.Log("[SHRINE] Furnace: Fuga invoked; fire starts in 1 second");
            }
            if(!pressed && down)
            {
                if(phase==Phase.Arrow && lower)
                {
                    Vector3 direction=lastForward;
                    if(direction.sqrMagnitude<.1f)direction=CameraForward();
                    Vector3 from=lower.playerHand.transform.position+
                        direction.normalized*.25f;
                    ShrineFurnaceArrow.Launch(from,direction.normalized);
                    Debug.Log("[SHRINE] Furnace: fire arrow launched");
                }
                Cancel();
                down=false;
                return;
            }
            down=pressed;
            if(!pressed || phase==Phase.Idle)return;
            if(!lower || lower!=hand)
            {Cancel();return;}
            if(phase==Phase.Invocation)
            {
                if(now<ignitionTime)return;
                phase=Phase.Fire;
                if(visuals)visuals.gameObject.SetActive(true);
                if(audio)audio.BeginCrackle();
                Debug.Log("[SHRINE] Furnace: live persistent fire trail");
            }
            if(phase==Phase.Fire || phase==Phase.Primed || phase==Phase.Arrow)
            {
                Vector3 at=lower.playerHand.transform.position+
                    lower.PalmDir.normalized*.075f;
                if(visuals)visuals.DrawTrail(at,now);
                if(phase==Phase.Arrow)
                {
                    if(visuals)visuals.DrawArrow(at,ArrowDirection(),now);
                    return;
                }
                Creature user=Player.local==null?null:Player.local.creature;
                if(!user)return;
                upper=lower==user.handLeft ? user.handRight : user.handLeft;
                if(!upper || !upper.playerHand || upper.grabbedHandle ||
                   upper.playerHand.controlHand==null)
                {phase=Phase.Fire;if(visuals)visuals.Column(false,at,at,now);return;}
                Vector3 top=upper.playerHand.transform.position;
                Vector3 diff=top-at;
                float span=diff.magnitude;
                bool lowerUp=Vector3.Dot(lower.PalmDir.normalized,Vector3.up)>.28f;
                bool upperDown=Vector3.Dot(upper.PalmDir.normalized,Vector3.down)>.28f;
                bool aligned=diff.y>.065f && span<.47f &&
                    Vector3.ProjectOnPlane(diff,Vector3.up).magnitude<.28f;
                bool column=lowerUp && upperDown && aligned;
                if(!column && phase==Phase.Fire)
                {if(visuals)visuals.Column(false,at,top,now);return;}
                if(column)
                {
                    
                    if(visuals)visuals.Column(true,at,top,now);
                    if(span<.215f && phase==Phase.Fire)
                    {
                        primedAt=top;phase=Phase.Primed;
                        Debug.Log("[SHRINE] Furnace: compressed fire column, draw upper hand back");
                    }
                }
                else if(visuals)visuals.Column(false,at,top,now);
                if(phase==Phase.Primed)
                {
                    // Pull the noncasting hand backwards after compressing
                    // the pillar, exactly the stated two-handed gesture.
                    Vector3 pull=top-primedAt;
                    float backward=-Vector3.Dot(pull,CameraForward());
                    if((pull.magnitude>.30f && backward>.11f) ||
                       (pull.magnitude>.42f && span>.32f))
                    {
                        phase=Phase.Arrow;
                        lastForward=ArrowDirection();
                        if(visuals)visuals.Column(false,at,top,now);
                        Debug.Log("[SHRINE] Furnace: fire arrow formed; release casting trigger to shoot");
                    }
                }
            }
        }

        private Vector3 ArrowDirection()
        {
            if(lower && lower.PointDir.sqrMagnitude>.4f)
            {
                Vector3 pointed=lower.PointDir.normalized;
                Vector3 forward=CameraForward();
                // A lowered palm faces UP, so its finger direction rather
                // than its palm normal must aim the eventual arrow.
                if(Vector3.Dot(pointed,forward)>.05f)return pointed;
            }
            return CameraForward();
        }
        private static Vector3 CameraForward()
        {
            Camera cam=Camera.main;
            return cam?cam.transform.forward:Vector3.forward;
        }
        private void Cancel()
        {
            if(audio)audio.StopCrackle();
            if(visuals)visuals.gameObject.SetActive(false);
            phase=Phase.Idle;lower=null;upper=null;
            down=false;
        }
        public override void Unload()
        {
            Cancel();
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
