#!/usr/bin/env python3
"""Cleave 1.7 shrine-video-inspired effect: pointed ends, long Minor
slash, visible hold, animated inward retraction. Static tests only.
"""
from pathlib import Path
import json
root=Path("Cleave")
fx=(root/"src/CleaveSlashVisuals.cs").read_text()
anim=(root/"src/CleaveShrineSlashAnimation.cs").read_text()
core=(root/"src/CleaveSpell.cs").read_text()
native=(root/"src/CleaveNativeSwordSlash.cs").read_text()
minor=(root/"src/CleaveMinor.cs").read_text()
manifest=json.loads((root/"manifest.json").read_text())
spell=json.loads((root/"Spells/Spell_Cleave.json").read_text())
assert manifest["ModVersion"] in ("1.7.0", "1.8.0", "1.9.0", "1.10.0")
assert manifest["Name"] in ("Cleave 1.7", "Cleave 1.8", "Cleave 1.9", "Cleave 1.10")
assert spell["fullPressureThreshold"] == .98
assert spell["rearmPressureThreshold"] == .12
for token in (
 "private const float MinorMinimumLength = 0.90f;",
 "private const float MinorMaximumLength = 1.95f;",
 "private const float StrongMinimumLength = 1.40f;",
 "private const float StrongMaximumLength = 2.80f;",
 "private const float MinorProjectedWidthMultiplier = 2.55f;",
 "private const float StrongProjectedWidthMultiplier = 3.15f;",
 "private const float MinorLife = 0.34f;",
 "private const float StrongLife = 0.42f;",
 "CleaveShrineSlashShape.Create(true)",
 "CleaveShrineSlashShape.Create(false)",
 "CleaveShrineSlashAnimation animation",
 "animation.Configure(white, black, strong);",
 "private const int MaximumSimultaneous = 18",
 "CleaveHitBus.MinorLanded += OnMinor;",
 "CleaveHitBus.StrongQueued += OnStrong;",
 "CleaveHitBus.MinorLanded -= OnMinor;",
 "CleaveHitBus.StrongQueued -= OnStrong;",
 "Vector3.ProjectOnPlane(",
 "Vector3.Cross(view, direction)",
 "root.transform.rotation = Quaternion.LookRotation(forward, across);",
):
 assert token in fx, "Missing 1.7 VFX: " + token
for token in (
 "public static class CleaveShrineSlashShape",
 "public sealed class CleaveShrineSlashAnimation",
 "LengthSamples",
 "WidthProfile",
 "vertices[2 * i]",
 "vertices[2 * i + 1]",
 "0.000f",
 "0.000f",
 "duration = strong ? 0.42f : 0.34f;",
 "hold = strong ? 0.17f : 0.135f;",
 "float lengthScale = Mathf.Pow(remaining, 1.22f);",
 "float widthScale = Mathf.Lerp(0.21f, 1f, Mathf.Sqrt(remaining));",
 "transform.localScale = new Vector3(lengthScale, widthScale, 1f);",
 "white.SetPropertyBlock(whiteBlock);",
 "black.SetPropertyBlock(blackBlock);",
 "Destroy(gameObject);",
):
 assert token in anim, "Missing 1.7 animation: " + token
assert "CleaveSkinProjector" not in fx+anim+minor
assert "CleaveStrokeProjector" not in fx+anim+minor
assert "BakeMesh(" not in fx+anim+minor
assert not (root/"src/CleaveBloodWounds.cs").exists()
assert "creature.Damage(" not in fx+anim+minor
assert "hit.creature.Damage(strike);" in native
assert "CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit," in minor
assert "ZandatsuScript.TryCleave(cut.creature, cut.part," in core
assert "adhesionHaptics.OnAttached(hand," in core
assert 'iconEffectId' in spell and spell["iconEffectId"] == "SpellOrbCleaveHidden"
# Endpoints of the outline and core are pointy, not rectangular.
assert "-0.500f" in anim and "0.500f" in anim
# The VFX is instant at t=0 then retracts after a deliberate hold.
assert "float contraction = 0f;" in anim
assert "if (elapsed > hold)" in anim
assert "float remaining = Mathf.Max(0.001f, 1f - contraction);" in anim
print("Cleave 1.7 shrine-slash animation and native wound preservation: PASS")
