#!/usr/bin/env python3
"""Regression guards for Cleave 1.10 surface-scattered minor cuts.

These checks verify source structure and JSON, NOT headset runtime behavior.
"""
import json
from pathlib import Path

p=Path("Cleave")
core=(p/"src/CleaveSpell.cs").read_text()
minor=(p/"src/CleaveMinor.cs").read_text()
visual=(p/"src/CleaveSlashVisuals.cs").read_text()
native=(p/"src/CleaveNativeSwordSlash.cs").read_text()
audio=(p/"src/CleaveV1Cosmetics.cs").read_text()
spell=json.loads((p/"Spells/Spell_Cleave.json").read_text())
manifest=json.loads((p/"manifest.json").read_text())
effect=json.loads((p/"Effects/Effect_CleaveLongFleshSlash.json").read_text())

assert manifest["ModVersion"]=="1.10.0"
assert manifest["Name"]==spell["wheelDisplayName"]=="Cleave 1.10"
assert spell["minorScatterDelay"]==1.0
assert spell["minorScatterRadius"]==0.26
assert spell["minorPressureThreshold"]==0.05
assert spell["minorInterval"]==0.25
assert spell["fullPressureThreshold"]==0.98
assert spell["rearmPressureThreshold"]==0.12
assert "public bool scattered;" in minor
assert "bool strong, bool scattered = false)" in minor
assert "scattered = scattered" in minor
assert "bool scattered = false)" in minor
assert "belowRearm && !belowRearmPreviousFrame" in minor
assert "nextHitAt = Time.time + Mathf.Clamp(slashIntervalSeconds" in minor
assert "return IsHeld(pressure) && Time.time >= nextHitAt;" in minor
assert "if (pressure >= strongPressureThreshold)" in minor

for x in (
    "public float minorScatterDelay = 1.0f;",
    "public float minorScatterRadius = 0.26f;",
    "private Creature minorHoldTarget;",
    "private float minorHeldSince = -1f;",
    "minor.IsHeld(pressure)",
    "if (!holdingMinor)",
    "ResetMinorHold();",
    "minorHoldTarget != minorTarget",
    "minorHeldSince = Time.time;",
    "Time.time - minorHeldSince >=",
    "TryScatterMinor(weakCut,",
    "minor.TryStrike(weakCut.creature, weakCut.part,",
    "cutAxis, scattered);",
    "Physics.OverlapSphereNonAlloc(center.position,",
    "part.ragdoll.creature != center.creature",
    "candidate.Raycast(ray, out surface, 0.64f)",
    "surface.normal.normalized",
    "axis = rotated.normalized;",
    "ResetMinorHold();\n            if (follower) follower.Release();",
    "if (!armed || pressure < fullPressureThreshold",
    "ZandatsuScript.TryCleave(cut.creature, cut.part,",
):
    assert x in core, "Cleave scatter missing: "+x
assert core.count("ZandatsuScript.TryCleave(cut.creature, cut.part,")==1
assert "hit.scattered" in visual
assert "Vector3 centre = hit.scattered" in visual
assert "Mathf.Clamp(width * 1.15f, 0.36f, 0.72f)" in visual
assert native.count("hit.creature.Damage(strike);")==1
assert "CleaveNativeBleeding.TryBleed(hit, bleedingSeconds);" in native
assert effect["modules"][0]["revealData"][0]["heightMultiplier"]==2.5
assert "CleaveV1Cosmetics.PlayMinorCut(hit.position);" in minor
assert '"light-slash.wav"' in audio and '"heavy-slash.wav"' in audio
print("Cleave 1.10 one-second surface scatter, rate limit and original mechanics: PASS")
