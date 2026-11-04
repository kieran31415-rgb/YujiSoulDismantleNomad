#!/usr/bin/env python3
"""Patch the public MIT-licensed Zandatsu 0.7.0 source with Cleave's bridge.
Use an isolated checkout so neither upstream nor the working mod is modified.
"""
from pathlib import Path

path = Path("Zandatsu/src/ZandatsuScript.cs")
src = path.read_text(encoding="utf-8")

anchor = "        private readonly List<PendingCut> pending = new List<PendingCut>();"
assert src.count(anchor) == 1, "Upstream source changed: cannot insert Cleave bridge"
bridge = """
        // Cleave integration: calls originate from the Unity main thread.
        private static ZandatsuScript activeCleaveBridge;

        /// <summary>Queue a contact-driven mesh cut on the palm-defined plane.
        /// True means queued, not that the mesh cut has finished.</summary>
        public static bool TryCleave(Creature creature, RagdollPart contactedPart,
            Vector3 contactPoint, Vector3 wristToFingers, Vector3 surfaceOutwardNormal)
        {
            ZandatsuScript owner = activeCleaveBridge;
            if (owner == null || !Enabled || !GoreAllowed || !creature ||
                creature.isPlayer || !creature.gameObject.activeInHierarchy ||
                !contactedPart || !creature.ragdoll || !contactedPart.ragdoll ||
                contactedPart.ragdoll.creature != creature)
                return false;

            if (surfaceOutwardNormal.sqrMagnitude < 1e-8f) return false;
            Vector3 outward = surfaceOutwardNormal.normalized;
            Vector3 surfaceLine = Vector3.ProjectOnPlane(wristToFingers, outward);
            if (surfaceLine.sqrMagnitude < 1e-6f) return false;
            Vector3 planeNormal = Vector3.Cross(surfaceLine.normalized, outward);
            if (planeNormal.sqrMagnitude < 1e-6f) return false;
            planeNormal.Normalize();

            try
            {
                return owner.Claim(new PendingCut
                {
                    creature = creature,
                    hitPart = contactedPart,
                    point = contactPoint,
                    normal = planeNormal,
                    bladeVelocity = Vector3.zero,
                    item = null,
                    fire = 0f
                });
            }
            catch (Exception e)
            {
                Debug.LogError("[Zandatsu/Cleave] Cut request failed: " + e);
                return false;
            }
        }

"""
src = src.replace(anchor, bridge + anchor, 1)

anchor = "        public override void ScriptEnable()\n        {\n            base.ScriptEnable();"
assert src.count(anchor) == 1, "Upstream source changed: ScriptEnable not found"
src = src.replace(anchor, anchor + "\n            activeCleaveBridge = this;", 1)

anchor = "        public override void ScriptDisable()\n        {"
assert src.count(anchor) == 1, "Upstream source changed: ScriptDisable not found"
src = src.replace(anchor, anchor + "\n            if (activeCleaveBridge == this) activeCleaveBridge = null;", 1)

assert "contactedPart.ragdoll.creature != creature" in src
path.write_text(src, encoding="utf-8")
print("Patched Zandatsu 0.7.0 Cleave entry point")
