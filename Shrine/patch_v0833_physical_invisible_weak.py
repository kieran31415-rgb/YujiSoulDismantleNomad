#!/usr/bin/env python3
"""v0.8.33 on the exact v0.8.32 Quest-tested source. Cosmetic and domain only."""
from pathlib import Path
root=Path("Shrine/src/src")
def replace(path,before,after):
    file=root/path
    s=file.read_text()
    count=s.count(before)
    assert count==1,(path,before[:95],count)
    file.write_text(s.replace(before,after,1))

projectile="Dismantle/Combat/ShrineDismantleProjectile.cs"
p=root/projectile
s=p.read_text()
# The previous release creates a LineRenderer for every weak projectile.
# Delete the entire visual emitter; collision sweeps, their travel, and
# impact damage/effects remain unchanged.
a='            if (!heavy)\n            {\n                Shader shader=Shader.Find("Sprites/Default");'
b='            }\n        }\n\n        private void Update()'
assert s.count(a)==1 and s.count(b)==1
start=s.index(a)
end=s.index(b,start)
s=s[:start]+s[end+len('            }\n'):]
assert 'flightLine=gameObject.AddComponent<LineRenderer>()' not in s
# Its legacy field and rendering methods are now inert and removed too.
a='        private void RenderFlight()\n        {'
b='        public static bool TryStrongLocked(CleaveHitInfo info)\n'
assert s.count(a)==1 and s.count(b)==1
start=s.index(a);end=s.index(b,start)
s=s[:start]+s[end:]
assert s.count('        private LineRenderer flightLine;\n')==1
s=s.replace('        private LineRenderer flightLine;\n','',1)
assert s.count('            if (flightLine) RenderFlight();\n')==1
s=s.replace('            if (flightLine) RenderFlight();\n','',1)
assert 'LineRenderer' not in s, 'Weak Dismantle projectile still creates visible lines'
p.write_text(s)

spell="Dismantle/Combat/ShrineDismantleSpell.cs"
replace(spell,
    """                        ShrineDismantleProjectile.Spawn(
                            hand.playerHand.transform.position+forward*0.17f,
                            forward,axis.normalized,false);""",
    """                    {
                        // Aimable invisible Weak Dismantle, old-style barrage:
                        // each interval sends 2 or 3 independently scattered
                        // collision-only cut planes around the palm-forward
                        // direction. Absolutely no projectile line renderers.
                        Vector3 across=Vector3.Cross(forward,axis).normalized;
                        int cuts=UnityEngine.Random.Range(2,4);
                        for(int j=0;j<cuts;j++)
                        {
                            Vector3 cutAxis=Quaternion.AngleAxis(
                                UnityEngine.Random.Range(-34f,34f),forward)
                                *axis.normalized;
                            Vector3 start=hand.playerHand.transform.position+
                                forward*0.17f+
                                axis.normalized*UnityEngine.Random.Range(-.11f,.11f)+
                                across*UnityEngine.Random.Range(-.11f,.11f);
                            ShrineDismantleProjectile.Spawn(start,
                                forward,cutAxis,false);
                        }
                    }""")
markings="Shared/ShrineFallenMarkings.cs"
replace(markings,
    '                "thigh_double_bands_v0832.png",\n                "ankle_wrists_v0832.png"',
    '                "thigh_single_band_v0833.png",\n                "ankle_single_band_v0833.png"')
replace(markings,
    """                if (!source || !source.sharedMesh || !source.enabled || !source.gameObject.activeInHierarchy) continue;
                ++inspected;""",
    """                if (!source || !source.sharedMesh || !source.enabled ||
                    !source.gameObject.activeInHierarchy) continue;
                // Only one live skin LOD. Duplicate LOD2 skinned shells
                // created z-fighting and thicker-looking ink, especially
                // on the thighs and ankles.
                if(source.name.IndexOf("LOD2",StringComparison.OrdinalIgnoreCase)>=0 ||
                   source.sharedMesh.name.IndexOf("LOD2",StringComparison.OrdinalIgnoreCase)>=0)
                    continue;
                ++inspected;""")
replace(markings,
    "                        outVertices.Add(vertices[vi] + originalNormal * .0012f);",
    "                        outVertices.Add(vertices[vi] + originalNormal * .00055f);")
replace(markings,
    "                material.renderQueue = 3000;",
    """                // Near-skin decal only; queue before typical transparent
                // clothing and rely on LessEqual depth test for solid gear.
                material.renderQueue = 2995;""")
# Safety: normal rendering must remain back-to-front with actual clothes,
# not paint on cloth submeshes. Existing IsClothingMaterial filtering stays.
print("v0.8.33: zero Weak lines, 2-3 random invisible travelling cuts, skin-deep single leg bands")
