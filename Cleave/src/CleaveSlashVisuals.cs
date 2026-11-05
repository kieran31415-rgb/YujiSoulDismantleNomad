using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Cleave 1.7: animated, shrine-inspired slash ribbon. Not a physical
    /// wound renderer. Blade & Sorcery's own native sword collision still
    /// applies Minor wounds and blood; Zandatsu still handles Strong cuts.
    ///
    /// Drawn immediately at full length over the struck body part, with
    /// sharp feathered ends, a black centre and narrow white edges. It
    /// holds, then the two ends retreat to the point of impact.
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
        private const float MinorLife = 0.34f;
        private const float StrongLife = 0.42f;

        // Prior Minor Cleave was limited to 0.23-0.85m. That looked tiny.
        // New streaks reach across torsos, extending well beyond the
        // touching hand and the contacted limb like the shrine reference.
        private const float MinorProjectedWidthMultiplier = 2.55f;
        private const float MinorMinimumLength = 0.90f;
        private const float MinorMaximumLength = 1.95f;
        private const float StrongProjectedWidthMultiplier = 3.15f;
        private const float StrongMinimumLength = 1.40f;
        private const float StrongMaximumLength = 2.80f;

        private const float MinorBlackWidth = 0.012f;
        private const float MinorOutlineWidth = 0.018f;
        private const float StrongBlackWidth = 0.044f;
        private const float StrongOutlineWidth = 0.058f;

        private Mesh outerMesh;
        private Mesh innerMesh;
        private Material whiteMaterial;
        private Material blackMaterial;
        private bool shaderWarned;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            CleaveHitBus.MinorLanded += OnMinor;
            CleaveHitBus.StrongQueued += OnStrong;
            PrepareMaterials();
        }

        private void PrepareMaterials()
        {
            if (outerMesh && innerMesh && whiteMaterial && blackMaterial)
                return;
            Shader shader = Shader.Find("Unlit/Transparent");
            if (!shader) shader = Shader.Find("Sprites/Default");
            if (!shader)
            {
                if (!shaderWarned)
                    Debug.LogWarning("[Cleave 1.7] Slash shader not found");
                shaderWarned = true;
                return;
            }

            if (!outerMesh) outerMesh = CleaveShrineSlashShape.Create(true);
            if (!innerMesh) innerMesh = CleaveShrineSlashShape.Create(false);
            if (!whiteMaterial)
            {
                whiteMaterial = new Material(shader);
                whiteMaterial.name = "Cleave1_7WhiteEdge";
                whiteMaterial.color = new Color(1f, 1f, 1f, 0.98f);
                whiteMaterial.renderQueue = 4000;
            }
            if (!blackMaterial)
            {
                blackMaterial = new Material(shader);
                blackMaterial.name = "Cleave1_7InkCore";
                blackMaterial.color = Color.black;
                blackMaterial.renderQueue = 4001;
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
                    : hit.scattered
                        // A flurry of compact, individually angled marks
                        // after one second; regular Light Cleave stays as-is.
                        ? Mathf.Clamp(width * 1.15f, 0.36f, 0.72f)
                        : Mathf.Clamp(width * MinorProjectedWidthMultiplier,
                            MinorMinimumLength, MinorMaximumLength);

                // Centre through the target's body, not in front of the
                // player's hand. Restrict movement from the actual hit
                // so the slash still starts where native sword damage lands.
                float along = Vector3.Dot(bounds.center - hit.position, direction);
                Vector3 centre = hit.scattered
                    ? hit.position
                    : hit.position + direction * Mathf.Clamp(
                        along, -width * 0.30f, width * 0.30f);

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

                root = new GameObject(strong
                    ? "Cleave1_7StrongShrineSlash" :
                      "Cleave1_7MinorShrineSlash");
                root.transform.position = centre + outward * 0.015f +
                    view * 0.006f;
                root.transform.rotation = Quaternion.LookRotation(forward, across);
                // Geometry is already tapered in both meshes. The local X
                // axis stays straight, preserving the exact wrist orientation.
                MeshRenderer white = AddLayer(root.transform, "RaggedWhiteEdge",
                    outerMesh, whiteMaterial, length,
                    strong ? StrongOutlineWidth : MinorOutlineWidth, 0f);
                MeshRenderer black = AddLayer(root.transform, "BlackInkCore",
                    innerMesh, blackMaterial, length,
                    strong ? StrongBlackWidth : MinorBlackWidth, 0.0015f);

                CleaveShrineSlashAnimation animation =
                    root.AddComponent<CleaveShrineSlashAnimation>();
                animation.Configure(white, black, strong);
                if (active.Count >= MaximumSimultaneous)
                {
                    DestroyFlash(active[0]);
                    active.RemoveAt(0);
                }
                active.Add(new Flash
                {
                    root = root,
                    expiry = Time.time + (strong ? StrongLife : MinorLife) + 0.06f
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
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Flash flash = active[i];
                if (flash.root && Time.time < flash.expiry) continue;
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
            outerMesh = null;
            innerMesh = null;
            whiteMaterial = null;
            blackMaterial = null;
            base.ScriptUnload();
        }
    }
}
