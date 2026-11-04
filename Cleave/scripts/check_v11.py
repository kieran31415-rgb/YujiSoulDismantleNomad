#!/usr/bin/env python3
"""V1.1 minor subsystem and strong safety guardrails (source-level only)."""
import json
from pathlib import Path
s=Path("Cleave/src/CleaveSpell.cs").read_text()
m=Path("Cleave/src/CleaveMinor.cs").read_text()
cfg=json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
assert cfg["fullPressureThreshold"] == .98
assert cfg["rearmPressureThreshold"] == .12
assert cfg["minorPressureThreshold"] == .20
assert cfg["minorInterval"] == .285
assert 'minor.ObservePressure(pressure);' in s
assert 'if (minor.CanStrike(pressure))' in s
assert 'minor.TryStrike(weakCut.creature, weakCut.part,' in s
assert 'creature.Damage(Mathf.Max(0.15f, damagePerHit), DamageType.Slash)' in m
assert 'reaction.SetStagger(Mathf.Clamp(staggerSeconds, 0.20f, 0.8f))' in m
assert 'public static event Action<CleaveHitInfo> MinorLanded;' in m
assert 'public static event Action<CleaveHitInfo> StrongQueued;' in m
assert 'CleaveHitBus.Minor(hit);' in m
assert 'CleaveHitBus.Strong(CleaveHitBus.Create(' in s
assert s.index('if (minor.CanStrike(pressure))') < s.index('if (!armed || pressure < fullPressureThreshold ||')
assert s.index('ZandatsuScript.TryCleave(') < s.index('CleaveV1Cosmetics.PlayCut(')
assert s.index('CleaveV1Cosmetics.PlayCut(') < s.index('DropContact(); // NEVER')
assert 'creature.AddForce(' not in m
assert 'hand.UnGrab(' not in s+m
assert '.TryCleave(' not in m
print("Cleave V1.1 minor damage/stun and strong safety checks: PASS")
