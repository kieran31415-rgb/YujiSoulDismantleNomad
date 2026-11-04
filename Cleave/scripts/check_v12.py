#!/usr/bin/env python3
"""Cleave 1.2 independent blood/wound regression checks."""
from pathlib import Path
import json
b=Path("Cleave/src/CleaveBloodWounds.cs").read_text()
minor=Path("Cleave/src/CleaveMinor.cs").read_text()
config=json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
for term in (
    "class CleaveBloodWounds : ThunderScript",
    "CleaveHitBus.MinorLanded += OnMinor",
    "CleaveHitBus.MinorLanded -= OnMinor",
    "collider.Raycast(search, out result, 0.42f)",
    "collider.ClosestPoint(",
    "CleaveMinorSkinnedWound",
    "sliceChildEffectData",
    "fx.SetIntensity(0.18f)",
    "private const int MaxWounds = 40",
    "private const int MaxDrops = 46",
    "public sealed class CleaveBloodDrop : MonoBehaviour",
    "wound.nextPulse = time + 0.38f",
):
    # The pulse update accesses w rather than wound.
    if term.startswith("wound.nextPulse"):
        term = "w.nextPulse = time + 0.38f"
    assert term in b, "missing blood safeguard: "+term
assert "creature.Damage(" not in b
assert "ZandatsuScript.TryCleave" not in b
assert "Physics.IgnoreCollision" not in b
assert "Hand" not in b or "hand.UnGrab" not in b
assert "CleaveHitBus.Minor(hit);" in minor
assert "CleaveSkinTrace skin = hit.skinTrace;" in b
assert "CleaveSurfaceStroke fallback = hit.colliderTrace;" in b
assert "skin.ContactWorldPosition" in b
assert config["fullPressureThreshold"] == .98
print("Cleave 1.2 bleeding/wounds checks: PASS")
