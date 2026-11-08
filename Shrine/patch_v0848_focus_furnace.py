#!/usr/bin/env python3
"""SHRINE 0.8.48: guarded, minimal corrections from verified 0.8.47."""
from pathlib import Path
r=Path("Shrine/src/src")
def change(path,old,new):
 p=r/path;s=p.read_text()
 n=s.count(old)
 if n!=1: raise RuntimeError(path+" expected one anchor, got "+str(n)+": "+old[:120])
 p.write_text(s.replace(old,new,1))
p="Shared/ShrineFurnaceGrant.cs"
# SpellData.isDefaultSkill is an engine-side flag, not an icon visibility flag.
# The packaged SpellData defaults FALSE at startup, so no reserved slot
# exists. Flip the flag only before the native live Mana registration.
change(p,"        private static bool inWheel, wheelApiLogged;",
"""        private static bool inWheel, wheelApiLogged;
        private static bool defaultFlagKnown;
        private static bool currentDefaultFlag;""")
change(p,"""        internal static void Ensure(Creature creature)
        {
            if(!creature)return;""",
"""        internal static void Ensure(Creature creature)
        {
            if(!creature)return;
            SetDefaultAvailability(true);""")
change(p,"""        internal static void Clear(Creature creature)
        {
            if(!creature)return;""",
"""        internal static void Clear(Creature creature)
        {
            if(!creature)return;
            SetDefaultAvailability(false);""")
change(p,"""        private static bool ManaHasFurnace(object mana)
        {""",
"""        // Make Furnace eligible to appear in the native wheel only
        // while Incarnation is active. This never mutates any other spell.
        // A static isDefaultSkill=true creates an invisible reserved slot
        // on entering a level (confirmed in 0.8.47).
        private static void SetDefaultAvailability(bool enabled)
        {
            if(defaultFlagKnown && currentDefaultFlag==enabled)return;
            try
            {
                SpellData spell=Catalog.GetData<SpellData>("ShrineFurnace");
                if(spell==null)return;
                bool assigned=false;
                for(Type t=spell.GetType();t!=null;t=t.BaseType)
                {
                    PropertyInfo property=t.GetProperty("isDefaultSkill",Flags);
                    if(property!=null && property.CanWrite &&
                       property.PropertyType==typeof(bool))
                    {
                        property.SetValue(spell,enabled,null);
                        assigned=true;break;
                    }
                    FieldInfo field=t.GetField("isDefaultSkill",Flags);
                    if(field!=null && field.FieldType==typeof(bool))
                    {
                        field.SetValue(spell,enabled);
                        assigned=true;break;
                    }
                }
                if(!assigned)
                {
                    Debug.LogWarning("[SHRINE] Furnace default eligibility "+
                        "flag absent from this Quest build");
                    return;
                }
                defaultFlagKnown=true;
                currentDefaultFlag=enabled;
                Debug.Log("[SHRINE] Furnace isDefaultSkill="+enabled+
                    " (other spells unchanged)");
            }
            catch(Exception ex)
            {
                Debug.LogWarning("[SHRINE] Furnace default gating: "+
                    ex.GetBaseException().Message);
            }
        }

        private static bool ManaHasFurnace(object mana)
        {""")
# Ensure a level or player switch doesn't trust a previous live flag.
change(p,"""                liveGranted=false;
                inWheel=false;
                nextAt=0f;""",
"""                liveGranted=false;
                inWheel=false;
                defaultFlagKnown=false;
                nextAt=0f;""")

p="Dismantle/Combat/ShrineDismantleSpell.cs"
# Initial base cutting axis is independent of hand/wrist, while departure
# forward stays palm-pointed, focused on a target only once at spawn.
change(p,"""                            float rotation=hasFocus?0f:UnityEngine.Random.Range(-12f,12f);
                            Vector3 baseAxis=Vector3.ProjectOnPlane(axis,travel);
                            if(baseAxis.sqrMagnitude<.02f)
                                baseAxis=Vector3.ProjectOnPlane(right,travel);
                            if(baseAxis.sqrMagnitude<.02f)continue;
                            Vector3 cutAxis=Quaternion.AngleAxis(rotation,travel)*
                                baseAxis.normalized;""",
"""                            // Random cut ORIENTATION, not random aim.
                            // World vertical is a stable orthogonal seed;
                            // a uniformly random roll produces horizontal,
                            // diagonal and vertical marks regardless of
                            // how the controller/wrist is rotated.
                            Vector3 baseAxis=Vector3.ProjectOnPlane(
                                Vector3.up,travel);
                            if(baseAxis.sqrMagnitude<.02f)
                                baseAxis=Vector3.ProjectOnPlane(
                                    Vector3.right,travel);
                            if(baseAxis.sqrMagnitude<.02f)continue;
                            Vector3 cutAxis=Quaternion.AngleAxis(
                                UnityEngine.Random.Range(-180f,180f),travel)*
                                baseAxis.normalized;""")
p="Dismantle/Combat/ShrineDismantleFlightVisual.cs"
change(p,"""            length=isKarate?2.6f:.62f;""",
         """            length=isKarate?2.6f:1.55f;""")
# Physical extent matches 1.55m art; the cut's full length travels with it.
p="Dismantle/Combat/ShrineDismantleProjectile.cs"
change(p,"""                halfExtent=new Vector3(.014f,.26f,.035f);""",
         """                halfExtent=new Vector3(.014f,.775f,.045f);""")
change(p,"""                halfExtent=new Vector3(strong?1.20f:.28f,.032f,.045f);""",
         """                halfExtent=new Vector3(strong?1.20f:.775f,.032f,.045f);""")
# Critical long-distance detection: the previous 0.17s cap could cause a
# real-time step to lag behind projectile art on an FPS hitch.
# Segment at <=.055s travel instead, no world-range clamp, and keep
# accurate segments by moving to the next position EACH sample.
change(p,"""                    (Time.smoothDeltaTime>.03f ? .046f : .024f);""",
         """                    (Time.smoothDeltaTime>.03f ? .034f : .016f);""")
change(p,"""                strong ? .05f : .17f);""",
         """                strong ? .05f : .11f);""")
# At >medium distance a native BoxCast can return unbounded clutter and
# fill the nonalloc buffer; report overflow and use narrow secondary
# SphereCast only when the broad cast misses all enemies.
change(p,"""            if (solid>=0 && (closest<0 || solidDistance<=nearest))""",
"""            if(n>=Hits.Length && !strong && Time.frameCount%360==0)
                Debug.LogWarning("[SHRINE] Weak sweep saturated the "+
                    "physics hit buffer; distant NPC contact may be missed");
            if (solid>=0 && (closest<0 || solidDistance<=nearest))""")
# Improve distant hit resolution without guessing damage: reject only truly
# obstructed paths, retain the same one-cut native Damage API.
# Broaden raycast sample from projectile centre on misses.
change(p,"""            if (closest >= 0)
            {
                AttemptImpact(Hits[closest]);
                Retire();
                return;
            }
            previous += forward * distance;""",
"""            if (closest >= 0)
            {
                AttemptImpact(Hits[closest]);
                Retire();
                return;
            }
            // Narrow forward sweep detects small distant ragdoll colliders
            // that can fall between broad boxcast physics updates.
            // Never pass through a nearer wall.
            RaycastHit narrow;
            if(!strong && Physics.SphereCast(previous,.14f,forward,
                   out narrow,distance,~0,QueryTriggerInteraction.Ignore))
            {
                Collider contact=narrow.collider;
                RagdollPart part=contact?
                    contact.GetComponentInParent<RagdollPart>():null;
                if(part && part.ragdoll && part.ragdoll.creature &&
                   !part.ragdoll.creature.isPlayer &&
                   !part.ragdoll.creature.isKilled &&
                   contact.GetComponentInParent<ColliderGroup>())
                {
                    AttemptImpact(narrow);
                    Retire();
                    return;
                }
            }
            previous += forward * distance;""")
print("0.8.48 guarded Furnace lifecycle, randomized Weak cut roll, longer physical/art slash and long-range sweep applied")
