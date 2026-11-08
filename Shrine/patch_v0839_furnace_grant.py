#!/usr/bin/env python3
"""Link Furnace spell-grant adapter. Strong and VFX remain gated by Incarnation.
Never call Creature.TryAddSkill for SpellContent (verified invalid on Quest)."""
from pathlib import Path
root=Path("Shrine/src/src")
def rep(name,a,b):
    p=root/name;s=p.read_text()
    n=s.count(a);assert n==1,(name,a[:110],n)
    p.write_text(s.replace(a,b,1))
gate="Shared/ShrineAbilityGate.cs"
rep(gate,
    '                AddSkill("ShrineFurnace");',
    '                ShrineFurnaceGrant.Ensure(player);')
rep(gate,
    '                RemoveSkill("ShrineFurnace");',
    '                ShrineFurnaceGrant.Clear(player);')
helper=Path("Shrine/additions_v0839/ShrineFurnaceGrant.cs")
assert helper.is_file()
(root/"Shared/ShrineFurnaceGrant.cs").write_text(helper.read_text())
print("Furnace native SpellContent inventory adapter is linked, invalid TryAddSkill removed")
