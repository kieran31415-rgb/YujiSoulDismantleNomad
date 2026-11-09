#!/usr/bin/env python3
"""Install audited one-time SHRINE soul transfer on the exact v0.8.58 expanded code."""
from pathlib import Path
import base64,bz2,hashlib,subprocess
root=Path("Shrine")
parts=[(root/("v0859_soul_part%d.txt"%i)).read_text().strip() for i in range(1,5)]
payload="".join(parts)
assert len(payload)==8648, ("source base64 length",len(payload))
source=bz2.decompress(base64.b64decode(payload))
assert hashlib.sha256(source).hexdigest()=="2fe79003d1ae334910f92d8cd612c112a4170240b5380b4a79deb3da9234a125"
target=root/"src/src/Shared/ShrinePermanentIncarnation.cs"
assert not target.exists()
target.write_bytes(source)
patch=bz2.decompress(base64.b64decode((root/"v0859_soul_repair.b64").read_text().strip()))
assert hashlib.sha256(patch).hexdigest()=="02f86f1aea6899c869707f1005453567d500c6673d5bc88246316ba3883aec5a"
repair=Path("/tmp/shrine-v0859-soul-repair.diff");repair.write_bytes(patch)
subprocess.run(["patch","--batch","--forward","-p1","-i",str(repair)],cwd=target.parent,check=True)
gate=root/"src/src/Shared/ShrineAbilityGate.cs"
s=gate.read_text()
changes=[
 ("            modRoot = modData != null ? modData.fullPath : null;",
  "            modRoot = modData != null ? modData.fullPath : null;\\n            ShrinePermanentIncarnation.StartSession();"),
 ("            if (!player) return;",
  "            if (!player) return;\\n            try { ShrinePermanentIncarnation.Tick(player); }\\n            catch (Exception e) { Debug.LogWarning(\\\"[SHRINE Soul] Runtime tick error: \\\"+e.Message); }"),
 ("        public override void ScriptUnload()\\n        {",
  "        public override void ScriptUnload()\\n        {\\n            ShrinePermanentIncarnation.StopSession();")
]
for before,after in changes:
 before=before.replace("\\n","\n").replace('\\\"','"')
 after=after.replace("\\n","\n").replace('\\\"','"')
 assert s.count(before)==1,(before,s.count(before))
 s=s.replace(before,after)
gate.write_text(s)
assert (root/"src/src/Shared/ShrineTechniqueDamage.cs").exists()
assert len(list((root/"src/src").rglob("*.cs")))==52
print("SHRINE v0.8.59 incarnation source installed, 52 C# files")
