#!/usr/bin/env python3
import dnfile
from pathlib import Path
pe=dnfile.dnPE("Zandatsu/references/ThunderRoad.dll")
wanted=["Mana","WheelMenuSpell","SpellData","SpellContent","SpellCaster","WheelMenu","WheelMenuOrb","PlayerControl","Player","Spell","SpellWheel"]
for t in pe.net.mdtables.TypeDef:
    n=str(t.TypeName)
    if not any(x.lower() in n.lower() for x in wanted): continue
    if str(t.TypeNamespace).startswith(("Unity","System")):continue
    print("\nTYPE",str(t.TypeNamespace)+"."+n)
    for m in t.MethodList:
        name=str(m.row.Name)
        if n in ("Mana","WheelMenuSpell","WheelMenu","SpellContent") or any(x in name.lower() for x in ("refresh","show","spell","wheel","orb","add","remove","init")):
            try: sig=m.row.Signature.value.hex()
            except Exception: sig="?"
            print(" METHOD",name,"sig",sig)
    for f in t.FieldList:
        name=str(f.row.Name)
        if n in ("Mana","WheelMenuSpell","WheelMenu","SpellContent") or any(x in name.lower() for x in ("spell","wheel","orb","refresh","has","ready")):
            print(" FIELD",name)
