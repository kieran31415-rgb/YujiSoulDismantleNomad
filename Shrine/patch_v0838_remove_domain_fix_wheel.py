#!/usr/bin/env python3
"""v0.8.38: remove Malevolent Shrine runtime; restore normal wheel movement,
make custom icon quads follow wheel orbs without HMD jitter, ease Strong."""
from pathlib import Path
import re
root=Path("Shrine/src/src")
def one(path,a,b):
    p=root/path
    s=p.read_text()
    n=s.count(a)
    assert n==1,(path,a[:100],n)
    p.write_text(s.replace(a,b,1))
spell="Dismantle/Combat/ShrineDismantleSpell.cs"
one(spell,"            ShrineDomainGesture.Report(hand, pressed);\n","")
one(spell,
"""            if (ShrineDomainGesture.IsForming(hand))
            {
                if (pose) pose.Request(hand, true, false, true);
                if (preview) preview.Hide();
                return;
            }
""","")
one(spell,"            if (trackedHand) ShrineDomainGesture.Release(trackedHand);\n","")
gate="Shared/ShrineAbilityGate.cs"
one(gate,"            ShrineDomainGesture.Configure(modRoot);\n","")
one(gate,"            ShrineDomainGesture.Reset();\n","")
domain=root/"Shared/ShrineDomainSystems.cs"
assert domain.exists()
domain.unlink()
wheel=root/"Shared/ShrineWheelWorldLock.cs"
assert wheel.exists()
wheel.unlink()
for file in root.rglob("*.cs"):
    content=file.read_text()
    assert "ShrineDomain" not in content and "Malevolent Shrine" not in content,(file,"domain residue")

# All three custom PNG overlays are attached mathematically to the wheel
# orbs. The native wheel is free to follow the headset/controller again.
for file,first,second in [
    ("Cleave/Effects/CleaveV1Cosmetics.cs","iconObject","secondIconObject"),
    ("Dismantle/Effects/ShrineDismantleWheelIcon.cs","overlay","secondOverlay"),
    ("Dismantle/Effects/ShrineFallenWheelIcon.cs","overlay","secondOverlay")]:
    p=root/file
    s=p.read_text()
    header="        private Quaternion fixedFirstFacing, fixedSecondFacing;"
    assert s.count(header)==1,(file,"missing v0835 fields")
    s=s.replace(header,header+"""
        private Vector3 firstOrbLocalOffset, secondOrbLocalOffset;
        private Quaternion firstOrbLocalFacing, secondOrbLocalFacing;""",1)
    for label,orb,go in [("First","targetOrb",first),
                         ("Second","secondTargetOrb",second)]:
        field=label.lower()
        old="fixed"+label+"Facing=Quaternion.LookRotation(facing,Vector3.up);"
        assert s.count(old)==1,(file,label,"capture facing")
        s=s.replace(old,old+"""
                %sOrbLocalOffset=%s.InverseTransformVector(facing*0.04f);
                %sOrbLocalFacing=Quaternion.Inverse(%s.rotation)*fixed%sFacing;"""%
                (field,orb,field,orb,label),1)
        oldRotation=f"{go}.transform.rotation=fixed{label}Facing;"
        assert s.count(oldRotation)==1,(file,label,"rotation")
        s=s.replace(oldRotation,
            f"""{go}.transform.rotation=visibleInWheel && {orb}
                ? {orb}.rotation*{field}OrbLocalFacing
                : fixed{label}Facing;""",1)
        pat=rf"{go}\.transform\.position\s*=\s*(?:center|centre)\s*\+\s*facing\s*\*\s*0\.04f;"
        matches=list(re.finditer(pat,s))
        assert len(matches)==1,(file,label,"old camera offset",len(matches))
        centre="center" if file.startswith("Cleave/") else "centre"
        pos=f"""{go}.transform.position=visibleInWheel && {orb}
                ? {orb}.TransformPoint({field}OrbLocalOffset)
                : {centre} + (fixed{label}Facing*Vector3.forward)*.04f;"""
        m=matches[0]
        s=s[:m.start()]+pos+s[m.end():]
    p.write_text(s)

# Easer deliberate hand swing, but not movement/head-turn triggering.
p=root/spell;s=p.read_text()
for key,old,new in [
    ("StrongSwingSpeed","0.95f","0.65f"),
    ("StrongSwingTravel","0.065f","0.038f")]:
    rx=rf"({key}\s*=\s*){re.escape(old)}"
    s,n=re.subn(rx,lambda m:m.group(1)+new,s)
    assert n==1,(key,n)
for old,new in [
 ("physicalSpeed >= 0.85f","physicalSpeed >= 0.58f"),
 ("physicalSpeed >= 1.20f","physicalSpeed >= 0.95f"),
 ("motion.InstantaneousSpeed >= 1.40f","motion.InstantaneousSpeed >= 1.10f"),
 ("relativeSpeed >= 0.85f","relativeSpeed >= 0.62f"),
 ("relativeSpeed >= 0.70f","relativeSpeed >= 0.55f"),
 ("physicalSpeed >= 0.65f","physicalSpeed >= 0.52f"),
 ("Vector3.Dot(relVelocity.normalized,handVelocity.normalized) >= 0.35f",
  "Vector3.Dot(relVelocity.normalized,handVelocity.normalized) >= 0.23f"),
 ("Vector3.Dot(relVelocity.normalized,handVelocity.normalized) >= 0.30f",
  "Vector3.Dot(relVelocity.normalized,handVelocity.normalized) >= 0.20f")]:
    # The old 0.8.27 motion detector uses compact C# spacing.
    pattern=re.escape(old).replace(r"\ ",r"\s*")
    s,count=re.subn(pattern,new.replace(" ",""),s)
    assert count>=1,("Strong threshold",old,count)
p.write_text(s)
one(gate,
'                AddSkill("ShrineDismantle");',
'                AddSkill("ShrineDismantle");\n                AddSkill("ShrineFurnace");')
one(gate,
'                RemoveSkill("ShrineDismantle");',
'                RemoveSkill("ShrineDismantle");\n                RemoveSkill("ShrineFurnace");')
assert not any("ShrineDomain" in x.read_text() for x in root.rglob("*.cs"))
print("v0.8.38 Domain code deleted, native wheel unfrozen, icons orb-relative, Strong easier, Furnace skill registered")
