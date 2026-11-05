using System;
using System.Collections.Generic;
using System.IO;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Skin-UV markings using original character shaders/materials, not floating lines.
    /// Generated against the BasSDK HumanMale_Complete_Model UVs. No game assets are
    /// overwritten. All material instances/texture modifications are undone on Reset.
    /// Real Quest appearance still needs verification: character skin mesh and LOD
    /// names/UVs may differ from the SDK example.
    /// </summary>
    internal sealed class ShrineMarkings
    {
        private sealed class Applied
        {
            internal SkinnedMeshRenderer renderer;
            internal Material[] original;
            internal Material[] replacement;
            internal readonly List<Material> ownedMaterials = new List<Material>();
            internal readonly List<Texture2D> ownedTextures = new List<Texture2D>();
        }
        private Creature attached;
        private readonly List<Applied> applied = new List<Applied>();
        private readonly Dictionary<string, Texture2D> masks = new Dictionary<string, Texture2D>();
        private const int MaxTargetRenderers = 16;

        internal void Apply(Creature target)
        {
            if (!target) { Reset(); return; }
            if (attached == target) return;
            Reset();
            attached = target;
            string root = ShrineRuntime.ModRoot;
            if (String.IsNullOrEmpty(root)) return;
            try
            {
                string dir = Path.Combine(root, "Assets");
                LoadMask(dir, "Head", "SHRINE_Sukuna_Face_UV_1024.png");
                LoadMask(dir, "Chest", "SHRINE_Sukuna_Torso_UpperArms_UV_1024.png");
                LoadMask(dir, "WristLeft", "SHRINE_Sukuna_WristLeft_UV_1024.png");
                LoadMask(dir, "WristRight", "SHRINE_Sukuna_WristRight_UV_1024.png");
                LoadMask(dir, "Wrist", "SHRINE_Sukuna_Wrist_UV_1024.png"); // Fallback for unsided custom meshes
                LoadMask(dir, "Unified", "SHRINE_Sukuna_Combined_UV_1024.png");
                int inspected = 0;
                foreach (SkinnedMeshRenderer renderer in target.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (!renderer || ++inspected > 100) break;
                    string key = GetMaskKey(renderer);
                    if (key == null || !masks.ContainsKey(key)) continue;
                    if (applied.Count >= MaxTargetRenderers) break;
                    ApplyRenderer(renderer, masks[key]);
                }
                Debug.Log("[SHRINE] UV skin markings: " + applied.Count + " renderer(s) updated.");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SHRINE] Markings application failed: " + e.Message);
                Reset();
            }
        }

        private static string GetMaskKey(SkinnedMeshRenderer renderer)
        {
            // Skin-only Manikin parts. Exclude hair/armor/outfits and other renderers.
            string name = ((renderer.sharedMesh ? renderer.sharedMesh.name : "") + " " + renderer.name).ToLowerInvariant();
            if (name.Contains("beard") || name.Contains("hair") || name.Contains("eyebrow") ||
                name.Contains("eye_") || name.Contains("eyelash") || name.Contains("teeth") ||
                name.Contains("armor") || name.Contains("helmet") || name.Contains("shirt") ||
                name.Contains("cloth") || name.Contains("outfit") || name.Contains("trouser")) return null;
            if (name.Contains("head") || name.Contains("face")) return "Head";
            if (name.Contains("wrist") || name.Contains("forearm") || name.Contains("lowerarm"))
            {
                // The player wrist parts have different UVs, so mirror in 3D, not texture-space.
                if (name.Contains("left") || name.Contains("_l_") || name.EndsWith("_l") || name.EndsWith(".l")) return "WristLeft";
                if (name.Contains("right") || name.Contains("_r_") || name.EndsWith("_r") || name.EndsWith(".r")) return "WristRight";
                return "Wrist";
            }
            if (name.Contains("chest") || name.Contains("torso") || name.Contains("upperarm")) return "Chest";
            if (name.Contains("unifiedmesh") || name.Contains("body") || name.Contains("skin")) return "Unified";
            return null;
        }
        private void LoadMask(string root, string key, string fileName)
        {
            string path = Path.Combine(root, fileName);
            if (!File.Exists(path)) { Debug.LogWarning("[SHRINE] Missing UV mask: " + fileName); return; }
            var mask = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(mask, File.ReadAllBytes(path)))
                    throw new InvalidDataException("PNG decode failed: " + fileName);
                mask.wrapMode = TextureWrapMode.Clamp;
                masks[key] = mask;
            }
            catch { UnityEngine.Object.Destroy(mask); throw; }
        }

        private void ApplyRenderer(SkinnedMeshRenderer renderer, Texture2D mask)
        {
            Material[] originals = renderer.sharedMaterials;
            if (originals == null || originals.Length == 0) return;
            var entry = new Applied { renderer = renderer, original = (Material[])originals.Clone(),
                replacement = (Material[])originals.Clone() };
            for (int i=0; i<originals.Length; i++)
            {
                Material m = originals[i];
                if (!m || !IsLikelySkin(m)) continue;
                string property = GetBaseMapProperty(m);
                if (property == null) continue;
                Texture tex = m.GetTexture(property);
                if (!tex) continue;
                try
                {
                    Texture2D replacementTexture = Composite(tex, mask);
                    if (!replacementTexture) continue;
                    Material replacement = new Material(m);
                    replacement.name = m.name + " [SHRINE Incarnation]";
                    replacement.SetTexture(property, replacementTexture);
                    entry.replacement[i] = replacement;
                    entry.ownedMaterials.Add(replacement);
                    entry.ownedTextures.Add(replacementTexture);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[SHRINE] UV material skipped (" + renderer.name + "): " + e.Message);
                }
            }
            if (entry.ownedMaterials.Count > 0)
            {
                renderer.sharedMaterials = entry.replacement;
                applied.Add(entry);
            }
        }
        private static bool IsLikelySkin(Material m)
        {
            string n = m.name.ToLowerInvariant();
            return !(n.Contains("bitmask") || n.Contains("shirt") || n.Contains("armor") ||
                     n.Contains("cloth") || n.Contains("hair") || n.Contains("eye") ||
                     n.Contains("metal") || n.Contains("trouser") || n.Contains("helmet") ||
                     n.Contains("fabric"));
        }
        private static string GetBaseMapProperty(Material m)
        {
            string[] names = { "_BaseMap", "_MainTex", "_BaseColorMap", "_AlbedoMap" };
            for (int i=0; i<names.Length; i++)
                if (m.HasProperty(names[i]) && m.GetTexture(names[i]) != null) return names[i];
            return null;
        }

        // Single GPU readback per skin material on activation; the result is ordinary
        // 1024x1024 RGBA skin albedo, so the UV tattoo follows mesh deformation without
        // per-frame BakeMesh or extra meshes. Alpha means tattoo opacity, not cutout.
        private static Texture2D Composite(Texture original, Texture2D stencil)
        {
            const int size=1024;
            RenderTexture rt=RenderTexture.GetTemporary(size,size,0,RenderTextureFormat.ARGB32);
            RenderTexture prior=RenderTexture.active;
            Texture2D baseMap = null;
            try
            {
                Graphics.Blit(original,rt);
                RenderTexture.active=rt;
                baseMap=new Texture2D(size,size,TextureFormat.RGBA32,false);
                baseMap.ReadPixels(new Rect(0,0,size,size),0,0);
                baseMap.Apply(false,false);
                Color32[] pixels = baseMap.GetPixels32();
                Color32[] tattoo = stencil.GetPixels32();
                if (tattoo.Length != pixels.Length)
                    throw new InvalidDataException("Stencil/base dimensions mismatch");
                for (int i=0; i<pixels.Length; i++)
                {
                    int a=tattoo[i].a;
                    if (a==0) continue;
                    int inv=255-a;
                    Color32 s=pixels[i]; Color32 t=tattoo[i];
                    s.r=(byte)((s.r*inv+t.r*a+127)/255);
                    s.g=(byte)((s.g*inv+t.g*a+127)/255);
                    s.b=(byte)((s.b*inv+t.b*a+127)/255);
                    pixels[i]=s;
                }
                baseMap.SetPixels32(pixels);
                baseMap.Apply(false,true);
                baseMap.wrapMode=original.wrapMode;
                baseMap.filterMode=FilterMode.Bilinear;
                baseMap.name="SHRINE Sukuna Tattoo Overlay";
                Texture2D result=baseMap;
                baseMap=null;
                return result;
            }
            finally
            {
                RenderTexture.active=prior;
                RenderTexture.ReleaseTemporary(rt);
                if (baseMap) UnityEngine.Object.Destroy(baseMap);
            }
        }
        internal void Reset()
        {
            foreach (Applied entry in applied)
            {
                if (entry.renderer)
                {
                    // Only revert slots we still own: don't erase new Manikin outfit swaps.
                    Material[] now=entry.renderer.sharedMaterials;
                    bool changed=false;
                    for (int i=0; i<Math.Min(now.Length, entry.replacement.Length); i++)
                    {
                        if (now[i] == entry.replacement[i] && now[i] != entry.original[i])
                        { now[i] = entry.original[i]; changed=true; }
                    }
                    if (changed) entry.renderer.sharedMaterials=now;
                }
                foreach (Material m in entry.ownedMaterials) if(m) UnityEngine.Object.Destroy(m);
                foreach (Texture2D t in entry.ownedTextures) if(t) UnityEngine.Object.Destroy(t);
            }
            applied.Clear();
            foreach (Texture2D m in masks.Values) if (m) UnityEngine.Object.Destroy(m);
            masks.Clear();attached=null;
        }
    }
}