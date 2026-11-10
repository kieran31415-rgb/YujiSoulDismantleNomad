import dnfile
p=dnfile.dnPE('Zandatsu/references/ThunderRoad.dll')
for t in p.net.mdtables.TypeDef:
 n=str(t.TypeName);ns=str(t.TypeNamespace)
 if ns!='ThunderRoad' or n not in ('EffectData','EffectInstance','SpellCaster','PlayerHand','RagdollHand','Mana','Creature'):continue
 print('\n###',n)
 for x in t.MethodList:
  m=x.row;mn=str(m.Name)
  if n=='EffectData' and mn not in ('Spawn',):continue
  if n=='EffectInstance' and mn not in ('Spawn','Play','Stop','End','SetSource','SetTarget','SetSourceAndTarget','SetSize','SetIntensity','SetParent','CreateEffectInstance'):continue
  if n=='PlayerHand' and mn not in ('get_PalmDir','get_ThumbDir'):continue
  if n=='RagdollHand' and mn not in ('get_PalmDir','get_PointDir'):continue
  if n=='SpellCaster' and mn not in ('get_Orb','GetShootDirection'):continue
  if n in ('Mana','Creature'):continue
  print(mn, 'params',[(str(q.row.Name),str(q.row.Sequence)) for q in m.ParamList], 'signature',m.Signature.value.hex())
