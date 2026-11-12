#!/usr/bin/env python3
"""Restore reliable domain skin-reveal attempts from native slash hits."""
from pathlib import Path
p=Path("SHRINE_v0885_USER_SOURCE/src")
def change(file,old,new):
    path=p/file
    source=path.read_text()
    count=source.count(old)
    if count!=1:raise RuntimeError("Unexpected wound source: "+file+" count="+str(count)+" "+old[:80])
    path.write_text(source.replace(old,new))
native="Cleave/Combat/CleaveNativeSwordSlash.cs"
change(native,
    '''if (current == null || !hit.Valid) return false;
            return current.Apply(ref hit, damage, woundLengthMultiplier,
                bleedingSeconds, shortWound);
        }

        private bool Apply(ref CleaveHitInfo hit, float damage,
            float woundLengthMultiplier, float bleedingSeconds, bool shortWound)
        {
            if (!hit.Valid || hit.creature.isKilled) return false;''',
    '''bool revealed;
            return TrySlashWithReveal(ref hit,damage,woundLengthMultiplier,
                bleedingSeconds,out revealed,shortWound);
        }

        internal static bool TrySlashWithReveal(ref CleaveHitInfo hit,float damage,
            float woundLengthMultiplier,float bleedingSeconds,out bool revealed,
            bool shortWound=false)
        {
            revealed=false;
            if (current==null || !hit.Valid)return false;
            return current.Apply(ref hit,damage,woundLengthMultiplier,
                bleedingSeconds,out revealed,shortWound);
        }

        private bool Apply(ref CleaveHitInfo hit, float damage,
            float woundLengthMultiplier, float bleedingSeconds,
            out bool revealed,bool shortWound)
        {
            revealed=false;
            if (!hit.Valid || hit.creature.isKilled) return false;''')
change(native,
    '''bool revealed = false;
            try
            {
                string revealId''',
    '''try
            {
                string revealId''')
dismantle="Dismantle/Combat/ShrineDismantleSpell.cs"
change(dismantle,
    '''if (!creature || colliders==null ||
                !creature.gameObject.activeInHierarchy)return false;
            for(int attempt=0;attempt<16;attempt++)''',
    '''if (!creature || colliders==null || colliders.Length==0 ||
                !creature.gameObject.activeInHierarchy)return false;
            for(int attempt=0;attempt<24;attempt++)''')
change(dismantle,
    '''landed=CleaveNativeSwordSlash.TrySlash(ref hit,0.75f,
                        9f,2.5f,false);
                    if(landed)
                    {
                        CleaveHitBus.Minor(hit);
                        CleaveV1Cosmetics.PlayMinorCut(hit.position);
                    }''',
    '''bool revealed;
                    landed=CleaveNativeSwordSlash.TrySlashWithReveal(
                        ref hit,0.75f,9f,2.5f,out revealed,false);
                    // The sword adapter may damage health even when its
                    // reveal catalog item failed to paint Quest skin.
                    // Attempt the dedicated native skin-reveal effect once,
                    // using the actual touched ragdoll part and collision.
                    if(!revealed)revealed=ShrineDomainSkinCuts.TryReveal(hit);
                    if(revealed)
                    {
                        CleaveHitBus.Minor(hit);
                        CleaveV1Cosmetics.PlayMinorCut(hit.position);
                        return true;
                    }
                    // Do not apply repeated HP hits if reveal alone failed.
                    if(landed)return false;''')
change(dismantle,
    '''                return landed;
            }
            return false;
        }
    }
}''',
    '''                // On failure continue searching real ragdoll surfaces;
                // v0.8.86 stopped after the first unsuccessful collider.
            }
            return false;
        }
    }
}''')
controller="Domain/ShrineDomainController.cs"
change(controller,
    '''                    try{ShrineDismantleBarrage.TryLightSlash(c,cols);}
                    catch(Exception e){Debug.LogWarning("[SHRINE Domain] Wound: "+e.Message);}''',
    '''                    bool marked=false;
                    try{marked=ShrineDismantleBarrage.TryLightSlash(c,cols);}
                    catch(Exception e){Debug.LogWarning("[SHRINE Domain] Wound: "+e.Message);}
                    if(!marked){debt+=1f;break;} // retry on a later tick; do not silently lose the wound''')
(p/"Domain/ShrineDomainSkinCuts.cs").write_text(r'''using System;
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
                    hit.part.transform,context,true,null,false,1f,1f);
                if(mark==null)return false;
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
''')
print("Native reveal success tracked; explicit native FleshSlash fallback; retry failed collider surfaces.")
