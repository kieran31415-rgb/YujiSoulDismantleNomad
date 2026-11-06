from pathlib import Path
p=Path("Shrine/src/src/Cleave/Combat/CleaveSpell.cs")
s=p.read_text()
needle="                            CleaveV1Cosmetics.PlayContact(found.position);"
assert s.count(needle)==1
s=s.replace(needle,"                            // Magnetic adhesion is silent; do not play Mahoraga grab audio.")
assert "CleaveV1Cosmetics.PlayContact(" not in s
p.write_text(s)
print("Removed magnetic adhesion contact sound without altering grip or cuts.")
