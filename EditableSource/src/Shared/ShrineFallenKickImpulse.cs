using ThunderRoad;
using UnityEngine;
namespace ShrineNomad
{
    internal sealed class ShrineFallenKickImpulse : MonoBehaviour
    {
        private Creature owner;
        private RagdollPart left,right;
        private float nextLeft,nextRight;
        internal void Bind(Creature value)
        {
            Disable();owner=value;if(!owner)return;
            left=owner.footLeft;right=owner.footRight;
            if(left && left.collisionHandler)left.collisionHandler.OnCollisionStartEvent+=Left;
            if(right && right.collisionHandler)right.collisionHandler.OnCollisionStartEvent+=Right;
            nextLeft=nextRight=0f;enabled=true;
        }
        private void Left(CollisionInstance hit){Contact(left,hit,ref nextLeft);}
        private void Right(CollisionInstance hit){Contact(right,hit,ref nextRight);}
        private void Contact(RagdollPart foot,CollisionInstance hit,ref float next)
        {
            if(!owner || !foot || !ShrineRuntime.IsActive || hit==null || ShrineNomad.ShrineFocusTime.Now<next)return;
            Player p=Player.local;
            PlayerFoot source=p ? (foot==left?p.footLeft:p.footRight) : null;
            if(!source || !source.isAutoKicking)return;
            float speed=hit.impactVelocity.magnitude;
            if(speed<2f)return;
            // Native floor at low finger counts; total nominal scaling caps at x10.
            if(ShrinePhysicalContact.Apply(owner,hit,Mathf.Max(1f,ShrineIncarnationProgress.Kick),speed,3f))
                next=ShrineNomad.ShrineFocusTime.Now+.38f;
        }
        internal void Disable()
        {
            if(left && left.collisionHandler)left.collisionHandler.OnCollisionStartEvent-=Left;
            if(right && right.collisionHandler)right.collisionHandler.OnCollisionStartEvent-=Right;
            owner=null;left=right=null;enabled=false;
        }
        private void OnDestroy(){Disable();}
    }
}
