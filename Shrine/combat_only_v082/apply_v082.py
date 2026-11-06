from pathlib import Path
root=Path("Shrine/src/src")
for relative, classname in [
 ("Cleave/Effects/CleaveV1Cosmetics.cs","CleaveV1Cosmetics"),
 ("Dismantle/Effects/ShrineDismantleWheelIcon.cs","ShrineDismantleWheelIcon"),
 ("Dismantle/Effects/ShrineFallenWheelIcon.cs","ShrineFallenWheelIcon")]:
 p=root/relative
 s=p.read_text()
 # Each overlay currently picks the first visible wheel. Create a second
 # independent renderer by mirroring the full visual class for the other hand
 # only if it is a ThunderScript with the standard scan implementation.
 if classname=="CleaveV1Cosmetics":
  print("Cleave uses a different static cosmetics renderer; leave untouched until inspected")
  continue
 assert "private Transform targetOrb;" in s
 assert "private GameObject overlay;" in s
 assert "private void ScanWheel()" in s
 assert "private void UpdateIconPosition()" in s
 # Use two independent instances of the original renderer, each targeting a
 # distinct active WheelMenuSpell. Each instance owns its own fade and transform.
 s=s.replace("private GameObject overlay;","private GameObject overlay;\n        private GameObject secondOverlay;")
 s=s.replace("private Transform targetOrb;","private Transform targetOrb;\n        private Transform secondTargetOrb;")
 s=s.replace("private Vector3 lastVisiblePoint;","private Vector3 lastVisiblePoint;\n        private Vector3 secondLastVisiblePoint;\n        private float secondLastVisibleTime = -100f;")
 marker="            overlay.SetActive(false);"
 assert s.count(marker)==1,(relative,s.count(marker))
 s=s.replace(marker,marker+"""
            secondOverlay = new GameObject(overlay.name + "_OtherHand");
            secondOverlay.AddComponent<MeshFilter>().sharedMesh = mesh;
            secondOverlay.AddComponent<MeshRenderer>().sharedMaterial = new Material(material);
            secondOverlay.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(secondOverlay);""")
 s=s.replace("if (overlay) overlay.SetActive(false);","if (overlay) overlay.SetActive(false);\n                if (secondOverlay) secondOverlay.SetActive(false);",1)
 s=s.replace("targetOrb = null;\n                return;","targetOrb = null;\n                secondTargetOrb = null;\n                return;",1)
 s=s.replace("                    targetOrb = null;","                    targetOrb = null;\n                    secondTargetOrb = null;",1)
 s=s.replace("            targetOrb = null;\n            WheelMenuSpell[] wheels", "            targetOrb = null;\n            secondTargetOrb = null;\n            WheelMenuSpell[] wheels",1)
 s=s.replace("                    targetOrb=found;\n                    break;","                    if (!targetOrb) targetOrb=found;\n                    else if (found != targetOrb) { secondTargetOrb=found; break; }",1)
 s=s.replace("            UpdateIconPosition();","            UpdateIconPosition();\n            UpdateSecondIconPosition();",1)
 a=s.index("        public override void ScriptUnload()")
 insert="""
        private void UpdateSecondIconPosition()
        {
            if (!secondOverlay) return;
            Camera camera = Camera.main;
            if (!camera) { secondOverlay.SetActive(false); return; }
            bool visibleInWheel = secondTargetOrb;
            if (visibleInWheel)
            {
                secondLastVisiblePoint = secondTargetOrb.position;
                secondLastVisibleTime = Time.unscaledTime;
            }
            float since = Time.unscaledTime - secondLastVisibleTime;
            bool visible = visibleInWheel || since < WheelReleaseFade;
            if (secondOverlay.activeSelf != visible) secondOverlay.SetActive(visible);
            if (!visible) return;
            MeshRenderer renderer = secondOverlay.GetComponent<MeshRenderer>();
            if (renderer && renderer.sharedMaterial)
                renderer.sharedMaterial.color = new Color(1f,1f,1f,
                    visibleInWheel ? 1f : Mathf.Clamp01(1f-since/WheelReleaseFade));
            Vector3 centre = visibleInWheel ? secondTargetOrb.position : secondLastVisiblePoint;
            Vector3 facing = camera.transform.position - centre;
            if (facing.sqrMagnitude < 0.001f) return;
            facing.Normalize();
            secondOverlay.transform.position = centre + facing * 0.04f;
            secondOverlay.transform.rotation = Quaternion.LookRotation(facing,camera.transform.up);
            secondOverlay.transform.localScale = new Vector3(WheelDiameter,WheelDiameter,1f);
        }

"""
 s=s[:a]+insert+s[a:]
 s=s.replace("if (overlay) UnityEngine.Object.Destroy(overlay);","if (overlay) UnityEngine.Object.Destroy(overlay);\n            if (secondOverlay) UnityEngine.Object.Destroy(secondOverlay);",1)
 p.write_text(s)
 print("Dual wheel",relative)
