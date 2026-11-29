using System;
using CleaveNomad;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Native blood/reveal fallback for domain skin cuts. No synthetic stripe
    /// renderer or health damage: play the existing FleshSlash reveal mask
    /// on the actual collider/ragdoll-part from a verified surface raycast.
    /// </summary>
    internal static class ShrineDomainSkinCuts
    {
        private static bool warnedMissing;
        internal static bool TryReveal(CleaveHitInfo hit)
        {
            if(!hit.Valid || hit.creature.isKilled || !hit.part || !hit.collider)
                return false;
            try
            {
                EffectData effect=Catalog.GetData<EffectData>("DismantleDeepFleshSlash");
                if(effect==null)
                    effect=Catalog.GetData<EffectData>("CleaveLongFleshSlash");
                if(effect==null)
                {
                    if(!warnedMissing)
                    {
                        warnedMissing=true;
                        Debug.LogWarning("[SHRINE Domain] FleshSlash reveal effect missing from catalog.");
                    }
                    return false;
                }
                ColliderGroup group=hit.collider.GetComponentInParent<ColliderGroup>();
                if(!group)return false;
                MaterialData surface=null;
                try{surface=MaterialData.GetMaterial(hit.collider);}
                catch(Exception){}
                DamageStruct wound=new DamageStruct(DamageType.Slash,.15f)
                {
                    hitRagdollPart=hit.part,pushLevel=0
                };
                CollisionInstance context=new CollisionInstance(wound)
                {
                    targetCollider=hit.collider,
                    targetColliderGroup=group,
                    contactPoint=hit.position,
                    contactNormal=hit.outward,
                    impactVelocity=hit.surfaceLine.normalized*1.8f,
                    intensity=.7f,
                    targetMaterial=surface,
                    sourceMaterial=Catalog.GetData<MaterialData>("Blade")
                };
                EffectInstance mark=effect.Spawn(
                    hit.position,Quaternion.LookRotation(hit.outward,hit.surfaceLine),
                    hit.part.transform,context,true,group,false,1f,1f);
                if(mark==null)return false;
                bool targetReady=false;
                foreach(Effect component in mark.effects)
                {
                    EffectReveal reveal=component as EffectReveal;
                    if(reveal)
                    {
                        var field=reveal.GetType().GetField("revealMaterialControllers");
                        var targets=field==null?null:field.GetValue(reveal) as System.Collections.ICollection;
                        if(targets!=null)foreach(object target in targets)
                        {
                            Component controller=target as Component;
                            if(!controller)continue;
                            Renderer renderer=controller.GetComponent<Renderer>();
                            // R58: not "enabled" - away from you the creature shows a lower LOD, so its full-detail
                            // renderer is switched off and every domain cut was dropped unless you stood close. The cut
                            // is painted into the reveal mask either way and shows on whichever LOD is drawn.
                            if(renderer && renderer.sharedMaterial)targetReady=true;
                        }
                    }
                }
                if(!targetReady){mark.Despawn();return false;}
                mark.source=hit.creature;
                mark.Play();
                ShrineFocusEffect.Track(mark);
                return true;
            }
            catch(Exception e)
            {
                if(!warnedMissing)
                {
                    warnedMissing=true;
                    Debug.LogWarning("[SHRINE Domain] Native skin wound fallback failed: "+e.Message);
                }
                return false;
            }
        }
    }
}
