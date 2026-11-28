using System;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Repeatable, genuine rigidbody air-hops while Incarnated.
    /// Reads Quest's real PlayerControl.jumpPressed rising edge; respects
    /// the natural ground jump and does not reset its cooldown midair.
    /// </summary>
    internal sealed class ShrineIncarnationAirJumps : MonoBehaviour
    {
        private Creature owner;
        private Locomotion jumpSource;
        private float lastGroundLaunch=-10f;
        private float heldThrustRemaining,heldThrustRate;
        private PlayerControl control;
        private Rigidbody body;
        private FieldInfo jumpPressed;
        private bool lastDown, warned, warnedBody;
        private float nextHop, nextResolve;
        private int hopPhysicsFrames;
        private float pendingUpwardSpeed, hopStartY, hopDiagnosticAt;
        private static readonly BindingFlags MemberFlags=
            BindingFlags.Public|BindingFlags.NonPublic|
            BindingFlags.Instance|BindingFlags.Static;

        internal void Bind(Creature creature)
        {
            Disable();
            owner=creature;
            control=null;body=null;
            jumpPressed=null;lastDown=false;
            warned=false;warnedBody=false;
            nextHop=Time.unscaledTime+.3f;
            nextResolve=0f;
            hopPhysicsFrames=0;pendingUpwardSpeed=0f;heldThrustRemaining=0f;
            hopDiagnosticAt=0f;
            enabled=true;
            Resolve();
        }
        private void Update()
        {
            if(!ShrineRuntime.IsActive || !owner || owner.isKilled ||
               owner.locomotion==null)
            {enabled=false;return;}
            if(!control || !body)
            {
                if(Time.unscaledTime>=nextResolve)
                {
                    nextResolve=Time.unscaledTime+1f;
                    Resolve();
                }
            }
            if(hopDiagnosticAt>0f && Time.unscaledTime>=hopDiagnosticAt)
            {
                hopDiagnosticAt=0f;
                if(body)Debug.Log("[SHRINE] Air hop actual deltaY="+
                    (body.position.y-hopStartY).ToString("F2")+
                    "m, vertical velocity="+body.velocity.y.ToString("F2")+
                    "m/s");
            }
            if(!control || jumpPressed==null)return;
            bool pressed;
            try {pressed=(bool)jumpPressed.GetValue(control);}
            catch(Exception e)
            {
                if(!warned)
                {warned=true;Debug.LogWarning("[SHRINE] Air hop button: "+e.Message);}
                return;
            }
            bool rising=pressed && !lastDown;
            lastDown=pressed;
            // Never jump while grounded. Player's live locomotion can be a
            // distinct component from Creature.locomotion on Quest.
            Locomotion current=Player.local!=null && Player.local.creature==owner &&
                Player.local.locomotion ? Player.local.locomotion : owner.locomotion;
            if(!rising || !current)return;
            if(current.isGrounded)
            {
                // The native OnJumpEvent schedules the calibrated ground launch.
                return;
            }
            // BOOK > CE Reinforcement & Output > Double Jumps: off = no mid-air jumps.
            if(!ShrineOutputSettings.DoubleJumps)return;
            if(Time.unscaledTime<nextHop)return;
            if(!body)
            {
                if(!warnedBody)
                {
                    warnedBody=true;
                    Debug.LogWarning("[SHRINE] Air hop lacks player locomotion Rigidbody");
                }
                return;
            }
            nextHop=Time.unscaledTime+ShrineIncarnationProgress.AirHopCooldown;
            float currentY=body.velocity.y;
            // An air hop sets only vertical velocity. Head direction, fist
            // position, horizontal movement and existing grip remain intact.
            // 0.8.85 used 5*sqrt(2*.5)=5m/s for an air-hop.
            // Solve for twice that real peak under current gravity/drag.
            // This is independent of the new 5x/10x GROUND jump.
            float step=Time.fixedDeltaTime/Mathf.Max(.0001f,
                TimeManager.GetTimeStepMultiplier());
            float gravity=Physics.gravity.magnitude*Mathf.Max(.01f,
                current.customGravity!=0f?current.customGravity:1f);
            float drag=current.flyDrag;
            float oldPeak=ShrineJumpMath.Peak(5f,gravity,drag,step);
            float hopSpeed=oldPeak>.001f ? ShrineJumpMath.LaunchForHeight(
                oldPeak*ShrineIncarnationProgress.AirHopHeightScale*
                (ShrineFocusPlayer.IsHyperfocusActive(owner) ?
                 ShrineIncarnationProgress.HyperfocusAirHopBonus : 1f),
                gravity,drag,step) : 5f*Mathf.Sqrt(2f);
            // Set an ABSOLUTE takeoff velocity on the next physics step.
            // Adding upward force atop a falling or ongoing jump previously
            // yielded increasingly high hops and 2.6m in only .28 seconds.
            // Same hold-to-extend launch as every other Fallen jump: a short
            // takeoff, then sustained thrust while jump stays held (real time).
            BeginHeldLaunch(hopSpeed);
            hopStartY=body.position.y;
            hopDiagnosticAt=Time.unscaledTime+.28f;
            PlayJumpEffect();
            Debug.Log("[SHRINE] Incarnation air hop: "+
                ShrineIncarnationProgress.Fingers+"F, height factor "+(ShrineIncarnationProgress.AirHopHeightScale*(ShrineFocusPlayer.IsHyperfocusActive(owner)?ShrineIncarnationProgress.HyperfocusAirHopBonus:1f)).ToString("F2")+", upward speed "+
                hopSpeed.ToString("F2")+"m/s, cooldown 0.30s");
        }

        private void FixedUpdate()
        {
            Locomotion current=Player.local!=null && Player.local.creature==owner &&
                Player.local.locomotion ? Player.local.locomotion :
                owner?owner.locomotion:null;
            if(!ShrineRuntime.IsActive || !owner || !body || !current)return;
            if(heldThrustRemaining>0f && hopPhysicsFrames<=0)
            {
                bool held=control && jumpPressed!=null && (bool)jumpPressed.GetValue(control);
                if(!held){heldThrustRemaining=0f;}
                else
                {
                    float dt=Time.fixedUnscaledDeltaTime;
                    float impulse=Mathf.Min(heldThrustRemaining,heldThrustRate*dt);
                    heldThrustRemaining-=impulse;
                    Vector3 v=body.velocity;
                    v.y+=ShrineFocusPlayer.EncodeVertical(impulse);
                    body.velocity=v;
                }
            }
            if(hopPhysicsFrames<=0)return;
            // Exactly one physics tick; do not keep re-adding velocity.
            Vector3 velocity=body.velocity;
            velocity.y=ShrineFocusPlayer.EncodeVertical(pendingUpwardSpeed);
            body.velocity=velocity;
            hopPhysicsFrames=0;
        }

        // 20% of the launch speed is instant; the other 80% is applied over
        // 0.35s real time only while the jump button is still held, so tapping
        // gives a short hop and holding gives the full height.
        private void BeginHeldLaunch(float totalSpeed)
        {
            heldThrustRemaining=totalSpeed*.8f;
            heldThrustRate=heldThrustRemaining/.35f;
            pendingUpwardSpeed=totalSpeed*.2f;
            hopPhysicsFrames=1;
        }

        private void GroundJump()
        {
            if(!ShrineRuntime.IsActive || !owner || !body || !jumpSource ||
               !jumpSource.isGrounded)return;
            if(Time.unscaledTime-lastGroundLaunch<.15f){jumpSource.isJumping=false;return;}
            lastGroundLaunch=Time.unscaledTime;
            // Stop the native prolonged thrust before the next physics simulation.
            jumpSource.isJumping=false;
            float step=Time.fixedDeltaTime/Mathf.Max(.0001f,TimeManager.GetTimeStepMultiplier());
            float gravity=Physics.gravity.magnitude*Mathf.Max(.01f,
                jumpSource.customGravity!=0f?jumpSource.customGravity:1f);
            float drag=jumpSource.flyDrag;
            float normal=ShrineJumpMath.NativePeak(jumpSource.jumpGroundForce,
                jumpSource.jumpMaxDuration,gravity,drag,step);
            if(normal<=.001f)return;
            float targetHeight=ShrineFocusPlayer.IsHyperfocusActive(owner) ?
                ShrineIncarnationProgress.HyperfocusJump : ShrineIncarnationProgress.Jump;
            // Hold jump to go higher, in every Fallen mode (not only Hyperfocus).
            // The thrust runs in real time and goes through EncodeVertical, so
            // under Hyperfocus the player is not slowed by the world time scale.
            BeginHeldLaunch(ShrineJumpMath.LaunchForHeight(
                normal*targetHeight,gravity,drag,step));
            nextHop=Time.unscaledTime+ShrineIncarnationProgress.AirHopCooldown;
        }

        private void Resolve()
        {
            if(!control)
            {
                try
                {
                    FieldInfo local=typeof(PlayerControl).GetField("local",
                        MemberFlags);
                    if(local!=null)
                        control=local.GetValue(null) as PlayerControl;
                }
                catch { }
                if(!control)
                    control=UnityEngine.Object.FindObjectOfType(
                        typeof(PlayerControl)) as PlayerControl;
                if(control!=null)
                    jumpPressed=control.GetType().GetField(
                        "jumpPressed",MemberFlags);
            }
            if(!body && owner && owner.locomotion)
            {
                Locomotion loc=Player.local!=null && Player.local.creature==owner &&
                    Player.local.locomotion ? Player.local.locomotion : owner.locomotion;
                if(jumpSource!=loc)
                {
                    if(jumpSource)jumpSource.OnJumpEvent-=GroundJump;
                    jumpSource=loc;jumpSource.OnJumpEvent+=GroundJump;
                }
                if(loc.physicBody!=null)
                    body=loc.physicBody.rigidBody;
                if(!body)body=loc.GetComponent<Rigidbody>();
            }
        }

        // Air-hop (double jump) sound: Sounds/woosh.wav, loaded once.
        private void PlayAirHopWhoosh()
        {
            ShrineSoundBank.Play("woosh.wav",ShrineFurnaceSpell.ModRoot,
                owner?owner.transform.position:Vector3.zero,.8f);
        }

        private void PlayJumpEffect()
        {
            PlayAirHopWhoosh();
            // The creature's own jumpEffectData is part of the SDK:
            // preserve any game's native sound/particles if available.
            if(!owner || owner.data==null ||
               owner.data.jumpEffectData==null)return;
            try
            {
                EffectData effect=owner.data.jumpEffectData;
                foreach(MethodInfo method in effect.GetType().GetMethods(
                    BindingFlags.Public|BindingFlags.Instance))
                {
                    if(method.Name!="Spawn")continue;
                    ParameterInfo[] p=method.GetParameters();
                    if(p.Length<2 || p[0].ParameterType!=typeof(Vector3) ||
                       p[1].ParameterType!=typeof(Quaternion))continue;
                    object[] args=new object[p.Length];
                    args[0]=body?body.position:owner.transform.position;
                    args[1]=Quaternion.identity;
                    for(int i=2;i<p.Length;i++)
                    {
                        if(p[i].HasDefaultValue)
                            args[i]=p[i].DefaultValue;
                        else if(p[i].ParameterType.IsValueType)
                            args[i]=Activator.CreateInstance(p[i].ParameterType);
                        else args[i]=null;
                    }
                    object instance=method.Invoke(effect,args);
                    if(instance!=null)
                    {
                        MethodInfo play=instance.GetType().GetMethod("Play",
                            BindingFlags.Public|BindingFlags.Instance,
                            null,Type.EmptyTypes,null);
                        if(play!=null)play.Invoke(instance,null);
                    }
                    break;
                }
            }
            catch(Exception e)
            {
                if(!warned)
                {
                    warned=true;
                    Debug.LogWarning("[SHRINE] Optional air-hop jump FX: "+
                        e.GetBaseException().Message);
                }
            }
        }
        internal void Disable()
        {
            if(jumpSource)jumpSource.OnJumpEvent-=GroundJump;
            jumpSource=null;
            owner=null;control=null;body=null;jumpPressed=null;
            lastDown=false;hopPhysicsFrames=0;
            hopDiagnosticAt=0f;enabled=false;
        }
        private void OnDestroy(){Disable();}
    }
}
