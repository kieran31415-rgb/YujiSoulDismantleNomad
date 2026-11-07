#!/usr/bin/env python3
"""Build-time patch with hash guard: abort rather than silently compiling a different SHRINE baseline."""
from pathlib import Path
import hashlib
base = Path("Shrine/src/src")
checks={
"Dismantle/Combat/ShrineDismantleSpell.cs":"b64c84cc5c036efbe4eb86f93c86d33103eeba19177261dbe3093a055bbe360c",
"Cleave/Effects/CleaveV1Cosmetics.cs":"de6f35b59664e3d6965cdd68652f3c05897e856e4cc71f46de559273ae02182d",
"Shared/ShrineAbilityGate.cs":"d7cff16445e916d4e3524cdc4648b7386a5550536932426b7041ce035ad73fc5",
"Shared/ShrineRuntime.cs":"fb35f0804e049355ae749a8502ad9acd1bfe9875a170918d07c663c24d724a46",
}
for name,want in checks.items():
    path=base/name
    if not path.exists(): raise SystemExit("Missing exact v0.8.9 source: "+str(path))
    actual=hashlib.sha256(path.read_bytes()).hexdigest()
    if actual!=want: raise SystemExit("ABORT: source does not match verified v0.8.9 release: "+name+" got "+actual)
print("Exact gameplay source hashes match v0.8.9 baseline")
p=base/"Dismantle/Combat/ShrineDismantleSpell.cs"
s=p.read_text()
for before,after in [
("private const float StrongSwingSpeed = 1.35f;", "private const float StrongSwingSpeed = 0.90f;"),
("private const float StrongSwingTravel = 0.14f;", "private const float StrongSwingTravel = 0.085f;"),
("private const int StrongSwingFrames = 4;", "private const int StrongSwingFrames = 2;"),
("bool swingSpeed=motion.Velocity.magnitude >= StrongSwingSpeed;", "bool swingSpeed=motion.Velocity.magnitude >= StrongSwingSpeed ||\n                (motion.InstantaneousSpeed >= 1.50f && motion.Velocity.magnitude >= 0.55f);"),
("else\n            {\n                fastFrames=0;\n                frozenCut=default(CleaveHitInfo);\n            }\n            if (fastFrames==0 && preview)", "else if (fastFrames>0 && motion.Velocity.magnitude >= 0.40f)\n            {\n                fastFrames++; // permit brief tracking dip while requiring valid frozen hit and hand travel\n            }\n            else\n            {\n                fastFrames=0;\n                frozenCut=default(CleaveHitInfo);\n            }\n            if (fastFrames==0 && preview)")
]:
    if before not in s:raise SystemExit("Mismatch Dismantle patch anchor: "+before)
    s=s.replace(before,after,1)
p.write_text(s)
p=base/"Cleave/Effects/CleaveV1Cosmetics.cs";s=p.read_text()
before='displayed == "Cleave 1.10" || displayed == "Cleave (Minor / Strong)"'
after='displayed == "Cleave 1.10" || displayed == "Cleave (Hold / Double Tap)" || displayed == "Cleave (Minor / Strong)"'
if before not in s: raise SystemExit("Mismatch Cleave wheel display name anchor")
p.write_text(s.replace(before,after,1))
print("Patched Strong swing thresholds and Cleave current display name")
