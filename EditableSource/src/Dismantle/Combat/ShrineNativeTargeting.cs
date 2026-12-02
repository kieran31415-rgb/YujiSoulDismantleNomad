using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Native NPC part geometry cache for all ranged Shrine techniques.
    /// It does not decide obstruction, damage, or hit order.
    /// </summary>
    internal static class ShrineNativeTargeting
    {
        private static readonly List<Creature> candidates=new List<Creature>(32);
        private static readonly List<Collider> colliderBuffer=new List<Collider>(64);
        private static float nextRefresh;
        private struct NativeShape
        {
            internal Collider collider;
            internal RagdollPart part;
        }
        private static readonly Dictionary<Creature,NativeShape[]> shapes=
            new Dictionary<Creature,NativeShape[]>();
        private static List<Creature> GetCandidates()
        {
            if(Time.unscaledTime>=nextRefresh)
            {
                nextRefresh=Time.unscaledTime+.45f;
                candidates.Clear();
                foreach(Creature creature in Creature.allActive)
                    if(Valid(creature))candidates.Add(creature);
                shapes.Clear();
                foreach(Creature creature in candidates)
                {
                    if(!Valid(creature))continue;
                    colliderBuffer.Clear();
                    creature.GetComponentsInChildren<Collider>(true,colliderBuffer);
                    List<NativeShape> valid=new List<NativeShape>(colliderBuffer.Count);
                    foreach(Collider c in colliderBuffer)
                    {
                        if(!c || c.isTrigger || !c.GetComponentInParent<ColliderGroup>())continue;
                        RagdollPart p=c.GetComponentInParent<RagdollPart>();
                        if(p && p.ragdoll && p.ragdoll.creature==creature)
                            valid.Add(new NativeShape{collider=c,part=p});
                    }
                    shapes[creature]=valid.ToArray();
                }
            }
            return candidates;
        }

        private static bool Valid(Creature npc)
        {
            return npc && !npc.isPlayer &&
                npc.gameObject.activeInHierarchy;
        }

        private static Vector3 BodyCentre(Creature npc)
        {
            // Character roots are at ground level; aim through the torso.
            return npc.isKilled && npc.ragdoll && npc.ragdoll.rootPart ?
                npc.ragdoll.rootPart.transform.position+Vector3.up*.16f :
                npc.transform.position+Vector3.up*.95f;
        }

        internal static bool TryAimPoint(Vector3 eye,Vector3 direction,
            float maxRange,out Vector3 focus)
        {
            focus=Vector3.zero;
            direction.Normalize();
            ShrineCollisionResolver.Hit aimed=ShrineCollisionResolver.Trace(
                eye,direction,maxRange,.08f,.025f,true);
            if(aimed.kind==ShrineCollisionResolver.Kind.Creature)
            {
                focus=aimed.point;
                return true;
            }
            float best=float.PositiveInfinity;
            foreach(Creature npc in GetCandidates())
            {
                if(!Valid(npc))continue;
                Vector3 centre=BodyCentre(npc);
                Vector3 delta=centre-eye;
                float along=Vector3.Dot(delta,direction);
                if(along<.7f || along>maxRange)continue;
                float error=Vector3.Distance(centre,eye+direction*along);
                // Camera aiming must be much narrower than the visual
                // 1.55m slash slab; don't magnetise attacks off-screen.
                float tolerance=Mathf.Clamp(along*.023f,.27f,.70f);
                if(error>tolerance || !ShrineCollisionResolver.ClearPath(eye,centre))continue;
                float score=error/Mathf.Max(1f,along)+along*.00025f;
                if(score>=best)continue;
                best=score;focus=centre;
            }
            return best<float.PositiveInfinity;
        }

        internal static bool TryFocus(Vector3 palm,Vector3 direction,
            out Vector3 focus)
        {
            // Keep the original hand-forward Weak gesture. Only the
            // acquisition step changes: target BODY location first, physics
            // is exclusively an independent obstruction check.
            return TryAimPoint(palm,direction,125f,out focus);
        }

        internal static bool TryPhysicalPart(Vector3 from,Vector3 forward,
            float distance,out Creature npc,out RagdollPart part,
            out Collider collider,out Vector3 point,float radius)
        {
            npc=null;part=null;collider=null;point=Vector3.zero;
            if(forward.sqrMagnitude<.4f || distance<=0f)return false;
            forward.Normalize();
            float best=float.PositiveInfinity;
            foreach(Creature candidate in GetCandidates())
            {
                if(!Valid(candidate) || !candidate.ragdoll)continue;
                Vector3 centre=BodyCentre(candidate);
                float middle=Mathf.Clamp(Vector3.Dot(centre-from,forward),0f,distance);
                // Broad phase only. This generous bound never chooses the hit
                // point or body part; each authored shape is tested below.
                if((centre-(from+forward*middle)).sqrMagnitude>12.25f)continue;
                NativeShape[] colliders;
                if(!shapes.TryGetValue(candidate,out colliders))continue;
                foreach(NativeShape shape in colliders)
                {
                    Collider c=shape.collider;
                    RagdollPart p=shape.part;
                    if(!c || !p || !p.ragdoll ||
                       p.ragdoll.creature!=candidate)continue;
                    float paddedAlong;
                    if(!ShrineColliderGeometry.Ray(c,p,from,forward,distance,radius,
                        out paddedAlong))continue;
                    float exactAlong;
                    bool exact=ShrineColliderGeometry.Ray(c,p,from,forward,
                        distance,0f,out exactAlong);
                    Vector3 proposed=from+forward*(exact?exactAlong:paddedAlong);
                    Vector3 surface,surfaceNormal;float gap;
                    if(!ShrineColliderGeometry.Surface(c,p,proposed,forward,
                        out surface,out surfaceNormal,out gap))continue;
                    // Only Dismantle uses the narrow real-flesh tolerance;
                    // large Furnace flame contacts keep their original reach.
                    // Reject hits supported solely by padded phantom boxes.
                    if(!exact && radius<=.20f && gap>Mathf.Min(radius+.015f,.11f))
                        continue;
                    float along=Vector3.Dot(surface-from,forward);
                    if(along<-.015f || along>distance+.015f || along>=best)continue;
                    best=along;npc=candidate;part=p;collider=c;
                    point=surface;
                }
            }
            return npc!=null;
        }
    }
}
