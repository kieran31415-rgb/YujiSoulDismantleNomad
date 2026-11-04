from pathlib import Path
import json
s=Path("Cleave/src/CleaveSpell.cs").read_text()
m=Path("Cleave/src/CleaveMinorDriver.cs").read_text()
c=Path("Cleave/src/CleaveV1Cosmetics.cs").read_text()
j=json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
manifest=json.loads(Path("Cleave/manifest.json").read_text())
assert j["fullPressureThreshold"]==.98
assert j["minorStartPressure"]==.20
assert j["minorCutsPerSecond"]==3.5
assert j["rearmPressureThreshold"]==.75
assert manifest["ModVersion"]=="1.1.0"
for phrase in ["minor.Tick(", "minorValid = follower.TryGetCutSurface",
               "GrabContact(grabbedPart", "if (!actualGrab && !adhered) return;",
               "ZandatsuScript.TryCleave", "CleaveV1Cosmetics.PlayCut",
               "DropContact(); // NEVER invokes hand.UnGrab"]:
 assert phrase in s,phrase
for phrase in ["CollisionInstance", "DamageStruct", "DamageType",
               'Enum.Parse(damageEnum, "Slash"', "creature.GetComponentInChildren<Animator>()",
               "state.expiresAt = Time.time", "RestoreAll()",
               "if (strongWasAttempted || pressure >= strongPressure)",
               "if (needsRelease || !target", "CleaveMinorEvents.Raise"]:
 assert phrase in m,phrase
assert "class CleaveV1Cosmetics" in c
assert "hand.UnGrab(" not in s
print("Cleave 1.1 source checks PASS")
