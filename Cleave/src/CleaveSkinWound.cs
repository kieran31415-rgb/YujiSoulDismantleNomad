using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// 1.4: The skin surface is authoritative for an accepted Minor Cleave.
    /// Resolve the actual posed skin triangles once, then keep each wound
    /// vertex attached to the same weighted bones. No per-frame BakeMesh,
    /// no skin vertex mutation, no dismemberment, no additional physics.
    ///
    /// If the game does not expose a readable weighted mesh, the caller may
    /// fall back to the shared ragdoll-collider trace, never a fabricated
    /// claim of skinned-mesh precision.
    /// </summary>
    public sealed class CleaveSkinTrace
    {
        public struct Anchor
        {
            public Vector3 basePoint;
            public Vector3 normalInMeshSpace;
            public BoneWeight weights;
        }

        public SkinnedMeshRenderer renderer;
        public Transform[] bones;
        public Matrix4x4[] bindposes;
        public Anchor[] anchors;
        public Vector3 worldSlashDirection;
        public int middleIndex;

        public bool Valid
        {
            get
            {
                return renderer && renderer.sharedMesh &&
                    bones != null && bindposes != null &&
                    anchors != null && anchors.Length >= 5 &&
                    middleIndex >= 0 && middleIndex < anchors.Length;
            }
        }

        public Vector3 WorldPosition(int index)
        {
            if (!Valid) return Vector3.zero;
            Anchor anchor = anchors[Mathf.Clamp(index, 0, anchors.Length - 1)];
            Vector3 p = Vector3.zero;
            float sum = 0f;
            for (int i = 0; i < 4; i++)
            {
                int bi; float weight;
                if (i == 0) { bi = anchor.weights.boneIndex0; weight = anchor.weights.weight0; }
                else if (i == 1) { bi = anchor.weights.boneIndex1; weight = anchor.weights.weight1; }
                else if (i == 2) { bi = anchor.weights.boneIndex2; weight = anchor.weights.weight2; }
                else { bi = anchor.weights.boneIndex3; weight = anchor.weights.weight3; }
                if (weight <= 0f || bi < 0 || bi >= bones.Length ||
                    bi >= bindposes.Length || !bones[bi]) continue;
                p += (bones[bi].localToWorldMatrix *
                      bindposes[bi]).MultiplyPoint3x4(anchor.basePoint) * weight;
                sum += weight;
            }
            return sum > 0.001f ? p / sum :
                renderer.transform.TransformPoint(anchor.basePoint);
        }

        public Vector3 ContactWorldPosition
        {
            get { return WorldPosition(middleIndex); }
        }

        public Vector3 ContactNormal
        {
            get
            {
                if (!Valid) return Vector3.up;
                int a = Mathf.Max(0, middleIndex - 1);
                int b = Mathf.Min(anchors.Length - 1, middleIndex + 1);
                Vector3 tangent = WorldPosition(b) - WorldPosition(a);
                if (tangent.sqrMagnitude < 0.000001f) return Vector3.up;
                tangent.Normalize();
                // Rotate the normal through the SAME bone weights as the
                // actual scar. A rigid renderer normal would point the wrong
                // way when an arm or neck turns.
                Anchor anchor = anchors[middleIndex];
                Vector3 weightedNormal = Vector3.zero;
                for (int i = 0; i < 4; i++)
                {
                    int bone; float weight;
                    if (i == 0) { bone = anchor.weights.boneIndex0; weight = anchor.weights.weight0; }
                    else if (i == 1) { bone = anchor.weights.boneIndex1; weight = anchor.weights.weight1; }
                    else if (i == 2) { bone = anchor.weights.boneIndex2; weight = anchor.weights.weight2; }
                    else { bone = anchor.weights.boneIndex3; weight = anchor.weights.weight3; }
                    if (weight <= 0f || bone < 0 || bone >= bones.Length ||
                        bone >= bindposes.Length || !bones[bone]) continue;
                    Matrix4x4 skin = bones[bone].localToWorldMatrix * bindposes[bone];
                    weightedNormal += skin.MultiplyVector(anchor.normalInMeshSpace)
                        * weight;
                }
                return weightedNormal.sqrMagnitude > 1e-6f
                    ? weightedNormal.normalized : Vector3.up;
            }
        }

        // Identical triangles and bone weights are used for the red wound
        // and the flash overlays. Their widths/lift/material alone differ.
        public GameObject Ribbon(float width, Color color, float lift, string name)
        {
            if (!Valid) return null;
            Shader shader = Shader.Find("Unlit/Transparent");
            if (!shader) shader = Shader.Find("Sprites/Default");
            if (!shader) return null;

            int count = anchors.Length;
            var vertices = new Vector3[count * 2];
            var weights = new BoneWeight[count * 2];
            var uv = new Vector2[count * 2];
            var indices = new int[(count - 1) * 12];

            Vector3 defaultTangent = renderer.transform.InverseTransformDirection(
                worldSlashDirection);
            if (defaultTangent.sqrMagnitude < 1e-6f)
                defaultTangent = Vector3.right;

            for (int i = 0; i < count; i++)
            {
                Anchor anchor = anchors[i];
                Vector3 tangent = anchors[Mathf.Min(count - 1, i + 1)].basePoint -
                                  anchors[Mathf.Max(0, i - 1)].basePoint;
                if (tangent.sqrMagnitude < 1e-7f)
                    tangent = defaultTangent;
                tangent.Normalize();
                Vector3 normal = anchor.normalInMeshSpace.normalized;
                Vector3 across = Vector3.Cross(normal, tangent);
                if (across.sqrMagnitude < 1e-7f)
                    across = Vector3.Cross(normal, Vector3.up);
                if (across.sqrMagnitude < 1e-7f)
                    across = Vector3.right;
                across.Normalize();

                Vector3 center = anchor.basePoint + normal * lift;
                vertices[2 * i] = center - across * (width * 0.5f);
                vertices[2 * i + 1] = center + across * (width * 0.5f);
                weights[2 * i] = anchor.weights;
                weights[2 * i + 1] = anchor.weights;
                float u = i / (float)(count - 1);
                uv[2 * i] = new Vector2(u, 0f);
                uv[2 * i + 1] = new Vector2(u, 1f);
                if (i == count - 1) continue;
                int baseV = i * 2, k = i * 12;
                indices[k] = baseV; indices[k + 1] = baseV + 1;
                indices[k + 2] = baseV + 2;
                indices[k + 3] = baseV + 1;
                indices[k + 4] = baseV + 3;
                indices[k + 5] = baseV + 2;
                indices[k + 6] = baseV + 2;
                indices[k + 7] = baseV + 1;
                indices[k + 8] = baseV;
                indices[k + 9] = baseV + 2;
                indices[k + 10] = baseV + 3;
                indices[k + 11] = baseV + 1;
            }

            Mesh patch = new Mesh();
            patch.name = name + "_SkinnedTriangles";
            patch.vertices = vertices;
            patch.uv = uv;
            patch.boneWeights = weights;
            patch.bindposes = bindposes;
            patch.triangles = indices;
            patch.RecalculateNormals();
            patch.RecalculateBounds();

            Material material = new Material(shader);
            material.color = color;
            material.renderQueue = 4000;

            GameObject surface = new GameObject(name);
            surface.transform.SetParent(renderer.transform, false);
            surface.transform.localPosition = Vector3.zero;
            surface.transform.localRotation = Quaternion.identity;
            surface.transform.localScale = Vector3.one;
            var skin = surface.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = patch;
            skin.bones = bones;
            skin.rootBone = renderer.rootBone ? renderer.rootBone :
                (bones.Length > 0 ? bones[0] : null);
            skin.sharedMaterial = material;
            skin.updateWhenOffscreen = false;
            // The tiny ribbon's rest bounds are much smaller than the bone
            // excursion. Enlarge from the base mesh to prevent culling.
            Bounds bounds = renderer.sharedMesh.bounds;
            bounds.Expand(0.4f);
            skin.localBounds = bounds;
            surface.AddComponent<CleaveStrokeMeshOwner>().Configure(patch, material);
            return surface;
        }
    }

    public static class CleaveSkinProjector
    {
        private const int Count = 13;
        private const int MaxMeshVertices = 26000;
        private const int MaxMeshTriangles = 48000;
        private const int MaxCandidateTriangles = 4800;
        private sealed class ReadableSkin
        {
            public Vector3[] vertices;
            public BoneWeight[] weights;
            public Matrix4x4[] bindposes;
        }

        // Shared by all NPCs wearing the same asset; avoid reading a full
        // mesh's vertex and bone-weight arrays on every minor slash.
        private static readonly Dictionary<Mesh, ReadableSkin> meshData =
            new Dictionary<Mesh, ReadableSkin>(12);
        private const int MaxCachedSkins = 12;

        private static ReadableSkin Read(Mesh mesh)
        {
            if (!mesh || !mesh.isReadable) return null;
            ReadableSkin data;
            if (meshData.TryGetValue(mesh, out data)) return data;
            if (mesh.vertexCount > MaxMeshVertices) return null;
            data = new ReadableSkin {
                vertices = mesh.vertices,
                weights = mesh.boneWeights,
                bindposes = mesh.bindposes
            };
            if (data.vertices.Length != mesh.vertexCount ||
                data.weights.Length != mesh.vertexCount ||
                data.bindposes.Length == 0) return null;
            if (meshData.Count >= MaxCachedSkins) meshData.Clear();
            meshData[mesh] = data;
            return data;
        }

        public static void ClearCache() { meshData.Clear(); }

        private const float MaxHitOffset = 0.13f;
        private const float MaxSampleGap = 0.065f;

        private struct Result
        {
            public int a, b, c;
            public Vector3 barycentric;
            public float distanceSq;
            public Vector3 normal;
            public Vector3 world;
            public bool valid;
        }

        public static bool TryBuild(CleaveHitInfo hit, float targetLength,
            out CleaveSkinTrace trace)
        {
            trace = null;
            if (!hit.Valid || !hit.creature) return false;
            var renderers = hit.creature.renderers;
            if (renderers == null || renderers.Count == 0) return false;

            // Candidate visible body meshes are ranked by the current
            // renderer bounds before any BakeMesh work is done.
            var candidates = new List<SkinnedMeshRenderer>(8);
            foreach (Creature.RendererData data in renderers)
            {
                SkinnedMeshRenderer skin = data == null ? null : data.renderer;
                if (!skin || !skin.enabled || !skin.gameObject.activeInHierarchy ||
                    !skin.sharedMesh || !skin.bounds.Intersects(hit.collider.bounds))
                    continue;
                if (skin.bounds.SqrDistance(hit.position) > MaxHitOffset * MaxHitOffset)
                    continue;
                if (!candidates.Contains(skin)) candidates.Add(skin);
            }
            if (candidates.Count == 0) return false;
            candidates.Sort((x, y) => x.bounds.SqrDistance(hit.position)
                .CompareTo(y.bounds.SqrDistance(hit.position)));

            float bestDistance = float.MaxValue;
            for (int i = 0; i < candidates.Count && i < 3; i++)
            {
                CleaveSkinTrace found;
                float distance;
                if (!TryRenderer(hit, targetLength, candidates[i],
                    out found, out distance)) continue;
                if (distance < bestDistance)
                {
                    trace = found;
                    bestDistance = distance;
                }
            }
            return trace != null && trace.Valid;
        }

        private static bool TryRenderer(CleaveHitInfo hit, float targetLength,
            SkinnedMeshRenderer renderer, out CleaveSkinTrace trace, out float score)
        {
            trace = null;
            score = float.MaxValue;
            Mesh source = renderer.sharedMesh;
            if (!source || source.vertexCount > MaxMeshVertices) return false;
            Transform[] bones = renderer.bones;
            if (bones == null || bones.Length == 0) return false;

            Mesh baked = new Mesh();
            try
            {
                ReadableSkin staticMesh = Read(source);
                if (staticMesh == null) return false;
                BoneWeight[] originalWeights = staticMesh.weights;
                Matrix4x4[] bindposes = staticMesh.bindposes;
                Vector3[] originalVertices = staticMesh.vertices;

                renderer.BakeMesh(baked);
                Vector3[] currentVertices = baked.vertices;
                int[] indices = baked.triangles;
                if (indices.Length / 3 > MaxMeshTriangles ||
                    currentVertices.Length != originalVertices.Length)
                    return false;

                Vector3 direction = hit.surfaceLine.normalized;
                Vector3 normal = hit.outward.normalized;
                float length = Mathf.Clamp(targetLength, 0.12f, 0.70f);
                float half = length * 0.5f;
                Vector3[] worldVertices = new Vector3[currentVertices.Length];
                Matrix4x4 world = renderer.transform.localToWorldMatrix;
                for (int i = 0; i < currentVertices.Length; i++)
                    worldVertices[i] = world.MultiplyPoint3x4(currentVertices[i]);

                // Narrow down geometry to the slash's neighborhood once,
                // rather than scanning all triangles thirteen times.
                var nearby = new List<int>(512);
                float regionSq = (half + 0.095f) * (half + 0.095f);
                for (int t = 0; t + 2 < indices.Length; t += 3)
                {
                    int a = indices[t], b = indices[t + 1], c = indices[t + 2];
                    if ((uint)a >= worldVertices.Length ||
                        (uint)b >= worldVertices.Length ||
                        (uint)c >= worldVertices.Length) continue;
                    Vector3 centroid = (worldVertices[a] + worldVertices[b] +
                                        worldVertices[c]) * (1f / 3f);
                    if ((centroid - hit.position).sqrMagnitude > regionSq)
                        continue;
                    nearby.Add(t);
                    // Never silently drop an arbitrary subset of a dense
                    // skinned surface. Prefer the safe collider fallback
                    // instead of painting a wound on the wrong triangles.
                    if (nearby.Count >= MaxCandidateTriangles) return false;
                }
                if (nearby.Count == 0) return false;

                Result[] projected = new Result[Count];
                float[] offsets = new float[Count];
                for (int i = 0; i < Count; i++)
                {
                    float u = (i - Count / 2f + 0.5f) / (Count - 1f);
                    float along = u * length;
                    offsets[i] = along;
                    Vector3 query = hit.position + direction * along;
                    Result best = default(Result);
                    best.distanceSq = float.MaxValue;
                    foreach (int t in nearby)
                    {
                        int a = indices[t], b = indices[t + 1], c = indices[t + 2];
                        Vector3 va = worldVertices[a], vb = worldVertices[b],
                            vc = worldVertices[c];
                        Vector3 face = Vector3.Cross(vb - va, vc - va);
                        if (face.sqrMagnitude < 1e-10f) continue;
                        face.Normalize();
                        // Ignore the back side or an unrelated nearby fold.
                        if (Vector3.Dot(face, normal) < 0.10f) continue;
                        Vector3 bary;
                        Vector3 closest = NearestTriangle(query, va, vb, vc, out bary);
                        float d = (query - closest).sqrMagnitude;
                        if (d >= best.distanceSq) continue;
                        best = new Result {
                            a = a, b = b, c = c,
                            barycentric = bary,
                            normal = face,
                            world = closest,
                            distanceSq = d, valid = true
                        };
                    }
                    projected[i] = best;
                }

                int middle = Count / 2;
                if (!projected[middle].valid ||
                    projected[middle].distanceSq > MaxHitOffset * MaxHitOffset)
                    return false;

                // A scratch/line must not jump across a body gap or onto
                // another limb. Keep the contiguous run containing contact.
                int left = middle, right = middle;
                for (int i = middle - 1; i >= 0; i--)
                {
                    if (!projected[i].valid ||
                        projected[i].distanceSq > MaxSampleGap * MaxSampleGap ||
                        (projected[i + 1].world - projected[i].world).magnitude >
                        length / (Count - 1f) + 0.04f)
                        break;
                    left = i;
                }
                for (int i = middle + 1; i < Count; i++)
                {
                    if (!projected[i].valid ||
                        projected[i].distanceSq > MaxSampleGap * MaxSampleGap ||
                        (projected[i - 1].world - projected[i].world).magnitude >
                        length / (Count - 1f) + 0.04f)
                        break;
                    right = i;
                }
                if (right - left + 1 < 5 ||
                    Vector3.Distance(projected[left].world, projected[right].world) < 0.055f)
                    return false;

                var anchors = new CleaveSkinTrace.Anchor[right - left + 1];
                for (int i = left; i <= right; i++)
                {
                    Result p = projected[i];
                    Vector3 bary = p.barycentric;
                    BoneWeight bw = Blend(originalWeights[p.a], originalWeights[p.b],
                        originalWeights[p.c], bary, bones.Length, bindposes.Length);
                    if (bw.weight0 <= 0f) return false;
                    // Use the ORIGINAL bind/rest-pose face normal. The
                    // source p.normal is already animated, and applying
                    // bone skinning to that would rotate it twice.
                    Vector3 restNormal = Vector3.Cross(
                        originalVertices[p.b] - originalVertices[p.a],
                        originalVertices[p.c] - originalVertices[p.a]);
                    if (restNormal.sqrMagnitude < 1e-9f) return false;
                    restNormal.Normalize();
                    anchors[i - left] = new CleaveSkinTrace.Anchor {
                        basePoint = originalVertices[p.a] * bary.x +
                                    originalVertices[p.b] * bary.y +
                                    originalVertices[p.c] * bary.z,
                        normalInMeshSpace = restNormal,
                        weights = bw
                    };
                }

                trace = new CleaveSkinTrace {
                    renderer = renderer, bones = bones, bindposes = bindposes,
                    anchors = anchors, middleIndex = middle - left,
                    worldSlashDirection = direction
                };
                score = projected[middle].distanceSq;
                return trace.Valid;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.4] Skin projection unavailable for " +
                    renderer.name + ": " + error.Message);
                return false;
            }
            finally
            {
                UnityEngine.Object.Destroy(baked);
            }
        }

        private static BoneWeight Blend(BoneWeight a, BoneWeight b, BoneWeight c,
            Vector3 bary, int boneCount, int bindCount)
        {
            var accumulated = new Dictionary<int, float>(12);
            Add(a, bary.x, boneCount, bindCount, accumulated);
            Add(b, bary.y, boneCount, bindCount, accumulated);
            Add(c, bary.z, boneCount, bindCount, accumulated);
            var best = new List<KeyValuePair<int, float>>(accumulated);
            best.Sort((x, y) => y.Value.CompareTo(x.Value));
            float total = 0f;
            for (int i = 0; i < best.Count && i < 4; i++)
                total += best[i].Value;
            if (total <= 0.00001f) return default(BoneWeight);
            BoneWeight output = default(BoneWeight);
            for (int i = 0; i < best.Count && i < 4; i++)
            {
                int index = best[i].Key;
                float value = best[i].Value / total;
                if (i == 0) { output.boneIndex0 = index; output.weight0 = value; }
                else if (i == 1) { output.boneIndex1 = index; output.weight1 = value; }
                else if (i == 2) { output.boneIndex2 = index; output.weight2 = value; }
                else { output.boneIndex3 = index; output.weight3 = value; }
            }
            return output;
        }

        private static void Add(BoneWeight bw, float scale, int count, int bindCount,
            Dictionary<int, float> weights)
        {
            Include(bw.boneIndex0, bw.weight0 * scale, count, bindCount, weights);
            Include(bw.boneIndex1, bw.weight1 * scale, count, bindCount, weights);
            Include(bw.boneIndex2, bw.weight2 * scale, count, bindCount, weights);
            Include(bw.boneIndex3, bw.weight3 * scale, count, bindCount, weights);
        }

        private static void Include(int bone, float weight, int count, int bindCount,
            Dictionary<int, float> weights)
        {
            if (weight <= 0f || bone < 0 || bone >= count ||
                bone >= bindCount) return;
            float old = 0f;
            weights.TryGetValue(bone, out old);
            weights[bone] = old + weight;
        }

        private static Vector3 NearestTriangle(Vector3 p, Vector3 a, Vector3 b,
            Vector3 c, out Vector3 bary)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) { bary = new Vector3(1, 0, 0); return a; }
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) { bary = new Vector3(0, 1, 0); return b; }
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f)
            {
                float v = d1 / (d1 - d3);
                bary = new Vector3(1f - v, v, 0f);
                return a + ab * v;
            }
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) { bary = new Vector3(0, 0, 1); return c; }
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f)
            {
                float w = d2 / (d2 - d6);
                bary = new Vector3(1f - w, 0f, w);
                return a + ac * w;
            }
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f)
            {
                float w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                bary = new Vector3(0f, 1f - w, w);
                return b + (c - b) * w;
            }
            float denom = 1f / (va + vb + vc);
            float v2 = vb * denom, w2 = vc * denom;
            bary = new Vector3(1f - v2 - w2, v2, w2);
            return a + ab * v2 + ac * w2;
        }
    }
}
