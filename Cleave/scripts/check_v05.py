#!/usr/bin/env python3
"""Guardrails for Cleave v0.5's non-stagger adhesion experiment."""
import json
from pathlib import Path

s=Path("Cleave/src/CleaveSpell.cs").read_text()
spell=json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
manifest=json.loads(Path("Cleave/manifest.json").read_text())
patch=Path("Cleave/scripts/patch_zandatsu.py").read_text()

required=(
  "public override void Fire(bool active) { }",
  "public override void FireAxis(float axis) { }",
  "object.ReferenceEquals(spellCaster.spellInstance, this)",
  "Physics.OverlapSphereNonAlloc",
  "collider.ClosestPoint(palm)",
  "GetComponentInParent<RagdollPart>()",
  "if (distance > Mathf.Max(attachDistance, collisionArmDistance)) continue;",
  "public sealed class CleavePalmCollisionGuard",
  "Physics.IgnoreCollision(h, n, true)",
  "Physics.IgnoreCollision(h, n, false)",
  "Physics.GetIgnoreCollision(h, n)",
  "if (!h || !h.enabled || h.isTrigger) continue;",
  "if (!n || !n.enabled || n.isTrigger || h == n) continue;",
  "part.ragdoll.creature != target",
  "RequestRelease()",
  "PairBoundsClear()",
  "RestoreNow();",
  "private void OnDisable() { RestoreNow(); }",
  "private void OnDestroy() { RestoreNow(); }",
  "collisionGuard.Protect(sourceHand, creature)",
  "collisionGuard && collisionGuard.Protecting(hand, target)",
  "collisionGuard.RequestRelease()",
  "handBody.MovePosition",
  "handBody.MoveRotation",
  "maxPalmDeviation",
  "Time.time - contactStarted >= settleTime",
  "RagdollPart grabbedPart = GrabbedNpcPart(hand);",
  "if (!actualGrab && !adhered) return;",
  "ZandatsuScript.TryCleave(cut.creature, cut.part,",
  "cut.position, fingerAxis, cut.outward",
  "hand.playerHand.transform.TransformDirection(localWristToFingers)",
  "hand.poser.UpdatePoseThumb(thumb)",
  "hand.poser.UpdatePoseIndex(index)",
  "hand.poser.UpdatePoseMiddle(middle)",
  "hand.poser.UpdatePoseRing(ring)",
  "hand.poser.UpdatePoseLittle(little)",
  "hand.poser.ResetTargetPose()",
  "private void LateUpdate()",
  "private void FixedUpdate()",
)
for term in required:
  assert term in s, "missing: "+term

for term in (
  "handBody.AddForce(", "handBody.AddTorque(",
  "ConfigurableJoint", "FixedJoint", "SpringJoint",
  "hand.Grab(", "hand.GrabRelative("):
  assert term not in s, "undesired physics/grab: "+term

assert s.index("if (!actualGrab && !adhered) return;") < s.index("ZandatsuScript.TryCleave")
assert "contactedPart.ragdoll.creature != creature" in patch
assert spell["closeHandPoseId"] is None and spell["openHandPoseId"] is None
assert spell["chargeEffectId"] is None and spell["fingerEffectId"] is None
assert spell["allowGripCast"] is False
assert spell["collisionArmDistance"] > spell["attachDistance"]
assert spell["adhesionSealDistance"] < spell["attachDistance"]
assert spell["adhesionSettleSeconds"] >= .04
assert spell["maximumPositionNudge"] < .005
assert spell["maxControllerPalmOffset"] < spell["releaseDistance"]
assert spell["adhesiveHandPoseId"] == "GrappleLimb"
assert manifest["ModVersion"] == "0.5.0"
print("Cleave v0.5 static preflight: PASS")
