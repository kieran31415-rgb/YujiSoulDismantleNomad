using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// A real world-space swept fire arrow. The original Furnace graphics
    /// continue moving with the projectile after leaving the hand. Only
    /// actual physical ragdoll contacts can set a target on fire.
    /// </summary>
    internal sealed class ShrineFurnaceArrow : MonoBehaviour
    {
        private Vector3 direction,previous;
        private float born;
        private ShrineFurnaceVisuals fire;
        private static readonly RaycastHit[] Hits=new RaycastHit[80];
        private const float Speed=29f, Life=4.2f;

        internal static void Launch(Vector3 from,Vector3 toward)
        {
            if(toward.sqrMagnitude<.25f)return;
            GameObject go=new GameObject("SHRINE Furnace launched fire arrow");
            ShrineFurnaceArrow projectile=go.AddComponent<ShrineFurnaceArrow>();
            projectile.direction=toward.normalized;
            projectile.previous=from;
            projectile.born=Time.time;
            go.transform.position=from;
            GameObject effects=new GameObject("SHRINE Furnace arrow flames");
            effects.transform.SetParent(go.transform,false);
            projectile.fire=effects.AddComponent<ShrineFurnaceVisuals>();
            projectile.fire.Initialize();
            projectile.fire.DrawArrow(from,projectile.direction,Time.time);
        }

        private void Update()
        {
            if(Time.time-born>Life)
            {Destroy(gameObject);return;}
            float distance=Speed*Mathf.Clamp(Time.deltaTime,0f,.065f);
            int count=Physics.SphereCastNonAlloc(previous,.18f,direction,
                Hits,distance,~0,QueryTriggerInteraction.Ignore);
            float nearest=float.PositiveInfinity;
            Creature victim=null;
            Collider struck=null;
            RagdollPart part=null;
            bool blocked=false;
            for(int i=0;i<count;i++)
            {
                Collider collider=Hits[i].collider;
                if(!collider || collider.isTrigger)continue;
                Creature parentCreature=collider.GetComponentInParent<Creature>();
                if(parentCreature && parentCreature.isPlayer)continue;
                if(Hits[i].distance>=nearest)continue;
                nearest=Hits[i].distance;
                part=collider.GetComponentInParent<RagdollPart>();
                if(part && part.ragdoll && part.ragdoll.creature &&
                   !part.ragdoll.creature.isPlayer)
                {
                    victim=part.ragdoll.creature;
                    struck=collider;blocked=false;
                }
                else
                {
                    victim=null;part=null;struck=collider;blocked=true;
                }
            }
            if(struck)
            {
                transform.position=previous+direction*Mathf.Max(.0f,nearest);
                if(victim && part && !victim.isKilled)
                {
                    ShrineFurnaceBurn.Ignite(victim,part,struck,
                        transform.position);
                    Debug.Log("[SHRINE] Furnace: arrow ignited "+victim.name);
                }
                // World geometry blocks the arrow, no teleport/homing.
                Destroy(gameObject);
                return;
            }
            previous+=direction*distance;
            transform.position=previous;
            if(fire)
            {
                fire.DrawArrow(previous,direction,Time.time);
                fire.DrawTrail(previous-direction*.36f,Time.time);
            }
        }
    }

    /// <summary>
    /// Repeated fire-coloured ribbons cling to the hit NPC's skinned body
    /// for six seconds. The burn attempts real typed Fire/Energy damage
    /// rather than inventing slice wounds; missing engine burn statuses are
    /// safely covered by the visible ongoing fire and periodic damage.
    /// </summary>
    internal sealed class ShrineFurnaceBurn : MonoBehaviour
    {
        private Creature target;
        private RagdollPart part;
        private Collider impact;
        private ShrineFurnaceVisuals fire;
        private float stopAt,nextDamage;
        private bool warned;
        private DamageType fireDamageType;

        internal static void Ignite(Creature creature,RagdollPart hitPart,
            Collider hitCollider,Vector3 position)
        {
            if(!creature || creature.isPlayer || creature.isKilled)return;
            ShrineFurnaceBurn existing=creature.GetComponent<ShrineFurnaceBurn>();
            if(existing)
            {
                existing.stopAt=Time.time+6f;
                existing.part=hitPart;
                existing.impact=hitCollider;
                return;
            }
            ShrineFurnaceBurn burn=creature.gameObject.AddComponent<ShrineFurnaceBurn>();
            burn.target=creature;burn.part=hitPart;burn.impact=hitCollider;
            burn.stopAt=Time.time+6f;
            burn.nextDamage=Time.time+.2f;
            burn.fireDamageType=ChooseFireDamage();
            GameObject fx=new GameObject("SHRINE Furnace burning NPC");
            fx.transform.SetParent(creature.transform,false);
            burn.fire=fx.AddComponent<ShrineFurnaceVisuals>();
            burn.fire.Initialize();
        }

        private static DamageType ChooseFireDamage()
        {
            DamageType kind;
            string[] names={"Fire","Burn","Energy","Heat"};
            foreach(string id in names)
                if(Enum.TryParse<DamageType>(id,true,out kind))
                    return kind;
            // Only if this game build has no thermal damage enum:
            return DamageType.Blunt;
        }

        private void Update()
        {
            if(!target || target.isKilled || Time.time>=stopAt)
            {Destroy(this);return;}
            Vector3 at=part ? part.transform.position :
                target.transform.position+Vector3.up*.85f;
            if(fire)
            {
                fire.DrawTrail(at,Time.time);
                fire.Column(true,at-Vector3.up*.32f,
                    at+Vector3.up*.65f,Time.time);
            }
            if(Time.time>=nextDamage)
            {
                nextDamage=Time.time+.50f;
                try {BurnTick(); }
                catch(Exception e)
                {
                    if(!warned)
                    {
                        warned=true;
                        Debug.LogWarning("[SHRINE] Furnace native burn context unavailable: "+e.Message);
                    }
                }
            }
        }

        private void BurnTick()
        {
            if(!target || target.isKilled || !part || !impact)return;
            ColliderGroup group=impact.GetComponentInParent<ColliderGroup>();
            if(!group)return;
            DamageStruct wound=new DamageStruct(fireDamageType,2.5f)
            {
                hitRagdollPart=part,
                pushLevel=0
            };
            CollisionInstance strike=new CollisionInstance(wound)
            {
                contactPoint=impact.bounds.center,
                contactNormal=Vector3.up,
                targetCollider=impact,
                targetColliderGroup=group,
                intensity=.3f
            };
            target.Damage(strike);
        }

        private void OnDestroy()
        {
            if(fire)Destroy(fire.gameObject);
        }
    }
}
