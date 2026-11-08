#!/usr/bin/env python3
"""Inspect the user-provided Blade & Sorcery v1.3.2 ThunderRoad.dll metadata.
This is an SDK evidence report, not an inferred API description.
"""
import dnfile
from pathlib import Path
p=dnfile.dnPE("Zandatsu/references/ThunderRoad.dll")
wanted=["Locomotion","CreatureData","Creature","PlayerControl","Player","RagdollHand",
        "ControlHand","Ragdoll","StatusData","Status","EffectData","Potion",
        "DamagerData","Decal","PlayerHand","RagdollPart","CollisionInstance"]
for t in p.net.mdtables.TypeDef:
    name=str(t.TypeName)
    if name in ("RevealDecal","EffectDecal","PlayerControl","Creature","Locomotion"):
        print("\\n===== ALL METHODS "+name+" =====")
        print("METHODS:", ",".join(str(m.row.Name) for m in t.MethodList))
        print("FIELDS:", ",".join(str(x.row.Name) for x in t.FieldList))
    if not any(n==name or n in name for n in wanted): continue
    ns=str(t.TypeNamespace)
    if 'ThunderRoad' not in ns:continue
    print("\\n===== "+ns+"."+name+" =====")
    for f in t.FieldList:
        row=f.row
        name=str(row.Name)
        if any(k in name.lower() for k in ["jump","fall","move","air","health",
             "regen","heal","wound","blood","dec","velocity","speed","grip",
             "ground","input","punch","force","heal","physics","locomotion"]):
            print(" FIELD ",name)
    for m in t.MethodList:
        name=str(m.row.Name)
        if any(k in name.lower() for k in ["jump","fall","move","air","health",
             "regen","heal","wound","blood","dec","velocity","speed","grip",
             "ground","input","punch","force","physic","state","damage"]):
            print(" METHOD ",name)

print("\n===== EXACT SELECTED METHOD SIGNATURE BLOBS =====")
for t in p.net.mdtables.TypeDef:
    if str(t.TypeName) not in ("RevealDecal","Creature","Locomotion","PlayerControl","Player"):
        continue
    for m in t.MethodList:
        name=str(m.row.Name)
        if name in ("Heal","UpdateReveal","UpdateOvertime","Reset","Jump","OnJumpButtonEvent","get_currentHealth"):
            blob=m.row.Signature
            try: encoded=blob.value.hex()
            except Exception as e: encoded=str(e)
            print(str(t.TypeName)+"."+name+" signature="+encoded)

print("\n===== INVENTORY ADD/REMOVE SIGNATURES (1.3.2) =====")
for t in p.net.mdtables.TypeDef:
    if str(t.TypeName) not in ("PlayerSaveData","Creature","ContainerData",
                               "Container","Player","SpellContent"):
        continue
    for m in t.MethodList:
        name=str(m.row.Name)
        if not any(x in name for x in ("AddToContainer",
            "RemoveFromContainer","AddSpell","RemoveSpell","GetContainer")):
            continue
        try: sig=m.row.Signature.value.hex()
        except Exception: sig="unavailable"
        parameters=[]
        for par in m.row.ParamList:
            try: parameters.append(str(par.row.Name))
            except Exception: pass
        print(str(t.TypeName)+"."+name+" params="+str(parameters)+
              " signature="+sig)
