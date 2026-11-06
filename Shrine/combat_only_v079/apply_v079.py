from pathlib import Path
root=Path("Shrine/src/src")
p=root/"Cleave/Combat/CleaveSpell.cs"
s=p.read_text()
needle="if (actualGrab) CleaveV1Cosmetics.PlayContact(audioPoint);"
assert s.count(needle)==1
s=s.replace(needle,"// No grab-triggered sound; weak cuts use their own loop.")
p.write_text(s)
p=root/"Cleave/Effects/CleaveV1Cosmetics.cs"
s=p.read_text()
changes={
"if (volume != null) volume.SetValue(weakLoopSource, 0.70f, null);":"if (volume != null) volume.SetValue(weakLoopSource, 1f, null);",
"if (spatialBlend != null) spatialBlend.SetValue(weakLoopSource, 1f, null);":"if (spatialBlend != null) spatialBlend.SetValue(weakLoopSource, 0f, null);",
"instance.lightAudio, position, 0.65f":"instance.lightAudio, position, 1f",
"{ instance.contactAudio, position, 0.67f }":"{ instance.contactAudio, position, 1f }",
'iconObject = new GameObject("CleaveV1KnifeWheelIcon");':'iconObject = new GameObject("CleaveV1KnifeWheelIcon");\n            UnityEngine.Object.DontDestroyOnLoad(iconObject);',
'displayed == "Cleave 1.10")':'displayed == "Cleave 1.10" || displayed == "Cleave (Minor / Strong)")'
}
for a,b in changes.items():
 assert s.count(a)==1,(a,s.count(a))
 s=s.replace(a,b)
p.write_text(s)
for name in ("ShrineDismantleWheelIcon","ShrineFallenWheelIcon"):
 p=root/("Dismantle/Effects/"+name+".cs")
 s=p.read_text()
 needle='overlay.SetActive(false);\n            Debug.Log("[SHRINE]'
 assert s.count(needle)==1,(name,s.count(needle))
 s=s.replace(needle,'overlay.SetActive(false);\n            UnityEngine.Object.DontDestroyOnLoad(overlay);\n            Debug.Log("[SHRINE]')
 p.write_text(s)
print("v0.7.9 audio and scene-persistent wheel overlays applied")
