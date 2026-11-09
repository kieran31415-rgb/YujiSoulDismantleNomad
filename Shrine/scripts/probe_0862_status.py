import dnfile
p=dnfile.dnPE("Zandatsu/references/ThunderRoad.dll")
names=("Status","Heat","Burn","Ignit","Fire","Brain","RagdollHand","ControlHand","Equipment","Item","Creature","Player","Mana")
for t in p.net.mdtables.TypeDef:
    n=str(t.TypeName);ns=str(t.TypeNamespace)
    if "ThunderRoad" not in ns:continue
    if not (n.startswith(("Status","Heat","Burn","Ignit","Fire")) or n in ("Brain","BrainModuleCombat","ControlHand","Equipment","Item","Creature","RagdollHand","Player","Holder","PlayerHand","Mana")):continue
    print("\\n====",ns,n)
    print("FIELDS:", ",".join(str(x.row.Name) for x in t.FieldList))
    print("METHODS:", ",".join(str(x.row.Name) for x in t.MethodList))
    for x in t.MethodList:
        m=x.row
        mn=str(m.Name)
        if any(k in mn.lower() for k in ("status","heat","burn","ignit","inflict","grab","release","unequip","equip","holster","target","faction","visible","refresh","damage","health","spawn")):
            print("SIG:",mn, [str(p.row.Name) for p in m.ParamList],m.Signature.value.hex())
