#!/usr/bin/env python3
"""Cleave v0.6 source-level guardrails. This is NOT a Quest runtime test."""
import json
from pathlib import Path

s=Path("Cleave/src/CleaveSpell.cs").read_text()
cfg=json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
manifest=json.loads(Path("Cleave/manifest.json").read_text())
zpatch=Path("Cleave/scripts/patch_zandatsu.py").read_text()

required=(
    "public override void Fire(bool active) { }",
    "public override void FireAxis(float axis) { }",
    "if (spell != null && caster)",
    "public float fullPressureThreshold = 0.98f;",
    "public float rearmPressureThreshold = 0.12f;",
    "if (pressure <= rearmPressureThreshold) armed = true;",
    "if (!armed || pressure < fullPressureThreshold ||",
    "if (!actualGrab && !adhered) return;",
    "armed = false; // one real cut attempt per squeeze",
    "if (!queued) return; // magnetic hold remains after a failed slice",
    "if (!actualGrab)",
    "reattachAfter = Time.time + Mathf.Max(0.10f, reattachmentLockout)",
    "Physics.OverlapSphereNonAlloc",
    "closeCaptureDistance",
    "swipeCaptureDistance",
    "minimumSwipeSpeed",
    "minimumApproachSpeed",
    "fingertipCaptureDistance",
    "hasIndexTip",
    "hasMiddleTip",
    "if (!close && !fingertips && !swipe) continue;",
    "private static RagdollPart GrabbedNpcPart",
    "if (hand.grabbedHandle && hasContact)",
    "if (!GrabContact(grabbedPart, palm, inward, out cut)) return;",
    "hand.playerHand.transform.TransformDirection(localWristToFingers)",
    "public bool CanAttach",
    "releaseBlockUntil = Time.time + 0.14f",
    "public bool Attached",
    "public bool IsAdhered",
    "public bool TryGetCutSurface",
    "Time.time - contactStarted >= settleTime",
    "Vector3 desiredPalm = surface + outward * surfaceGap;",
    "handBody.MovePosition(handBody.position + step)",
    "normalDistance > pullAwayNormalDistance",
    "tangentDistance > releaseDistance",
    "handBody.MoveRotation",
    "public sealed class CleavePalmCollisionGuard",
    "Physics.GetIgnoreCollision(h, n)",
    "Physics.IgnoreCollision(h, n, true)",
    "Physics.IgnoreCollision(h, n, false)",
    "collisionGuard.Protect(source, creature)",
    "collisionGuard.RequestRelease()",
    "hand.poser.UpdatePoseThumb(thumb)",
    "hand.poser.UpdatePoseIndex(index)",
    "hand.poser.UpdatePoseMiddle(middle)",
    "hand.poser.UpdatePoseRing(ring)",
    "hand.poser.UpdatePoseLittle(little)",
    "hand.poser.ResetTargetPose()",
    "ZandatsuScript.TryCleave(cut.creature, cut.part,",
    "cut.position, fingerAxis, cut.outward",
    "private void OnDisable() { Release(); }",
    "private void OnDestroy() { Release(); }",
)
for term in required:
    assert term in s, "Missing: "+term
for forbidden in (
    "handBody.AddForce(", "handBody.AddTorque(",
    "FixedJoint", "SpringJoint", "ConfigurableJoint",
    "hand.UnGrab(", "hand.Grab(", "hand.GrabRelative(",
):
    assert forbidden not in s, "Not allowed in magnetic grip: "+forbidden

assert s.index("if (!actualGrab && !adhered) return;") < s.index("armed = false; // one real cut attempt")
assert s.index("armed = false; // one real cut attempt") < s.index("ZandatsuScript.TryCleave")
assert "contactedPart.ragdoll.creature != creature" in zpatch
assert cfg["fullPressureThreshold"] == .98
assert cfg["rearmPressureThreshold"] == .12
assert cfg["surfaceGap"] >= .012
assert cfg["closeCaptureDistance"] < cfg["swipeCaptureDistance"]
assert cfg["reattachmentLockout"] >= .15
assert cfg["adhesionSettleSeconds"] <= .05
assert cfg["openHandPoseId"] is None and cfg["closeHandPoseId"] is None
assert cfg["chargeEffectId"] is None and cfg["fingerEffectId"] is None
assert cfg["allowGripCast"] is False
assert manifest["ModVersion"] in ("0.6.0", "1.0.0", "1.1.0", "1.2.0", "1.3.0", "1.3.1", "1.4.0", "1.5.0", "1.5.1", "1.5.2", "1.6.0", "1.7.0", "1.8.0", "1.9.0", "1.10.0")
print("Cleave v0.6 magnetic-grip preflight: PASS")
