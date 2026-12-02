using System;
using System.Collections.Generic;
using System.IO;
using ThunderRoad;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>
    /// Native skin-albedo ink for the actual player Creature, sourced from
    /// approved v0.8.20 BasSDK full-body projections. Never spawns a rigid GLB,
    /// replaces the player, or mutates the original skin textures or shared meshes.
    /// Projection meshes supply UV stamps only; native skin renders the ink.
    /// Quest player Manikin topology/coordinates must still be verified on headset.
    /// </summary>
    internal sealed class ShrineFallenMarkings
    {
        private readonly Dictionary<SkinnedMeshRenderer,Mesh> observedSkin=new Dictionary<SkinnedMeshRenderer,Mesh>();
        private readonly List<SkinnedMeshRenderer> skinScanBuffer=new List<SkinnedMeshRenderer>(32);

        private enum Part { Front, Back, Arms, Side, Top, Head, Thigh, Ankle }

        private sealed class Overlay
        {
            internal GameObject gameObject;
            internal Mesh mesh;
            internal SkinnedMeshRenderer source;
        }

        private readonly ShrineSkinInk skinInk=new ShrineSkinInk();
        private readonly List<Overlay> overlays = new List<Overlay>();
        private readonly List<Material> materials = new List<Material>();
        private readonly List<Texture2D> textures = new List<Texture2D>();
        private Creature bound;
        private bool showing;
        private bool previousActive;
        private float fadeAlpha;
        private bool built;
        private float retryAfter;
        private float nextSkinCheck;
        private int attempts;
        private int consecutiveStaleChecks;
        private float nextRebuildAllowed;
        private string root;
        private Material[] partMaterial;
        /// <summary>Set by the gate: Sukuna's True Form uses single thicker arm/wrist bands and no forehead mark.</summary>
        internal static bool TrueFormMarks;
        private bool builtTrueForm;

        internal void SetActive(Creature player, string modPath, bool active)
        {
            // Permanent Sukuna markings remain visible even when the separate
            // physical-buff toggle is off. During the swap they fade in for 3s.
            active=active || ShrinePermanentIncarnation.HasCompleted ||
                ShrinePermanentIncarnation.TransferFadeActive;
            if (player != bound || modPath != root)
            {
                Reset();
                bound = player;
                root = modPath;
            }
            // During a body transfer the awakening sound waits for the black screen to lift.
            bool hold=ShrinePermanentIncarnation.Transitioning;
            if (active && !previousActive && !hold && player && player.isPlayer && !String.IsNullOrEmpty(root))
                ShrineFallenActivationSound.Play(player, root);
            if(!hold)previousActive = active;
            // BOOK > The Fallen's Incarnation > Mark Visibility: With The Fallen / Hidden / Always.
            // Only the markings follow it; the awakening sound above still marks The Fallen turning on.
            bool show = ShrineFallenSettings.MarksShown(active);
            if (!show)
            {
                if (showing)
                {
                    MoveFade(0f);
                    if (fadeAlpha <= 0.001f)
                    {
                        foreach (Overlay o in overlays)
                            if (o.gameObject) o.gameObject.SetActive(false);
                        showing = false;
                        Debug.Log("[SHRINE] Fallen skin markings faded OUT");
                    }
                }
                return;
            }
            if (!player || String.IsNullOrEmpty(root)) return;
            // Changing trousers or boots can destroy/rebind Manikin skin LODs.
            // Regenerate from the NEW live skinned skin, never keep the stale
            // decal parent or freeze old band meshes in place.
            if (built && Time.unscaledTime>=nextSkinCheck)
            {
                nextSkinCheck=Time.unscaledTime+0.5f;
                bool stale=false;
                foreach(var pair in observedSkin)
                {
                    if(!pair.Key){stale=true;break;}
                    // A garment that replaces this body part is NOT a skin change: the ink steps aside on its own
                    // (ShrineSkinInk) and comes straight back when it is taken off. Only a different SKIN mesh
                    // (e.g. a new body) needs a rebuild.
                    Mesh now=ShrineTrueForm.Unwrap(pair.Key.sharedMesh);
                    if(now!=pair.Value && now && IsBareSkin(pair.Key)){stale=true;break;}
                }
                if(!stale)
                {
                    // Reuse the buffer instead of allocating a renderer array
                    // on every 2s Manikin stability scan.
                    skinScanBuffer.Clear();
                    player.GetComponentsInChildren<SkinnedMeshRenderer>(true,skinScanBuffer);
                    foreach(SkinnedMeshRenderer candidate in skinScanBuffer)
                        if(candidate && candidate.sharedMesh && IsBareSkin(candidate) &&
                           !candidate.name.StartsWith("SHRINE") && !observedSkin.ContainsKey(candidate))
                        {stale=true;break;}
                }
                // A helmet/eye garment can temporarily hide the old skin
                // renderers. The old code rebuilt ALL ten meshes every .75s.
                // Require a stable mismatch plus a long cooling period, while
                // preserving the existing markings during brief Manikin swaps.
                consecutiveStaleChecks=stale?consecutiveStaleChecks+1:0;
                if(stale && consecutiveStaleChecks>=2 &&
                    Time.unscaledTime>=nextRebuildAllowed)
                {
                    Debug.Log("[SHRINE] Sustained Manikin skin change: rebuilding markings once");
                    float previousFade=fadeAlpha;
                    DestroyOwned();
                    fadeAlpha=previousFade;
                    attempts=0;
                    retryAfter=Time.unscaledTime+1.2f;
                    nextRebuildAllowed=Time.unscaledTime+2f;
                    consecutiveStaleChecks=0;
                }
            }
            // Wardrobe changes can temporarily disable every skin renderer.
            // Never permanently abandon the bands after four quick misses.
            if(built && builtTrueForm!=TrueFormMarks)
            {
                // True Form switched: rebuild with the other band/face art, keeping the current fade.
                float previousFade=fadeAlpha;
                DestroyOwned();
                fadeAlpha=previousFade;attempts=0;retryAfter=0f;
            }
            if(!built && attempts>=4 && Time.unscaledTime>=retryAfter)
            {
                attempts=0;
                retryAfter=Time.unscaledTime+4f;
            }
            if (!built && attempts < 4 && UnityEngine.Time.unscaledTime >= retryAfter)
            {
                // Player Manikin meshes may load after the Creature object.
                // Retry sparingly; do not rescan skeletons each frame.
                attempts++;
                retryAfter = UnityEngine.Time.unscaledTime + 6f;
                DestroyOwned();
                try
                {
                    Build(player);
                    if(built)
                    {
                        foreach(Overlay o in overlays)
                            if(o.gameObject)o.gameObject.SetActive(true);
                        showing=true;
                        ApplyFade();
                        nextSkinCheck=Time.unscaledTime+2.0f;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[SHRINE] Fallen markings build skipped: " + exception);
                    DestroyOwned();
                }
            }
            if (!built) return;
            skinInk.Maintain();
            if (!showing)
            {
                fadeAlpha = 0f;
                ApplyFade();
                foreach (Overlay o in overlays)
                    if (o.gameObject) o.gameObject.SetActive(true);
                showing = true;
                Debug.Log("[SHRINE] Fallen markings fading IN");
            }
            if(ShrinePermanentIncarnation.TransferFadeActive)
            {
                fadeAlpha=ShrinePermanentIncarnation.TransferFadeAlpha;
                ApplyFade();
            }
            else MoveFade(1f);
            // R72: a single state report once the ink is fully in (and again after any rebuild).
            if(!reported && fadeAlpha>=.999f && Time.unscaledTime>=reportAt)
            {
                if(reportAt<=0f){reportAt=Time.unscaledTime+1f;return;}
                reported=true;
                try{skinInk.Report();}catch(Exception e){Debug.LogWarning("[SHRINE MARKINGS] report: "+e.Message);}
            }
        }
        private bool reported;
        private float reportAt;

        /// <summary>Builds the markings hidden ahead of time (while the Fallen spell is in a hand), so turning
        /// the Fallen on only fades them in instead of freezing for the mesh build.</summary>
        internal void Prepare(Creature player,string modPath)
        {
            if(!player || String.IsNullOrEmpty(modPath))return;
            if(player!=bound || modPath!=root){Reset();bound=player;root=modPath;}
            if(built || attempts>=4 || Time.unscaledTime<retryAfter)return;
            attempts++;retryAfter=Time.unscaledTime+6f;
            DestroyOwned();
            try{Build(player);}
            catch(Exception e){Debug.LogWarning("[SHRINE] Fallen markings prebuild skipped: "+e.Message);DestroyOwned();}
        }

        internal void Reset()
        {
            DestroyOwned();
            bound = null;
            root = null;
            built = false;
            attempts = 0;
            retryAfter = 0f;
            nextSkinCheck=0f;
            consecutiveStaleChecks=0;
            nextRebuildAllowed=0f;
            showing = false;
            previousActive = false;
            fadeAlpha = 0f;
        }

        private void MoveFade(float target)
        {
            // The ink blooms in over 0.98s (50% longer than the 0.65s it used to take); fading out is unchanged.
            fadeAlpha = Mathf.MoveTowards(fadeAlpha, target,
                Time.unscaledDeltaTime / (target > fadeAlpha ? 0.98f : 0.55f));
            ApplyFade();
        }

        private void ApplyFade()
        {
            skinInk.Fade(fadeAlpha*ShrinePermanentIncarnation.TransferFadeAlpha);
            foreach (Material material in materials)
            {
                if (!material) continue;
                Color tint = new Color(1f, 1f, 1f,
                    fadeAlpha*ShrinePermanentIncarnation.TransferFadeAlpha);
                material.color = tint;
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", tint);
            }
        }

        private void DestroyOwned()
        {
            skinInk.Dispose();
            foreach (Overlay o in overlays)
            {
                if (o.gameObject) UnityEngine.Object.Destroy(o.gameObject);
                if (o.mesh) UnityEngine.Object.Destroy(o.mesh);
            }
            overlays.Clear();
            foreach (Material m in materials) if (m) UnityEngine.Object.Destroy(m);
            materials.Clear();
            foreach (Texture2D t in textures) if (t) UnityEngine.Object.Destroy(t);
            textures.Clear();
            partMaterial = null;
            reported=false;reportAt=0f;
            observedSkin.Clear();
            built = false;
            showing = false;
        }

        private void Build(Creature player)
        {
            Shader shader = GetOverlayShader();
            if (!shader)
            {
                Debug.LogWarning("[SHRINE] No compatible transparent decal shader on this runtime; player skin unchanged.");
                return;
            }

            partMaterial = new Material[8];
            builtTrueForm=TrueFormMarks;
            string assetDirectory = Path.Combine(root, "Assets", "FallenMarkings");
            string[] names = {
                builtTrueForm ? "front_no_stomach_trueform.png" : "front_sukuna_v0840.png",
                "back_sukuna_reference_decals_v0824.png",
                builtTrueForm ? "arms_single_thick_trueform.png" : "arms_original_double_bands_v0824.png",
                builtTrueForm ? "side_deltoid_dot_trueform.png" : "side_deltoid_circle_v0838.png",   // R46 true form: the centre dot 1.5x, no outer ring
                "top_collar_connection_v0824.png",
                builtTrueForm ? "face_no_forehead_trueform.png" : "SHRINE_Sukuna_Face_UV_1024_v0832.png",
                "single_ring_ink_v0834.png",
                "single_ring_ink_v0834.png"
            };
            for (int i = 0; i < names.Length; i++)
            {
                string path = Path.Combine(assetDirectory, names[i]);
                if (!File.Exists(path))
                {
                    Debug.LogWarning("[SHRINE] Missing v0.8.24 marking mask: " + names[i]);
                    return;
                }
                Texture2D image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                textures.Add(image);
                if (!ImageConversion.LoadImage(image, File.ReadAllBytes(path), false))
                    throw new InvalidDataException("Bad marking PNG: " + names[i]);
                image.wrapMode = TextureWrapMode.Clamp;
                image.filterMode = FilterMode.Bilinear;
                image.name = "SHRINE Fallen " + names[i];
                var material = new Material(shader);
                material.name = "SHRINE Fallen skinned ink " + i;
                // URP/Unlit and legacy Unlit/Transparent both accept mainTexture.
                material.mainTexture = image;
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", image);
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
                material.color = Color.white;
                // Near-skin decal only; queue before typical transparent
                // clothing and rely on LessEqual depth test for solid gear.
                // Painted flush with skinned flesh, behind all transparent
                // costume materials; opaque clothing depth always occludes.
                material.renderQueue = 2975;
                if (material.HasProperty("_Surface"))
                {
                    material.SetFloat("_Surface", 1f);
                    material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                }
                if (material.HasProperty("_AlphaClip")) material.SetFloat("_AlphaClip", 0f);
                if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", 5f); // SrcAlpha
                if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", 10f); // OneMinusSrcAlpha
                if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
                if (material.HasProperty("_ZTest")) material.SetFloat("_ZTest", 4f); // LessEqual: do not render ink through clothes
                partMaterial[i] = material;
                materials.Add(material);
            }

            int compatible = 0;
            int inspected = 0;
            SkinnedMeshRenderer[] renderers = player.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            observedSkin.Clear();
            foreach(var skin in renderers)
                if(skin && skin.sharedMesh && IsBareSkin(skin) && !skin.name.StartsWith("SHRINE"))observedSkin[skin]=ShrineTrueForm.Unwrap(skin.sharedMesh);
            for (int i = 0; i < renderers.Length && inspected < 100; ++i)
            {
                SkinnedMeshRenderer source = renderers[i];
                if (!source || !source.sharedMesh || source.name.StartsWith("SHRINE")) continue;
                // Only one live skin LOD. Duplicate LOD2 skinned shells
                // created z-fighting and thicker-looking ink, especially
                // on the thighs and ankles.
                // Every skin LOD gets its own albedo; there is no duplicate
                // visible geometry and distance changes cannot drop markings.
                ++inspected;
                if (!IsBareSkin(source)) continue;
                Mesh mesh = source.sharedMesh;
                BoneWeight[] weights = mesh.boneWeights;
                if (weights == null || weights.Length != mesh.vertexCount ||
                    source.bones == null || source.bones.Length == 0)
                {
                    Debug.LogWarning("[SHRINE] Skipping unskinned skin mesh " + source.name);
                    continue;
                }
                bool head = IsHead(source);
                // The runtime Manikin mesh may use different coordinate systems
                // from the FBX example. Reject incompatible coordinates instead
                // of painting incorrect tattoos onto outfits or arbitrary gear.
                bool zUp;
                if (!TryGetAxisConvention(mesh.bounds, out zUp))
                {
                    Debug.LogWarning("[SHRINE] No compatible BasSDK body axes in mesh " + mesh.name +
                        " (bounds " + mesh.bounds + "); skipping markings to avoid bad placement.");
                    continue;
                }
                compatible++;
                Debug.Log("[SHRINE MARKINGS] Skin renderer=" + source.name +
                    " mesh=" + mesh.name + " axis=" + (zUp ? "Z" : "Y") +
                    " height=" + (zUp ? mesh.bounds.size.z : mesh.bounds.size.y));
                if (head)
                    AddOverlay(source, Part.Head, zUp);
                else if (IsSkinLegs(source))
                {
                    AddOverlay(source, Part.Thigh, zUp);
                    AddOverlay(source, Part.Ankle, zUp);
                    AddOverlay(source, Part.Front, zUp);   // the abdomen strokes reach the waist
                }
                else
                {
                    // R61b: the female hand meshes face the other way front-to-back from the male's, so the art landed
                    // on her palms; mirrored front-to-back it lands where the male's does.
                    flipDepth = IsFemaleHand(source);
                    for (int part = 0; part < (int)Part.Head; ++part)
                        AddOverlay(source, (Part)part, zUp);
                    flipDepth = false;
                }
            }
            built = overlays.Count > 0;
            if (!built)
            {
                Debug.LogWarning("[SHRINE] No compatible player skin renderer. Checked " +
                    inspected + " SkinnedMeshRenderer(s); view Quest log for axes/materials. " +
                    "Gameplay unchanged; markings will retry briefly.");
                int shown = 0;
                foreach (SkinnedMeshRenderer candidate in renderers)
                {
                    if (!candidate || !candidate.sharedMesh || shown++ >= 8) continue;
                    Debug.Log("[SHRINE MARKINGS DIAG] renderer=" + candidate.name +
                        " mesh=" + candidate.sharedMesh.name +
                        " bounds=" + candidate.sharedMesh.bounds +
                        " bones=" + (candidate.bones == null ? 0 : candidate.bones.Length));
                }
            }
            else
                Debug.Log("[SHRINE] Prepared v0.8.24 skinned markings for " + compatible +
                    " player skin renderer(s), overlays=" + overlays.Count + ".");
        }

        private static Shader GetOverlayShader()
        {
            string[] shaders = {
                "Sprites/Default", // already used by SHRINE aim-line/icon cosmetics
                "Universal Render Pipeline/Unlit",
                "Unlit/Transparent",
                "Legacy Shaders/Transparent/Diffuse"
            };
            foreach (string shader in shaders)
            {
                Shader candidate = Shader.Find(shader);
                if (candidate && candidate.isSupported) return candidate;
            }
            return null;
        }

        internal static bool IsClothingMaterial(string materialName)
        {
            if (String.IsNullOrEmpty(materialName)) return false;
            string name = materialName.ToLowerInvariant();
            string[] blocked = { "cloth", "shirt", "outfit", "armor", "trouser", "pant",
                "boot", "shoe", "fabric", "glove", "leather", "metal", "hair",
                "civilian", "robe", "tunic", "dress", "vest", "hood", "coat", "apron" };
            foreach (string word in blocked) if (name.Contains(word)) return true;
            return false;
        }

        /// <summary>R63: positive skin test. The game's own skin materials are named Human(Male|Female)_ followed
        /// directly by the body part (LOD1_HumanMale_Body, LOD1_HumanFemale_Hands, LOD1_HumanMale_Head). Outfit and
        /// armour materials put the outfit's name in between (LOD0_HumanMale_BattleMage_Hands_Reveal,
        /// HumanMale_Officer_...), so they never take ink, whatever their mesh or renderer is called.</summary>
        internal static bool IsSkinMaterial(Material material)
        {
            if (!material) return false;
            string name = material.name.ToLowerInvariant().Replace(" (instance)", "").Trim();
            if (IsClothingMaterial(name)) return false;
            string rest = name;
            if (rest.StartsWith("lod"))
            {
                int us = rest.IndexOf('_');
                if (us > 3 && us < 6) rest = rest.Substring(us + 1);
            }
            string tail = null;
            if (rest.StartsWith("humanmale_")) tail = rest.Substring(10);
            else if (rest.StartsWith("humanfemale_")) tail = rest.Substring(12);
            if (tail != null)
            {
                int end = tail.IndexOfAny(new[] { '_', ' ', '(' });
                string first = end < 0 ? tail : tail.Substring(0, end);
                switch (first)
                {
                    case "body": case "hand": case "hands": case "head": case "leg": case "legs": case "feet": case "foot":
                    case "torso": case "chest": case "arm": case "arms": case "skin":
                        return true;
                }
                return false;
            }
            return name.Contains("skin") || name.Contains("flesh");
        }

        internal static bool IsSkinLegs(SkinnedMeshRenderer renderer)
        {
            string name=(renderer.name+" "+renderer.sharedMesh.name).ToLowerInvariant();
            // Only the real player Legs_LOD, never clothing or civilian mesh.
            return (name.Contains("legs_lod") || name.Contains("leg_lod")) &&
                !name.Contains("civilian") && !name.Contains("trouser") &&
                !name.Contains("pants") && !name.Contains("outfit");
        }

        private bool flipDepth;
        private Vector3 Canon(Vector3 v, bool zUp, Bounds b)
        {
            Vector3 p = CanonicalPosition(v, zUp, b);
            if (flipDepth) p.y = -p.y;
            return p;
        }

        private static bool IsFemale(SkinnedMeshRenderer renderer)
        {
            Creature owner = renderer.GetComponentInParent<Creature>();
            string id = owner && owner.data != null ? owner.data.id : "";
            return id.IndexOf("Female", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsFemaleHand(SkinnedMeshRenderer renderer)
        {
            string name = ((renderer.sharedMesh ? renderer.sharedMesh.name : "") + " " + renderer.name).ToLowerInvariant();
            if (!name.Contains("hand")) return false;
            Creature owner = renderer.GetComponentInParent<Creature>();
            string id = owner && owner.data != null ? owner.data.id : "";
            return id.IndexOf("Female", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static bool IsHead(SkinnedMeshRenderer renderer)
        {
            string name = ((renderer.sharedMesh ? renderer.sharedMesh.name : "") + " " + renderer.name).ToLowerInvariant();
            return name.Contains("head") || name.Contains("face");
        }

        internal static bool IsBareSkin(SkinnedMeshRenderer renderer)
        {
            string name = ((renderer.sharedMesh ? renderer.sharedMesh.name : "") + " " + renderer.name).ToLowerInvariant();
            string[] reject = {
                "hair", "beard", "eye", "brow", "lash", "teeth", "tongue", "cloth",
                "shirt", "outfit", "armor", "helmet", "metal", "trouser", "pants", "boot",
                "shoe", "fabric", "gauntlet", "hat", "blade", "weapon", "finger_",
                "lowerleg", "thigh", "calf", "skirt", "civilian", "robe",
                "tunic", "dress", "vest", "coat", "apron", "bracer", "pauldron"
            };
            foreach (string bad in reject) if (name.Contains(bad)) return false;
            // R63: a renderer takes ink only if it is showing real skin (see IsSkinMaterial). Renderer and mesh
            // names are not enough: armour meshes can be called "..._Torso_..." or "..._Legs_LOD1".
            Material[] candidateMaterials = renderer.sharedMaterials;
            if (candidateMaterials != null)
                foreach (Material candidate in candidateMaterials)
                    if (IsSkinMaterial(candidate)) return true;
            return false;
        }

        private static bool TryGetAxisConvention(Bounds bounds, out bool zUp)
        {
            Vector3 size = bounds.size;
            // SDK authoring FBX is Z-up. Unity/Manikin runtime often uses
            // Y-up instead. Centre alone is NOT a reliable discriminator:
            // in-game skinned meshes can be centred at the skeleton origin.
            zUp = size.z > size.y * 1.18f;
            if (size.y <= size.z * 1.18f && size.z <= size.y * 1.18f)
                zUp = Mathf.Abs(bounds.center.z) > Mathf.Abs(bounds.center.y);
            float height = zUp ? size.z : size.y;
            return height > 0.08f && height < 3.0f &&
                   size.x > 0.03f && size.x < 2.5f;
        }

        private static Vector3 ModelPosition(Vector3 vertex, bool zUp)
        {
            // Canonical BasSDK coordinates: X lateral, Y depth, Z height.
            // Y-up Manikin coordinates are rotated into that same frame.
            return zUp ? vertex : new Vector3(vertex.x, -vertex.z, vertex.y);
        }

        private static Vector3 CanonicalPosition(Vector3 vertex, bool zUp, Bounds bounds)
        {
            Vector3 p = ModelPosition(vertex, zUp);
            float fullHeight = zUp ? bounds.size.z : bounds.size.y;
            if (fullHeight >= 1.15f && fullHeight < 3f)
            {
                // Runtime Manikin full-body meshes can have a pelvis-centred
                // origin (-1..+1m) instead of SDK feet-centred (0..2m).
                // Normalize *only* full-body meshes. Small head/arm segments
                // retain their own original coordinates, avoiding stretching.
                float k = 2.033f / fullHeight;
                Vector3 centre = ModelPosition(bounds.center, zUp);
                Vector3 min = ModelPosition(bounds.min, zUp);
                return new Vector3((p.x - centre.x) * k,
                    (p.y - centre.y) * k, (p.z - min.z) * k);
            }
            return p;
        }

        private static bool Include(Part part, Vector3 c, Vector3 n)
        {
            switch (part)
            {
                case Part.Front:
                    // Down to the waist (R38): the abdomen strokes run on below the old 1.28m cut-off.
                    return c.z > 1.05f && c.z < 1.84f && Mathf.Abs(c.x) < .37f &&
                        (n.y < -.10f || (Mathf.Abs(n.y) <= .10f && c.y < .02f));
                case Part.Back:
                    return c.z > 1.28f && c.z < 1.84f && Mathf.Abs(c.x) < .33f &&
                        (n.y > .10f || (Mathf.Abs(n.y) <= .10f && c.y >= .02f));
                case Part.Arms:
                    return c.z > 1.13f && c.z < 1.64f && Mathf.Abs(c.x) > .34f;
                case Part.Side:
                {
                    // R38: the deltoid circle is projected along the shoulder's own outward normal (the arm slopes
                    // down ~40 deg in the bind pose), not sideways - the old lateral projection stretched it.
                    Vector3 centre=DeltoidCentre(c.x),normal=DeltoidNormal(c.x);
                    return c.z > 1.46f && c.z < 1.78f && Mathf.Abs(c.x) > .2f &&
                        Vector3.Dot(n,normal) > 0f && (c-centre).magnitude < .07f;
                }
                case Part.Top:
                    return c.z > 1.68f && c.z < 1.84f && Mathf.Abs(c.x) > .095f &&
                        Mathf.Abs(c.x) < .29f && n.z > .30f;
                case Part.Head: return true; // fine lower jaw clipping is performed per actual head-mesh bounds
                default: return false;
            }
        }

        // Canonical BasSDK coordinates (X lateral, Y depth with front = -Y, Z height), measured on the SDK male.
        private static Vector3 DeltoidCentre(float x){return new Vector3(x>=0f?.30f:-.30f,.04f,1.632f);}
        private static Vector3 DeltoidNormal(float x){return new Vector3(x>=0f?.70f:-.70f,0f,.71f);}

        /// <summary>Female face correction in UV units (positive = marks move up the face).</summary>
        internal const float FemaleFaceShift=.045f;
        private static Vector2 Project(Part part, Vector3 p, Vector2 originalUv)
        {
            switch (part)
            {
                case Part.Front:
                case Part.Back:
                case Part.Arms:
                    return new Vector2((p.x + .9f) / 1.8f, p.z / 2.10f);
                case Part.Side:
                {
                    float sg=p.x>=0f?1f:-1f;
                    Vector3 d=p-DeltoidCentre(p.x);
                    Vector3 up=new Vector3(-sg*.71f,0f,.70f);   // in the plane of the circle, perpendicular to its normal
                    return new Vector2(.5f+d.y/.16f,.5f+Vector3.Dot(d,up)/.16f);
                }
                case Part.Top:
                    return new Vector2((p.x + .42f) / .84f, (p.y + .19f) / .38f);
                default: return originalUv;
            }
        }

        /// <summary>
        /// One physically complete circumferential strip on each skinned leg,
        /// clipped against the real original surface; no 2D front projection.
        /// All other markings keep their existing approved assets unchanged.
        /// </summary>
        private void AddLegBand(SkinnedMeshRenderer source, Part part, bool zUp)
        {
            Mesh shell=ShrineLegBandProjector.Make(source,zUp,part==Part.Thigh);
            if (!shell) return;
            GameObject go=new GameObject("SHRINE_Fallen_Complete_" + part + "_Band");
            go.transform.SetParent(source.transform,false);
            SkinnedMeshRenderer renderer=go.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh=shell;
            renderer.sharedMaterial=partMaterial[(int)part];
            renderer.enabled=false;
            skinInk.Add(source,shell,partMaterial[(int)part]);
            renderer.bones=source.bones;
            renderer.rootBone=source.rootBone;
            renderer.localBounds=source.localBounds;
            renderer.updateWhenOffscreen=source.updateWhenOffscreen;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            go.SetActive(false);
            overlays.Add(new Overlay { gameObject=go, mesh=shell, source=source });
        }

        private void AddOverlay(SkinnedMeshRenderer source, Part part, bool zUp)
        {
            if (part == Part.Thigh || part == Part.Ankle)
            {
                AddLegBand(source, part, zUp);
                return;
            }
            Mesh mesh = source.sharedMesh;
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector2[] originalUv = mesh.uv;
            BoneWeight[] weights = mesh.boneWeights;
            if (vertices.Length == 0 || mesh.bindposes.Length == 0) return;
            if (part == Part.Head && (originalUv == null || originalUv.Length != vertices.Length)) return;
            // R63: positions in the art's coordinates, computed once; on a female body each is first carried onto
            // the male skeleton the art was drawn for (ShrineFemaleMarkWarp), so the marks land where his do.
            var canon = new Vector3[vertices.Length];
            for (int v = 0; v < vertices.Length; v++) canon[v] = Canon(vertices[v], zUp, mesh.bounds);
            if (part != Part.Head && IsFemale(source))
            {
                // R65: her vertices carried onto the male skeleton through her own bind poses; that path needs no
                // mirroring, so R61b's front-to-back flip of her hands is turned off when it succeeds.
                try { if (ShrineFemaleMarkWarp.Apply(source, mesh, vertices, canon)) flipDepth = false; }
                catch (Exception e) { Debug.LogWarning("[SHRINE MARKINGS] Female warp skipped: " + e.Message); }
            }
            var outVertices = new List<Vector3>(1024);
            var outNormals = new List<Vector3>(1024);
            var outUv = new List<Vector2>(1024);
            var skinUv = new List<Vector2>(1024);
            var outWeights = new List<BoneWeight>(1024);
            var triangles = new List<int>(1024);
            // The face art was drawn on the male head's UV layout; the female head's face sits higher
            // in UV space, so the marks landed too low. Shift the lookup for female heads.
            Vector2 headShift=Vector2.zero;
            if(part==Part.Head)
            {
                Creature owner=source.GetComponentInParent<Creature>();
                string id=owner&&owner.data!=null?owner.data.id:"";
                if(id.IndexOf("Female",System.StringComparison.OrdinalIgnoreCase)>=0)headShift=new Vector2(0f,-FemaleFaceShift);
            }
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                Material subMaterial = source.sharedMaterials != null && sub < source.sharedMaterials.Length
                    ? source.sharedMaterials[sub] : null;
                if (!IsSkinMaterial(subMaterial)) continue;   // R63: only skin, never the armour on the same mesh
                int[] indices = mesh.GetTriangles(sub);
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    Vector3 pa = canon[a];
                    Vector3 pb = canon[b];
                    Vector3 pc = canon[c];
                    Vector3 normal = Vector3.Cross(pb - pa, pc - pa).normalized;
                    if (flipDepth) normal = -normal;   // mirroring flips the winding
                    Vector3 centre = (pa + pb + pc) / 3f;
                    if (part == Part.Head)
                    {
                        // v0.8.31's fixed global 1.795m cutoff could erase the
                        // chin on a Quest local-coordinate Head_LOD1. Clip just
                        // the low neck band relative to that actual head mesh.
                        float bottom=ModelPosition(mesh.bounds.min,zUp).z;
                        float height=zUp ? mesh.bounds.size.z : mesh.bounds.size.y;
                        float ratio=(centre.z-bottom)/Mathf.Max(height,.01f);
                        if(ratio<.14f)continue;
                    }
                    else if (part == Part.Thigh || part == Part.Ankle)
                    {
                        float bottom=ModelPosition(mesh.bounds.min,zUp).z;
                        float height=zUp ? mesh.bounds.size.z : mesh.bounds.size.y;
                        float ratio=(centre.z-bottom)/Mathf.Max(height,.01f);
                        if(part==Part.Thigh && (ratio<.52f || ratio>.82f))continue;
                        if(part==Part.Ankle && (ratio<.06f || ratio>.25f))continue;
                    }
                    else if (!Include(part, centre, normal)) continue;
                    int[] corners = {a, b, c};
                    for (int n = 0; n < 3; n++)
                    {
                        int vi = corners[n];
                        Vector3 originalNormal = normals != null && normals.Length == vertices.Length
                            ? normals[vi] : Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).normalized;
                        outVertices.Add(vertices[vi]);
                        skinUv.Add(originalUv[vi]);
                        outNormals.Add(originalNormal);
                        if(part==Part.Thigh || part==Part.Ankle)
                        {
                            Vector3 pos=CanonicalPosition(vertices[vi],zUp,mesh.bounds);
                            Vector3 start=ModelPosition(mesh.bounds.min,zUp);
                            float height=zUp ? mesh.bounds.size.z : mesh.bounds.size.y;
                            // Map each actual Leg_LOD1 vertex into custom ink
                            // with the source mesh's own stable local bounds.
                            outUv.Add(new Vector2(
                                Mathf.Clamp01((pos.x-start.x)/Mathf.Max(.01f,mesh.bounds.size.x)),
                                Mathf.Clamp01((pos.z-start.z)/Mathf.Max(.01f,height))));
                        }
                        else
                            outUv.Add(Project(part, canon[vi],
                                part == Part.Head ? originalUv[vi]+headShift : Vector2.zero));
                        outWeights.Add(weights[vi]);
                        triangles.Add(triangles.Count);
                    }
                }
            }
            if (triangles.Count == 0) return;
            var shell = new Mesh();
            shell.name = "SHRINE Fallen skinned tattoo " + part;
            if (outVertices.Count > 65535) shell.indexFormat = IndexFormat.UInt32;
            shell.SetVertices(outVertices);
            shell.SetNormals(outNormals);
            shell.SetUVs(0, outUv);
            shell.SetUVs(1, skinUv);
            shell.boneWeights = outWeights.ToArray();
            shell.bindposes = mesh.bindposes;
            shell.SetTriangles(triangles.ToArray(), 0);
            shell.bounds = mesh.bounds;

            GameObject go = new GameObject("SHRINE_Fallen_Tattoo_" + part);
            go.transform.SetParent(source.transform, false);
            var renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = shell;
            renderer.sharedMaterial = partMaterial[(int)part];
            renderer.enabled=false;
            skinInk.Add(source,shell,partMaterial[(int)part]);
            renderer.bones = source.bones;
            renderer.rootBone = source.rootBone;
            renderer.localBounds = source.localBounds;
            renderer.updateWhenOffscreen = source.updateWhenOffscreen;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.SetActive(false);
            overlays.Add(new Overlay { gameObject = go, mesh = shell, source = source });
        }
    }
}
