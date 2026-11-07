#!/usr/bin/env python3
"""Apply guarded cosmetic-only v0.8.24 corrections to the compiled v0.8.23 source."""
from pathlib import Path
import hashlib
p=Path("Shrine/src/src/Shared/ShrineFallenMarkings.cs")
s=p.read_text()
want="b5517f91399e4ebfd224008b24c5a2cf01809fc10877ea45454fd7452d8f1d2c"
assert hashlib.sha256(s.encode()).hexdigest()==want,"Refusing unrecognised gameplay source"
def edit(a,b):
    global s
    assert s.count(a)==1,(a,s.count(a))
    s=s.replace(a,b,1)
for stem in ("front_original_approved_decals","back_sukuna_reference_decals","arms_original_double_bands","side_deltoid_circles","top_collar_connection"):
    edit(stem+"_v0820.png",stem+"_v0824.png")
edit("Missing v0.8.20 marking mask: ","Missing v0.8.24 marking mask: ")
edit("Prepared v0.8.20 skinned markings for ","Prepared v0.8.24 skinned markings for ")
edit("if (!source || !source.sharedMesh) continue;",
     "if (!source || !source.sharedMesh || !source.enabled || !source.gameObject.activeInHierarchy) continue;")
edit('if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);',
     'if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);\n                if (material.HasProperty("_ZTest")) material.SetFloat("_ZTest", 4f); // LessEqual: do not render ink through clothes')
edit("return c.z > 1.15f && c.z < 1.84f && Mathf.Abs(c.x) < .37f",
     "return c.z > 1.28f && c.z < 1.84f && Mathf.Abs(c.x) < .37f")
edit("return c.z > 1.25f && c.z < 1.84f && Mathf.Abs(c.x) < .33f",
     "return c.z > 1.28f && c.z < 1.84f && Mathf.Abs(c.x) < .33f")
edit("return c.z > 1.08f && c.z < 1.62f && Mathf.Abs(c.x) > .36f;",
     "return c.z > 1.13f && c.z < 1.64f && Mathf.Abs(c.x) > .34f;")
edit("return c.z > 1.50f && c.z < 1.77f && Mathf.Abs(c.x) > .305f &&\n                        Mathf.Abs(c.x) < .525f && n.x * c.x > .06f;",
     "return c.z > 1.46f && c.z < 1.79f && Mathf.Abs(c.x) > .26f &&\n                        Mathf.Abs(c.x) < .58f && n.x * c.x > -.04f;")
edit("return c.z > 1.64f && c.z < 1.84f && Mathf.Abs(c.x) > .095f &&\n                        Mathf.Abs(c.x) < .33f && n.z > .22f;",
     "return c.z > 1.68f && c.z < 1.84f && Mathf.Abs(c.x) > .095f &&\n                        Mathf.Abs(c.x) < .29f && n.z > .30f;")
edit("case Part.Head: return true;",
     "case Part.Head: return c.z >= 1.795f; // remove legacy lower-neck UV artifacts")
edit("            for (int sub = 0; sub < mesh.subMeshCount; sub++)\n            {\n                int[] indices = mesh.GetTriangles(sub);",
     "            for (int sub = 0; sub < mesh.subMeshCount; sub++)\n            {\n                Material subMaterial = source.sharedMaterials != null && sub < source.sharedMaterials.Length\n                    ? source.sharedMaterials[sub] : null;\n                if (subMaterial && IsClothingMaterial(subMaterial.name)) continue;\n                int[] indices = mesh.GetTriangles(sub);")
edit("        private static bool IsHead(SkinnedMeshRenderer renderer)",
     '        private static bool IsClothingMaterial(string materialName)\n        {\n            if (String.IsNullOrEmpty(materialName)) return false;\n            string name = materialName.ToLowerInvariant();\n            string[] blocked = { "cloth", "shirt", "outfit", "armor", "trouser", "pant",\n                "boot", "shoe", "fabric", "glove", "leather", "metal", "hair" };\n            foreach (string word in blocked) if (name.Contains(word)) return true;\n            return false;\n        }\n\n        private static bool IsHead(SkinnedMeshRenderer renderer)')
edit('            if (name.Contains("head") || name.Contains("face") || name.Contains("body") ||',
     '            Material[] candidateMaterials = renderer.sharedMaterials;\n            if (candidateMaterials != null && candidateMaterials.Length > 0)\n            {\n                bool allClothing = true;\n                foreach (Material candidate in candidateMaterials)\n                    if (!candidate || !IsClothingMaterial(candidate.name)) { allClothing = false; break; }\n                if (allClothing) return false;\n            }\n            if (name.Contains("head") || name.Contains("face") || name.Contains("body") ||')
p.write_text(s)
print("Cosmetic changes applied, original combat code preserved:",hashlib.sha256(s.encode()).hexdigest())
