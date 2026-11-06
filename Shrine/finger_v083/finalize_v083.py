import json
from pathlib import Path
root=Path("build/Shrine")
finger=json.loads(Path("Shrine/patches/Item_ShrineSukunaFinger_FULL.json").read_text())
mods=[m for m in finger["modules"] if "ShrineFingerEdible" in m.get("$type","")]
assert len(mods)==1
mods[0]["consumeTime"]=0.45
finger["description"]="Hold at your mouth to consume one of 20 Sukuna fingers. The Fallen unlocks at 1."
(root/"Items/Item_ShrineFinger.json").write_text(json.dumps(finger,indent=2)+"\n")
for p in (root/"Spells").glob("*.json"):
    data=json.loads(p.read_text())
    data["isDefaultSkill"]=False
    if data["id"]=="ShrineIncarnation":
        data["castDescription"]="Requires 1 eaten Sukuna finger. Incarnation grants Cleave, Dismantle and scaling regeneration/strength."
    p.write_text(json.dumps(data,indent=2)+"\n")
assert len(list((root/"Items").glob("*.json")))==4
print("Finger consumable and gated abilities restored")
