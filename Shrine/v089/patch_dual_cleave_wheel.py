"""SHRINE v0.8.9: dual-hand Cleave wheel PNG; no combat changes."""
from pathlib import Path
p=Path("Shrine/src/src/Cleave/Effects/CleaveV1Cosmetics.cs")
s=p.read_text()
def swap(a,b):
    global s
    assert s.count(a)==1,(a[:100],s.count(a))
    s=s.replace(a,b)
swap("""        private GameObject iconObject;
        private Transform targetOrb;""",
"""        private GameObject iconObject;
        private GameObject secondIconObject;
        private Material secondIconMaterial;
        private Transform targetOrb;
        private Transform secondTargetOrb;
        private Vector3 secondLastVisibleOrbPoint;
        private float secondLastVisibleOrbTime = -100f;""")
swap("""            iconObject.AddComponent<MeshRenderer>().sharedMaterial = iconMaterial;
            iconObject.SetActive(false);""",
"""            iconObject.AddComponent<MeshRenderer>().sharedMaterial = iconMaterial;
            iconObject.SetActive(false);
            secondIconMaterial = new Material(iconMaterial);
            secondIconObject = new GameObject("CleaveV1KnifeWheelIcon_OtherHand");
            UnityEngine.Object.DontDestroyOnLoad(secondIconObject);
            secondIconObject.AddComponent<MeshFilter>().sharedMesh = iconMesh;
            secondIconObject.AddComponent<MeshRenderer>().sharedMaterial = secondIconMaterial;
            secondIconObject.SetActive(false);""")
swap("""                if (iconObject) iconObject.SetActive(false);
                targetOrb=null;""",
"""                if (iconObject) iconObject.SetActive(false);
                if (secondIconObject) secondIconObject.SetActive(false);
                targetOrb=null;
                secondTargetOrb=null;""")
swap("""                    targetOrb = null;
                    if (!warned)""",
"""                    targetOrb = null;
                    secondTargetOrb = null;
                    if (!warned)""")
swap("""            UpdateIconPosition();
        }

        private void ScanWheel()""",
"""            UpdateIconPosition();
            UpdateSecondIconPosition();
        }

        private void ScanWheel()""")
swap("""        private void ScanWheel()
        {
            targetOrb = null;""",
"""        private void ScanWheel()
        {
            targetOrb = null;
            secondTargetOrb = null;""")
swap("""                if (found)
                {
                    targetOrb = found;
                    break;
                }""",
"""                if (found)
                {
                    if (!targetOrb) targetOrb = found;
                    else if (found != targetOrb)
                    {
                        secondTargetOrb = found;
                        break;
                    }
                }""")
anchor="""        public override void ScriptUnload()
        {"""
assert s.count(anchor)==1
method="""        // Independent rendering state, shared wheel discovery and PNG mesh.
        private void UpdateSecondIconPosition()
        {
            if (!secondIconObject) return;
            if (!secondTargetOrb &&
                Time.unscaledTime - secondLastVisibleOrbTime >= WheelReleaseFade)
            {
                if (secondIconObject.activeSelf) secondIconObject.SetActive(false);
                return;
            }
            Camera camera = Camera.main;
            if (!camera)
            {
                if (secondIconObject.activeSelf) secondIconObject.SetActive(false);
                return;
            }
            bool visibleInWheel = secondTargetOrb;
            if (visibleInWheel)
            {
                secondLastVisibleOrbPoint = secondTargetOrb.position;
                secondLastVisibleOrbTime = Time.unscaledTime;
            }
            float since = Time.unscaledTime - secondLastVisibleOrbTime;
            bool visible = visibleInWheel || since < WheelReleaseFade;
            if (secondIconObject.activeSelf != visible)
                secondIconObject.SetActive(visible);
            if (!visible) return;
            float alpha = visibleInWheel ? 1f :
                Mathf.Clamp01(1f - since / WheelReleaseFade);
            if (secondIconMaterial)
                secondIconMaterial.color = new Color(1f, 1f, 1f, alpha);
            Vector3 center = visibleInWheel
                ? secondTargetOrb.position : secondLastVisibleOrbPoint;
            Vector3 facing = camera.transform.position - center;
            if (facing.sqrMagnitude < 0.001f) return;
            facing.Normalize();
            secondIconObject.transform.position = center + facing * 0.04f;
            secondIconObject.transform.rotation =
                Quaternion.LookRotation(facing, camera.transform.up);
            secondIconObject.transform.localScale = new Vector3(
                CleaveWheelDiameter, CleaveWheelDiameter, 1f);
        }

"""
s=s.replace(anchor,method+anchor)
swap("""            if (iconObject) UnityEngine.Object.Destroy(iconObject);
            if (iconMesh)""",
"""            if (iconObject) UnityEngine.Object.Destroy(iconObject);
            if (secondIconObject) UnityEngine.Object.Destroy(secondIconObject);
            if (secondIconMaterial) UnityEngine.Object.Destroy(secondIconMaterial);
            if (iconMesh)""")
assert "ShrineWheelScan.Get()" in s
assert s.count('new GameObject("CleaveV1KnifeWheelIcon')==2
assert "UpdateSecondIconPosition()" in s
p.write_text(s)
print("v0.8.9: Cleave now supports two simultaneous wheel PNG overlays")
