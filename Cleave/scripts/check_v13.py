#!/usr/bin/env python3
"""Cleave 1.3 independent slash visuals and identical wound geometry checks."""
import json
from pathlib import Path
vis=Path("Cleave/src/CleaveSlashVisuals.cs").read_text()
blood=Path("Cleave/src/CleaveBloodWounds.cs").read_text()
core=Path("Cleave/src/CleaveSpell.cs").read_text()
config=json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
for token in (
 "class CleaveSlashVisuals : ThunderScript",
 "CleaveHitBus.MinorLanded += OnMinor",
 "CleaveHitBus.StrongQueued += OnStrong",
 "CleaveHitBus.MinorLanded -= OnMinor",
 "CleaveHitBus.StrongQueued -= OnStrong",
 "CleaveSurfaceStroke stroke = hit.colliderTrace",
 "MinorBlackWidth = 0.012f",
 "MinorOutlineWidth = 0.018f",
 "StrongBlackWidth = 0.050f",
 "StrongOutlineWidth = 0.065f",
 "WhiteEdge",
 "BlackCore",
 "SetParent(null, true)",
 "endTime = Time.time + Lifetime",
 "private const int MaximumSimultaneous = 18",
 "sharedMaterial.renderQueue = 4000",
 "sharedMaterial.renderQueue = 4001",
):
 assert token in vis, "Missing visual invariant: "+token
assert "CleaveSkinTrace skin = hit.skinTrace;" in blood
assert "CleaveSkinTrace skin = !strong ? hit.skinTrace : null;" in vis
assert "CleaveHitBus.Strong(CleaveHitBus.Create(" in core
assert "ZandatsuScript.TryCleave(" not in vis
assert "creature.Damage(" not in vis
assert "Physics.IgnoreCollision" not in vis
assert "hand.UnGrab(" not in vis
assert config["fullPressureThreshold"] == .98
assert json.loads(Path("Cleave/manifest.json").read_text())["ModVersion"] in ("1.3.0", "1.3.1", "1.4.0", "1.5.0", "1.5.1")
print("Cleave 1.3 black/white visual and shared projected wound checks: PASS")
