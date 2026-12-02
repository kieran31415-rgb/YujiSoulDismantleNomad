using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// The sole hit-ordering policy for SHRINE's ranged techniques.
    /// 1) Intersect real NPC RagdollPart collider shapes (works even when PhysX
    ///    sleeps Quest's distant ragdolls), 2) find the first solid world hit,
    /// 3) optionally find an already-detached Zandatsu piece, 4) choose the
    /// earliest contact. No attack can independently override obstruction.
    /// All queries use world-space metres; input directions are normalised.
    /// </summary>
    internal static class ShrineCollisionResolver
    {
        internal enum Kind { Miss, Creature, DetachedPiece, World, Overflow }
        internal struct Hit
        {
            internal Kind kind;
            internal Creature creature;
            internal RagdollPart part;
            internal Collider collider;
            internal Vector3 point;
            internal Vector3 normal;
            internal float distance;
        }
        private const float TieEpsilon=.012f;
        private static readonly RaycastHit[] SolidHits=new RaycastHit[256];
        private static readonly RaycastHit[] PieceHits=new RaycastHit[128];
        private static float nextOverflowWarning;

        internal static bool IsPlayerOwned(Collider c)
        {
            if(!c)return false;
            Player player=Player.local;
            if(!player || !player.creature)return false;
            Creature owner=c.GetComponentInParent<Creature>();
            if(owner && owner.isPlayer)return true;
            if(c.transform.IsChildOf(player.creature.transform))return true;
            if(c.attachedRigidbody &&
                c.attachedRigidbody.transform.IsChildOf(player.creature.transform))
                return true;
            Item item=c.GetComponentInParent<Item>();
            if(!item)return false;
            RagdollHand left=player.creature.handLeft;
            RagdollHand right=player.creature.handRight;
            return (left && left.grabbedHandle &&
                left.grabbedHandle.GetComponentInParent<Item>()==item) ||
                (right && right.grabbedHandle &&
                right.grabbedHandle.GetComponentInParent<Item>()==item);
        }

        internal static bool IsWorld(Collider c)
        {
            if(!c || !c.enabled || c.isTrigger || IsPlayerOwned(c))return false;
            if(c.GetComponentInParent<RagdollPart>() ||
               c.GetComponentInParent<Creature>() ||
               ShrineZandatsuBridge.IsPiece(c))return false;
            return true;
        }

        private static Hit World(Vector3 origin,Vector3 direction,
            float range,float radius)
        {
            Hit result=new Hit{kind=Kind.Miss,distance=float.PositiveInfinity};
            int count=Physics.SphereCastNonAlloc(origin,Mathf.Max(.008f,radius),
                direction,SolidHits,range,~0,QueryTriggerInteraction.Ignore);
            if(count>=SolidHits.Length)
            {
                if(Time.unscaledTime>nextOverflowWarning)
                {
                    nextOverflowWarning=Time.unscaledTime+3f;
                    Debug.LogWarning("[SHRINE Collision] world cast buffer full; blocking to prevent wall penetration");
                }
                return new Hit{kind=Kind.Overflow,distance=0f};
            }
            for(int i=0;i<count;i++)
            {
                RaycastHit hit=SolidHits[i];
                if(!IsWorld(hit.collider) || hit.distance>=result.distance)continue;
                // A zero-distance hit is legitimate when the emitter starts in
                // geometry. Player-held objects were excluded above.
                result.kind=Kind.World;
                result.distance=hit.distance;
                result.collider=hit.collider;
                result.point=hit.point;
                result.normal=hit.normal;
            }
            return result;
        }

        internal static Hit Trace(Vector3 origin,Vector3 direction,float range,
            float bodyRadius,float worldRadius,bool allowDead=false,
            float slashHalfWidth=0f,Vector3 slashAxis=default(Vector3),
            bool checkPieces=false,Creature ignore=null)
        {
            Hit miss=new Hit{kind=Kind.Miss,distance=float.PositiveInfinity};
            if(direction.sqrMagnitude<.2f || range<=.0001f)return miss;
            direction.Normalize();
            Hit barrier=World(origin,direction,range,worldRadius);
            if(barrier.kind==Kind.Overflow)return barrier;
            float firstBarrier=barrier.distance;

            Hit best=miss;
            // A slash occupies a real plane rather than a sphere around the
            // centreline. Three narrowly padded native-shape rays cover it.
            // The impact is still measured at the collider, not an invented
            // torso location. Furnace/Strong/Karate use the centre ray only.
            int lanes=slashHalfWidth>.08f && slashAxis.sqrMagnitude>.01f?3:1;
            Vector3 sideways=lanes==3 ?
                Vector3.ProjectOnPlane(slashAxis,direction).normalized : Vector3.zero;
            if(lanes==3 && sideways.sqrMagnitude<.2f)lanes=1;
            for(int i=0;i<lanes;i++)
            {
                float offset=lanes==1?0f:(i-1)*Mathf.Max(.05f,slashHalfWidth-bodyRadius);
                Vector3 laneOrigin=origin+sideways*offset;
                Creature creature;RagdollPart part;Collider collider;Vector3 point;
                bool found=ShrineNativeTargeting.TryPhysicalPart(laneOrigin,direction,
                    Mathf.Min(range,firstBarrier+TieEpsilon),
                    out creature,out part,out collider,out point,bodyRadius);
                // If the authored primitive geometry missed, Quest may have
                // disabled the actual native collider of a distant mesh part.
                // Temporarily wake only a narrow, nearby-to-ray NPC corridor
                // and query real colliders. We still compare contact against
                // the SAME firstBarrier as every other technique.
                if(!found)
                    found=ShrineDistantPhysicsWake.TryNativePart(laneOrigin,direction,
                        Mathf.Min(range,firstBarrier+TieEpsilon),bodyRadius,
                        out creature,out part,out collider,out point);
                if(!found)continue;
                if(!creature || (!allowDead && creature.isKilled) || creature==ignore)continue;
                float depth=Vector3.Dot(point-laneOrigin,direction);
                if(depth<-TieEpsilon || depth>range+TieEpsilon ||
                   depth>=best.distance || depth>firstBarrier+TieEpsilon)continue;
                best.kind=Kind.Creature;
                best.creature=creature;best.part=part;best.collider=collider;
                best.distance=Mathf.Max(0f,depth);
                // Wound, Zandatsu and blood effects receive the *actual*
                // collider surface, never the centre of a padded SphereCast.
                Vector3 realSurface,realNormal;float separation;
                if(ShrineColliderGeometry.Surface(collider,part,point,direction,
                    out realSurface,out realNormal,out separation))
                {best.point=realSurface;best.normal=realNormal;}
                else
                {best.point=point;best.normal=-direction;}
            }
            if(checkPieces)
            {
                // Only Weak corpse work needs detached mesh contacts. There
                // is one swept cast; it never changes world blocking order.
                Vector3 planeAxis=Vector3.ProjectOnPlane(slashAxis,direction);
                if(planeAxis.sqrMagnitude<.05f)planeAxis=Vector3.up;
                Quaternion orientation=Quaternion.LookRotation(direction,planeAxis.normalized);
                Vector3 extents=new Vector3(.055f,Mathf.Max(bodyRadius,slashHalfWidth),.050f);
                int count=Physics.BoxCastNonAlloc(origin,extents,direction,
                    PieceHits,orientation,range,~0,QueryTriggerInteraction.Ignore);
                if(count>=PieceHits.Length)return new Hit{kind=Kind.Overflow,distance=0f};
                for(int i=0;i<count;i++)
                {
                    RaycastHit h=PieceHits[i];
                    if(!h.collider || h.distance>=best.distance ||
                       h.distance>firstBarrier+TieEpsilon)continue;
                    Component piece=ShrineZandatsuBridge.PieceOf(h.collider);
                    if(!piece || ShrineZandatsuBridge.PieceDead(piece))continue;
                    best.kind=Kind.DetachedPiece;
                    best.distance=h.distance;best.collider=h.collider;
                    best.point=h.point;best.normal=h.normal;
                    best.creature=null;best.part=null;
                }
            }
            if(best.kind==Kind.Creature)
                ShrineDistantPhysicsWake.EnsureActive(best.creature);
            return best.kind!=Kind.Miss ? best : barrier;
        }

        internal static bool ClearPath(Vector3 from,Vector3 to)
        {
            Vector3 delta=to-from;
            float length=delta.magnitude;
            if(length<=.08f)return true;
            Hit world=World(from,delta/length,Mathf.Max(.001f,length-.06f),.025f);
            return world.kind==Kind.Miss;
        }
    }
}
