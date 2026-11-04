using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Cleave 1.6: crisp world-space sword-like slash.
    /// One straight, fixed-axis streak that spans 150% of the contacted
    /// body-part collider width along the wrist-defined slash direction.
    /// This is NOT a wound or blood effect: the game provides native damage,
    /// wound reveals and blood independently.
    ///
    /// Neither the skinned surface nor the collider triangulation is used
    /// to bend the slash. A little overhang outside the limb is intentional.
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
        private const float Lifetime = 0.155f;
        private const float RelativeSlashLength = 1.50f;

        // Thin Minor Cleave, substantially bolder Strong Cleave.
        private const float MinorBlackWidth = 0.009f;
        private const float MinorOutlineWidth = 0.014f;
        private const float StrongBlackWidth = 0.034f;
        private const float StrongOutlineWidth = 0.046f;

        private Mesh sharedQuad;
        private Material whiteMaterial, blackMaterial;
        private bool shaderWarned;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            CleaveHitBus.MinorLanded += OnMinor;
            CleaveHitBus.StrongQueued += OnStrong;
            InitializeRenderResources();
        }

        private void InitializeRenderResources()
        {
            if (sharedQuad) return;
            Shader shader = Shader.Find("Unlit/Transparent");
            if (!shader) shader = Shader.Find("Sprites/Default");
            if (!shader)
            {
                if (!shaderWarned)
                    Debug.LogWarning("[Cleave 1.6] Unlit slash shader unavailable");
                shaderWarned = true;
                return;
            }

            sharedQuad = new Mesh { name = "Cleave1_6StraightSlashQuad" };
            sharedQuad.vertices = new Vector3[]
            {
                new Vector3(-0.5f,-0.5f,0f), new Vector3(0.5f,-0.5f,0f),
                new Vector3(0.5f,0.5f,0f), new Vector3(-0.5f,0.5f,0f)
            };
            sharedQuad.uv = new Vector2[]
            {
                Vector2.zero, Vector2.right, Vector2.one, Vector2.up
            };
            // Both sides are drawable regardless of camera angle.
            sharedQuad.triangles = new int[]
            {
                0,1,2, 0,2,3, 2,1,0, 3,2,0
            };
            sharedQuad.RecalculateBounds();

            whiteMaterial = new Material(shader);
            whiteMaterial.name = "Cleave1_6WhiteEdge";
            whiteMaterial.color = new Color(1f,1f,1f,0.99f);
            whiteMaterial.renderQueue = 4000;
            blackMaterial = new Material(shader);
            blackMaterial.name = "Cleave1_6BlackCore";
            blackMaterial.color = new Color(0f,0f,0f,1f);
            blackMaterial.renderQueue = 4001;
        }

        private void OnMinor(CleaveHitInfo hit) { Show(hit, false); }
        private void OnStrong(CleaveHitInfo hit) { Show(hit, true); }

        private void Show(CleaveHitInfo hit, bool strong)
        {
            if (!hit.Valid || !hit.collider) return;
            if (!sharedQuad || !blackMaterial || !whiteMaterial)
                InitializeRenderResources();
            if (!sharedQuad || !blackMaterial || !whiteMaterial) return;

            try
            {
                Vector3 direction = hit.surfaceLine.normalized;
                Vector3 normal = hit.outward.normalized;
                // Use the wrist axis at the moment of the cut, and preserve
                // it as one perfectly STRAIGHT direction through the effect.
                direction = Vector3.ProjectOnPlane(direction, normal);
                if (direction.sqrMagnitude < 0.0001f) return;
                direction.Normalize();

                Bounds bounds = hit.collider.bounds;
                Vector3 e = bounds.extents;
                float bodyWidth = 2f * (
                    Mathf.Abs(direction.x) * e.x +
                    Mathf.Abs(direction.y) * e.y +
                    Mathf.Abs(direction.z) * e.z);
                // 1.5x the projected body-part width: roughly 25% overhang
                // at each end when centred, i.e. 50% additional length.
                float length = Mathf.Clamp(
                    bodyWidth * RelativeSlashLength,
                    strong ? 0.42f : 0.23f,
                    strong ? 1.25f : 0.85f);
                float projectedOffset = Vector3.Dot(
                    bounds.center - hit.position, direction);
                Vector3 centre = hit.position + direction * Mathf.Clamp(
                    projectedOffset, -bodyWidth * 0.30f, bodyWidth * 0.30f);

                Camera camera = Camera.main;
                Vector3 view = camera
                    ? (camera.transform.position - centre) : normal;
                if (view.sqrMagnitude < 0.001f) view = normal;
                view.Normalize();

                // Make the quad face the viewer without twisting or bending
                // its long X-axis away from the actual wrist direction.
                Vector3 across = Vector3.Cross(view, direction);
                if (across.sqrMagnitude < 0.00001f)
                    across = Vector3.Cross(normal, direction);
                if (across.sqrMagnitude < 0.00001f)
                    across = Vector3.Cross(Vector3.up, direction);
                if (across.sqrMagnitude < 0.00001f)
                    across = Vector3.Cross(Vector3.right, direction);
                across.Normalize();
                Vector3 facing = Vector3.Cross(direction, across).normalized;

                GameObject root = new GameObject(
                    strong ? "Cleave1_6StrongStraightSlash" :
                             "Cleave1_6MinorStraightSlash");
                // Place the straight line just in front of the tangent
                // surface: it intentionally extends OUTSIDE the body.
                root.transform.position = centre + normal * 0.016f +
                    view * 0.005f;
                root.transform.rotation = Quaternion.LookRotation(
                    facing, across);
                AddLayer(root.transform, "WhiteOutline", whiteMaterial,
                    length, strong ? StrongOutlineWidth : MinorOutlineWidth,
                    0f);
                AddLayer(root.transform, "BlackCore", blackMaterial,
                    length, strong ? StrongBlackWidth : MinorBlackWidth,
                    0.0015f);

                if (active.Count >= MaximumSimultaneous)
                {
                    Remove(active[0]);
                    active.RemoveAt(0);
                }
                active.Add(new Flash
                {
                    root = root,
                    expiry = Time.time + Lifetime
                });
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.6] Straight slash skipped: " +
                    error.Message);
            }
        }

        private void AddLayer(Transform root, string name,
            Material material, float length, float width, float front)
        {
            GameObject layer = new GameObject(name);
            layer.transform.SetParent(root, false);
            layer.transform.localPosition = new Vector3(0f, 0f, front);
            layer.transform.localRotation = Quaternion.identity;
            layer.transform.localScale = new Vector3(length, width, 1f);
            layer.AddComponent<MeshFilter>().sharedMesh = sharedQuad;
            layer.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            for (int i = active.Count - 1; i >= 0; --i)
            {
                if (Time.time < active[i].expiry && active[i].root) continue;
                Remove(active[i]);
                active.RemoveAt(i);
            }
        }

        private static void Remove(Flash flash)
        {
            if (flash != null && flash.root)
                UnityEngine.Object.Destroy(flash.root);
        }

        public override void ScriptUnload()
        {
            CleaveHitBus.MinorLanded -= OnMinor;
            CleaveHitBus.StrongQueued -= OnStrong;
            foreach (Flash flash in active) Remove(flash);
            active.Clear();
            if (sharedQuad) UnityEngine.Object.Destroy(sharedQuad);
            if (whiteMaterial) UnityEngine.Object.Destroy(whiteMaterial);
            if (blackMaterial) UnityEngine.Object.Destroy(blackMaterial);
            sharedQuad = null;
            whiteMaterial = null;
            blackMaterial = null;
            CleaveSkinProjector.ClearCache();
            base.ScriptUnload();
        }
    }
}
