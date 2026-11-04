#!/usr/bin/env python3
"""Cleave 1.4: one skinned hit trace, shared visuals/blood, bounded Quest cost.
Source tests only: the game must still be tested on a standalone headset.
"""
from pathlib import Path
import json
core=Path("Cleave/src/CleaveSpell.cs").read_text()
minor=Path("Cleave/src/CleaveMinor.cs").read_text()
skin=Path("Cleave/src/CleaveSkinWound.cs").read_text()
blood=Path("Cleave/src/CleaveBloodWounds.cs").read_text()
visual=Path("Cleave/src/CleaveSlashVisuals.cs").read_text()
cfg=json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
meta=json.loads(Path("Cleave/manifest.json").read_text())

for token in (
  "public sealed class CleaveSkinTrace",
  "public static class CleaveSkinProjector",
  "SkinnedMeshRenderer",
  "renderer.BakeMesh(baked);",
  "mesh.isReadable",
  "mesh.boneWeights",
  "mesh.bindposes",
  "NearestTriangle(query, va, vb, vc, out bary)",
  "BoneWeight bw = Blend(",
  "world.MultiplyPoint3x4(currentVertices[i])",
  "skin.sharedMesh = patch;",
  "skin.bones = bones;",
  "skin.rootBone = renderer.rootBone",
  "patch.boneWeights = weights;",
  "patch.bindposes = bindposes;",
  "skin.bounds.SqrDistance(hit.position)",
  "if (right - left + 1 < 5",
  "MaxCandidateTriangles = 4800",
  "MaxMeshVertices = 26000",
  "MaxMeshTriangles = 48000",
  "return sum > 0.001f ? p / sum",
):
 assert token in skin, "Missing skin attachment invariant: " + token

for token in (
 "public CleaveSkinTrace skinTrace;",
 "public CleaveSurfaceStroke colliderTrace;",
 "CleaveSkinProjector.TryBuild(hit, 0.28f, out skin)",
 "hit.skinTrace = skin;",
 "hit.colliderTrace = fallback;",
):
 assert token in minor, "Missing shared geometry handshake: " + token

assert minor.count("CleaveSkinProjector.TryBuild(") == 1
assert "public static bool TryPrepareMinor(ref CleaveHitInfo hit)" in minor
assert "if (!CleaveHitBus.TryPrepareMinor(ref hit)) return false;" in minor
assert minor.index("if (!CleaveHitBus.TryPrepareMinor(ref hit)) return false;") < minor.index("creature.Damage(")
assert "hit.position = skin.ContactWorldPosition;" in minor
assert "hit.outward = skin.ContactNormal;" in minor
assert "CleaveSkinTrace skin = hit.skinTrace;" in blood
assert "CleaveSurfaceStroke fallback = hit.colliderTrace;" in blood
assert "skin.Ribbon(0.007f, woundColour, 0.0035f," in blood
assert "skin.ContactWorldPosition" in blood
assert "CleaveSkinTrace skin = !strong ? hit.skinTrace : null;" in visual
assert "skin.Ribbon(outlineWidth, WhiteEdge" in visual
assert "skin.Ribbon(coreWidth, BlackCore" in visual
assert "CleaveStrokeProjector.TryBuild(" not in visual
assert "CleaveStrokeProjector.TryBuild(" not in blood.split("public sealed class CleaveBloodWounds")[1]
assert "ZandatsuScript.TryCleave(" not in skin + blood + visual
assert "creature.Damage(" not in skin + blood + visual
assert "hand.UnGrab(" not in skin + blood + visual
assert "Physics.IgnoreCollision(" not in skin + blood + visual
assert "CleaveV1Cosmetics.PlayCut(cut.position);" in core
assert cfg["fullPressureThreshold"] == .98
assert cfg["rearmPressureThreshold"] == .12
assert meta["ModVersion"] in ("1.4.0", "1.5.0", "1.5.1")

# Closest-point-on-triangle and barycentric interpolation sanity checks
# (matching the standard Ericson algorithm implemented in C#).
def closest(p,a,b,c):
 import math
 def sub(x,y):return [i-j for i,j in zip(x,y)]
 def dot(x,y):return sum(i*j for i,j in zip(x,y))
 ab=sub(b,a);ac=sub(c,a);ap=sub(p,a)
 d1=dot(ab,ap);d2=dot(ac,ap)
 if d1<=0 and d2<=0:return [1.,0.,0.]
 bp=sub(p,b);d3=dot(ab,bp);d4=dot(ac,bp)
 if d3>=0 and d4<=d3:return [0.,1.,0.]
 vc=d1*d4-d3*d2
 if vc<=0 and d1>=0 and d3<=0:
  v=d1/(d1-d3);return [1-v,v,0.]
 cp=sub(p,c);d5=dot(ab,cp);d6=dot(ac,cp)
 if d6>=0 and d5<=d6:return [0.,0.,1.]
 vb=d5*d2-d1*d6
 if vb<=0 and d2>=0 and d6<=0:
  w=d2/(d2-d6);return [1-w,0.,w]
 va=d3*d6-d5*d4
 if va<=0 and d4-d3>=0 and d5-d6>=0:
  w=(d4-d3)/((d4-d3)+(d5-d6));return [0.,1-w,w]
 d=1/(va+vb+vc);v=vb*d;w=vc*d
 return [1-v-w,v,w]
triangle=([0.,0.,0.],[1.,0.,0.],[0.,1.,0.])
for sample,expected in [
 ([0.25,0.25,0.4],[0.5,0.25,0.25]),
 ([-2,0,0],[1.,0.,0.]),
 ([1,1,0],[0.,.5,.5]),
]:
 got=closest(sample,*triangle)
 assert all(abs(x-y)<1e-5 for x,y in zip(got,expected)), (sample,got,expected)
print("Cleave 1.4 skinned wound/bleed/visual shared geometry preflight: PASS")
