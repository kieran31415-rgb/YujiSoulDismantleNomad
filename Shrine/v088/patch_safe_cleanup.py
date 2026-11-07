"""SHRINE v0.8.8: conservative cleanup based on Fallen-only v0.8.7.
No gameplay timing, cut sampling density, gesture changes, or gating changes.
"""
from pathlib import Path
root = Path("Shrine/src/src")

def replace_once(path, before, after):
    text = path.read_text()
    count = text.count(before)
    assert count == 1, (str(path), before[:100], count)
    path.write_text(text.replace(before, after))

# Three independent PNG decorators previously used FindObjectsOfType every
# 0.085 s. Share discovery, without sharing orb selection or fade state.
scanner = root / "Shared/ShrineWheelScan.cs"
assert not scanner.exists()
scanner.write_text("""using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    internal static class ShrineWheelScan
    {
        private static WheelMenuSpell[] wheels;
        private static float nextRefresh = -1f;

        internal static WheelMenuSpell[] Get()
        {
            float now = Time.time;
            if (wheels == null || now >= nextRefresh)
            {
                wheels = UnityEngine.Object.FindObjectsOfType<WheelMenuSpell>();
                nextRefresh = now + 0.085f;
            }
            return wheels;
        }
    }
}
""")
icon_files = [
    root / "Dismantle/Effects/ShrineDismantleWheelIcon.cs",
    root / "Dismantle/Effects/ShrineFallenWheelIcon.cs",
    root / "Cleave/Effects/CleaveV1Cosmetics.cs",
]
for p in icon_files:
    replace_once(p,
        "WheelMenuSpell[] wheels = UnityEngine.Object.FindObjectsOfType<WheelMenuSpell>();",
        "WheelMenuSpell[] wheels = ShrineWheelScan.Get();")

# Avoid a Camera.main tag search every frame for already-hidden,
# non-fading wheel icons. This does not change the 0.27s fade.
p = icon_files[2]
replace_once(p,
    """        private void UpdateIconPosition()
        {
            Camera camera = Camera.main;""",
    """        private void UpdateIconPosition()
        {
            if (!targetOrb && Time.unscaledTime - lastVisibleOrbTime >= WheelReleaseFade)
            {
                if (iconObject.activeSelf) iconObject.SetActive(false);
                return;
            }
            Camera camera = Camera.main;""")

for p in icon_files[:2]:
    replace_once(p,
        "        private Material material;",
        "        private Material material;\n        private Material secondMaterial;")
    replace_once(p,
        "secondOverlay.AddComponent<MeshRenderer>().sharedMaterial = new Material(material);",
        "secondMaterial = new Material(material);\n            secondOverlay.AddComponent<MeshRenderer>().sharedMaterial = secondMaterial;")
    replace_once(p,
        """        private void UpdateIconPosition()
        {
            Camera camera=Camera.main;""",
        """        private void UpdateIconPosition()
        {
            if (!targetOrb && Time.unscaledTime - lastVisibleTime >= WheelReleaseFade)
            {
                if (overlay.activeSelf) overlay.SetActive(false);
                return;
            }
            Camera camera=Camera.main;""")
    replace_once(p,
        """        private void UpdateSecondIconPosition()
        {
            if (!secondOverlay) return;
            Camera camera = Camera.main;""",
        """        private void UpdateSecondIconPosition()
        {
            if (!secondOverlay) return;
            if (!secondTargetOrb &&
                Time.unscaledTime - secondLastVisibleTime >= WheelReleaseFade)
            {
                if (secondOverlay.activeSelf) secondOverlay.SetActive(false);
                return;
            }
            Camera camera = Camera.main;""")
    replace_once(p,
        """            MeshRenderer renderer = secondOverlay.GetComponent<MeshRenderer>();
            if (renderer && renderer.sharedMaterial)
                renderer.sharedMaterial.color = new Color(1f,1f,1f,""",
        """            if (secondMaterial)
                secondMaterial.color = new Color(1f,1f,1f,""")
    replace_once(p,
        """            if (material) UnityEngine.Object.Destroy(material);
            if (texture)""",
        """            if (material) UnityEngine.Object.Destroy(material);
            if (secondMaterial) UnityEngine.Object.Destroy(secondMaterial);
            if (texture)""")

# Surface selection keeps the exact same condition/order of winning hits,
# but doesn't ask for a collider group on irrelevant world/NPC colliders.
p = root / "Dismantle/Combat/ShrineDismantleSpell.cs"
replace_once(p,
    """                if (!c || !c.GetComponentInParent<ColliderGroup>())continue;
                RagdollPart part=c.GetComponentInParent<RagdollPart>();
                if (!part || !part.ragdoll || part.ragdoll.creature!=target)continue;
                if (SurfaceHits[i].distance>=min)continue;""",
    """                if (!c)continue;
                RagdollPart part=c.GetComponentInParent<RagdollPart>();
                if (!part || !part.ragdoll || part.ragdoll.creature!=target)continue;
                if (!c.GetComponentInParent<ColliderGroup>())continue;
                if (SurfaceHits[i].distance>=min)continue;""")

preview = p.read_text()
assert "private const int Samples=25;" in preview
assert "previewNextAt=Time.unscaledTime+0.035f;" in preview
assert "new Color(0.003f,0.003f,0.003f,0.95f)" in preview
assert "TryHeldSweepCleave" in (root/"Cleave/Combat/CleaveSpell.cs").read_text()
assert "IsActive = !IsActive" in (root/"Shared/ShrineRuntime.cs").read_text()
assert not (root/"Shared/ShrineFingerEdible.cs").exists()
assert not (root/"Shared/ShrineIncarnationEffects.cs").exists()
print("v0.8.8: shared scans, idle wheel fast paths, material cleanup, target-first preview lookup; combat and gating intact")
