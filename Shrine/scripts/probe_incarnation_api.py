import dnfile
p=dnfile.dnPE('Zandatsu/references/ThunderRoad.dll')
wanted={'SaveManager','PlayerSaveData','CharacterData','Player','PlayerSpawner','CreatureData','Creature','CreatureMouthRelay','Equipment','ItemData','Item','RagdollHand','Brain','Manikin','Wardrobe','GameMode','GameManager','PlayerControl','Catalog','Ragdoll','CreatureSpawner'}
for t in p.net.mdtables.TypeDef.rows:
    n=str(t.TypeName);ns=str(t.TypeNamespace)
    if not ns.startswith('ThunderRoad') or (n not in wanted and not any(w in n for w in ['SaveManager','CharacterData','Manikin','Wardrobe','CreatureMouth'])):continue
    print('TYPE',ns+'.'+n)
    print('FIELDS',', '.join(str(r.row.Name) for r in t.FieldList))
    print('METHODS',', '.join(str(r.row.Name) for r in t.MethodList))

print('SELECTED API METHOD SIGNATURES')
for t in p.net.mdtables.TypeDef.rows:
    if str(t.TypeName) not in ['ItemData','CreatureData','Creature','Player','Equipment','PlayerSaveData','Catalog','ItemContent']:continue
    for entry in t.MethodList:
        m=entry.row
        if str(m.Name) not in ['SpawnAsync','Teleport','GetCurrentWardrobesData','SetEthnicGroupFromId','SetEthnicGroup','GetEthnicGroupFromId','EquipWardrobe','UnequipAllWardrobes','GetData','SaveAsync','GetWornContents','InstanceContent','.ctor','GetCurrentWardrobesData']:continue
        args=[str(x.row.Name) for x in m.ParamList]
        print(str(t.TypeName)+'.'+str(m.Name),args,m.Signature.value.hex())
