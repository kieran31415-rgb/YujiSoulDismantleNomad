#!/usr/bin/env python3
"""Register Furnace and copy four new C# systems into the real unified assembly.
The preceding patch has already removed the old domain code and world lock."""
from pathlib import Path
root=Path("Shrine/src/src")
add=Path("Shrine/additions_v0838")
sources=["ShrineFurnaceSpell.cs","ShrineFurnaceVisuals.cs",
         "ShrineFurnaceArrow.cs","ShrineFurnaceAudio.cs"]
for name in sources:
    source=add/name
    assert source.is_file(),source
    dest=root/"Shared"/name
    assert not dest.exists(),dest
    dest.write_text(source.read_text())
    assert "ShrineDomain" not in dest.read_text()
spell=root/"Shared/ShrineFurnaceSpell.cs"
s=spell.read_text()
assert s.count("Object.ReferenceEquals(caster.spellInstance,this)")==1
s=s.replace("Object.ReferenceEquals(caster.spellInstance,this)",
            "object.ReferenceEquals(caster.spellInstance,this)")
spell.write_text(s)

icons=root/"Shared/ShrineSpellIcons.cs"
s=icons.read_text()
def replace(a,b):
    global s
    n=s.count(a)
    assert n==1,(a[:110],n)
    s=s.replace(a,b,1)
replace(
    "        private static Sprite cleave, dismantle, fallen;",
    "        private static Sprite cleave, dismantle, fallen, furnace;")
replace(
    "        private static bool loggedCleave, loggedDismantle, loggedFallen;",
    "        private static bool loggedCleave, loggedDismantle, loggedFallen, loggedFurnace;")
replace(
    "        private static bool errorCleave, errorDismantle, errorFallen;",
    "        private static bool errorCleave, errorDismantle, errorFallen, errorFurnace;")
replace(
    '            if(!fallen) fallen=Load(root,"Fallen",ref errorFallen);',
    '            if(!fallen) fallen=Load(root,"Fallen",ref errorFallen);\n'
    '            if(!furnace) furnace=Load(root,"Furnace",ref errorFurnace);')
replace(
    '            Register("SpellShrineIncarnation",fallen,ref loggedFallen);',
    '            Register("SpellShrineIncarnation",fallen,ref loggedFallen);\n'
    '            Register("SpellShrineFurnace",furnace,ref loggedFurnace);')
icons.write_text(s)
gate=root/"Shared/ShrineAbilityGate.cs"
s=gate.read_text()
needle="            modRoot = modData != null ? modData.fullPath : null;"
assert s.count(needle)==1
s=s.replace(needle,needle+
    "\n            ShrineFurnaceSpell.ModRoot=modRoot;")
gate.write_text(s)

# The compiled .dll must not contain Malevolent Shrine classes or their
# old spell-wheel freeze driver. All furnace assets are packaged separately.
for file in root.rglob("*.cs"):
    content=file.read_text()
    assert "ShrineDomainGesture" not in content,(file,"old Domain trigger")
    assert "ShrineDomainStorm" not in content,(file,"old Domain storm")
    assert "ShrineDomainAirCuts" not in content,(file,"old Domain air cuts")
    assert "ShrineWorldWheelDriver" not in content,(file,"world lock")
print("FURNACE v0.8.38: registered actual furnace spell, audio, fire visuals, collision arrow and burning status in one DLL; domain code absent")
