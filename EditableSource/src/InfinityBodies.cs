using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Physical threats: thrown and swung weapons, arrows, magic projectiles, NPC fists and feet, flying bodies.
    /// Anything that could hurt you is caught where it crosses the shell. From then on it hangs there (no gravity,
    /// no spin) and may only close half of its remaining distance to your skin per second. Walking into it pushes it.
    /// When it is no longer in front of you it carries on at the speed it arrived with; when Infinity goes down,
    /// everything held carries on and hits you.
    /// Contact between a held thing and your body is switched off while it is held, so it can never land a hit.
    /// </summary>
    internal static class InfinityBodies
    {
        // A weapon/item counts as a threat when it closes on your skin this fast (relative to that part of you, so
        // running onto a still blade counts). A body part counts on its own speed (so you can walk into people and
        // punch them, but their punches, kicks and falling bodies are stopped).
        private const float ItemThreatSpeed = 1.2f;      // blades and points
        private const float BluntThreatSpeed = 3.5f;     // clubs, rocks, junk: too slow to hurt below this
        private const float PartThreatSpeed = 2.5f;
        private const float ReleaseMargin = 0.012f;
        private const float Ln2 = 0.693147f;

        internal sealed class Held
        {
            public Rigidbody rb;
            public Item item;
            public RagdollPart part;
            public Creature owner;
            public Collider[] colliders;
            public Vector3 storedVelocity, storedAngular;
            public bool gravityChanged, storedGravity;
            public float prevD;
            public Vector3 normal;
            public bool entering;
            public float since;
            public ItemMagicProjectile projectile;
            public bool projHoming, projDirected;
            public Func<Vector3> projGuidance;
        }

        private static readonly Dictionary<Rigidbody, Held> held = new Dictionary<Rigidbody, Held>();
        private static readonly List<Held> scratch = new List<Held>();
        private static readonly List<Collider> bodyColliders = new List<Collider>();
        private static int bodyCollidersFrame = -1;
        private static Creature bodyCollidersFor;
        private static readonly Dictionary<Collider, float> ignoring = new Dictionary<Collider, float>();
        private static readonly List<Collider> ignoreScratch = new List<Collider>();
        private static readonly Dictionary<Rigidbody, Collider[]> colliderCache = new Dictionary<Rigidbody, Collider[]>();
        private static FieldInfo expiryStart;

        internal static int Count { get { return held.Count; } }
        internal static IEnumerable<Held> All { get { return held.Values; } }

        internal static bool IsHeldBy(Creature owner)
        {
            foreach (Held h in held.Values) if (h.owner == owner) return true;
            return false;
        }

        // ---------------------------------------------------------------------------------------------
        // Before the physics step.
        internal static void FixedTick()
        {
            if (!InfinityState.Active || !InfinityShell.Ready)
            {
                if (held.Count > 0) ReleaseAll(true);
                RestoreIgnores(true);
                return;
            }
            float dt = Time.fixedDeltaTime;
            float range = InfinitySettings.Range;
            Creature player = InfinityPlayer.Creature;
            RefreshBodyColliders(player);
            Bounds body = InfinityShell.BodyBounds;

            // 1) Things already held: hold them where Infinity allows.
            scratch.Clear();
            scratch.AddRange(held.Values);
            for (int i = 0; i < scratch.Count; i++)
            {
                Held h = scratch[i];
                if (!Valid(h)) { Forget(h); continue; }
                Vector3 n, bodyVel, contact;
                float d = Closest(h.colliders, range + 0.5f, out n, out bodyVel, out contact);
                h.since += dt;
                if (d > range + ReleaseMargin && !h.entering) { Release(h, true); continue; }
                h.normal = n;
                float floor = Mathf.Max(h.prevD * Mathf.Pow(2f, -dt), 0.0004f);
                Vector3 v = d > floor ? -n * ((d - floor) / dt) : n * ((floor - d) / dt);
                if (v.sqrMagnitude > 4f) v = v.normalized * 2f;
                if (!h.rb.isKinematic)
                {
                    h.rb.velocity = v;
                    h.rb.angularVelocity = Vector3.zero;
                }
                KeepProjectileAlive(h);
            }

            // 2) New threats crossing the shell this step.
            List<Item> items = Item.allActive;
            if (items != null)
                for (int i = 0; i < items.Count; i++)
                {
                    Item item = items[i];
                    if (!item || item.physicBody == null) continue;
                    Rigidbody rb = item.physicBody.rigidBody;
                    if (!rb || held.ContainsKey(rb)) continue;
                    if (item.holder) continue;                   // sheathed or worn
                    Vector3 ip = rb.position;
                    float far = 1.5f + rb.velocity.magnitude * dt * 2f;
                    if ((ip - body.ClosestPoint(ip)).sqrMagnitude > far * far) continue;
                    if (InfinityPlayer.OwnsItem(item)) continue; // yours: held, thrown or worn
                    Consider(rb, item, null, null, body, range, dt);
                }
            List<Creature> creatures = Creature.allActive;
            if (creatures != null)
                for (int i = 0; i < creatures.Count; i++)
                {
                    Creature c = creatures[i];
                    if (!c || c.isPlayer || c.ragdoll == null || c.ragdoll.parts == null) continue;
                    Transform root = c.ragdoll.rootPart ? c.ragdoll.rootPart.transform : c.transform;
                    if ((root.position - body.ClosestPoint(root.position)).sqrMagnitude > 9f) continue;
                    List<RagdollPart> parts = c.ragdoll.parts;
                    for (int k = 0; k < parts.Count; k++)
                    {
                        RagdollPart part = parts[k];
                        if (!part || part.physicBody == null) continue;
                        Rigidbody rb = part.physicBody.rigidBody;
                        if (!rb || held.ContainsKey(rb)) continue;
                        Consider(rb, null, part, c, body, range, dt);
                    }
                }
            RestoreIgnores(false);
        }

        private static void Consider(Rigidbody rb, Item item, RagdollPart part, Creature owner, Bounds body, float range, float dt)
        {
            Vector3 vel = rb.velocity;
            float speed = vel.magnitude;
            Collider[] cols = Colliders(rb);
            if (cols.Length == 0) return;
            Bounds ob = cols[0].bounds;
            for (int i = 1; i < cols.Length; i++) ob.Encapsulate(cols[i].bounds);
            float size = ob.extents.magnitude;
            float reachThisStep = range + speed * dt * 1.6f + 0.06f;
            Vector3 centre = ob.center;
            if ((centre - body.ClosestPoint(centre)).magnitude > size + reachThisStep + 0.1f) return;

            Vector3 n, bodyVel, contact;
            bool hand;
            float d = Closest(cols, reachThisStep + 0.2f, out n, out bodyVel, out contact, out hand);
            if (d > reachThisStep) return;

            Vector3 pointVel = rb.GetPointVelocity(contact);
            ItemMagicProjectile proj = item ? item.GetComponentInChildren<ItemMagicProjectile>() : null;
            bool threat;
            float approach;
            if (part)
            {
                approach = -Vector3.Dot(pointVel, n);
                threat = approach > PartThreatSpeed;
            }
            else
            {
                // Your hands reaching for something never make it a threat (you can still pick things up);
                // only its own motion counts there. Anywhere else, running onto a still blade counts.
                approach = hand ? -Vector3.Dot(pointVel, n) : -Vector3.Dot(pointVel - bodyVel, n);
                float limit = Sharp(item) ? ItemThreatSpeed : BluntThreatSpeed;
                threat = approach > limit || (proj && -Vector3.Dot(pointVel, n) > 0.05f);
                // The floor or anything you stand on is never pushed away.
                if (threat && n.y < -0.6f && pointVel.magnitude < 2f) threat = false;
            }
            if (!threat) return;
            // Will it reach the shell during this step?
            if (d > range && d - Mathf.Max(approach, 0.01f) * dt * 1.25f > range) return;

            Capture(rb, item, part, owner, cols, d, n, approach, range, dt, proj);
        }

        private static void Capture(Rigidbody rb, Item item, RagdollPart part, Creature owner, Collider[] cols, float d, Vector3 n,
            float approach, float range, float dt, ItemMagicProjectile proj)
        {
            var h = new Held { rb = rb, item = item, part = part, colliders = cols, normal = n };
            h.owner = owner;
            if (!h.owner && item)
            {
                try
                {
                    if (item.mainHandler && item.mainHandler.creature && !item.mainHandler.creature.isPlayer) h.owner = item.mainHandler.creature;
                    else if (item.lastHandler && item.lastHandler.creature && !item.lastHandler.creature.isPlayer &&
                             item.handlers != null && item.handlers.Count > 0) h.owner = item.lastHandler.creature;
                }
                catch (Exception) { }
            }
            h.storedVelocity = rb.velocity;
            h.storedAngular = rb.angularVelocity;
            if (item && !rb.isKinematic && rb.useGravity && !(item.handlers != null && item.handlers.Count > 0))
            {
                h.gravityChanged = true; h.storedGravity = true;
                rb.useGravity = false;
            }
            if (proj)
            {
                h.projectile = proj;
                h.projHoming = proj.homing; h.projDirected = proj.directedHoming; h.projGuidance = proj.guidanceFunc;
                proj.homing = false; proj.directedHoming = false; proj.guidanceFunc = null;
            }
            Ignore(cols, true);
            if (d > range)
            {
                // Crossing this step: let it travel exactly to the shell, along its own path, then hold it.
                float t = Mathf.Clamp01((d - range) / Mathf.Max(approach * dt, 1e-4f));
                if (!rb.isKinematic) { rb.velocity = h.storedVelocity * t; rb.angularVelocity = h.storedAngular * t; }
                h.entering = true;
                h.prevD = range;
            }
            else
            {
                h.prevD = Mathf.Max(d, 0.0004f);
                if (!rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            }
            held[rb] = h;
            if (h.owner) InfinityStruggle.Engage(h.owner, approach);
        }

        // ---------------------------------------------------------------------------------------------
        // After the physics step: correct anything that got closer than allowed (joint forces, your own movement).
        internal static void AfterPhysics()
        {
            if (held.Count == 0) return;
            if (!InfinityState.Active) return;
            float dt = Time.fixedDeltaTime;
            float range = InfinitySettings.Range;
            scratch.Clear();
            scratch.AddRange(held.Values);
            for (int i = 0; i < scratch.Count; i++)
            {
                Held h = scratch[i];
                if (!Valid(h)) { Forget(h); continue; }
                Vector3 n, bodyVel, contact;
                float d = Closest(h.colliders, range + 0.5f, out n, out bodyVel, out contact);
                float floor = Mathf.Max(h.prevD * Mathf.Pow(2f, -dt), 0.0004f);
                if (d < floor)
                {
                    Vector3 push = n * (floor - d + 0.0005f);
                    if (h.owner && InfinityStruggle.IsStruggling(h.owner))
                        push += UnityEngine.Random.insideUnitSphere * 0.0015f;   // straining against it
                    Vector3 np = h.rb.position + push;
                    h.rb.position = np;
                    h.rb.transform.position = np;
                    d = floor;
                }
                h.prevD = Mathf.Max(d, floor);
                h.normal = n;
                if (h.entering)
                {
                    h.entering = false;
                    if (!h.rb.isKinematic) { h.rb.velocity = Vector3.zero; h.rb.angularVelocity = Vector3.zero; }
                }
            }
        }

        /// <summary>Distance from the nearest point of these colliders to your body.</summary>
        internal static float Closest(Collider[] cols, float reach, out Vector3 normal, out Vector3 bodyVel, out Vector3 contact)
        {
            bool hand;
            return Closest(cols, reach, out normal, out bodyVel, out contact, out hand);
        }

        internal static float Closest(Collider[] cols, float reach, out Vector3 normal, out Vector3 bodyVel, out Vector3 contact, out bool hand)
        {
            float best = float.MaxValue;
            hand = false;
            normal = Vector3.up; bodyVel = Vector3.zero; contact = Vector3.zero;
            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (!c || !c.enabled) continue;
                Vector3 n, v;
                bool hd;
                Vector3 p = c.bounds.center;
                float d = InfinityShell.Distance(p, reach + c.bounds.extents.magnitude, out n, out v, out hd);
                for (int k = 0; k < 2; k++)
                {
                    Vector3 surface = p - n * d;
                    Vector3 q = ClosestOn(c, surface);
                    Vector3 n2, v2;
                    bool hd2;
                    float d2 = InfinityShell.Distance(q, reach, out n2, out v2, out hd2);
                    if (d2 < d || k == 0) { d = d2; n = n2; v = v2; p = q; hd = hd2; }
                }
                if (d < best) { best = d; normal = n; bodyVel = v; contact = p; hand = hd; }
            }
            return best;
        }

        private static readonly Dictionary<Item, bool> sharp = new Dictionary<Item, bool>();

        /// <summary>Has an edge or a point (any slash or pierce damager).</summary>
        private static bool Sharp(Item item)
        {
            bool v;
            if (sharp.TryGetValue(item, out v)) return v;
            v = false;
            try
            {
                if (item.collisionHandlers != null)
                    foreach (CollisionHandler ch in item.collisionHandlers)
                    {
                        if (!ch || ch.damagers == null) continue;
                        foreach (Damager dm in ch.damagers)
                            if (dm && dm.type != Damager.Type.Blunt) { v = true; break; }
                        if (v) break;
                    }
            }
            catch (Exception) { }
            if (sharp.Count > 1024) sharp.Clear();
            sharp[item] = v;
            return v;
        }

        private static Vector3 ClosestOn(Collider c, Vector3 p)
        {
            MeshCollider mc = c as MeshCollider;
            if (mc && !mc.convex) return c.bounds.ClosestPoint(p);
            return c.ClosestPoint(p);
        }

        private static Collider[] Colliders(Rigidbody rb)
        {
            Collider[] cols;
            if (colliderCache.TryGetValue(rb, out cols) && cols != null) return cols;
            var list = new List<Collider>();
            foreach (Collider c in rb.GetComponentsInChildren<Collider>())
                if (c && !c.isTrigger && c.attachedRigidbody == rb) list.Add(c);
            if (list.Count > 10)
            {
                list.Sort((a, b) => b.bounds.extents.sqrMagnitude.CompareTo(a.bounds.extents.sqrMagnitude));
                list.RemoveRange(10, list.Count - 10);
            }
            cols = list.ToArray();
            if (colliderCache.Count > 512) colliderCache.Clear();
            colliderCache[rb] = cols;
            return cols;
        }

        private static bool Valid(Held h)
        {
            if (!h.rb || !h.rb.gameObject.activeInHierarchy) return false;
            if (h.item && !h.item.gameObject.activeInHierarchy) return false;
            if (h.item && InfinityPlayer.OwnsItem(h.item)) return false;   // you took it out of the air
            return true;
        }

        private static void KeepProjectileAlive(Held h)
        {
            if (!h.projectile) return;
            try
            {
                if (expiryStart == null)
                    expiryStart = typeof(ItemMagicProjectile).GetField("expiryStartTime", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (expiryStart != null) expiryStart.SetValue(h.projectile, Time.time);
            }
            catch (Exception) { }
        }

        private static void Forget(Held h)
        {
            if (h.rb) held.Remove(h.rb);
            else
            {
                Rigidbody dead = null;
                foreach (KeyValuePair<Rigidbody, Held> pair in held) if (pair.Value == h) { dead = pair.Key; break; }
                if (!ReferenceEquals(dead, null)) held.Remove(dead);
            }
            RestoreState(h);
            Ignore(h.colliders, false, 0f);
        }

        private static void RestoreState(Held h)
        {
            try
            {
                if (h.gravityChanged && h.rb) h.rb.useGravity = h.storedGravity;
                if (h.projectile)
                {
                    h.projectile.homing = h.projHoming;
                    h.projectile.directedHoming = h.projDirected;
                    h.projectile.guidanceFunc = h.projGuidance;
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// Free things (arrows, thrown items, projectiles, falling bodies) carry on at their stored speed. A weapon or
        /// limb still attached to its owner is left to the owner, so a retracting arm is never flung back at you.
        /// </summary>
        private static bool Free(Held h)
        {
            try
            {
                if (h.item) return h.item.handlers == null || h.item.handlers.Count == 0;
                if (h.part && h.owner)
                    return h.owner.isKilled || (h.owner.ragdoll && h.owner.ragdoll.state != Ragdoll.State.Standing);
            }
            catch (Exception) { }
            return true;
        }

        /// <summary>Let it go: it carries on with the speed it arrived with.</summary>
        private static void Release(Held h, bool resume)
        {
            held.Remove(h.rb);
            RestoreState(h);
            if (resume && h.rb && !h.rb.isKinematic && Free(h))
            {
                h.rb.velocity = h.storedVelocity;
                h.rb.angularVelocity = h.storedAngular;
            }
            // Keep ignoring your body for a moment so a thing sliding past doesn't clip you on the way out.
            Ignore(h.colliders, false, 0.6f);
        }

        internal static void ReleaseAll(bool resume)
        {
            scratch.Clear();
            scratch.AddRange(held.Values);
            held.Clear();
            for (int i = 0; i < scratch.Count; i++)
            {
                Held h = scratch[i];
                RestoreState(h);
                if (resume && h.rb && !h.rb.isKinematic && Free(h))
                {
                    h.rb.velocity = h.storedVelocity;
                    h.rb.angularVelocity = h.storedAngular;
                }
            }
            RestoreIgnores(true);
        }

        // ---------------------------------------------------------------------------------------------
        // Contact switching between held things and your body.
        private static void RefreshBodyColliders(Creature player)
        {
            if (bodyCollidersFor == player && Time.frameCount - bodyCollidersFrame < 90) return;
            bodyCollidersFor = player;
            bodyCollidersFrame = Time.frameCount;
            bodyColliders.Clear();
            if (!player) return;
            try
            {
                foreach (RagdollPart part in player.ragdoll.parts)
                {
                    if (!part || part.colliderGroup == null) continue;
                    foreach (Collider c in part.colliderGroup.colliders)
                        if (c && !c.isTrigger) bodyColliders.Add(c);
                }
                foreach (Collider c in player.GetComponentsInChildren<Collider>())
                    if (c && !c.isTrigger && !bodyColliders.Contains(c)) bodyColliders.Add(c);
                if (player.locomotion && player.locomotion.capsuleCollider && !bodyColliders.Contains(player.locomotion.capsuleCollider))
                    bodyColliders.Add(player.locomotion.capsuleCollider);
            }
            catch (Exception) { }
        }

        private static void Ignore(Collider[] cols, bool on, float holdFor = 0f)
        {
            if (cols == null) return;
            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (!c) continue;
                if (on)
                {
                    if (!ignoring.ContainsKey(c)) SetIgnore(c, true);
                    ignoring[c] = float.MaxValue;
                }
                else if (ignoring.ContainsKey(c))
                {
                    if (holdFor <= 0f) { SetIgnore(c, false); ignoring.Remove(c); }
                    else ignoring[c] = Time.time + holdFor;
                }
            }
        }

        private static void SetIgnore(Collider c, bool on)
        {
            for (int i = 0; i < bodyColliders.Count; i++)
            {
                Collider b = bodyColliders[i];
                if (b && c) Physics.IgnoreCollision(c, b, on);
            }
        }

        private static void RestoreIgnores(bool all)
        {
            if (ignoring.Count == 0) return;
            ignoreScratch.Clear();
            float now = Time.time;
            foreach (KeyValuePair<Collider, float> pair in ignoring)
                if (all || pair.Value <= now) ignoreScratch.Add(pair.Key);
            for (int i = 0; i < ignoreScratch.Count; i++)
            {
                Collider c = ignoreScratch[i];
                if (c) SetIgnore(c, false);
                ignoring.Remove(c);
            }
        }
    }
}
