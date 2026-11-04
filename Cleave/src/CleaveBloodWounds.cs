using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    public sealed class CleaveSurfaceStroke
    {
        public Transform parent;
        public Vector3[] localPoints;
        public Vector3[] localNormals;
        public Collider collider;
    }

    /// <summary>
    /// Project the same wrist-defined surface line used by Zandatsu onto
    /// the contacted ragdoll collider. The sampler is shared by both the
    /// persistent Minor wound and the transient Cleave slash flash.
    /// A fallback to ClosestPoint is used only if raycasting misses.
    /// </summary>
    public static class CleaveStrokeProjector
    {
        private const int Samples = 13;
        private static Material bloodMaterial;
        private static Mesh dropMesh;

        public static bool TryBuild(CleaveHitInfo hit, float targetLength,
            out CleaveSurfaceStroke stroke)
        {
            stroke = null;
            if (!hit.Valid) return false;
            Collider collider = hit.collider;
            Transform parent = collider.attachedRigidbody
                ? collider.attachedRigidbody.transform : collider.transform;
            if (!parent) return false;

            Vector3 normal = hit.outward.normalized;
            Vector3 tangent = Vector3.ProjectOnPlane(hit.surfaceLine, normal);
            if (tangent.sqrMagnitude < 1e-5f) return false;
            tangent.Normalize();

            // Limbs stay short; broad torso surfaces allow a longer slash.
            float limit = Mathf.Clamp(collider.bounds.extents.magnitude * 1.10f,
                0.13f, 0.57f);
            float length = Mathf.Min(targetLength, limit);
            Vector3[] localPoints = new Vector3[Samples];
            Vector3[] localNormals = new Vector3[Samples];
            for (int i = 0; i < Samples; i++)
            {
                float u = (i / (float)(Samples - 1) - 0.5f) * length;
                Vector3 expected = hit.position + tangent * u;
                RaycastHit result;
                Vector3 surface;
                Vector3 faceNormal;
                Ray search = new Ray(expected + normal * 0.20f, -normal);
                if (collider.Raycast(search, out result, 0.42f))
                {
                    surface = result.point;
                    faceNormal = result.normal;
                }
                else
                {
                    surface = collider.ClosestPoint(expected + normal * 0.025f);
                    faceNormal = expected + normal * 0.025f - surface;
                    if (faceNormal.sqrMagnitude < 1e-6f) faceNormal = normal;
                }
                faceNormal.Normalize();
                if (Vector3.Dot(faceNormal, normal) < 0.10f)
                    faceNormal = normal;
                localPoints[i] = parent.InverseTransformPoint(surface);
                localNormals[i] = parent.InverseTransformDirection(faceNormal).normalized;
            }

            if (Vector3.Distance(localPoints[0], localPoints[Samples - 1]) < 0.035f)
                return false;
            stroke = new CleaveSurfaceStroke
            {
                parent = parent, collider = collider,
                localPoints = localPoints, localNormals = localNormals
            };
            return true;
        }

        public static GameObject Ribbon(CleaveSurfaceStroke stroke,
            float width, Color tint, float lift, string name)
        {
            if (stroke == null || !stroke.parent || stroke.localPoints == null)
                return null;
            Shader shader = Shader.Find("Unlit/Transparent");
            if (!shader) shader = Shader.Find("Sprites/Default");
            if (!shader) return null;
            Material material = new Material(shader);
            material.color = tint;
            material.renderQueue = 4000;
            GameObject root = new GameObject(name);
            root.transform.SetParent(stroke.parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            int count = stroke.localPoints.Length;
            Vector3[] vertices = new Vector3[count * 2];
            Vector2[] uv = new Vector2[count * 2];
            int[] triangles = new int[(count - 1) * 12];
            for (int i = 0; i < count; i++)
            {
                int last = Mathf.Max(0, i - 1);
                int next = Mathf.Min(count - 1, i + 1);
                Vector3 tangent = stroke.localPoints[next] -
                                  stroke.localPoints[last];
                if (tangent.sqrMagnitude < 1e-7f)
                    tangent = i > 0 ? stroke.localPoints[i] -
                        stroke.localPoints[i - 1] : Vector3.right;
                tangent.Normalize();
                Vector3 n = stroke.localNormals[i].normalized;
                Vector3 across = Vector3.Cross(n, tangent);
                if (across.sqrMagnitude < 1e-7f)
                    across = Vector3.Cross(n, Vector3.up);
                if (across.sqrMagnitude < 1e-7f)
                    across = Vector3.Cross(n, Vector3.right);
                across.Normalize();

                Vector3 center = stroke.localPoints[i] + n * lift;
                vertices[2 * i] = center - across * (width * 0.5f);
                vertices[2 * i + 1] = center + across * (width * 0.5f);
                float along = i / (float)(count - 1);
                uv[2 * i] = new Vector2(along, 0f);
                uv[2 * i + 1] = new Vector2(along, 1f);
                if (i == count - 1) continue;
                int a = 2 * i, b = a + 1, c = a + 2, d = a + 3;
                int p = i * 12;
                // Double-sided ribbons survive changes in camera orientation.
                triangles[p] = a; triangles[p+1] = b; triangles[p+2] = c;
                triangles[p+3] = b; triangles[p+4] = d; triangles[p+5] = c;
                triangles[p+6] = c; triangles[p+7] = b; triangles[p+8] = a;
                triangles[p+9] = c; triangles[p+10] = d; triangles[p+11] = b;
            }
            Mesh mesh = new Mesh();
            mesh.name = name + "Mesh";
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            MeshFilter filter = root.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            root.AddComponent<CleaveStrokeMeshOwner>().Configure(mesh, material);
            return root;
        }
    }

    public sealed class CleaveStrokeMeshOwner : MonoBehaviour
    {
        private Mesh mesh;
        private Material material;
        public void Configure(Mesh m, Material mat) { mesh = m; material = mat; }
        private void OnDestroy()
        {
            if (mesh) UnityEngine.Object.Destroy(mesh);
            if (material) UnityEngine.Object.Destroy(material);
        }
    }

    /// <summary>
    /// Cleave 1.2. Independent wound/bleed subscriber:
    /// each actual Minor hit leaves a dark-red, body-attached surface wound,
    /// periodically pulsing a tiny native gore effect when one exists.
    /// The system is capped for standalone Quest performance.
    /// Strong Cleave keeps Zandatsu's existing stump-blood pipeline.
    /// </summary>
    public sealed class CleaveBloodWounds : ThunderScript
    {
        private sealed class Wound
        {
            public GameObject mark;
            public bool nativeSwordEffect;
            public CleaveSkinTrace skinTrace;
            public Creature creature;
            public RagdollPart part;
            public Transform parent;
            public Vector3 localPoint;
            public Vector3 localNormal;
            public float born;
            public float bleedEnds;
            public float nextPulse;
            public int pulseCount;
        }

        private sealed class NativeBurst
        {
            public EffectInstance effect;
            public float endAt;
        }

        private readonly List<Wound> wounds = new List<Wound>();
        private readonly List<GameObject> drops = new List<GameObject>();
        private readonly List<NativeBurst> nativeBursts = new List<NativeBurst>();
        private float nextNativeBlood;
        private Material dropMaterial;
        private Mesh dropMesh;
        private float nextCleanup;
        private int dropSerial;

        private const int MaxWounds = 40;
        private const int MaxDrops = 46;
        private const float WoundLifetime = 95f;
        private const float BleedTime = 1.35f;
        private const int BloodPulses = 3;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            CleaveHitBus.MinorLanded += OnMinor;
            SetupDrops();
        }

        private void OnMinor(CleaveHitInfo hit)
        {
            if (!hit.Valid || !hit.creature || hit.creature.isPlayer) return;
            // The hit bus has already computed ONE surface path. Blood,
            // visible red lesion and flash all share it.
            CleaveSkinTrace skin = hit.skinTrace;
            CleaveSurfaceStroke fallback = hit.colliderTrace;
            if ((skin == null || !skin.Valid) && fallback == null) return;

            try
            {
                // If native Sword impact produced its own wound/reveal,
                // do not paint a second synthetic red wound on top.
                // If the Quest material has no native effect, fall back to
                // the existing skinned or collider-aligned injury.
                Color woundColour = new Color(0.40f, 0.012f, 0.020f, 0.95f);
                GameObject mark = hit.nativeWoundEffect
                    ? null
                    : skin != null && skin.Valid
                        ? skin.Ribbon(0.007f, woundColour, 0.0035f,
                            "CleaveMinorSkinnedWound")
                        : CleaveStrokeProjector.Ribbon(fallback, 0.007f,
                            woundColour, 0.0035f, "CleaveMinorFallbackWound");
                if (!hit.nativeWoundEffect && !mark) return;
                Transform parent = skin != null && skin.Valid
                    ? skin.renderer.transform : fallback.parent;
                Vector3 anchorPoint = skin != null && skin.Valid
                    ? skin.ContactWorldPosition : hit.position;
                Vector3 anchorNormal = skin != null && skin.Valid
                    ? skin.ContactNormal : hit.outward;

                Wound wound = new Wound
                {
                    mark = mark,
                    nativeSwordEffect = hit.nativeWoundEffect,
                    skinTrace = skin,
                    creature = hit.creature,
                    part = hit.part,
                    parent = parent,
                    localPoint = parent.InverseTransformPoint(anchorPoint),
                    localNormal = parent.InverseTransformDirection(
                        anchorNormal).normalized,
                    born = Time.time,
                    bleedEnds = Time.time + BleedTime,
                    nextPulse = Time.time,
                    pulseCount = 0
                };
                if (wounds.Count >= MaxWounds)
                {
                    Release(wounds[0]);
                    wounds.RemoveAt(0);
                }
                wounds.Add(wound);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.2] Wound projection failed: " +
                    error.Message);
            }
        }

        private void SetupDrops()
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (!shader) shader = Shader.Find("Unlit/Transparent");
            if (!shader) return;
            dropMaterial = new Material(shader);
            dropMaterial.color = new Color(0.62f, 0.008f, 0.017f, 0.94f);
            dropMaterial.renderQueue = 4000;
            dropMesh = new Mesh();
            dropMesh.name = "CleaveBloodDotMesh";
            dropMesh.vertices = new Vector3[] {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)};
            dropMesh.uv = new Vector2[] {
                Vector2.zero, Vector2.right, Vector2.one, Vector2.up};
            dropMesh.triangles = new int[] {0,1,2,0,2,3,2,1,0,3,2,0};
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            float time = Time.time;
            for (int i = wounds.Count - 1; i >= 0; i--)
            {
                Wound w = wounds[i];
                if (!w.creature || !w.parent ||
                    (!w.nativeSwordEffect && !w.mark) ||
                    time - w.born > WoundLifetime)
                {
                    Release(w);
                    wounds.RemoveAt(i);
                    continue;
                }
                if (w.pulseCount < BloodPulses && time <= w.bleedEnds &&
                    time >= w.nextPulse)
                {
                    w.pulseCount++;
                    w.nextPulse = time + 0.38f;
                    Pulse(w);
                }
            }
            // Explicitly end burst effects: the game's slice effects may
            // otherwise persist when driven outside a real dismemberment.
            for (int i = nativeBursts.Count - 1; i >= 0; i--)
            {
                NativeBurst burst = nativeBursts[i];
                if (time < burst.endAt) continue;
                StopNative(burst);
                nativeBursts.RemoveAt(i);
            }

            if (time > nextCleanup)
            {
                nextCleanup = time + 0.4f;
                for (int i = drops.Count - 1; i >= 0; i--)
                    if (!drops[i]) drops.RemoveAt(i);
            }
        }

        private void Pulse(Wound wound)
        {
            // Skinned scars have a bone-weighted midpoint. Bleeding follows
            // that same skin point even while the arm/torso animates.
            Vector3 point = wound.skinTrace != null && wound.skinTrace.Valid
                ? wound.skinTrace.ContactWorldPosition
                : wound.parent.TransformPoint(wound.localPoint);
            Vector3 outward = wound.skinTrace != null && wound.skinTrace.Valid
                ? wound.skinTrace.ContactNormal
                : wound.parent.TransformDirection(wound.localNormal).normalized;
            // A tiny guaranteed visible drip: no particle module or external
            // asset bundle is required for Quest. All drops lack colliders.
            SpawnDrop(point + outward * 0.011f, outward);

            // Use the game's existing gore effect *sparingly*, only when this
            // specific body part supplies one. Do not request a dismemberment
            // or force the creature into a sliced state.
            if (wound.pulseCount == 1 && Time.time >= nextNativeBlood)
            {
                nextNativeBlood = Time.time + 0.44f;
                try
                {
                    EffectData native = wound.part && wound.part.data != null
                        ? wound.part.data.sliceChildEffectData : null;
                    if (native != null)
                    {
                        EffectInstance fx = native.Spawn(point,
                            Quaternion.LookRotation(outward), wound.parent,
                            null, true, null, false, 0.18f, 0.70f);
                        if (fx != null)
                        {
                            fx.SetIntensity(0.18f);
                            fx.Play();
                            nativeBursts.Add(new NativeBurst
                            {
                                effect = fx, endAt = Time.time + 0.17f
                            });
                            // One short optional burst at a time; the
                            // guaranteed droplet/wound effect works alone.
                        }
                    }
                }
                catch (Exception error)
                {
                    Debug.LogWarning("[Cleave 1.2] Native blood unavailable: " +
                        error.Message);
                }
            }
        }

        private void SpawnDrop(Vector3 point, Vector3 outward)
        {
            if (!dropMaterial || !dropMesh) return;
            if (drops.Count >= MaxDrops)
            {
                if (drops[0]) UnityEngine.Object.Destroy(drops[0]);
                drops.RemoveAt(0);
            }
            GameObject go = new GameObject("CleaveMinorBloodDrop");
            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = dropMesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = dropMaterial;
            dropSerial++;
            float jitter = Mathf.Sin(dropSerial * 1.234f);
            float size = 0.008f + Mathf.Abs(jitter) * 0.007f;
            go.transform.position = point;
            go.transform.localScale = new Vector3(size, size * 1.4f, size);
            CleaveBloodDrop behaviour = go.AddComponent<CleaveBloodDrop>();
            behaviour.Init(outward * (0.07f + Mathf.Abs(jitter) * 0.07f) +
                Vector3.down * 0.09f +
                Vector3.right * (jitter * 0.04f), 0.72f);
            drops.Add(go);
        }

        private static void StopNative(NativeBurst burst)
        {
            try { if (burst != null && burst.effect != null)
                burst.effect.End(false, -1f); }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.2] Native blood stop: " + error.Message);
            }
        }

        private static void Release(Wound wound)
        {
            if (wound != null && wound.mark)
                UnityEngine.Object.Destroy(wound.mark);
        }

        public override void ScriptUnload()
        {
            CleaveHitBus.MinorLanded -= OnMinor;
            foreach (Wound wound in wounds) Release(wound);
            wounds.Clear();
            foreach (GameObject drop in drops)
                if (drop) UnityEngine.Object.Destroy(drop);
            drops.Clear();
            foreach (NativeBurst burst in nativeBursts) StopNative(burst);
            nativeBursts.Clear();
            CleaveSkinProjector.ClearCache();
            if (dropMaterial) UnityEngine.Object.Destroy(dropMaterial);
            if (dropMesh) UnityEngine.Object.Destroy(dropMesh);
            base.ScriptUnload();
        }
    }

    /// <summary>Very cheap collider-free moving droplet; no physics impulses.</summary>
    public sealed class CleaveBloodDrop : MonoBehaviour
    {
        private Vector3 velocity;
        // Avoid Camera.main lookups for each of up to 46 droplets every frame.
        private static Camera cachedMainCamera;
        private float life;
        private float born;

        public void Init(Vector3 initialVelocity, float duration)
        {
            velocity = initialVelocity;
            born = Time.time;
            life = Mathf.Max(0.1f, duration);
        }

        private void LateUpdate()
        {
            float delta = Mathf.Min(Time.deltaTime, 0.05f);
            velocity += Vector3.down * (2.1f * delta);
            transform.position += velocity * delta;
            if (!cachedMainCamera) cachedMainCamera = Camera.main;
            Camera camera = cachedMainCamera;
            if (camera)
                transform.rotation = Quaternion.LookRotation(
                    camera.transform.position - transform.position,
                    camera.transform.up);
            if (Time.time >= born + life)
                UnityEngine.Object.Destroy(gameObject);
        }
    }
}
