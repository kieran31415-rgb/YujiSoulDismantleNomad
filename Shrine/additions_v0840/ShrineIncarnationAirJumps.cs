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

        private static object hopSound;
        private static MethodInfo hopSoundPlay;
        private static bool attemptedAudio;

        // Small original 0.25s rush-of-air sound synthesized once in memory.
        // No third-party audio, audio bundle or expensive per-hop allocations.
        private void PlayAirHopWhoosh()
        {
            try
            {
                if(!attemptedAudio)
                {
                    attemptedAudio=true;
                    Type clipType=Type.GetType("UnityEngine.AudioClip, UnityEngine.AudioModule",false);
                    Type sourceType=Type.GetType("UnityEngine.AudioSource, UnityEngine.AudioModule",false);
                    if(clipType==null || sourceType==null)return;
                    MethodInfo create=clipType.GetMethod("Create",
                        BindingFlags.Public|BindingFlags.Static,null,
                        new Type[]{typeof(string),typeof(int),typeof(int),
                            typeof(int),typeof(bool)},null);
                    MethodInfo setData=clipType.GetMethod("SetData",
                        BindingFlags.Public|BindingFlags.Instance,null,
                        new Type[]{typeof(float[]),typeof(int)},null);
                    hopSoundPlay=sourceType.GetMethod("PlayClipAtPoint",
                        BindingFlags.Public|BindingFlags.Static,null,
                        new Type[]{clipType,typeof(Vector3),typeof(float)},null);
                    if(create==null || setData==null || hopSoundPlay==null)return;
                    const int sampleRate=22050;
                    const int count=5512;
                    float[] samples=new float[count];
                    uint state=0x412BC90Du;
                    float smoothed=0f;
                    for(int i=0;i<count;i++)
                    {
                        float t=i/(float)count;
                        float envelope=Mathf.Sin(t*Mathf.PI);
                        state=1664525u*state+1013904223u;
                        float white=((state>>9)/8388608f)-1f;
                        smoothed=smoothed*.61f+white*.39f;
                        float frequency=680f+840f*t;
                        float whistle=Mathf.Sin(2f*Mathf.PI*
                            (680f*t+420f*t*t)*.25f);
                        samples[i]=Mathf.Clamp(
                            (smoothed*.36f+whistle*.07f)*
                            envelope*envelope,-.65f,.65f);
                    }
                    object clip=create.Invoke(null,new object[]{
                        "SHRINE Original Air Hop Whoosh",count,1,sampleRate,false});
                    setData.Invoke(clip,new object[]{samples,0});
                    hopSound=clip;
                }
                if(hopSound!=null && hopSoundPlay!=null)
                    hopSoundPlay.Invoke(null,new object[]{
                        hopSound,owner.transform.position,.42f});
            }
            catch(Exception e)
            {
                if(!warned)
                {
                    warned=true;
                    Debug.LogWarning("[SHRINE] Optional air hop whoosh: "+
                        e.GetBaseException().Message);
                }
            }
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
            owner=null;control=null;body=null;jumpPressed=null;
            lastDown=false;enabled=false;
        }
        private void OnDestroy(){Disable();}
    }
}
