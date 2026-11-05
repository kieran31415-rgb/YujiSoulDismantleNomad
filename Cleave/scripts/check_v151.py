#!/usr/bin/env python3
"""Cleave 1.5.1: one-shot adhesion haptics with bounded intensity/cooldown.
Static safety checks; does not prove Quest hardware feedback.
"""
import json
from pathlib import Path
core=Path("Cleave/src/CleaveSpell.cs").read_text()
haptic=Path("Cleave/src/CleaveAdhesionHaptics.cs").read_text()
j=json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
meta=json.loads(Path("Cleave/manifest.json").read_text())

assert meta["Name"] in ("Cleave 1.5.1", "Cleave 1.5.2", "Cleave 1.6", "Cleave 1.7", "Cleave 1.8", "Cleave 1.9", "Cleave 1.10")
assert meta["ModVersion"] in ("1.5.1", "1.5.2", "1.6.0", "1.7.0", "1.8.0", "1.9.0", "1.10.0")
assert j["adhesionHapticIntensity"] == .20
assert j["adhesionHapticCooldown"] == .30
assert j["fullPressureThreshold"] == .98
assert j["rearmPressureThreshold"] == .12
assert "public sealed class CleaveAdhesionHaptics" in haptic
assert "hand.playerHand.controlHand.HapticShort(" in haptic
assert "Mathf.Clamp(strength, 0.05f, 0.45f)" in haptic
assert "nextPulseAt = Time.time + Mathf.Max(0.22f, cooldownSeconds);" in haptic
assert "if (Time.time < nextPulseAt) return;" in haptic
assert "hand.grabbedHandle" in haptic
assert "try" in haptic and "catch (Exception error)" in haptic
assert "adhesionHaptics.OnAttached(hand," in core
assert core.count("adhesionHaptics.OnAttached(hand,") == 1
assert core.index("if (follower && follower.Attach(hand,") < core.index("adhesionHaptics.OnAttached(hand,")
assert core.index("hasContact = true;") < core.index("adhesionHaptics.OnAttached(hand,")
assert core.index("adhesionHaptics.OnAttached(hand,") < core.index("if (holdingMinor && minor.CanStrike(pressure))")
assert "adhesionHaptics.Reset();" in core
assert "ZandatsuScript.TryCleave(" in core
assert "CleaveNativeSwordSlash.TrySlash(" not in haptic
for forbidden in ("Update(", "FixedUpdate(", "LateUpdate(", "AddForce(", "UnGrab(", "Physics.IgnoreCollision("):
    assert forbidden not in haptic, "Haptic helper must not mutate gameplay: "+forbidden
print("Cleave 1.5.1 contact-haptic regression checks: PASS")
