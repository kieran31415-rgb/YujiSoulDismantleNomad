using System;
using System.Collections;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// The player's real outline: every skinned mesh the player wears (body, hands, head and armour) is baked bone by
    /// bone into a radial height map around that bone's main axis (the outermost surface at each height and angle).
    /// A distance query is a handful of maths per bone, so it is cheap enough for every particle near you.
    /// If no mesh can be read the ragdoll colliders (the game's own hitbox) are used instead.
    /// </summary>
    internal static class InfinityShell
    {
        private const int Angles = 24;
        private const float BinLength = 0.02f;

        private sealed class Bone
        {
            public Transform transform;
            public Vector3 centre;          // bone-local
            public Vector3 axis, u, w;      // bone-local orthonormal frame
            public float tMin, tMax;
            public int bins;
            public float[] radius;          // bins x Angles, bone-local units
            public float maxRadius;
            public Matrix4x4 toWorld, toLocal;
            public float scale;
            public Vector3 worldCentre, velocity;
            public Vector3 lateCentre;      // where it was after the last full pose (animation + VR IK)
            public bool hasLate;
            public float worldReach;        // bounding sphere radius in metres
            public bool hand;               // a hand, foot or finger bone (what you punch, kick and grab with)
            public Rigidbody limb;          // the physics body that hand or foot rides on (its real speed)
        }

        private static readonly List<Bone> bones = new List<Bone>();
        private static readonly List<Collider> fallbackColliders = new List<Collider>();
        // The game's own hitbox (your ragdoll colliders). Physical threats are kept off both your mesh and these, so the
        // shell can never sit inside your hitbox anywhere.
        private static readonly List<Collider> hitbox = new List<Collider>();
        private static readonly HashSet<Collider> hitboxHands = new HashSet<Collider>();
        private static Vector3[] hitboxCentre = new Vector3[0];
        private static float[] hitboxReach = new float[0];
        private static Creature bakedFor;
        private static int bakedSignature;
        private static bool baking;
        private static float nextCheck;
        private static int frame = -1;
        private static Bounds bounds;
        internal static bool Ready { get { return bones.Count > 0 || fallbackColliders.Count > 0; } }

        /// <summary>World bounds of the body this frame (before adding the range).</summary>
        internal static Bounds BodyBounds { get { return bounds; } }

        /// <summary>Refresh transforms once per frame and rebake when the body or its armour changes.</summary>
        internal static void Tick(MonoBehaviour host)
        {
            Creature player = InfinityPlayer.Creature;
            if (!player) { Clear(); return; }
            if (Time.unscaledTime >= nextCheck && !baking)
            {
                nextCheck = Time.unscaledTime + 1f;
                int signature = Signature(player);
                if (player != bakedFor || signature != bakedSignature)
                {
                    bakedFor = player;
                    bakedSignature = signature;
                    host.StartCoroutine(Bake(player));
                }
            }
            Refresh();
        }

        internal static void Clear()
        {
            bones.Clear();
            fallbackColliders.Clear();
            bakedFor = null;
            bakedSignature = 0;
        }

        private static int Signature(Creature player)
        {
            int s = 17;
            try
            {
                List<Creature.RendererData> list = player.renderers;
                if (list != null)
                    for (int i = 0; i < list.Count; i++)
                    {
                        SkinnedMeshRenderer r = list[i].renderer;
                        if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                        Mesh m = r.sharedMesh;
                        s = s * 31 + r.GetInstanceID();
                        s = s * 31 + (m ? m.GetInstanceID() : 0);
                    }
            }
            catch (Exception) { }
            return s;
        }

        private static IEnumerator Bake(Creature player)
        {
            baking = true;
            var points = new Dictionary<Transform, List<Vector3>>();
            int readable = 0, unreadable = 0;
            List<Creature.RendererData> list = null;
            try { list = player.renderers; } catch (Exception) { }
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    SkinnedMeshRenderer r = null;
                    try { r = list[i].renderer; } catch (Exception) { }
                    if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    bool ok = false;
                    try { ok = AddRenderer(r, points); } catch (Exception e) { Debug.LogWarning("[Infinity] Mesh bake skipped " + r.name + ": " + e.Message); }
                    if (ok) readable++; else unreadable++;
                    yield return null;
                }
            }
            // Hands and feet: what you punch, kick and grab with. Their speed is read from the physics body they ride on
            // (the mesh bones only move when the pose is applied, so frame to frame they don't show a punch reliably).
            var limbs = new List<Transform>();
            var limbBodies = new List<Rigidbody>();
            try
            {
                foreach (RagdollPart part in player.ragdoll.parts)
                    if (part && part.meshBone && (part.type & (RagdollPart.Type.LeftHand | RagdollPart.Type.RightHand |
                        RagdollPart.Type.LeftFoot | RagdollPart.Type.RightFoot)) != 0)
                    {
                        limbs.Add(part.meshBone);
                        Rigidbody body = null;
                        try { if (part.physicBody != null) body = part.physicBody.rigidBody; } catch (Exception) { }
                        limbBodies.Add(body);
                    }
            }
            catch (Exception) { }
            var built = new List<Bone>();
            foreach (KeyValuePair<Transform, List<Vector3>> pair in points)
            {
                if (!pair.Key || pair.Value.Count < 6) continue;
                Bone b = Build(pair.Key, pair.Value);
                if (b == null) continue;
                for (int k = 0; k < limbs.Count && !b.hand; k++)
                {
                    b.hand = pair.Key == limbs[k] || pair.Key.IsChildOf(limbs[k]);
                    if (b.hand) b.limb = limbBodies[k];
                }
                built.Add(b);
            }
            bones.Clear();
            bones.AddRange(built);
            fallbackColliders.Clear();
            CollectColliders(player, hitbox);
            if (bones.Count == 0) fallbackColliders.AddRange(hitbox);
            baking = false;
            Debug.Log("[Infinity] Body outline baked: " + bones.Count + " bones from " + readable + " meshes" +
                (unreadable > 0 ? " (" + unreadable + " unreadable)" : "") +
                (bones.Count == 0 ? ", using " + fallbackColliders.Count + " hitbox colliders instead" : ""));
            Refresh(true);
        }

        private static bool AddRenderer(SkinnedMeshRenderer r, Dictionary<Transform, List<Vector3>> points)
        {
            Mesh mesh = r.sharedMesh;
            if (!mesh || !mesh.isReadable) return false;
            Vector3[] vertices = mesh.vertices;
            BoneWeight[] weights = mesh.boneWeights;
            Matrix4x4[] bind = mesh.bindposes;
            Transform[] skin = r.bones;
            if (vertices == null || weights == null || bind == null || skin == null) return false;
            if (weights.Length != vertices.Length || bind.Length == 0) return false;
            for (int v = 0; v < vertices.Length; v++)
            {
                BoneWeight w = weights[v];
                int b = w.boneIndex0; float best = w.weight0;
                if (w.weight1 > best) { best = w.weight1; b = w.boneIndex1; }
                if (w.weight2 > best) { best = w.weight2; b = w.boneIndex2; }
                if (w.weight3 > best) { best = w.weight3; b = w.boneIndex3; }
                if (b < 0 || b >= skin.Length || b >= bind.Length) continue;
                Transform bone = skin[b];
                if (!bone) continue;
                List<Vector3> into;
                if (!points.TryGetValue(bone, out into)) { into = new List<Vector3>(256); points.Add(bone, into); }
                into.Add(bind[b].MultiplyPoint3x4(vertices[v]));
            }
            return true;
        }

        private static Bone Build(Transform t, List<Vector3> pts)
        {
            int n = pts.Count;
            Vector3 c = Vector3.zero;
            for (int i = 0; i < n; i++) c += pts[i];
            c /= n;
            // Main axis by power iteration on the covariance.
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = pts[i] - c;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z;
                yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
            Vector3 a = new Vector3(1f, 0.7f, 0.3f).normalized;
            for (int k = 0; k < 24; k++)
            {
                Vector3 na = new Vector3(xx * a.x + xy * a.y + xz * a.z, xy * a.x + yy * a.y + yz * a.z, xz * a.x + yz * a.y + zz * a.z);
                if (na.sqrMagnitude < 1e-12f) break;
                a = na.normalized;
            }
            Vector3 u = Vector3.Cross(a, Mathf.Abs(a.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 w = Vector3.Cross(a, u);
            float tMin = float.MaxValue, tMax = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                float tt = Vector3.Dot(pts[i] - c, a);
                if (tt < tMin) tMin = tt;
                if (tt > tMax) tMax = tt;
            }
            float span = Mathf.Max(tMax - tMin, 1e-4f);
            int bins = Mathf.Clamp(Mathf.CeilToInt(span / BinLength), 2, 40);
            var radius = new float[bins * Angles];
            for (int i = 0; i < radius.Length; i++) radius[i] = -1f;
            float maxR = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = pts[i] - c;
                float tt = Vector3.Dot(d, a);
                Vector3 radial = d - a * tt;
                float rho = radial.magnitude;
                int bi = Mathf.Clamp((int)((tt - tMin) / span * bins), 0, bins - 1);
                float ang = Mathf.Atan2(Vector3.Dot(radial, w), Vector3.Dot(radial, u));
                int ai = ((int)Mathf.Floor((ang + Mathf.PI) / (2f * Mathf.PI) * Angles) % Angles + Angles) % Angles;
                int idx = bi * Angles + ai;
                if (rho > radius[idx]) radius[idx] = rho;
                if (rho > maxR) maxR = rho;
            }
            // Fill empty cells from their neighbours (angle first, then along the axis).
            for (int pass = 0; pass < 6; pass++)
            {
                bool any = false;
                for (int bi = 0; bi < bins; bi++)
                    for (int ai = 0; ai < Angles; ai++)
                    {
                        int idx = bi * Angles + ai;
                        if (radius[idx] >= 0f) continue;
                        float sum = 0f; int cnt = 0;
                        int l = bi * Angles + (ai + Angles - 1) % Angles, r = bi * Angles + (ai + 1) % Angles;
                        if (radius[l] >= 0f) { sum += radius[l]; cnt++; }
                        if (radius[r] >= 0f) { sum += radius[r]; cnt++; }
                        if (bi > 0 && radius[idx - Angles] >= 0f) { sum += radius[idx - Angles]; cnt++; }
                        if (bi < bins - 1 && radius[idx + Angles] >= 0f) { sum += radius[idx + Angles]; cnt++; }
                        if (cnt > 0) { radius[idx] = sum / cnt; any = true; }
                    }
                if (!any) break;
            }
            for (int i = 0; i < radius.Length; i++) if (radius[i] < 0f) radius[i] = 0f;
            float reach = Mathf.Sqrt(maxR * maxR + Mathf.Max(tMax * tMax, tMin * tMin));
            return new Bone { transform = t, centre = c, axis = a, u = u, w = w, tMin = tMin, tMax = tMax, bins = bins, radius = radius, maxRadius = maxR, worldReach = reach };
        }

        private static void CollectColliders(Creature player, List<Collider> into)
        {
            into.Clear();
            hitboxHands.Clear();
            try
            {
                foreach (RagdollPart part in player.ragdoll.parts)
                {
                    if (!part || part.colliderGroup == null) continue;
                    bool isHand = (part.type & (RagdollPart.Type.LeftHand | RagdollPart.Type.RightHand |
                        RagdollPart.Type.LeftFoot | RagdollPart.Type.RightFoot)) != 0;
                    foreach (Collider c in part.colliderGroup.colliders)
                        if (c && c.enabled && !c.isTrigger)
                        {
                            into.Add(c);
                            if (isHand) hitboxHands.Add(c);
                        }
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// After animation and VR IK have posed the body (LateUpdate): update the matrices, and measure each bone's
        /// speed from one finished pose to the next (sampling at the same point of every frame, so the IK correction
        /// is never mistaken for movement).
        /// </summary>
        internal static void LatePose()
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            for (int i = bones.Count - 1; i >= 0; i--)
            {
                Bone b = bones[i];
                if (!b.transform) continue;
                b.toWorld = b.transform.localToWorldMatrix;
                b.toLocal = b.transform.worldToLocalMatrix;
                b.worldCentre = b.toWorld.MultiplyPoint3x4(b.centre);
                if (b.hasLate)
                {
                    Vector3 v = (b.worldCentre - b.lateCentre) / dt;
                    b.velocity = v.sqrMagnitude > 2500f ? Vector3.zero : v;   // a teleport, not motion
                }
                b.lateCentre = b.worldCentre;
                b.hasLate = true;
            }
        }

        /// <summary>How fast this part of your body is moving: the physics speed for hands and feet, whichever is larger.</summary>
        private static Vector3 BoneVelocity(Bone b)
        {
            if (b.limb)
            {
                Vector3 pv = b.limb.GetPointVelocity(b.worldCentre);
                if (pv.sqrMagnitude > b.velocity.sqrMagnitude) return pv;
            }
            return b.velocity;
        }

        private static void Refresh(bool force = false)
        {
            if (!force && frame == Time.frameCount) return;
            frame = Time.frameCount;
            bool first = true;
            for (int i = bones.Count - 1; i >= 0; i--)
            {
                Bone b = bones[i];
                if (!b.transform) { bones.RemoveAt(i); continue; }
                b.toWorld = b.transform.localToWorldMatrix;
                b.toLocal = b.transform.worldToLocalMatrix;
                b.scale = b.toWorld.MultiplyVector(b.axis).magnitude;
                b.worldCentre = b.toWorld.MultiplyPoint3x4(b.centre);
                if (force) { b.velocity = Vector3.zero; b.hasLate = false; }
                float reach = b.worldReach * b.scale;
                Bounds bb = new Bounds(b.worldCentre, Vector3.one * (reach * 2f));
                if (first) { bounds = bb; first = false; } else bounds.Encapsulate(bb);
            }
            for (int i = fallbackColliders.Count - 1; i >= 0; i--)
            {
                Collider c = fallbackColliders[i];
                if (!c) { fallbackColliders.RemoveAt(i); continue; }
                if (first) { bounds = c.bounds; first = false; } else bounds.Encapsulate(c.bounds);
            }
            for (int i = hitbox.Count - 1; i >= 0; i--) if (!hitbox[i]) hitbox.RemoveAt(i);
            if (hitboxCentre.Length != hitbox.Count) { hitboxCentre = new Vector3[hitbox.Count]; hitboxReach = new float[hitbox.Count]; }
            for (int i = 0; i < hitbox.Count; i++)
            {
                Bounds hb = hitbox[i].bounds;
                hitboxCentre[i] = hb.center;
                hitboxReach[i] = hb.extents.magnitude;
                if (first) { bounds = hb; first = false; } else bounds.Encapsulate(hb);
            }
        }

        /// <summary>Distance to your mesh or your hitbox, whichever is nearer (used for physical threats).</summary>
        internal static float DistanceWithHitbox(Vector3 p, float reach, out Vector3 normal, out Vector3 velocity, out bool hand)
        {
            float best = Distance(p, reach, out normal, out velocity, out hand);
            float lim0 = Mathf.Min(reach, best);
            for (int i = 0; i < hitbox.Count && i < hitboxCentre.Length; i++)
            {
                float lim = hitboxReach[i] + lim0;
                if ((p - hitboxCentre[i]).sqrMagnitude > lim * lim) continue;
                Collider c = hitbox[i];
                if (!c || !c.enabled) continue;
                Vector3 cp = c.ClosestPoint(p);
                Vector3 off = p - cp;
                float d = off.magnitude;
                Vector3 n = d > 1e-5f ? off / d : (p - hitboxCentre[i]).normalized;
                if (d < 1e-5f) d = -0.01f;
                if (d < best)
                {
                    best = d; normal = n; hand = hitboxHands.Contains(c);
                    Rigidbody rb = c.attachedRigidbody;
                    velocity = rb ? rb.GetPointVelocity(cp) : Vector3.zero;
                }
            }
            return best;
        }

        /// <summary>A rough centre of the body this frame.</summary>
        internal static Vector3 Centre { get { return bounds.center; } }

        /// <summary>
        /// Distance from p to the outside of your body (negative inside). Points further than `reach` from the
        /// body return a value larger than reach. normal: outward direction at the nearest surface; velocity: how
        /// fast that part of your body is moving.
        /// </summary>
        internal static float Distance(Vector3 p, float reach, out Vector3 normal, out Vector3 velocity)
        {
            bool hand;
            return Distance(p, reach, out normal, out velocity, out hand);
        }

        internal static float Distance(Vector3 p, float reach, out Vector3 normal, out Vector3 velocity, out bool hand)
        {
            normal = Vector3.up; velocity = Vector3.zero; hand = false;
            float best = reach + 1f;
            if (!bounds.Contains(p))
            {
                Vector3 cp = bounds.ClosestPoint(p);
                if ((cp - p).sqrMagnitude > reach * reach) return best;
            }
            for (int i = 0; i < bones.Count; i++)
            {
                Bone b = bones[i];
                float bodyReach = b.worldReach * b.scale;
                float sq = (p - b.worldCentre).sqrMagnitude;
                float lim = bodyReach + Mathf.Min(reach, best);
                if (sq > lim * lim) continue;
                Vector3 n;
                float d = BoneDistance(b, p, out n);
                if (d < best) { best = d; normal = n; velocity = BoneVelocity(b); hand = b.hand; }
            }
            for (int i = 0; i < fallbackColliders.Count; i++)
            {
                Collider c = fallbackColliders[i];
                if (!c) continue;
                Vector3 cp = c.ClosestPoint(p);
                Vector3 off = p - cp;
                float d = off.magnitude;
                Vector3 n = d > 1e-5f ? off / d : (p - c.bounds.center).normalized;
                if (d < 1e-5f) d = -0.01f;
                if (d < best)
                {
                    best = d; normal = n;
                    Rigidbody rb = c.attachedRigidbody;
                    velocity = rb ? rb.GetPointVelocity(cp) : Vector3.zero;
                }
            }
            return best;
        }

        internal static float Distance(Vector3 p, float reach)
        {
            Vector3 n, v;
            return Distance(p, reach, out n, out v);
        }

        private static float BoneDistance(Bone b, Vector3 world, out Vector3 normalWorld)
        {
            Vector3 p = b.toLocal.MultiplyPoint3x4(world) - b.centre;
            float t = Vector3.Dot(p, b.axis);
            Vector3 radial = p - b.axis * t;
            float rho = radial.magnitude;
            float x = Vector3.Dot(radial, b.u), y = Vector3.Dot(radial, b.w);
            float ang = Mathf.Atan2(y, x);
            float span = Mathf.Max(b.tMax - b.tMin, 1e-4f);
            float tc = Mathf.Clamp(t, b.tMin, b.tMax);
            float R = Sample(b, (tc - b.tMin) / span, ang);
            Vector3 radialDir = rho > 1e-6f ? radial / rho : b.u;
            Vector3 nLocal;
            float dLocal;
            if (t >= b.tMin && t <= b.tMax)
            {
                dLocal = rho - R;
                nLocal = radialDir;
            }
            else
            {
                // Beyond an end of the bone: distance to the end disk of radius R.
                float over = t < b.tMin ? b.tMin - t : t - b.tMax;
                float side = Mathf.Max(0f, rho - R);
                dLocal = Mathf.Sqrt(over * over + side * side);
                Vector3 endDir = t < b.tMin ? -b.axis : b.axis;
                nLocal = (endDir * over + radialDir * side).normalized;
                if (nLocal.sqrMagnitude < 0.5f) nLocal = endDir;
            }
            normalWorld = b.toWorld.MultiplyVector(nLocal).normalized;
            return dLocal * b.scale;
        }

        private static float Sample(Bone b, float tn, float ang)
        {
            float fb = Mathf.Clamp(tn * b.bins - 0.5f, 0f, b.bins - 1);
            int b0 = (int)fb; int b1 = Mathf.Min(b0 + 1, b.bins - 1); float tb = fb - b0;
            float fa = (ang + Mathf.PI) / (2f * Mathf.PI) * Angles - 0.5f;
            int a0 = (int)Mathf.Floor(fa); float ta = fa - a0;
            a0 = ((a0 % Angles) + Angles) % Angles; int a1 = (a0 + 1) % Angles;
            float r00 = b.radius[b0 * Angles + a0], r01 = b.radius[b0 * Angles + a1];
            float r10 = b.radius[b1 * Angles + a0], r11 = b.radius[b1 * Angles + a1];
            return Mathf.Lerp(Mathf.Lerp(r00, r01, ta), Mathf.Lerp(r10, r11, ta), tb);
        }

        /// <summary>March along a ray to the first point where the body is within `range`; -1 if it never gets there.</summary>
        internal static float RayEnter(Vector3 origin, Vector3 dir, float maxDistance, float range)
        {
            float t = 0f;
            for (int i = 0; i < 96 && t <= maxDistance; i++)
            {
                float d = Distance(origin + dir * t, range + 1f);
                if (d <= range + 0.001f) return t;
                t += Mathf.Max((d - range) * 0.8f, 0.004f);
            }
            return -1f;
        }

        /// <summary>
        /// Like <see cref="RayEnter"/>, but also against your hitbox (the colliders the game uses for contact), which
        /// can sit outside your mesh: used to catch fast things before the physics step lets them touch you.
        /// </summary>
        internal static float RayEnterWithHitbox(Vector3 origin, Vector3 dir, float maxDistance, float range)
        {
            float t = 0f;
            for (int i = 0; i < 64 && t <= maxDistance; i++)
            {
                Vector3 n, v;
                bool h;
                float d = DistanceWithHitbox(origin + dir * t, range + 1f, out n, out v, out h);
                if (d <= range + 0.001f) return t;
                t += Mathf.Max((d - range) * 0.8f, 0.004f);
            }
            return -1f;
        }

        /// <summary>Closest approach of a ray segment to the body (min distance found while marching).</summary>
        internal static float RayClosest(Vector3 origin, Vector3 dir, float maxDistance, float range)
        {
            float t = 0f, best = float.MaxValue;
            for (int i = 0; i < 96 && t <= maxDistance; i++)
            {
                float d = Distance(origin + dir * t, range + 1f);
                if (d < best) best = d;
                if (best <= range) return best;
                t += Mathf.Max((d - range) * 0.8f, 0.004f);
            }
            return best;
        }
    }
}
