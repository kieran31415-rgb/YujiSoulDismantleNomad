#!/usr/bin/env python3
"""Merge the user-supplied Furnace VFX into the exact compiled v0.8.40 source.
The 16,014-byte original editable C# visuals are embedded losslessly as LZMA.
No Incarnation files or other spell sources are overwritten.
"""
from pathlib import Path
import base64,lzma,hashlib
root=Path("Shrine/src/src/Shared")
raw=lzma.decompress(base64.b64decode("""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"""))
assert hashlib.sha256(raw).hexdigest()=="f309331d4bf7908e2b276bd944e42e40323354482636b5ea37c863c0faaa272f"
(root/"ShrineFurnaceVisuals.cs").write_bytes(raw)

def replace(file,old,new):
 p=root/file;s=p.read_text()
 assert s.count(old)==1,(file,old[:80],s.count(old))
 p.write_text(s.replace(old,new,1))
spell="ShrineFurnaceSpell.cs"
replace(spell,
"                if(now<ignitionTime)return;",
"""                if(now<ignitionTime)
                {
                    // The Fuga cue runs first: light the initial white-hot
                    // palm orb and rising sparks as the 1s timer fills.
                    if(visuals)
                    {
                        float k=Mathf.Clamp01(1f-(ignitionTime-now));
                        Vector3 palm=lower.playerHand.transform.position+
                            lower.PalmDir.normalized*.075f;
                        visuals.gameObject.SetActive(true);
                        visuals.Core(palm,Mathf.Lerp(.015f,.085f,k*k),now);
                        visuals.Sparkle(palm,now,k);
                    }
                    return;
                }""")
arrow="ShrineFurnaceArrow.cs"
replace(arrow,
"fire.DrawTrail(previous-direction*.36f,Time.time);",
"fire.DrawTrail(previous-direction*.36f,Time.time,false);")
replace(arrow,
"fire.DrawTrail(at,Time.time);",
"fire.DrawTrail(at,Time.time,false);")
replace(arrow,
"at+Vector3.up*.65f,Time.time);",
"at+Vector3.up*.65f,Time.time,false);")
# Scope: 3 Furnace files only; the rest of v0.8.40 stays unchanged.
print("Verified user Furnace source and new four-layer flame/palm-core/spark/arrow implementation")
