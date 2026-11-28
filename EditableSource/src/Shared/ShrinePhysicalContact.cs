using ThunderRoad;
using UnityEngine;
namespace ShrineNomad
{
    internal static class ShrinePhysicalContact
    {
        internal static bool Apply(Creature player,CollisionInstance contact,float scale,float speed,float maxVelocity,float knockbackMultiplier=1f,float damageMultiplier=1f)
        {
            RagdollPart part=contact.damageStruct.hitRagdollPart;
            if(!part && contact.targetCollider)part=contact.targetCollider.GetComponentInParent<RagdollPart>();
            Creature target=part && part.ragdoll ? part.ragdoll.creature : null;
            if(!target || target==player || target.isPlayer ||
               !contact.sourceColliderGroup || !contact.targetColliderGroup)return false;
            float effort=Mathf.Clamp01((speed-1.5f)/3.5f);
            float bonus=Mathf.Max(0f,scale-1f)*effort;
            // Quest native OnPunchHit can report 0 HP although it supplies a
            // real RagollPart collision. Estimate the *baseline* from measured
            // controller speed; never multiply zero damage into zero damage.
            float nativeBaseline=Mathf.Max(0f,contact.damageStruct.damage);
            float kineticBaseline=.23f*speed*speed;
            float baseline=Mathf.Max(nativeBaseline,kineticBaseline);
            float extraDamage=Mathf.Min(1200f,baseline*bonus)*Mathf.Max(1f,damageMultiplier);
            if(extraDamage>0f && !target.isKilled)
            {
                var damage=new DamageStruct(DamageType.Blunt,extraDamage){hitRagdollPart=part,pushLevel=0};
                var hit=new CollisionInstance(damage)
                {
                    sourceCollider=contact.sourceCollider,targetCollider=contact.targetCollider,
                    sourceColliderGroup=contact.sourceColliderGroup,targetColliderGroup=contact.targetColliderGroup,
                    contactPoint=contact.contactPoint,contactNormal=contact.contactNormal,
                    impactVelocity=contact.impactVelocity,casterHand=contact.casterHand
                };
                target.Damage(hit);
            }
            // Momentum is also speed-dependent; square root avoids absurd
            // 50x joint acceleration while 20-finger hits stay formidable.
            // Multiply knockback ONLY, after the existing speed curve and cap.
            // Damage and kick impulses use their previous values.
            float change=Mathf.Min(maxVelocity,Mathf.Sqrt(bonus)*(.75f+.16f*speed))*
                Mathf.Max(1f,knockbackMultiplier); // Hyperfocus adds sublinear time-compensation, no artificial speed cap
            if(change>.15f)
            {
                if(!target.isKilled && change>1f)target.ragdoll.SetState(Ragdoll.State.Destabilized);
                Vector3 direction=contact.impactVelocity;
                if(direction.sqrMagnitude<.05f)direction=-contact.contactNormal;
                if(direction.sqrMagnitude<.05f)direction=target.transform.forward;
                Vector3 delta=direction.normalized*change;
                // Equal velocity change moves the ragdoll coherently instead of
                // having every joint absorb an impulse applied only to the pelvis.
                foreach(RagdollPart bodyPart in target.ragdoll.parts)
                {
                    var body=bodyPart.physicBody;
                    if(body!=null && body.rigidBody && !body.rigidBody.isKinematic)
                        body.rigidBody.AddForce(delta,ForceMode.VelocityChange);
                }
            }
#if SHRINE_VERBOSE_CONTACT_LOGS
            Debug.Log("[SHRINE] Native contact bonus: speed="+speed.ToString("F2")+
                " damage="+extraDamage.ToString("F2")+" deltaV="+change.ToString("F2"));
#endif
            return true;
        }
    }
}
