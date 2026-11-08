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
        private PlayerControl control;
        private Rigidbody body;
        private FieldInfo jumpPressed;
        private bool lastDown, warned, warnedBody;
        private float nextHop, nextResolve;
        private static readonly BindingFlags MemberFlags=
            BindingFlags.Public|BindingFlags.NonPublic|
            BindingFlags.Instance|BindingFlags.Static;

        internal void Bind(Creature creature)
        {
            owner=creature;
            control=null;body=null;
            jumpPressed=null;lastDown=false;
            warned=false;warnedBody=false;
            nextHop=Time.unscaledTime+.3f;
            nextResolve=0f;
            enabled=true;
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
            // Never jump while still grounded. Let the game's ordinary
            // locomotion physics do the initial grounded jump.
            if(!rising || owner.locomotion.isGrounded ||
               Time.unscaledTime<nextHop)return;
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
            float hopSpeed=5.0f*Mathf.Sqrt(ShrineIncarnationProgress.Jump);
            // Cancel downward velocity and boost only upward; never
            // subtract from an already stronger jump.
            body.AddForce(Vector3.up*Mathf.Max(0f,hopSpeed-currentY),
                ForceMode.VelocityChange);
            PlayJumpEffect();
            Debug.Log("[SHRINE] Incarnation air hop: "+
                ShrineIncarnationProgress.Fingers+"F, upward speed "+
                hopSpeed.ToString("F2")+"m/s, cooldown 0.30s");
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
                Locomotion loc=owner.locomotion;
                if(loc.physicBody!=null)
                    body=loc.physicBody.rigidBody;
                if(!body)body=loc.GetComponent<Rigidbody>();
            }
        }

        private void PlayJumpEffect()
        {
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
            owner=null;control=null;body=null;jumpPressed=null;
            lastDown=false;enabled=false;
        }
        private void OnDestroy(){Disable();}
    }
}
