import json
from pathlib import Path
root=Path("build/Shrine")
spell_dir=root/"Spells"; item_dir=root/"Items"
def load(p):return json.loads(p.read_text())
def save(p,j):p.write_text(json.dumps(j,indent=2)+"\n")
sp=load(spell_dir/"Spell_Shrine_Dismantle.json")
sp.update({"$type":"ShrineNomad.ShrineIncarnationSpell, ShrineNomad",
"id":"ShrineIncarnation","wheelDisplayName":"The Fallen",
"castDescription":"Test toggle: trigger or open palm toward face.",
"hasOrder":True,"order":19,"isDefaultSkill":True,
"closeHandPoseId":None,"openHandPoseId":None})
save(spell_dir/"Spell_Shrine_Incarnation.json",sp)
it=load(item_dir/"Item_Spell_Shrine_Dismantle.json")
it.update({"id":"SpellShrineIncarnation","displayName":"The Fallen",
"description":"Incarnation test: unlocks Cleave and Dismantle.",
"modules":[{"$type":"ThunderRoad.ItemModuleSpell, ThunderRoad","spellId":"ShrineIncarnation"}]})
save(item_dir/"Item_Spell_Shrine_Incarnation.json",it)
for name in ("Spell_Cleave.json","Spell_Shrine_Dismantle.json"):
 p=spell_dir/name;j=load(p);j["isDefaultSkill"]=False
 j["castDescription"]="Unlocked only while Incarnation is active."
 save(p,j)
manifest=root/"manifest.json"
j=load(manifest);j["Name"]="SHRINE Incarnation Unlock Moves TEST"
j["ModVersion"]="0.6.0-test"
j["Description"]="Incarnation test only; no fingers, stats, markings. Zandatsu separate."
save(manifest,j)
assert len(list(spell_dir.glob("*.json")))==3
assert sum(bool(load(p).get("isDefaultSkill")) for p in spell_dir.glob("*.json"))==1
print("Finalized three spells: only The Fallen default; no finger content")
