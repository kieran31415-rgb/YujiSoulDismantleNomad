#!/usr/bin/env python3
"""Cleave 1.8 native flesh wounds and native bleed checks.
Static guards only: Android particle and EffectReveal runtime behavior still
requires testing on a Quest headset.
"""
import json
from pathlib import Path

p=Path("Cleave")
core=(p/"src/CleaveSpell.cs").read_text()
minor=(p/"src/CleaveMinor.cs").read_text()
hit=(p/"src/CleaveNativeSwordSlash.cs").read_text()
bleed=(p/"src/CleaveNativeBleeding.cs").read_text()
visual=(p/"src/CleaveSlashVisuals.cs").read_text()
anim=(p/"src/CleaveShrineSlashAnimation.cs").read_text()
config=json.loads((p/"Spells/Spell_Cleave.json").read_text())
manifest=json.loads((p/"manifest.json").read_text())

assert manifest["Name"] == config["wheelDisplayName"] == "Cleave 1.8"
assert manifest["ModVersion"] == "1.8.0"
assert config["minorNativeWoundLengthMultiplier"] >= 2.5
assert config["minorNativeBleedingSeconds"] == 1.5
assert config["fullPressureThreshold"] == 0.98
assert config["rearmPressureThreshold"] == 0.12

assert "public float minorNativeWoundLengthMultiplier = 2.5f;" in core
assert "public float minorNativeBleedingSeconds = 1.50f;" in core
assert "minor.nativeWoundLengthMultiplier = Mathf.Max(2.5f," in core
assert "minor.nativeBleedingSeconds = Mathf.Clamp(" in core
assert "nativeWoundLengthMultiplier, nativeBleedingSeconds" in minor

for needle in (
  "public sealed class CleaveNativeBleeding : ThunderScript",
  'Catalog.GetData<EffectData>("SliceFleshChild")',
  'Catalog.GetData<EffectData>("SliceFleshParent")',
  "bloodEffect.Spawn(",
  "hit.part.transform",
  "Quaternion.LookRotation(outward, axis)",
  "effect.SetIntensity(0.55f);",
  "effect.Play();",
  "private const int MaximumEmitters = 8;",
  "stopAt = Time.time + Mathf.Clamp(duration, 0.35f, 2.5f)",
  "emitter.effect.End(false, -1f);",
  "public override void ScriptUpdate()",
  "public override void ScriptUnload()"
):
  assert needle in bleed, "Native bleed missing: "+needle

for needle in (
 "private struct RevealSize",
 "public float min;",
 "public float max;",
 "component as EffectReveal",
 "reveal.applyOn != EffectReveal.Direction.Target",
 "Mathf.Clamp(",
 "woundLengthMultiplier, 2.5f, 4f",
 "reveal.minSize = reveal.minSize * multiplier;",
 "reveal.maxSize = reveal.maxSize * multiplier;",
 "effect.Play();",
 "reveal.minSize = original.min;",
 "reveal.maxSize = original.max;",
 "CleaveNativeBleeding.TryBleed(hit, bleedingSeconds);",
):
 assert needle in hit, "Native wound length missing: "+needle

# One and only one actual damage event. Blood and wound revealing are
# visual/game-native hit effects, not extra HP damage.
assert hit.count("hit.creature.Damage(strike);") == 1
assert "creature.Damage(" not in bleed
assert "creature.Damage(" not in visual+anim
assert "CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit," in minor

# No custom red decal, synthetic blood texture, particle or red spots.
sources="\n".join(x.read_text() for x in (p/"src").glob("*.cs"))
for forbidden in ("CleaveBloodWounds", "CleaveBloodDrop", "CleaveMinorPersistentWound",
                  "CleaveMinorSkinnedWound", "CleaveMinorBloodDrop",
                  "SpawnDrop(", "CleaveBloodDotMesh"):
 assert forbidden not in sources, "Synthetic effect returned: "+forbidden

# Strong Cleave uses exactly the same original mesh-cutting bridge.
assert "ZandatsuScript.TryCleave(cut.creature, cut.part," in core
assert "adhesionHaptics.OnAttached(hand," in core
assert "CleaveShrineSlashShape.Create(true)" in visual
assert "duration = strong ? 0.42f : 0.34f" in anim
print("Cleave 1.8 larger native wound + game blood + original Strong invariants: PASS")
