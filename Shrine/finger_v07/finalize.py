import json
from pathlib import Path
root=Path("build/Shrine")
src=Path("Shrine/patches/Item_ShrineSukunaFinger_FULL.json")
finger=json.loads(src.read_text())
assert finger["id"]=="ShrineSukunaFinger"
mods=[m for m in finger["modules"] if m.get("$type","").startswith("ShrineNomad.ShrineFingerEdible")]
assert len(mods)==1
mods[0]["consumeTime"]=0.45
finger["description"]="Hold at your mouth to consume. Unlock The Fallen at one finger; up to 20."
out=root/"Items/Item_ShrineFinger.json"
out.write_text(json.dumps(finger,indent=2)+"\n")
spells=list((root/"Spells").glob("*.json"))
assert len(spells)==3
for p in spells:
 data=json.loads(p.read_text())
 data["isDefaultSkill"]=False
 p.write_text(json.dumps(data,indent=2)+"\n")
assert all(not json.loads(p.read_text())["isDefaultSkill"] for p in spells)
assert len(list((root/"Items").glob("*.json")))==4
print("v0.7: zero default spells, edible finger in Consumables, finger-granted Fallen, combat conditional")
