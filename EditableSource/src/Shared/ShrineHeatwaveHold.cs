using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Sustains the actual Inferno Staff flame EffectData while the player keeps
    /// the native Fire hand extended after a deliberate forward push. This is
    /// visual-only: native Heatwave owns its hit, heat, and impulse behaviour.
    /// No fresh effects are spawned in the frame loop while one is playing.
    /// </summary>
    internal static class ShrineHeatwaveHold
    {
        private sealed class HandState
        {
            internal bool valid, armed=true, tracking, active;
            internal float lastAt, candidateAt, highProjection, endProjection;
            internal Vector3 previous, candidate, pushLocal;
            internal Transform anchor;
            internal EffectInstance effect;
            internal float nextEffectTry;
            internal void Stop(bool blockUntilRetract)
            {
                if(effect!=null)
                {
                    try { effect.Stop();effect.End(false,1f); }
                    catch(Exception error){ Debug.LogWarning("[SHRINE] Heatwave held flame stop: "+error.Message); }
                    effect=null;
                }
                if(anchor){UnityEngine.Object.Destroy(anchor.gameObject);anchor=null;}
                if(active)endProjection=highProjection;
                active=false;tracking=false;
                if(blockUntilRetract)armed=false;
                nextEffectTry=0f;
            }
        }

        private static readonly HandState left=new HandState(),right=new HandState();
        private static Camera view;
        private static bool warned;

        private static bool NativeFireEquipped(SpellCaster caster)
        {
            if(!caster || !caster.ragdollHand || caster.ragdollHand.grabbedHandle)return false;
            SpellData spell=caster.spellInstance;
            return spell is SpellCastCharge &&
                string.Equals(spell.id,"Fire",StringComparison.OrdinalIgnoreCase);
        }

        private static Vector3 Palm(RagdollHand hand)
        {
            Vector3 p=hand.palmCollider ? hand.palmCollider.bounds.center : hand.transform.position;
            Vector3 normal=hand.PalmDir;
            if(normal.sqrMagnitude>.1f)normal.Normalize();
            else normal=hand.transform.up;
            return p+normal*.035f;
        }

        internal static void Tick(Creature owner,EffectData nativeStaffFlame)
        {
            if(!view)view=Camera.main;
            if(!owner || !owner.mana || !view || nativeStaffFlame==null ||
                !ShrineRuntime.IsActive || Player.local==null || Player.local.creature!=owner)
            { Reset();return; }
            Transform head=view.transform;
            // Work in a yaw-aligned, headset-relative frame. Walking forward
            // shouldn't count as an arm thrust, and stationary hands can hold.
            Quaternion yaw=Quaternion.Euler(0f,head.eulerAngles.y,0f);
            Vector3 origin=head.position-Vector3.up*.26f;
            Hand(left,owner.mana.casterLeft,nativeStaffFlame,yaw,origin);
            Hand(right,owner.mana.casterRight,nativeStaffFlame,yaw,origin);
        }

        private static void Hand(HandState state,SpellCaster caster,
            EffectData flame,Quaternion yaw,Vector3 origin)
        {
            if(!NativeFireEquipped(caster))
            {
                state.Stop(false);state.valid=false;state.armed=true;
                return;
            }
            RagdollHand hand=caster.ragdollHand;
            float now=Time.unscaledTime;
            Vector3 palm=Palm(hand);
            Vector3 rel=Quaternion.Inverse(yaw)*(palm-origin);
            if(!state.valid || now-state.lastAt>.25f)
            {
                state.Stop(false);state.valid=true;state.armed=true;
                state.previous=rel;state.lastAt=now;return;
            }
            float dt=Mathf.Max(.005f,now-state.lastAt);
            Vector3 speed=(rel-state.previous)/dt;
            state.previous=rel;state.lastAt=now;

            if(state.active)
            {
                float along=Vector3.Dot(rel,state.pushLocal);
                if(along>state.highProjection)state.highProjection=along;
                // Position must stay forward; a 10cm retreat or sweeping the
                // arm >~42 degrees away from its original push ends the flame.
                Vector3 arm=new Vector3(rel.x,rel.y+.12f,rel.z);
                bool aimed=arm.sqrMagnitude>.025f &&
                    Vector3.Dot(arm.normalized,state.pushLocal)>.74f;
                if(state.highProjection-along>.10f || along<.23f || !aimed)
                { state.Stop(true);return; }
                Vector3 worldDir=yaw*state.pushLocal;
                if(worldDir.sqrMagnitude<.1f)worldDir=headForward(yaw);
                if(state.anchor)
                {
                    state.anchor.position=palm;
                    state.anchor.rotation=Quaternion.LookRotation(worldDir);
                }
                // The native staff effect is expected to loop, but recover if
                // a one-shot module stops itself on this game version. Retry
                // no more than twice a second, never every render frame.
                if((state.effect==null || !state.effect.isPlaying) &&
                   now>=state.nextEffectTry)
                    StartEffect(state,flame,hand,palm,worldDir,now);
                return;
            }
            if(!state.armed)
            {
                if(Vector3.Dot(rel,state.pushLocal)<state.endProjection-.12f ||
                   rel.z<.16f)
                    state.armed=true;
                else return;
            }
            // First recognise the forward impulse, then require actual travel.
            // A hand already held out doesn't automatically activate flames.
            if(!state.tracking && speed.z>.38f && rel.z>.08f)
            {
                state.tracking=true;state.candidate=rel-speed*dt;
                state.candidateAt=now;
            }
            if(!state.tracking)return;
            Vector3 travel=rel-state.candidate;
            if(now-state.candidateAt>.42f || travel.z<-.025f)
            { state.tracking=false;return; }
            if(travel.z<.12f || rel.z<.26f)return;
            state.pushLocal=travel.normalized;
            if(state.pushLocal.z<.55f){state.tracking=false;return;}
            state.highProjection=Vector3.Dot(rel,state.pushLocal);
            state.active=true;state.tracking=false;
            StartEffect(state,flame,hand,palm,yaw*state.pushLocal,now);
        }

        private static Vector3 headForward(Quaternion yaw){return yaw*Vector3.forward;}

        private static void StartEffect(HandState state,EffectData flame,
            RagdollHand hand,Vector3 palm,Vector3 direction,float now)
        {
            state.nextEffectTry=now+.5f;
            if(state.effect!=null)
            {try{state.effect.Stop();state.effect.End(false,1f);}catch(Exception){}state.effect=null;}
            if(!state.anchor)
            {
                GameObject obj=new GameObject("SHRINE sustained native Inferno palm");
                state.anchor=obj.transform;
                state.anchor.SetParent(hand.transform,false);
            }
            state.anchor.position=palm;
            state.anchor.rotation=Quaternion.LookRotation(direction);
            try
            {
                // Native effect instance with the staff's real VFX modules,
                // scaled threefold in ShrineNativeFireTuning. One playing
                // effect follows the palm until the hand is retracted.
                state.effect=flame.Spawn(state.anchor,true,null,true);
                if(state.effect!=null)state.effect.Play();
            }
            catch(Exception error)
            {
                if(!warned)
                {
                    warned=true;
                    Debug.LogWarning("[SHRINE] Sustained Heatwave native effect failed: "+
                        error.GetBaseException().Message);
                }
                state.effect=null;
            }
        }

        internal static void Reset()
        {
            left.Stop(false);right.Stop(false);
            left.valid=right.valid=false;
            left.armed=right.armed=true;
        }
    }
}
