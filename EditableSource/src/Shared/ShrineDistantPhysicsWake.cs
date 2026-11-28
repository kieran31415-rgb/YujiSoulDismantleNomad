using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Quest's native Ragdoll.State.NoPhysic can disable an NPC's actual
    /// collider GameObjects beyond the player physics bubble. The unified
    /// resolver remains the ONLY authority for obstacle/target ordering;
    /// this class merely offers native collider contacts when authored-shape
    /// intersection has no matching real body part.
    /// </summary>
    internal static class ShrineDistantPhysicsWake
    {
        private static readonly object Owner=new object();
        private static readonly Dictionary<Creature,float> AwakeUntil=new Dictionary<Creature,float>();
        private static readonly List<Creature> ToRelease=new List<Creature>();
        private static readonly RaycastHit[] Contacts=new RaycastHit[256];
        private static float nextDiagnostic;
        private static float nextReleaseCheck;
        private const float HoldSeconds=.35f;
        private const float MaxBroadPhase=1.65f;

        internal static void ReleaseExpired(bool all=false)
        {
            if(AwakeUntil.Count==0)return;
            // Release checks are called by the 72Hz ability gate, but a 50ms
            // cadence is sufficient for the existing 350ms native wake hold.
            // Unload must always release immediately.
            if(!all && Time.unscaledTime<nextReleaseCheck)return;
            nextReleaseCheck=Time.unscaledTime+.05f;
            ToRelease.Clear();
            foreach(var entry in AwakeUntil)
                if(all || !entry.Key || entry.Value<Time.unscaledTime)
                    ToRelease.Add(entry.Key);
            foreach(Creature npc in ToRelease)
            {
                try
                {
                    if(npc && npc.ragdoll && npc.ragdoll.forcePhysic!=null)
                        npc.ragdoll.forcePhysic.Remove(Owner);
                }
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE Range] Native ragdoll release: "+e.Message);
                }
                AwakeUntil.Remove(npc);
            }
            ToRelease.Clear();
        }

        // Also activate a correctly identified authored-shape target before
        // handing it to native Damage/Zandatsu. This avoids passing a contact
        // whose ColliderGroup is still in the engine's NoPhysic state.
        internal static void EnsureActive(Creature npc)
        {
            if(!npc || !npc.ragdoll ||
               (npc.ragdoll.state!=Ragdoll.State.NoPhysic &&
                !AwakeUntil.ContainsKey(npc)))return;
            if(!AwakeUntil.ContainsKey(npc))
            {
                try
                {
                    npc.ragdoll.forcePhysic.Add(Owner);
                    Physics.SyncTransforms();
                }
                catch(Exception e)
                {
                    if(Time.unscaledTime>nextDiagnostic)
                    {
                        nextDiagnostic=Time.unscaledTime+4f;
                        Debug.LogWarning("[SHRINE Range] Hit contact physics activation: "+e.Message);
                    }
                    return;
                }
            }
            AwakeUntil[npc]=Time.unscaledTime+HoldSeconds;
        }

        internal static bool TryNativePart(Vector3 from,Vector3 forward,float distance,
            float radius,out Creature npc,out RagdollPart part,
            out Collider collider,out Vector3 point)
        {
            npc=null;part=null;collider=null;point=Vector3.zero;
            if(distance<.01f || forward.sqrMagnitude<.2f)return false;
            forward.Normalize();
            bool changed=false;
            int awakened=0;
            foreach(Creature candidate in Creature.allActive)
            {
                if(!candidate || candidate.isPlayer || candidate.isKilled ||
                   !candidate.initialized || !candidate.loaded ||
                   !candidate.gameObject.activeInHierarchy || !candidate.ragdoll)continue;
                // Do not activate nearby physics or all remote NPCs at once.
                if(candidate.ragdoll.state!=Ragdoll.State.NoPhysic &&
                   !AwakeUntil.ContainsKey(candidate))continue;
                Vector3 torso=candidate.transform.position+Vector3.up*.95f;
                float along=Vector3.Dot(torso-from,forward);
                if(along<-.25f || along>distance+MaxBroadPhase)continue;
                float nearest=Mathf.Clamp(along,0f,distance);
                if((torso-(from+forward*nearest)).sqrMagnitude>
                   MaxBroadPhase*MaxBroadPhase)continue;
                if(!AwakeUntil.ContainsKey(candidate))
                {
                    // Ragdoll.forcePhysic is a native owner-keyed BoolHandler;
                    // removing OUR key never removes a key held by other mods.
                    try
                    {
                        candidate.ragdoll.forcePhysic.Add(Owner);
                        changed=true;awakened++;
                    }
                    catch(Exception e)
                    {
                        if(Time.unscaledTime>nextDiagnostic)
                        {
                            nextDiagnostic=Time.unscaledTime+4f;
                            Debug.LogWarning("[SHRINE Range] Native wake failed: "+e.Message);
                        }
                        continue;
                    }
                }
                AwakeUntil[candidate]=Time.unscaledTime+HoldSeconds;
                if(awakened>=3)break;
            }
            if(changed)Physics.SyncTransforms();
            int count=Physics.SphereCastNonAlloc(from,Mathf.Max(.008f,radius),
                forward,Contacts,distance,~0,QueryTriggerInteraction.Ignore);
            RaycastHit[] results=Contacts;
            if(count>=Contacts.Length)
            {
                // Never silently drop a nearer body part when a dense scene
                // fills the fixed buffer.
                results=Physics.SphereCastAll(from,Mathf.Max(.008f,radius),
                    forward,distance,~0,QueryTriggerInteraction.Ignore);
                count=results.Length;
            }
            float best=float.PositiveInfinity;
            for(int i=0;i<count;i++)
            {
                RaycastHit hit=results[i];Collider c=hit.collider;
                if(!c || hit.distance>=best || !c.enabled || c.isTrigger)continue;
                ColliderGroup group=c.GetComponentInParent<ColliderGroup>();
                RagdollPart p=group && group.collisionHandler ?
                    group.collisionHandler.ragdollPart : null;
                if(!p)p=c.GetComponentInParent<RagdollPart>();
                Creature owner=p && p.ragdoll?p.ragdoll.creature:null;
                if(!owner || owner.isPlayer || owner.isKilled ||
                   !owner.gameObject.activeInHierarchy)continue;
                best=hit.distance;npc=owner;part=p;collider=c;point=hit.point;
            }
            return npc!=null;
        }
    }
}
