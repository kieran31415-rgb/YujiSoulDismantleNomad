#!/usr/bin/env python3
"""SHRINE v0.8.36: 50% maximum HP on native long bleeding skin slash.
Only excess/lethal Strong hits request a Zandatsu mesh cut.
Preserve every other v0.8.35 ability and original Cleave sword-hit behaviour.
"""
from pathlib import Path
root=Path("Shrine/src/src")
projectile=root/"Dismantle/Combat/ShrineDismantleProjectile.cs"
s=projectile.read_text()
start_key="            bool shouldFinish=ShrineStrongHealthHit.WouldKill(info.creature,50f);"
end_key="        private void AttemptImpact(RaycastHit hit)"
assert s.count(start_key)==1,s.count(start_key)
assert s.count(end_key)==1,s.count(end_key)
a=s.index(start_key)
b=s.index(end_key,a)
old=s[a:b]
assert "ShrineStrongHealthHit.Apply(info.creature,50f)" in old
assert "ZandatsuScript.TryCleave" in old
assert "ShrineStrongHealthHit.Finish(" in old
assert old.rstrip().endswith("}"),"Expected TryStrongLocked closing brace"
replacement="""            // Strong's native flesh wound, not a direct HP edit.
            // 50% of CURRENT MAXIMUM health is the nominal damage; one slash.
            float nominal, remaining;
            if (!ShrineStrongHealthHit.TryHalfMaxDamage(info.creature,
                out nominal, out remaining)) return false;
            bool lethal = nominal >= remaining - .0001f;

            // A synthetic fatal CollisionInstance without player attribution
            // previously threw in onCreatureKill. On lethal contacts we first
            // create the genuine LONG wound and native bleed with nonlethal
            // damage, THEN request the original Zandatsu physical mesh cut.
            // On lethal hits, the preparatory native wound uses at most 1 HP\n            // to avoid other mods' damage multipliers killing the NPC before\n            // Zandatsu has a chance to mesh-cut.\n            // The Zandatsu mesh cut, not a duplicated HP subtraction, is the
            // sole finishing step when nominal damage exhausts remaining HP.
            float applied = lethal
                ? Mathf.Min(1f, remaining*.08f)
                : nominal;
            bool wound=false;
            if (applied>=.15f)
            {
                try
                {
                    // 4.5 selects DismantleDeepFleshSlash: a dedicated
                    // 4.5x-long, deeper native skin reveal (not Cleave's own).
                    // Native SliceFlesh blood lasts 2.5 seconds.
                    wound=CleaveNativeSwordSlash.TrySlash(
                        ref info,applied,4.5f,2.5f);
                }
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE] Strong native deep wound: "+
                        e.Message);
                }
            }
            if (!lethal)
            {
                Debug.Log("[SHRINE] Strong dealt native bleeding skin cut: "+
                    applied.ToString("F1")+" HP (no mesh cut)");
                return wound;
            }

            bool severed=false;
            try
            {
                severed=ZandatsuScript.TryCleave(info.creature,info.part,
                    info.position,info.surfaceLine,info.outward);
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] Strong lethal Zandatsu mesh cut: "+
                    e.Message);
            }
            if(!severed)
                Debug.LogWarning("[SHRINE] Strong damage was lethal but Zandatsu "+
                    "could not perform a real mesh cut on that part");
            return wound || severed;
        }

"""
s=s[:a]+replacement+s[b:]
assert s.count("ShrineStrongHealthHit.Apply(info.creature,50f)")==0
assert s.count("if (!lethal)")==1
assert s.count("ZandatsuScript.TryCleave(info.creature,info.part,")==1
projectile.write_text(s)

# Cleave has an existing native flesh-reveal and bleeding adapter. Give
# Strong Dismantle its OWN reveal asset ID, gated by its explicit 4.5 value.
# No change to Cleave's effect or Weak Dismantle's short wounds.
native=root/"Cleave/Combat/CleaveNativeSwordSlash.cs"
s=native.read_text()
old='''                EffectData longer = Catalog.GetData<EffectData>(
                    "CleaveLongFleshSlash");'''
assert s.count(old)==1,(native,s.count(old))
new='''                string revealId=woundLengthMultiplier >= 4f
                    ? "DismantleDeepFleshSlash"
                    : "CleaveLongFleshSlash";
                EffectData longer = Catalog.GetData<EffectData>(revealId);'''
s=s.replace(old,new,1)
native.write_text(s)

# Helper was updated in the development branch; compiled in addition to
# existing health helpers. Keep previous dead-code methods for compatibility
# with references elsewhere without calling them for Strong Dismantle.
extra=Path("Shrine/additions_v0832/ShrineStrongHealthHit.cs")
assert extra.is_file()
helper=extra.read_text()
assert "TryHalfMaxDamage" in helper
(root/"Shared/ShrineStrongHealthHit.cs").write_text(helper)
print("SHRINE v0.8.36: 50% max-HP native long/deep bleeding wound; only lethal damage escalates to Zandatsu")
