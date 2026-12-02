using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>
    /// R79: the Domain Furnace ritual's heated palm, painted ON the player's own hand skin (reference 9.6-12.4 s):
    /// dark red rounded blotches appear in a row across the base of the fingers, then on the palm and on each
    /// finger segment, multiply and stretch along the fingers while the whole palm warms to orange (yellower toward
    /// the fingertips); at full heat the blotches turn yellow-white hot.
    /// It is a skinned copy of the palm-side triangles of the hand's skin mesh (same bones, same weights, lifted
    /// 0.6 mm along the skin normal) drawn unlit on top of the skin, so it bends with the fingers and can never pass
    /// through the hand. The pattern is a small texture laid out over the palm in the hand bone's rest pose and
    /// redrawn on the CPU only while it changes (~15 Hz).
    /// </summary>
    internal sealed class ShrineHandHeatSkin
    {
        private const int Tex=128;
        private struct Spot { internal Vector2 c, axis; internal float r, len, order; internal int seed; internal bool palm; }

        private readonly RagdollHand hand;
        private GameObject go;
        private SkinnedMeshRenderer source, overlay;
        private Mesh shell;
        private Material material;
        private Texture2D texture;
        private Color32[] pixels;
        private readonly List<Spot> spots = new List<Spot>();
        private Vector2 min, size;           // hand-space rect the texture covers
        private float lastPk = -1f, lastHk = -1f, nextPaint, lastSeen, shown;
        private bool failed;
        internal bool Ready => overlay;

        internal ShrineHandHeatSkin(RagdollHand hand) { this.hand = hand; }

        // ------------------------------------------------------------------ build
        private bool Build()
        {
            if (failed) return false;
            if (overlay) return true;
            failed = true;   // one attempt; a failure is logged once
            Transform hb = hand ? hand.meshBone : null;
            Creature owner = hand ? hand.creature : null;
            if (!hb || !owner) { Debug.LogWarning("[SHRINE Domain] hand heat: no hand bone"); return false; }
            // the hand's skin: the skinned renderer that has the most vertices weighted to this hand
            SkinnedMeshRenderer best = null; int bestCount = 0; int bestHb = -1;
            foreach (SkinnedMeshRenderer r in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r || !r.sharedMesh || r.name.StartsWith("SHRINE") || r.bones == null) continue;
                int idx = Array.IndexOf(r.bones, hb);
                if (idx < 0) continue;
                if (!HasSkin(r)) continue;
                BoneWeight[] w = r.sharedMesh.boneWeights;
                if (w == null || w.Length != r.sharedMesh.vertexCount) continue;
                int n = 0;
                for (int i = 0; i < w.Length; i++) if (InHand(r.bones, w[i].boneIndex0, hb)) n++;
                if (n > bestCount) { bestCount = n; best = r; bestHb = idx; }
            }
            if (!best || bestCount < 50) { Debug.LogWarning("[SHRINE Domain] hand heat: no skin mesh on the " + hand.side + " hand"); return false; }
            source = best;
            Mesh mesh = best.sharedMesh;
            Vector3[] vtx = mesh.vertices; Vector3[] nrm = mesh.normals; BoneWeight[] bw = mesh.boneWeights;
            Matrix4x4[] bind = mesh.bindposes;
            if (nrm == null || nrm.Length != vtx.Length) { Debug.LogWarning("[SHRINE Domain] hand heat: mesh has no normals"); return false; }
            Matrix4x4 toHand = bind[bestHb];
            // the hand bone's own axes (constant in its local space)
            Vector3 palmL = hb.InverseTransformDirection(hand.PalmDir).normalized;
            Vector3 alongL = hb.InverseTransformDirection(hand.PointDir);
            alongL = (alongL - palmL * Vector3.Dot(alongL, palmL)).normalized;
            Vector3 acrossL = Vector3.Cross(palmL, alongL);
            if (alongL.sqrMagnitude < .5f || palmL.sqrMagnitude < .5f) { Debug.LogWarning("[SHRINE Domain] hand heat: hand axes unknown"); return false; }

            // palm-side triangles of the hand's skin, in rest pose, projected onto the palm plane
            var outV = new List<Vector3>(2048); var outN = new List<Vector3>(2048); var outUV = new List<Vector2>(2048);
            var outC = new List<Color>(2048); var outW = new List<BoneWeight>(2048); var tris = new List<int>(4096);
            var plane = new List<Vector2>(2048);
            Material[] mats = best.sharedMaterials;
            bool anySkin = false;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
                if (sub < mats.Length && ShrineFallenMarkings.IsSkinMaterial(mats[sub])) anySkin = true;
            var remap = new Dictionary<int, int>();
            // 0.6 mm in mesh units (mesh -> hand bone -> world scale; the rig may be in cm)
            float unit = toHand.MultiplyVector(Vector3.right).magnitude * Mathf.Abs(hb.lossyScale.x);
            float lift = .0006f / Mathf.Max(1e-5f, unit);
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                Material m = sub < mats.Length ? mats[sub] : null;
                if (anySkin && !ShrineFallenMarkings.IsSkinMaterial(m)) continue;
                int[] idx = mesh.GetTriangles(sub);
                for (int i = 0; i + 2 < idx.Length; i += 3)
                {
                    int a = idx[i], b = idx[i + 1], c = idx[i + 2];
                    if (!InHand(best.bones, bw[a].boneIndex0, hb) || !InHand(best.bones, bw[b].boneIndex0, hb) || !InHand(best.bones, bw[c].boneIndex0, hb)) continue;
                    Vector3 na = toHand.MultiplyVector(nrm[a]).normalized, nb = toHand.MultiplyVector(nrm[b]).normalized, nc = toHand.MultiplyVector(nrm[c]).normalized;
                    float face = (Vector3.Dot(na, palmL) + Vector3.Dot(nb, palmL) + Vector3.Dot(nc, palmL)) / 3f;
                    if (face < -.25f) continue;                                    // the back of the hand: untouched
                    int[] corner = { a, b, c };
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = corner[k];
                        int o;
                        if (!remap.TryGetValue(vi, out o))
                        {
                            o = outV.Count; remap[vi] = o;
                            Vector3 nn = nrm[vi].normalized;
                            outV.Add(vtx[vi] + nn * lift); outN.Add(nn); outW.Add(bw[vi]);
                            Vector3 p = toHand.MultiplyPoint3x4(vtx[vi]);
                            plane.Add(new Vector2(Vector3.Dot(p, acrossL), Vector3.Dot(p, alongL)));
                            float f = Vector3.Dot(toHand.MultiplyVector(nn).normalized, palmL);
                            outC.Add(new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, (f + .25f) / .55f)));   // fades round the sides
                            outUV.Add(Vector2.zero);
                        }
                        tris.Add(o);
                    }
                }
            }
            if (tris.Count < 30) { Debug.LogWarning("[SHRINE Domain] hand heat: no palm-side skin found"); return false; }
            Vector2 lo = plane[0], hi = plane[0];
            foreach (Vector2 p in plane) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            min = lo; size = Vector2.Max(hi - lo, new Vector2(1e-4f, 1e-4f));
            for (int i = 0; i < plane.Count; i++) outUV[i] = new Vector2((plane[i].x - min.x) / size.x, (plane[i].y - min.y) / size.y);

            LayoutSpots(best, bind, toHand, acrossL, alongL);

            shell = new Mesh { name = "SHRINE hand heat " + hand.side };
            if (outV.Count > 65535) shell.indexFormat = IndexFormat.UInt32;
            shell.SetVertices(outV); shell.SetNormals(outN); shell.SetUVs(0, outUV); shell.SetColors(outC);
            shell.boneWeights = outW.ToArray(); shell.bindposes = bind;
            shell.SetTriangles(tris, 0); shell.bounds = mesh.bounds;
            Shader sh = Shader.Find("Sprites/Default");
            if (!sh) { Debug.LogWarning("[SHRINE Domain] hand heat: Sprites/Default missing"); return false; }
            texture = new Texture2D(Tex, Tex, TextureFormat.RGBA32, false) { name = "SHRINE hand heat", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            pixels = new Color32[Tex * Tex];
            material = new Material(sh) { name = "SHRINE hand heat", mainTexture = texture, renderQueue = 2990 };
            go = new GameObject("SHRINE_HandHeat_" + hand.side);
            go.transform.SetParent(best.transform, false);
            overlay = go.AddComponent<SkinnedMeshRenderer>();
            overlay.sharedMesh = shell; overlay.sharedMaterial = material;
            overlay.bones = best.bones; overlay.rootBone = best.rootBone; overlay.localBounds = best.localBounds;
            overlay.updateWhenOffscreen = true; overlay.shadowCastingMode = ShadowCastingMode.Off; overlay.receiveShadows = false;
            overlay.enabled = false;
            failed = false;
            Debug.Log("[SHRINE Domain] hand heat on " + best.name + " (" + hand.side + "): " + tris.Count / 3 + " palm-side triangles, " + spots.Count + " blotches");
            return true;
        }

        private static bool HasSkin(SkinnedMeshRenderer r)
        {
            foreach (Material m in r.sharedMaterials) if (ShrineFallenMarkings.IsSkinMaterial(m)) return true;
            return r.name.IndexOf("hand", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        private static bool InHand(Transform[] bones, int i, Transform hb)
        {
            if (i < 0 || i >= bones.Length || !bones[i]) return false;
            return bones[i] == hb || bones[i].IsChildOf(hb);
        }

        // ------------------------------------------------------------------ the blotches (reference layout)
        private Vector2 JointOnPlane(Transform bone, Transform[] bones, Matrix4x4[] bind, Matrix4x4 toHand, Vector3 across, Vector3 along, out bool ok)
        {
            ok = false;
            if (!bone) return Vector2.zero;
            int i = Array.IndexOf(bones, bone);
            Vector3 p;
            if (i >= 0) p = toHand.MultiplyPoint3x4(bind[i].inverse.MultiplyPoint3x4(Vector3.zero));
            else if (hand.meshBone) p = hand.meshBone.InverseTransformPoint(bone.position);
            else return Vector2.zero;
            ok = true;
            return new Vector2(Vector3.Dot(p, across), Vector3.Dot(p, along));
        }
        private void LayoutSpots(SkinnedMeshRenderer r, Matrix4x4[] bind, Matrix4x4 toHand, Vector3 across, Vector3 along)
        {
            spots.Clear();
            RagdollHand.Finger[] f = { hand.fingerIndex, hand.fingerMiddle, hand.fingerRing, hand.fingerLittle, hand.fingerThumb };
            float seg = 0f; int segN = 0;
            var joints = new Vector2[5, 4]; var have = new bool[5];
            for (int i = 0; i < 5; i++)
            {
                if (f[i] == null || f[i].proximal == null || f[i].intermediate == null || f[i].distal == null) continue;
                bool a, b, c;
                Vector2 p0 = JointOnPlane(f[i].proximal.mesh, r.bones, bind, toHand, across, along, out a);
                Vector2 p1 = JointOnPlane(f[i].intermediate.mesh, r.bones, bind, toHand, across, along, out b);
                Vector2 p2 = JointOnPlane(f[i].distal.mesh, r.bones, bind, toHand, across, along, out c);
                if (!a || !b || !c) continue;
                Vector2 d = p2 - p1;
                Vector2 p3 = p2 + (d.sqrMagnitude > 1e-10f ? d.normalized : Vector2.up) * d.magnitude * .95f;
                joints[i, 0] = p0; joints[i, 1] = p1; joints[i, 2] = p2; joints[i, 3] = p3; have[i] = true;
                if (i < 4) { seg += (p1 - p0).magnitude; segN++; }
            }
            if (segN == 0) { seg = size.y * .18f; }
            else seg /= segN;                                                        // one proximal phalanx, in hand units
            float R = seg * .20f;                                                     // blotch radius ~ 9 mm on a 45 mm phalanx
            int s = 0;
            // the row across the base of the fingers (first), then the heel of the palm
            for (int i = 0; i < 4; i++)
            {
                if (!have[i]) continue;
                Vector2 axis = (joints[i, 1] - joints[i, 0]).normalized;
                Vector2 c = joints[i, 0] - axis * seg * .30f;
                spots.Add(new Spot { c = c, axis = axis, r = R * (1.0f + .25f * ShrineFxKit.H(s, 1)), len = 0f, order = .02f * i, seed = s++, palm = true });
            }
            Vector2 palmC = Vector2.zero; int pc = 0;
            for (int i = 0; i < 4; i++) if (have[i]) { palmC += joints[i, 0]; pc++; }
            if (pc > 0)
            {
                palmC /= pc;
                Vector2 up = have[1] ? (joints[1, 1] - joints[1, 0]).normalized : Vector2.up;
                Vector2 side = new Vector2(up.y, -up.x);
                spots.Add(new Spot { c = palmC - up * seg * 1.05f + side * seg * .35f, axis = up, r = R * 1.15f, order = .18f, seed = s++, palm = true });
                spots.Add(new Spot { c = palmC - up * seg * 1.35f - side * seg * .45f, axis = up, r = R * 1.05f, order = .24f, seed = s++, palm = true });
                spots.Add(new Spot { c = palmC - up * seg * .70f - side * seg * .15f, axis = up, r = R * .85f, order = .30f, seed = s++, palm = true });
            }
            // one on every finger segment, spreading out to the tips
            for (int i = 0; i < 5; i++)
            {
                if (!have[i]) continue;
                for (int j = (i == 4 ? 1 : 0); j < 3; j++)
                {
                    Vector2 a = joints[i, j], b = joints[i, j + 1];
                    Vector2 axis = (b - a).normalized;
                    float L = (b - a).magnitude;
                    float u = .5f + .12f * (ShrineFxKit.H(s, 2) - .5f);
                    spots.Add(new Spot { c = a + (b - a) * u, axis = axis, r = R * (i == 3 ? .78f : .9f) * (1f - .1f * j), len = L * .36f,
                        order = .32f + .17f * j + .03f * i, seed = s++, palm = false });
                }
            }
        }

        // ------------------------------------------------------------------ per frame
        /// <summary>palm 0..1: hands held forward (blotches, warming, then white-hot); heat 0..1: arms open (full heat).</summary>
        internal void Tick(float palm, float heat, float now)
        {
            lastSeen = Time.unscaledTime;
            if (!Build()) return;
            Paint(palm, heat);
        }
        /// <summary>Called every frame by the owner: hides the paint shortly after the ritual stops feeding it.</summary>
        internal void Maintain()
        {
            if (!overlay) return;
            float target = Time.unscaledTime - lastSeen < .25f ? 1f : 0f;
            shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime * (target > shown ? 6f : 1.2f));
            bool on = shown > .01f && source && source.enabled && source.gameObject.activeInHierarchy;
            if (overlay.enabled != on) overlay.enabled = on;
            if (on && material) material.color = new Color(1f, 1f, 1f, shown);
        }

        private void Paint(float pk, float hk)
        {
            if (Mathf.Abs(pk - lastPk) < .006f && Mathf.Abs(hk - lastHk) < .006f) return;
            if (Time.unscaledTime < nextPaint) return;
            nextPaint = Time.unscaledTime + .066f;
            lastPk = pk; lastHk = hk;
            float warm = ShrineFxKit.Smooth((pk - .15f) / .6f);
            float hot = Mathf.Max(ShrineFxKit.Smooth((pk - .62f) / .38f), ShrineFxKit.Smooth(hk / .3f));
            float stretch = ShrineFxKit.Smooth((pk - .35f) / .4f);
            // 1) the warming palm: orange low on the palm, yellower to the fingertips
            for (int y = 0; y < Tex; y++)
            {
                float v = y / (float)(Tex - 1);
                Color c = Color.Lerp(new Color(1f, .40f, .10f), new Color(1f, .74f, .34f), ShrineFxKit.Smooth((v - .35f) / .6f));
                c = Color.Lerp(c, new Color(1f, .86f, .55f), hot * .45f);
                c.a = warm * (.42f + .30f * hot);
                Color32 c32 = c;
                int row = y * Tex;
                for (int x = 0; x < Tex; x++) pixels[row + x] = c32;
            }
            // 2) the blotches: rounded, ragged-edged, appearing palm-row first, stretching along the fingers, then white-hot
            Color halo = new Color(1f, .62f, .18f, 1f);
            foreach (Spot sp in spots)
            {
                float g = ShrineFxKit.Smooth((pk - .05f - .55f * sp.order) / .25f);
                if (g <= .001f) continue;
                float rb = sp.r * (.35f + .65f * ShrineFxKit.Smooth((g - .1f) / .9f));
                float ra = sp.palm ? rb * 1.1f : Mathf.Min(rb + sp.len * stretch, rb + sp.len);
                float reach = Mathf.Max(ra, rb) * (1.25f + .6f * hot);
                Vector2 axis = sp.axis.sqrMagnitude > 1e-8f ? sp.axis : Vector2.up, side = new Vector2(axis.y, -axis.x);
                int x0 = Mathf.Max(0, Mathf.FloorToInt((sp.c.x - reach - min.x) / size.x * (Tex - 1)));
                int x1 = Mathf.Min(Tex - 1, Mathf.CeilToInt((sp.c.x + reach - min.x) / size.x * (Tex - 1)));
                int y0 = Mathf.Max(0, Mathf.FloorToInt((sp.c.y - reach - min.y) / size.y * (Tex - 1)));
                int y1 = Mathf.Min(Tex - 1, Mathf.CeilToInt((sp.c.y + reach - min.y) / size.y * (Tex - 1)));
                float px = size.x / (Tex - 1);
                Color core = Ramp(hot);
                Color edge = Ramp(hot * .8f) * .92f; edge.a = 1f;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        Vector2 d = new Vector2(min.x + x * size.x / (Tex - 1), min.y + y * size.y / (Tex - 1)) - sp.c;
                        float da = Vector2.Dot(d, axis) / ra, db = Vector2.Dot(d, side) / rb;
                        float th = Mathf.Atan2(db, da);
                        float ragged = 1f + .05f * Mathf.Sin(3f * th + sp.seed * 1.7f) + .03f * Mathf.Sin(5f * th + sp.seed * 2.9f);
                        float q = Mathf.Sqrt(da * da + db * db) / ragged;                    // 1 = the blotch's edge
                        float aa = px / Mathf.Max(1e-6f, Mathf.Min(ra, rb));
                        float inside = 1f - ShrineFxKit.Smooth((q - 1f + aa) / (2f * aa));
                        float glow = hot * (1f - ShrineFxKit.Smooth((q - 1f) / (.25f + .35f * hot))) * (1f - inside);
                        if (inside <= .002f && glow <= .002f) continue;
                        int k = y * Tex + x;
                        Color dst = pixels[k];
                        Color spot = Color.Lerp(edge, core, ShrineFxKit.Smooth((.95f - q) / .5f));
                        Color outc = Color.Lerp(dst, spot, inside);
                        outc.a = Mathf.Max(dst.a, inside * .96f);
                        if (glow > 0f) { outc = Color.Lerp(outc, halo, glow * .6f); outc.a = Mathf.Max(outc.a, glow * .7f); }
                        pixels[k] = outc;
                    }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        // dark red -> red -> orange -> yellow -> white-hot (no greyish blend on the way)
        private static readonly float[] RampK = { 0f, .3f, .55f, .8f, 1f };
        private static readonly Color[] RampC = { new Color(.60f, .05f, .05f), new Color(.85f, .15f, .06f), new Color(1f, .45f, .12f),
            new Color(1f, .78f, .35f), new Color(1f, .96f, .70f) };
        private static Color Ramp(float h)
        {
            for (int i = 1; i < RampK.Length; i++)
                if (h <= RampK[i]) return Color.Lerp(RampC[i - 1], RampC[i], (h - RampK[i - 1]) / (RampK[i] - RampK[i - 1]));
            return RampC[RampC.Length - 1];
        }

        internal void Destroy()
        {
            if (go) UnityEngine.Object.Destroy(go);
            if (shell) UnityEngine.Object.Destroy(shell);
            if (material) UnityEngine.Object.Destroy(material);
            if (texture) UnityEngine.Object.Destroy(texture);
            go = null; overlay = null;
        }
    }
}
