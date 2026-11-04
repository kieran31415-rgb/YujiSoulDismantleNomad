#!/usr/bin/env python3
"""Static integration invariants for the experimental Cleave v0.3 build."""
import json
from pathlib import Path

source = Path("Cleave/src/CleaveSpell.cs").read_text()
patch = Path("Cleave/scripts/patch_zandatsu.py").read_text()
spell = json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
manifest = json.loads(Path("Cleave/manifest.json").read_text())

# Crucially, physical NPC colliders rather than named/grab handles are now
# the authoritative source of surface contact.
for required in (
    "Physics.OverlapSphereNonAlloc", "collider.ClosestPoint(palm)",
    "GetComponentInParent<RagdollPart>()", "CleavePalmFollower",
    "handBody.AddForce(force, ForceMode.Force)",
    "Vector3.Cross(actual, -outward)",
    "Vector3.Distance(trackedPalm, surface) > releaseDistance",
    "ZandatsuScript.TryCleave(contact.creature, contact.part,",
    "hand.playerHand.transform.TransformDirection(localWristToFingers)",
    "armed = false;",
    "if (pressure <= rearmPressureThreshold) armed = true",
):
    assert required in source, required

for forbidden in ("grabbedHandle", "HandleRagdoll", "ConfigurableJoint", "FixedJoint", "SpringJoint"):
    assert forbidden not in source, "Grab/rigid locking dependency found: " + forbidden

assert "contactedPart.ragdoll.creature != creature" in patch
assert spell["id"] == "CleaveNomad"
assert spell["adhesionMaximumForce"] <= 30
assert spell["attachDistance"] < spell["releaseDistance"]
assert spell["minimumFacing"] > 0
assert manifest["ModVersion"] == "0.3.0"
print("Cleave v0.3 static preflight: PASS")
