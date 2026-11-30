using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Thin, clean cosmetic blade flash over the REAL contact. Only its look
    /// changes; native wound/HP, Cleave contact and Zandatsu stay independent.
    /// Ink-like dark centre, silver pinline edge, tapered endpoints.
    /// </summary>
    public sealed class CleaveSlashVisuals : ThunderScript
    {
        private sealed class Flash
        {
            public GameObject root;
            public float expiry;
        }

        private readonly List<Flash> active = new List<Flash>(18);
        private const int MaximumSimultaneous = 18;
        private const float MinorLife = 0.19f;
        private const float StrongLife = 0.37f;

        // Match the struck limb rather than stretching past the character.
        // These are metres of VFX ONLY, not damage reach / collision volumes.
        private const float MinorProjectedWidthMultiplier = 1.12f;
        private const float MinorMinimumLength = 0.28f;
        private const float MinorMaximumLength = 0.98f;
        private const float StrongProjectedWidthMultiplier = 1.60f;
        private const float StrongMinimumLength = 0.65f;
        private const float StrongMaximumLength = 2.05f;

        // Razor-like profile; a separate, fine rim makes the edge legible in VR.
        private const float MinorBlackWidth = 0.0055f;
        private const float MinorOutlineWidth = 0.0085f;
        private const float StrongBlackWidth = 0.019f;
        private const float StrongOutlineWidth = 0.029f;

        private Mesh outerMesh;
        private Mesh innerMesh;
        private Mesh outerSharp;
        private Mesh innerSharp;
        // Cleave (not Dismantle): narrower, pointed cut.
        private const float CleaveWidthScale = 0.5f;
        private Material whiteMaterial;
        private Material blackMaterial;
        // High VFX: a soft wide sheen behind each slash.
        private Material glowMaterial;
        private bool shaderWarned;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            ShrineNomad.ShrineLoopGuard.Register(this);
            CleaveHitBus.MinorLanded += OnMinor;
            CleaveHitBus.StrongQueued += OnStrong;
            PrepareMaterials();
        }

        private void PrepareMaterials()
        {
            if (outerMesh && innerMesh && whiteMaterial && blackMaterial)
                return;
            // Sprites/Default is available on Quest and avoids the one-sided
            // disappearing strips seen with Unlit/Transparent on some builds.
            Shader shader = Shader.Find("Sprites/Default");
            if (!shader) shader = Shader.Find("Unlit/Transparent");
            if (!shader)
            {
                if (!shaderWarned)
                    Debug.LogWarning("[Cleave 1.7] Slash shader not found");
                shaderWarned = true;
                return;
            }

            if (!outerMesh) outerMesh = CleaveShrineSlashShape.Create(true);
            if (!innerMesh) innerMesh = CleaveShrineSlashShape.Create(false);
            if (!outerSharp) outerSharp = CleaveShrineSlashShape.Create(true, true);
            if (!innerSharp) innerSharp = CleaveShrineSlashShape.Create(false, true);
            if (!whiteMaterial)
            {
                whiteMaterial = new Material(shader);
                whiteMaterial.name = "SHRINE Razor Silver Edge";
                whiteMaterial.color = new Color(.82f, .87f, .95f, .66f);
                whiteMaterial.renderQueue = 4000;
            }
            if (!blackMaterial)
            {
                blackMaterial = new Material(shader);
                blackMaterial.name = "SHRINE Razor Ink Core";
                blackMaterial.color = new Color(.008f, .009f, .014f, .96f);
                blackMaterial.renderQueue = 4001;
            }
            if (!glowMaterial)
            {
                glowMaterial = new Material(shader);
                glowMaterial.name = "SHRINE Razor Sheen";
                glowMaterial.color = new Color(1f, 1f, 1f, .16f);
                glowMaterial.renderQueue = 3999;
            }
        }

        private void OnMinor(CleaveHitInfo hit) { Show(hit, false); }
        private void OnStrong(CleaveHitInfo hit) { Show(hit, true); }

        private void Show(CleaveHitInfo hit, bool strong)
        {
            if (!hit.Valid || !hit.collider) return;
            if (!outerMesh || !innerMesh || !whiteMaterial || !blackMaterial)
                PrepareMaterials();
            if (!outerMesh || !innerMesh || !whiteMaterial || !blackMaterial)
                return;

            whiteMaterial.color = ShrineNomad.ShrineDismantleVisibility.Rim(new Color(.82f, .87f, .95f, .66f));
            blackMaterial.color = ShrineNomad.ShrineDismantleVisibility.Core(new Color(.008f, .009f, .014f, .96f));
            GameObject root = null;
            try
            {
                Vector3 outward = hit.outward.normalized;
                Vector3 direction = Vector3.ProjectOnPlane(
                    hit.surfaceLine, outward);
                if (direction.sqrMagnitude < 0.0001f) return;
                direction.Normalize();

                // Measure projected body width along the actual wrist line.
                // Never depend on skin-triangle tracing: the art is a straight
                // energetic cut, not an imprint bending around the model.
                Bounds bounds = hit.collider.bounds;
                Vector3 e = bounds.extents;
                float width = 2f * (
                    Mathf.Abs(direction.x) * e.x +
                    Mathf.Abs(direction.y) * e.y +
                    Mathf.Abs(direction.z) * e.z);
                float length = strong
                    ? Mathf.Clamp(width * StrongProjectedWidthMultiplier,
                        StrongMinimumLength, StrongMaximumLength)
                    : Mathf.Clamp(width * MinorProjectedWidthMultiplier,
                        MinorMinimumLength, MinorMaximumLength);
                // Cleave callers retain their short, precise length. Dismantle callers
                // explicitly request the original larger footprint; neither
                // system changes its short 0.19/0.25-second fade.
                length *= Mathf.Clamp(hit.visualLengthMultiplier, 1f, 4.5f);
                // Dismantle callers set a length multiplier above 1; Cleave leaves it at 1.
                bool cleave = hit.visualLengthMultiplier <= 1.01f;

                // Centre through the target's body, not in front of the
                // player's hand. Restrict movement from the actual hit
                // so the slash still starts where native sword damage lands.
                float along = Vector3.Dot(bounds.center - hit.position, direction);
                Vector3 centre = !strong
                    ? hit.position
                    : hit.position + direction * Mathf.Clamp(
                        along, -width * 0.12f, width * 0.12f);

                // Yuji Visuals: a landed Cleave is a scissor cut, not the razor flash (it applies Impact / Big Cleave itself).
                if (strong && cleave && ShrineNomad.ShrineAppearanceSettings.YujiVisuals)
                {
                    CleaveScissorCut.Spawn(centre, direction, outward, length);
                    return;
                }
                // Visual Intensity (Impact and High VFX): a landed Cleave stays 2x as long and is 80% longer;
                // a Dismantle's cut on the body stays 80% longer (its length grows only a little).
                bool impact = ShrineNomad.ShrineVfx.IsImpact;
                float lifeScale = !impact ? 1f : cleave ? 2f : 1.8f;
                length *= cleave && impact ? 1.8f : ShrineNomad.ShrineVfx.Scale(1.15f, 1.3f);
                // Visuals > Big Cleave Effect: Cleave lasts 2x longer, 2x longer and 2x thicker (stacks).
                bool bigCleave = cleave && ShrineNomad.ShrineDismantleVisibility.BigCleave;
                if (bigCleave) { lifeScale *= 2f; length *= 2f; }

                Camera camera = Camera.main;
                Vector3 view = camera
                    ? camera.transform.position - centre : outward;
                if (view.sqrMagnitude < 0.0001f) view = outward;
                view.Normalize();
                Vector3 across = Vector3.Cross(view, direction);
                if (across.sqrMagnitude < 0.0001f)
                    across = Vector3.Cross(outward, direction);
                if (across.sqrMagnitude < 0.0001f)
                    across = Vector3.Cross(Vector3.up, direction);
                if (across.sqrMagnitude < 0.0001f)
                    across = Vector3.Cross(Vector3.right, direction);
                across.Normalize();
                Vector3 forward = Vector3.Cross(direction, across).normalized;
                float thickness=hit.visualThicknessMultiplier<=0f ? 1f :
                    Mathf.Clamp(hit.visualThicknessMultiplier,.90f,1.75f);
                thickness *= ShrineNomad.ShrineVfx.Scale(1.25f, 1.5f) * (bigCleave ? 2f : 1f);

                // R60 High VFX: the cut is drawn by the textured VFX driver (anti-aliased, glowing, drawn across in a
                // blink, white-hot cooling to ink) - same length, widths, life and hold as below; no objects per hit.
                if (ShrineNomad.ShrineVfx.IsHigh)
                {
                    float widthScale = thickness * (cleave ? CleaveWidthScale : 1f);
                    float beat = Mathf.Clamp(lifeScale, .5f, 4f);
                    ShrineNomad.ShrineVfx.Cut(centre + outward * 0.006f + view * 0.002f, direction, across, length,
                        (strong ? StrongBlackWidth : MinorBlackWidth) * widthScale,
                        (strong ? StrongOutlineWidth : MinorOutlineWidth) * widthScale,
                        (strong ? 0.25f : 0.19f) * beat, (strong ? 0.050f : 0.035f) * beat,
                        strong ? (cleave ? .035f : .04f) : .03f, cleave);
                    return;
                }

                root = new GameObject(strong
                    ? "Cleave1_7StrongShrineSlash" :
                      "Cleave1_7MinorShrineSlash");
                // Near the flesh surface, not floating centimetres in front.
                root.transform.position = centre + outward * 0.006f +
                    view * 0.002f;
                root.transform.rotation = Quaternion.LookRotation(forward, across);
                // Geometry is already tapered in both meshes. The local X
                // axis stays straight, preserving the exact wrist orientation.
                MeshRenderer white = AddLayer(root.transform, "SilverPinline",
                    cleave ? outerSharp : outerMesh, whiteMaterial, length,
                    (strong ? StrongOutlineWidth : MinorOutlineWidth)*thickness*(cleave ? CleaveWidthScale : 1f), 0f);
                MeshRenderer black = AddLayer(root.transform, "BlackRazor",
                    cleave ? innerSharp : innerMesh, blackMaterial, length,
                    (strong ? StrongBlackWidth : MinorBlackWidth)*thickness*(cleave ? CleaveWidthScale : 1f), 0.0015f);

                MeshRenderer sheen = null;
                if (ShrineNomad.ShrineVfx.IsHigh && glowMaterial)
                    sheen = AddLayer(root.transform, "Sheen",
                        cleave ? outerSharp : outerMesh, glowMaterial, length * 1.04f,
                        (strong ? StrongOutlineWidth : MinorOutlineWidth)*thickness*(cleave ? CleaveWidthScale : 1f)*3.2f, -0.001f);

                CleaveShrineSlashAnimation animation =
                    root.AddComponent<CleaveShrineSlashAnimation>();
                animation.Configure(white, black, strong, sheen, lifeScale);
                if (active.Count >= MaximumSimultaneous)
                {
                    DestroyFlash(active[0]);
                    active.RemoveAt(0);
                }
                active.Add(new Flash
                {
                    root = root,
                    expiry = ShrineNomad.ShrineFocusTime.Now + (strong ? StrongLife : MinorLife) * lifeScale + 0.06f
                });
            }
            catch (Exception error)
            {
                if (root) UnityEngine.Object.Destroy(root);
                Debug.LogWarning("[Cleave 1.7] Animated slash skipped: " +
                    error.Message);
            }
        }

        private MeshRenderer AddLayer(Transform root, string name,
            Mesh mesh, Material material, float length, float width, float z)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(root, false);
            child.transform.localPosition = new Vector3(0f, 0f, z);
            child.transform.localRotation = Quaternion.identity;
            child.transform.localScale = new Vector3(length, width, 1f);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            if (!ShrineNomad.ShrineLoopGuard.Enter(this)) return;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Flash flash = active[i];
                if (flash.root && ShrineNomad.ShrineFocusTime.Now < flash.expiry) continue;
                DestroyFlash(flash);
                active.RemoveAt(i);
            }
        }

        private static void DestroyFlash(Flash flash)
        {
            if (flash != null && flash.root)
                UnityEngine.Object.Destroy(flash.root);
        }

        public override void ScriptUnload()
        {
            CleaveHitBus.MinorLanded -= OnMinor;
            CleaveHitBus.StrongQueued -= OnStrong;
            foreach (Flash flash in active) DestroyFlash(flash);
            active.Clear();

            if (outerMesh) UnityEngine.Object.Destroy(outerMesh);
            if (innerMesh) UnityEngine.Object.Destroy(innerMesh);
            if (whiteMaterial) UnityEngine.Object.Destroy(whiteMaterial);
            if (blackMaterial) UnityEngine.Object.Destroy(blackMaterial);
            if (glowMaterial) UnityEngine.Object.Destroy(glowMaterial);
            glowMaterial = null;
            outerMesh = null;
            innerMesh = null;
            whiteMaterial = null;
            blackMaterial = null;
            base.ScriptUnload();
        }
    }
}
