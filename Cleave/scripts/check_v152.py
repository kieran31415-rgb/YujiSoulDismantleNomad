#!/usr/bin/env python3
"""Cleave 1.5.2: native sword injuries only.
No artificial red scar, droplet, synthetic bleeding burst or HP-only damage fallback.
These are structural checks, not a substitute for Quest runtime tests.
"""
from pathlib import Path
import json

root=Path("Cleave")
core=(root/"src/CleaveSpell.cs").read_text()
minor=(root/"src/CleaveMinor.cs").read_text()
native=(root/"src/CleaveNativeSwordSlash.cs").read_text()
flash=(root/"src/CleaveSlashVisuals.cs").read_text()
geometry=(root/"src/CleaveSlashGeometry.cs").read_text()
skin=(root/"src/CleaveSkinWound.cs").read_text()
haptics=(root/"src/CleaveAdhesionHaptics.cs").read_text()
cfg=json.loads((root/"Spells/Spell_Cleave.json").read_text())
meta=json.loads((root/"manifest.json").read_text())

assert meta["ModVersion"] == "1.5.2"
assert meta["Name"] == cfg["wheelDisplayName"] == "Cleave 1.5.2"
assert not (root/"src/CleaveBloodWounds.cs").exists(), "Remove entire synthetic blood system"
all_sources="\n".join(p.read_text() for p in (root/"src").glob("*.cs"))
for forbidden in (
    "class CleaveBloodWounds",
    "class CleaveBloodDrop",
    "CleaveMinorPersistentWound",
    "CleaveMinorSkinnedWound",
    "CleaveMinorFallbackWound",
    "CleaveMinorBloodDrop",
    "CleaveBloodDotMesh",
    "sliceChildEffectData",
    "SpawnDrop(",
    "nativeWoundEffect",
    "nativeSwordEffect",
):
    assert forbidden not in all_sources, "Synthetic wound/blood fallback left: "+forbidden

assert "private static void PrepareOptionalFlash(ref CleaveHitInfo hit)" in minor
assert "CleaveSkinProjector.TryBuild(hit, 0.28f, out skin)" in minor
assert "CleaveStrokeProjector.TryBuild(hit, 0.28f, out stroke)" in minor
assert "PrepareOptionalFlash(ref hit);" in minor
assert "CleaveHitBus.TryPrepareMinor" not in minor
assert "creature.Damage(Mathf.Max(" not in minor
assert "creature.Damage(" not in minor
assert "CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit)" in minor
assert minor.index("CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit)") < minor.index("CleaveHitBus.Minor(hit);")
assert minor.index("CleaveHitBus.Minor(hit);") < len(minor)
assert "Vector3.Cross(outward, Vector3.up)" in minor
assert "Vector3.Cross(outward, Vector3.right)" in minor
assert "creature.brain.instance.GetModule<BrainModuleHitReaction>(false)" in minor

assert "if (!EnsureDamager()) return false;" in native
assert "if (npcMaterial == null) return false;" in native
assert "if (!group) return false;" in native
assert "hitRagdollPart = hit.part" in native
assert "damager = nativeDamager" in native
assert "pushLevel = 0" in native
assert "DamageType.Slash" in native
assert "contactPoint = hit.position" in native
assert "contactNormal = normal" in native
assert "targetCollider = hit.collider" in native
assert "targetColliderGroup = group" in native
assert "hit.creature.Damage(strike);" in native
assert native.count("hit.creature.Damage(") == 1
assert "strike.SpawnEffect(bladeMaterial, npcMaterial," in native
assert "effect.Play();" in native
assert "new DamageStruct(" in native
assert "HapticShort(" in haptics
assert "ZandatsuScript.TryCleave(" in core
assert "CleaveV1Cosmetics.PlayCut(" in core

# Black-and-white Sukuna flash stays cosmetic. It is not a native wound.
assert "BlackCore" in flash and "WhiteEdge" in flash
assert "CleaveStrokeProjector" in geometry
assert "CleaveSkinTrace" in skin
assert "CleaveSkinProjector.ClearCache();" in flash
assert cfg["fullPressureThreshold"] == .98
assert cfg["rearmPressureThreshold"] == .12
assert cfg["adhesionHapticIntensity"] == .20
assert cfg["adhesionHapticCooldown"] == .30
print("Cleave 1.5.2 native-only slash/wound regression checks: PASS")
