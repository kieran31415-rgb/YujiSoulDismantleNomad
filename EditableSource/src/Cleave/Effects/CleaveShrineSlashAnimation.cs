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
        // Smooth, asymmetric blade profile instead of jagged saw teeth.
        // 24 samples make tapered tips clean at steep VR viewing angles.
        public static Mesh Create(bool outerEdge,bool sharp=false)
        {
            const int count = 24;
            Vector3[] vertices = new Vector3[count * 2];
            Vector2[] uv = new Vector2[count * 2];
            int[] triangles = new int[(count - 1) * 12];
            for (int i = 0; i < count; i++)
            {
                float t = i / (count - 1f);
                float x = t - .5f;
                if (!outerEdge) x *= .992f;

                // Exact zero-width ends, continuous bevel and a minute,
                // deliberately non-symmetrical cutting edge.
                // sharp = Cleave: a straight taper to needle points (less rounded belly).
                float profile = sharp
                    ? Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Abs(2f * t - 1f)), 0.8f)
                    : Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * t)), 0.85f);
                float tilt = .045f * Mathf.Sin(t * Mathf.PI * 1.45f);
                float upper = profile * (1f + tilt);
                float lower = profile * (1f - tilt * .65f);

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
            mesh.name = (outerEdge
                ? "SHRINE Razor Silver Bevel" : "SHRINE Razor Dark Edge") + (sharp ? " (sharp)" : "");
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// A brief flash with short alpha decay. No prolonged collapsing beam.
    /// Shared meshes/materials; only renderer property blocks are animated.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class CleaveShrineSlashAnimation : MonoBehaviour
    {
        private Renderer white;
        private Renderer black;
        private Renderer sheen;
        private MaterialPropertyBlock whiteBlock;
        private MaterialPropertyBlock blackBlock;
        private MaterialPropertyBlock sheenBlock;
        private float birth;
        private float hold;
        private float duration;
        private bool configured;
        private static readonly int ColorProperty = Shader.PropertyToID("_Color");

        public void Configure(Renderer whiteRenderer, Renderer blackRenderer,
            bool strong)
        { Configure(whiteRenderer, blackRenderer, strong, null, 1f); }

        /// <summary>sheenRenderer: optional High VFX glow layer. lifeScale: Visual Intensity stretches the beat.</summary>
        public void Configure(Renderer whiteRenderer, Renderer blackRenderer,
            bool strong, Renderer sheenRenderer, float lifeScale)
        {
            white = whiteRenderer;
            black = blackRenderer;
            sheen = sheenRenderer;
            whiteBlock = new MaterialPropertyBlock();
            blackBlock = new MaterialPropertyBlock();
            sheenBlock = sheen ? new MaterialPropertyBlock() : null;
            birth = ShrineNomad.ShrineFocusTime.Now;
            lifeScale = Mathf.Clamp(lifeScale, .5f, 4f);
            // Reference: instant impact, readable beat, then retreat.
            duration = (strong ? 0.25f : 0.19f) * lifeScale;
            hold = (strong ? 0.050f : 0.035f) * lifeScale;
            configured = white && black;
        }

        private void LateUpdate()
        {
            if (!configured) return;
            float elapsed = Mathf.Max(0f, ShrineNomad.ShrineFocusTime.Now - birth);
            if (elapsed >= duration)
            {
                Destroy(gameObject);
                return;
            }

            // A razor cut has a visible instant, then dissipates. It does
            // not expand, pulse or retract into a giant rectangular beam.
            float t = elapsed <= hold ? 0f : Mathf.Clamp01(
                (elapsed - hold) / Mathf.Max(.001f, duration - hold));
            float fade = (1f - t) * (1f - t);
            transform.localScale = new Vector3(
                1f - .08f * t, Mathf.Lerp(1f, .4f, t), 1f);

            // Shared materials remain unchanged even with overlapping cuts.
            // Colours follow the Slash Colour setting (the block used to force the default colours).
            whiteBlock.SetColor(ColorProperty, ShrineNomad.ShrineDismantleVisibility.Rim(
                new Color(.82f, .87f, .95f, .66f * fade)));
            blackBlock.SetColor(ColorProperty, ShrineNomad.ShrineDismantleVisibility.Core(
                new Color(.008f, .009f, .014f, .96f * fade)));
            white.SetPropertyBlock(whiteBlock);
            black.SetPropertyBlock(blackBlock);
            if (sheen && sheenBlock != null)
            {
                sheenBlock.SetColor(ColorProperty, new Color(1f, 1f, 1f, .16f * fade));
                sheen.SetPropertyBlock(sheenBlock);
            }
        }
    }
}
