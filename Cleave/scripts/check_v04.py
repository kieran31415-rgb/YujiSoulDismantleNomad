#!/usr/bin/env python3
"""Static v0.4 invariants: no charge, adhesive or real-grab gate, finger pose,
tracked wrist angle, untouched mesh-slicing entry point and safe release."""
import json
from pathlib import Path

source = Path("Cleave/src/CleaveSpell.cs").read_text()
spell = json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
manifest = json.loads(Path("Cleave/manifest.json").read_text())
patch = Path("Cleave/scripts/patch_zandatsu.py").read_text()

required = (
    "public override void Fire(bool active) { }",
    "public override void FireAxis(float axis) { }",
    "public override void UpdateCaster()",
    "try { Tick(); }",
    "if (!actualGrab && !adhered) return;",
    "RagdollPart grabbedPart = GrabbedNpcPart(hand);",
    "hand.grabbedHandle",
    "handle.GetComponentInParent<HandleRagdoll>()",
    "Time.time - contactStarted >= settleTime",
    "public bool IsAdhered",
    "lastTrackedGap < 0.084f",
    "Physics.OverlapSphereNonAlloc",
    "collider.ClosestPoint(palm)",
    "GetComponentInParent<RagdollPart>()",
    "hand.playerHand.transform.TransformDirection(localWristToFingers)",
    "ZandatsuScript.TryCleave(cut.creature, cut.part,",
    "cut.position, fingerAxis, cut.outward",
    "handBody.AddForce",
    "handBody.MovePosition",
    "handBody.MoveRotation",
    "Vector3.Distance(physicalPalm + nudge, trackedPalm)",
    "hand.poser.SetTargetPose(grapplePose, true, true, true, true, true)",
    "hand.poser.UpdatePoseThumb(thumb)",
    "hand.poser.UpdatePoseIndex(index)",
    "hand.poser.UpdatePoseMiddle(middle)",
    "hand.poser.UpdatePoseRing(ring)",
    "hand.poser.UpdatePoseLittle(little)",
    "hand.poser.ResetTargetPose()",
    "private void LateUpdate()",
    "private void FixedUpdate()",
)
for token in required:
    assert token in source, token

for forbidden in ("ConfigurableJoint", "FixedJoint", "SpringJoint",
                  "hand.Grab(", "hand.GrabRelative(", "hand.SetBlockGrab("):
    assert forbidden not in source, "Unexpected grab/lock: " + forbidden

assert source.index("if (!actualGrab && !adhered) return;") < source.index("ZandatsuScript.TryCleave")
assert "contactedPart.ragdoll.creature != creature" in patch
assert spell["closeHandPoseId"] is None and spell["openHandPoseId"] is None
assert spell["chargeEffectId"] is None and spell["fingerEffectId"] is None
assert spell["allowGripCast"] is False
assert spell["adhesionSealDistance"] < spell["attachDistance"]
assert spell["adhesionSettleSeconds"] >= 0.04
assert spell["adhesiveHandPoseId"] == "GrappleLimb"
assert manifest["ModVersion"] == "0.4.0"
print("Cleave v0.4 static preflight: PASS")
