import dnfile
p=dnfile.dnPE('Zandatsu/references/ThunderRoad.dll')
need=('fire','heatwave','inferno','detonat','explos','staff','lightning','projectile','spellcast','effectdata','effectinstance','skilldata','effectmodule','catalog')
for t in p.net.mdtables.TypeDef:
 n=str(t.TypeName);ns=str(t.TypeNamespace)
 if not ('ThunderRoad' in ns): continue
 if not any(k in n.lower() for k in need):continue
 print('\nTYPE',ns+'.'+n)
 print('FIELDS',' '.join(str(x.row.Name) for x in t.FieldList))
 print('METHODS',' '.join(str(x.row.Name) for x in t.MethodList)[:1800])
