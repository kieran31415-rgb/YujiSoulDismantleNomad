using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Cleave 1.7 shrine-style slash silhouette and timed retreat.
    /// This is a cosmetic effect ONLY; it never modifies native damage,
    /// blood, collision, meshes or the Zandatsu severing process.
    /// </summary>
    public static class CleaveShrineSlashShape
    {
        // Straight spine, hand-drawn asymmetrical edges, sharpened ends.
        // The tip is mathematically 0-width rather than a blunt rectangle.
        private static readonly float[] LengthSamples = new float[]
        {
            -0.500f,-0.492f,-0.474f,-0.450f,-0.408f,-0.349f,
            -0.240f,-0.076f,0.105f,0.259f,0.355f,0.417f,
             0.455f,0.478f,0.493f,0.500f
        };

        private static readonly float[] WidthProfile = new float[]
        {
            0.000f,0.076f,0.263f,0.505f,0.765f,0.946f,
            1.000f,0.957f,0.990f,0.912f,0.754f,0.545f,
            0.327f,0.160f,0.046f,0.000f
        };

        public static Mesh Create(bool outerEdge)
        {
            const int count = 16;
            Vector3[] vertices = new Vector3[count * 2];
            Vector2[] uv = new Vector2[count * 2];
            int[] triangles = new int[(count - 1) * 12];
            for (int i = 0; i < count; i++)
            {
                float x = LengthSamples[i];
                if (!outerEdge) x *= 0.984f;

                float profile = WidthProfile[i];
                // Tiny changes in edge silhouette, not in the straight axis.
                // The outer white shape is a little more ragged than the
                // dark interior, like the long attack shown in the footage.
                float upper = profile * (outerEdge
                    ? 1f + Mathf.Sin(i * 2.73f) * 0.080f
                    : 1f + Mathf.Sin(i * 2.22f) * 0.025f);
                float lower = profile * (outerEdge
                    ? 1f + Mathf.Cos(i * 2.41f) * 0.065f
                    : 1f + Mathf.Cos(i * 2.04f) * 0.020f);

                vertices[2 * i] = new Vector3(x, -0.5f * lower, 0f);
                vertices[2 * i + 1] = new Vector3(x, 0.5f * upper, 0f);
                float u = (x + 0.5f);
                uv[2 * i] = new Vector2(u, 0f);
                uv[2 * i + 1] = new Vector2(u, 1f);
                if (i >= count - 1) continue;
                int v = i * 2, p = i * 12;
                // Double-sided: camera rotation does not erase the cut.
                triangles[p] = v;
                triangles[p + 1] = v + 1;
                triangles[p + 2] = v + 2;
                triangles[p + 3] = v + 1;
                triangles[p + 4] = v + 3;
                triangles[p + 5] = v + 2;
                triangles[p + 6] = v + 2;
                triangles[p + 7] = v + 1;
                triangles[p + 8] = v;
                triangles[p + 9] = v + 2;
                triangles[p + 10] = v + 3;
                triangles[p + 11] = v + 1;
            }
            Mesh mesh = new Mesh();
            mesh.name = outerEdge
                ? "Cleave1_7TaperedWhiteEdge" : "Cleave1_7TaperedBlackCore";
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// The slash appears fully extended on frame one; it holds briefly,
    /// then both pointed tips retract toward the actual impact, fading
    /// naturally rather than vanishing as a straight-ended rectangle.
    /// Uses shared meshes and shared materials. Only the two renderer
    /// property blocks and the root scale change; no mesh is rebuilt.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class CleaveShrineSlashAnimation : MonoBehaviour
    {
        private Renderer white;
        private Renderer black;
        private MaterialPropertyBlock whiteBlock;
        private MaterialPropertyBlock blackBlock;
        private float birth;
        private float hold;
        private float duration;
        private bool configured;
        private static readonly int ColorProperty = Shader.PropertyToID("_Color");

        public void Configure(Renderer whiteRenderer, Renderer blackRenderer,
            bool strong)
        {
            white = whiteRenderer;
            black = blackRenderer;
            whiteBlock = new MaterialPropertyBlock();
            blackBlock = new MaterialPropertyBlock();
            birth = Time.time;
            // Reference: instant impact, readable beat, then retreat.
            duration = strong ? 0.42f : 0.34f;
            hold = strong ? 0.17f : 0.135f;
            configured = white && black;
        }

        private void LateUpdate()
        {
            if (!configured) return;
            float elapsed = Mathf.Max(0f, Time.time - birth);
            if (elapsed >= duration)
            {
                Destroy(gameObject);
                return;
            }

            // Exact full length at birth (no slow beam sweep). Both tips
            // collapse progressively inward after the hold interval.
            float contraction = 0f;
            if (elapsed > hold)
            {
                float t = Mathf.Clamp01(
                    (elapsed - hold) / Mathf.Max(0.001f, duration - hold));
                contraction = t * t * (3f - 2f * t);
            }
            float remaining = Mathf.Max(0.001f, 1f - contraction);
            float lengthScale = Mathf.Pow(remaining, 1.22f);
            float widthScale = Mathf.Lerp(0.21f, 1f, Mathf.Sqrt(remaining));
            transform.localScale = new Vector3(lengthScale, widthScale, 1f);

            // Keep the core dark and the edge bright until near the end.
            // Per-instance property blocks avoid mutating shared materials
            // on other overlapping slashes.
            float fade = Mathf.Clamp01(remaining * 3.6f);
            whiteBlock.SetColor(ColorProperty,
                new Color(1f, 1f, 1f, 0.98f * fade));
            blackBlock.SetColor(ColorProperty,
                new Color(0f, 0f, 0f, fade));
            white.SetPropertyBlock(whiteBlock);
            black.SetPropertyBlock(blackBlock);
        }
    }
}
