#!/usr/bin/env python3
"""Avoid repeated native joint-force reflection after fallback failure.
Applied only after exact v0.8.45r1 audited patch hash validation.
"""
from pathlib import Path
import hashlib
p=Path("Shrine/src/src/Shared/ShrineFallenStats.cs")
s=p.read_text()
edits=[
("private bool nativeSpeedApplied, nativeJointApplied, legacyLiftApplied;",
 "private bool nativeSpeedApplied, nativeJointApplied, nativeJointAttempted, legacyLiftApplied;"),
("            if (!nativeJointApplied)\n            {\n                nativeJointApplied = TryJointForce(creature, LiftForceScale);",
 "            if (!nativeJointAttempted)\n            {\n                nativeJointAttempted=true;\n                nativeJointApplied = TryJointForce(creature, LiftForceScale);"),
("            nativeJointApplied = false;\n            if (liveLocomotion)",
 "            nativeJointApplied = false;\n            nativeJointAttempted=false;\n            if (liveLocomotion)")
]
for old,new in edits:
    assert s.count(old)==1,("Unexpected source shape",old[:70])
    s=s.replace(old,new,1)
p.write_text(s)
actual=hashlib.sha256(p.read_bytes()).hexdigest()
assert actual=="bb2c17475df405d6181ca7d1234149ad905f46bce07408dd697646e04a6f8a85",actual
print("VERIFIED native strength fallback is one-time per activation")
