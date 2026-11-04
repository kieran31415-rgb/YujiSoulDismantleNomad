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
    /// Projection geometry for the optional black-and-white Sukuna flash.
    /// This is NOT a blood, wound or injury effect. The game alone
    /// provides all wounds and blood for Minor Cleave.
    /// </summary>
    public static class CleaveStrokeProjector
    {
        private const int Samples = 13;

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

}
