#!/usr/bin/env python3
"""Cleave 1.6: wheel fade/size, straight slash geometry, trigger-held open hand.
Structural regression checks; not a substitute for actual Quest gameplay.
"""
from pathlib import Path
import json
root=Path("Cleave")
core=(root/"src/CleaveSpell.cs").read_text()
wheel=(root/"src/CleaveV1Cosmetics.cs").read_text()
flash=(root/"src/CleaveSlashVisuals.cs").read_text()
pose=(root/"src/CleaveCastingHandPose.cs").read_text()
minor=(root/"src/CleaveMinor.cs").read_text()
native=(root/"src/CleaveNativeSwordSlash.cs").read_text()
haptic=(root/"src/CleaveAdhesionHaptics.cs").read_text()
orb=json.loads((root/"Effects/Effect_SpellOrbCleaveHidden.json").read_text())
spell=json.loads((root/"Spells/Spell_Cleave.json").read_text())
item=json.loads((root/"Items/Item_Spell_Cleave.json").read_text())
meta=json.loads((root/"manifest.json").read_text())
assert meta["Name"] == spell["wheelDisplayName"] == item["displayName"] == "Cleave 1.6"
assert meta["ModVersion"] == "1.6.0"
assert spell["id"] == "CleaveNomad" and item["id"] == "SpellCleaveNomad"
assert spell["iconEffectId"] == item["iconEffectId"] == orb["id"] == "SpellOrbCleaveHidden"
assert orb["modules"] and len(orb["modules"]) == 1
m=orb["modules"][0]
assert "EffectModuleMesh" in m["$type"]
assert all(0<=m["localScale"][i]<=.0002 for i in ("x","y","z"))
assert "Gravity" not in orb["id"]
for token in (
    "private const float CleaveWheelDiameter = 0.105f;",
    "private const float WheelReleaseFade = 0.27f;",
    "lastVisibleOrbTime = Time.unscaledTime;",
    "float timeSinceWheel = Time.unscaledTime - lastVisibleOrbTime;",
    "bool fading = !visibleInWheel && timeSinceWheel < WheelReleaseFade;",
    "iconMaterial.color = new Color(1f, 1f, 1f, alpha);",
    "CleaveWheelDiameter, CleaveWheelDiameter, 1f",
    'displayed == "Cleave 1.6"'
):
    assert token in wheel, "Missing wheel fix: "+token
assert 'new Vector3(0.14f, 0.14f, 1f)' not in wheel

for token in (
    "private const float RelativeSlashLength = 1.50f;",
    "bodyWidth * RelativeSlashLength",
    "Vector3 centre = hit.position + direction * Mathf.Clamp(",
    "Vector3.ProjectOnPlane(direction, normal)",
    "StrongBlackWidth",
    "MinorBlackWidth",
    "Vector3.Cross(view, direction)",
    "new GameObject(",
    "layer.AddComponent<MeshFilter>().sharedMesh = sharedQuad;",
    "layer.AddComponent<MeshRenderer>().sharedMaterial = material;",
    "private const float Lifetime = 0.155f;",
    "private const int MaximumSimultaneous = 18",
    "CleaveHitBus.MinorLanded += OnMinor",
    "CleaveHitBus.StrongQueued += OnStrong",
    "CleaveHitBus.MinorLanded -= OnMinor",
    "CleaveHitBus.StrongQueued -= OnStrong"
):
    assert token in flash, "Missing straight slash fix: "+token

# No per-hit mesh baking or curved projection for the flash.
assert "CleaveSkinTrace" not in minor+flash
assert "CleaveStrokeProjector" not in minor+flash
assert "BakeMesh(" not in "\n".join(p.read_text() for p in (root/"src").glob("*.cs"))
assert not (root/"src/CleaveSkinWound.cs").exists()
assert not (root/"src/CleaveSlashGeometry.cs").exists()
assert not (root/"src/CleaveBloodWounds.cs").exists()
assert "CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit)" in minor
assert "hit.creature.Damage(strike);" in native
assert "creature.Damage(" not in minor
assert "ZandatsuScript.TryCleave(cut.creature, cut.part," in core

for token in (
    "public sealed class CleaveCastingHandPose : MonoBehaviour",
    "[DefaultExecutionOrder(10000)]",
    'Catalog.GetData<HandPoseData>("DefaultClose")',
    "hand.poser.SetTargetPose(relaxed, true, true, true, true, true)",
    "hand.poser.UpdatePoseIndex(0.065f * blend)",
    "hand.poser.UpdatePoseMiddle(0.13f * blend)",
    "hand.poser.ResetTargetPose()",
    "if (!hand.grabbedHandle)",
    "Time.frameCount != lastFrame",
    "private void LateUpdate()"
):
    assert token in pose, "Missing casting pose: "+token
assert "if (castingHandPose) castingHandPose.Release();" in core
assert "castingHandPose = caster.gameObject.AddComponent<CleaveCastingHandPose>();" in core
assert "castingHandPose.Request(hand, pressure >= 0.10f &&" in core
assert "(follower == null || !follower.Attached)" in core
assert "adhesionHaptics.OnAttached(hand," in core
assert "HapticShort(" in haptic
assert spell["fullPressureThreshold"] == .98
assert spell["rearmPressureThreshold"] == .12
assert spell["adhesionHapticIntensity"] == .2
print("Cleave 1.6 three-fix and native-wound preservation checks: PASS")
