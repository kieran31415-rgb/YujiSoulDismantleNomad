#!/usr/bin/env python3
"""Cleave 1.3.1 targeted audit fixes, not a substitute for Quest gameplay testing."""
import json
from pathlib import Path
core=Path("Cleave/src/CleaveSpell.cs").read_text()
minor=Path("Cleave/src/CleaveMinor.cs").read_text()
cos=Path("Cleave/src/CleaveV1Cosmetics.cs").read_text()
blood=Path("Cleave/src/CleaveBloodWounds.cs").read_text()
cfg=json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
meta=json.loads(Path("Cleave/manifest.json").read_text())
assert meta["ModVersion"] in ("1.3.1", "1.4.0", "1.5.0", "1.5.1")
assert cfg["fullPressureThreshold"] == .98
assert cfg["rearmPressureThreshold"] == .12
assert "public float rearmPressureThreshold = 0.12f;" in core
assert "minor.reenablePressure = rearmPressureThreshold;" in core
assert "public float reenablePressure = 0.12f;" in minor
assert "if (pressure <= rearmPressureThreshold) armed = true;" in core
assert 'displayed == "Cleave 1.3.1"' in cos
assert "if (!cachedMainCamera) cachedMainCamera = Camera.main;" in blood
assert "private static Camera cachedMainCamera;" in blood
assert core.count("ZandatsuScript.TryCleave(") == 1
assert core.count("CleaveV1Cosmetics.PlayCut(") == 1
print("Cleave 1.3.1 focused audit preflight: PASS")
