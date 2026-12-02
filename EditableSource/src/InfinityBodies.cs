using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Physical threats: swung and thrown weapons, arrows, magic projectiles, NPC fists and feet, flying bodies.
    /// Anything that could hurt you is caught where it crosses the shell and from then on follows Infinity's halving
    /// (see <see cref="Halving"/>) down to the Hard Stop, where it freezes. Free things (arrows, thrown things, bodies,
    /// fireballs) are frozen in place for everyone while held, so nothing else can carry them off; walking or reaching
    /// into them pushes them back, so your hand never touches a fireball or a blade. Something still in its owner's grip
    /// (a weapon, an enemy's arm) is never moved by force: it is only stopped from coming any closer, so it stays in their
    /// hand and they can always pull it away (enemy attacks are mostly slowed before they get here: see
    /// <see cref="InfinityStruggle"/>). Infinity slows motion toward you, not time: a caught thing's flames, glow and trail
    /// carry on as they are. When one is no longer in front of you it carries on at the speed it arrived with; when
    /// Infinity goes down, everything held carries on and hits you. Contact between a held thing and your body is switched
    /// off while it is held (exactly those pairs, and exactly those are given back), so it can never land a hit; your own
    /// punches and kicks on enemies always land.
    /// </summary>
    internal static class InfinityBodies
    {
        private const float ReleaseMargin = 0.012f;
        private const float StrikeSpeed = 0.8f;     // your hand or foot closing on an enemy faster than this: your strike
        private const float ClockFloor = 0.015f;    // the slowest a caught thing's own spin gets (never quite stopped)
        private const float ClockEase = 0.06f;      // how quickly that spin settles to how slow its approach has become

        internal sealed class Held
        {
            public Rigidbody rb;
            public PhysicBody pb;
            public Item item;
            public RagdollPart part;
            public Creature owner;          // the NPC whose weapon or limb this is, if any
            public bool free;               // not held by anyone: frozen in place while held
            public bool frozeIt;            // we froze it (and must unfreeze it)
            public Collider[] colliders;
            public Vector3 storedVelocity, storedAngular;
            public bool gravityChanged, storedGravity;
            public Halving zeno;
            public bool entering;
            public ItemMagicProjectile projectile;
            public bool projHoming, projDirected;
            public Func<Vector3> projGuidance;
            public float arrival;           // how fast it was closing on you when it was caught (m/s)
            public float clock = 1f;        // how much of its own spin it keeps: as slow as its approach has become
            public List<ParticleSystem> effects;   // an arrow's or thrown weapon's own embers, slowed with it
            public List<float> effectSpeeds;
        }

        /// <summary>The body colliders one held collider has been told to ignore (exactly these get contact back).</summary>
        private sealed class Ignored
        {
            public readonly HashSet<Collider> partners = new HashSet<Collider>();
            public float until = float.MaxValue;
        }

        private static readonly Dictionary<Rigidbody, Held> held = new Dictionary<Rigidbody, Held>();
        private static readonly List<Held> scratch = new List<Held>();
        private static readonly List<Collider> bodyColliders = new List<Collider>();
        private static readonly HashSet<Collider> limbColliders = new HashSet<Collider>();
        private static int bodyCollidersFrame = -1;
        private static int bodySignature;
        private static Creature bodyCollidersFor;
        private static readonly Dictionary<Collider, Ignored> ignoring = new Dictionary<Collider, Ignored>();
        private static readonly List<Collider> ignoreScratch = new List<Collider>();
        private static readonly List<Collider> partnerScratch = new List<Collider>();
        private static readonly Dictionary<Rigidbody, Collider[]> colliderCache = new Dictionary<Rigidbody, Collider[]>();
        private static readonly Dictionary<Rigidbody, float> cacheTimes = new Dictionary<Rigidbody, float>();
        private static FieldInfo expiryStart, forcedFreeze, noPierceField;
        private static bool loggedThresholds;
        private static readonly Dictionary<Creature, float> hitByYou = new Dictionary<Creature, float>();
        private static readonly List<Creature> justHit = new List<Creature>();
        // Items told not to pierce you, and exactly which of your parts each was told about (to undo exactly that).
        private static readonly Dictionary<Item, List<RagdollPart>> noPierce = new Dictionary<Item, List<RagdollPart>>();
        private static bool hitHooked;

        internal static int Count { get { return held.Count; } }

        // The game's own "this counts as a hit" speeds: an item hit registers above collisionEnterVelocityRange.x
        // (0.25 m/s in the base game, and any registered hit on the player does at least 5 damage), a body part above
        // its ragdoll's collisionMinVelocity (2 m/s). Infinity stops things well before either.
        private static float ItemHitSpeed
        {
            get
            {
                float v = 0.25f;
                try { if (Catalog.gameData != null) v = Catalog.gameData.collisionEnterVelocityRange.x; } catch (Exception) { }
                return Mathf.Clamp(v, 0.1f, 2f);
            }
        }

        private static float PartHitSpeed(Creature c)
        {
            float v = 2f;
            try { if (c && c.ragdoll) v = c.ragdoll.collisionMinVelocity; } catch (Exception) { }
            return Mathf.Clamp(v * 0.75f, 0.8f, 3f);
        }

        /// <summary>Anyone you just hit is reacting to your hit, not attacking: leave them alone for a moment.</summary>
        private static void HookHits()
        {
            if (hitHooked) return;
            hitHooked = true;
            EventManager.onCreatureHit += (c, ci, time) =>
            {
                try
                {
                    if (!c || c.isPlayer || ci == null || time != EventTime.OnEnd) return;
                    bool yours = false;
                    if (ci.sourceColliderGroup && ci.sourceColliderGroup.collisionHandler)
                    {
                        CollisionHandler ch = ci.sourceColliderGroup.collisionHandler;
                        if (ch.item) yours = InfinityPlayer.OwnsItem(ch.item);
                        else if (ch.ragdollPart && ch.ragdollPart.ragdoll) yours = ch.ragdollPart.ragdoll.creature && ch.ragdollPart.ragdoll.creature.isPlayer;
                    }
                    if (!yours && ci.casterHand && ci.casterHand.mana) yours = ci.casterHand.mana.creature && ci.casterHand.mana.creature.isPlayer;
                    if (!yours) return;
                    hitByYou[c] = Time.time + 1.2f;
                    // They react to your hit: nothing of theirs stays held, and they stop straining.
                    if (!justHit.Contains(c)) justHit.Add(c);
                    InfinityStruggle.Release(c);
                }
                catch (Exception) { }
            };
        }

        /// <summary>You're hitting this enemy or holding them: what they do now is a reaction to you.</summary>
        internal static bool Exempt(Creature c, Creature player)
        {
            return c && BeingHitOrHeldByYou(c, player);
        }

        private static bool BeingHitOrHeldByYou(Creature c, Creature player)
        {
            float until;
            if (hitByYou.TryGetValue(c, out until) && Time.time < until) return true;
            try
            {
                if (player)
                {
                    if (GrabbedFrom(player.handLeft, c) || GrabbedFrom(player.handRight, c)) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        private static bool GrabbedFrom(RagdollHand hand, Creature c)
        {
            if (!hand || !hand.grabbedHandle) return false;
            Creature owner = hand.grabbedHandle.GetComponentInParent<Creature>();
            return owner == c;
        }

        // ---------------------------------------------------------------------------------------------
        // Piercing.
        private static HashSet<RagdollPart> NoPierceSet(Item item)
        {
            try
            {
                if (noPierceField == null)
                    noPierceField = typeof(Item).GetField("penetrateNotAllowedParts", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return noPierceField != null ? noPierceField.GetValue(item) as HashSet<RagdollPart> : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Nothing may stick in you while Infinity is up: pop out anything that does, and forbid new ones.</summary>
        private static void NoPiercing(Item item, Creature player)
        {
            if (!player || noPierce.ContainsKey(item)) return;
            var added = new List<RagdollPart>();
            try
            {
                HashSet<RagdollPart> set = NoPierceSet(item);
                foreach (RagdollPart part in player.ragdoll.parts)
                {
                    if (!part) continue;
                    if (set != null) { if (set.Add(part)) added.Add(part); }   // only the ones not already forbidden
                    else { item.PreventPenetration(part); added.Add(part); }
                }
            }
            catch (Exception) { }
            noPierce[item] = added;
        }

        private static bool StuckInYou(Item item)
        {
            try
            {
                if (item.collisionHandlers == null) return false;
                foreach (CollisionHandler ch in item.collisionHandlers)
                {
                    if (!ch || ch.penetratedObjects == null) continue;
                    foreach (CollisionHandler other in ch.penetratedObjects)
                        if (other && other.ragdollPart && other.ragdollPart.ragdoll && other.ragdollPart.ragdoll.creature &&
                            other.ragdollPart.ragdoll.creature.isPlayer) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        private static void AllowPiercingAgain()
        {
            if (noPierce.Count == 0) return;
            foreach (KeyValuePair<Item, List<RagdollPart>> pair in noPierce)
            {
                Item item = pair.Key;
                if (!item) continue;
                try
                {
                    HashSet<RagdollPart> set = NoPierceSet(item);
                    foreach (RagdollPart part in pair.Value)
                    {
                        if (ReferenceEquals(part, null)) continue;
                        if (set != null) set.Remove(part);
                        else if (part) item.AllowPenetration(part);
                    }
                }
                catch (Exception) { }
            }
            noPierce.Clear();
        }

        // ---------------------------------------------------------------------------------------------
        // Before the physics step.
        internal static void FixedTick()
        {
            tickCount++;
            HookHits();
            if (!InfinityState.Active || !InfinityShell.Ready)
            {
                if (held.Count > 0) ReleaseAll(true);
                RestoreIgnores(true);
                AllowPiercingAgain();
                justHit.Clear();
                return;
            }
            if (!loggedThresholds)
            {
                loggedThresholds = true;
                Debug.Log("[Infinity] Stops items closing faster than " + (ItemHitSpeed * 0.8f).ToString("0.00") +
                          " m/s and enemy limbs faster than " + PartHitSpeed(null).ToString("0.00") + " m/s");
            }
            float dt = Time.fixedDeltaTime;
            float range = InfinitySettings.Range;
            Creature player = InfinityPlayer.Creature;
            RefreshBodyColliders(player);
            Bounds body = InfinityShell.BodyBounds;

            // 0) Enemies you just hit: let go of their limbs so your hit and their reaction play out.
            if (justHit.Count > 0)
            {
                for (int i = 0; i < justHit.Count; i++) LetGoOfParts(justHit[i]);
                justHit.Clear();
            }

            // 1) Things already held: put them where Infinity allows this step.
            scratch.Clear();
            scratch.AddRange(held.Values);
            for (int i = 0; i < scratch.Count; i++)
            {
                Held h = scratch[i];
                if (!Valid(h)) { Forget(h); continue; }
                Vector3 n, bodyVel, contact;
                bool limb;
                float d = HeldDistance(h, range + 0.5f, out n, out bodyVel, out contact, out limb);
                // Your fist or foot driving into an enemy: that's your strike, and it lands. Anything that could hurt you
                // (a blade, an arrow, a fireball) is never let through this way: reaching into it pushes it back.
                if (h.part && limb && d < range + 0.2f && Vector3.Dot(bodyVel, n) > StrikeSpeed) { LetGoForStrike(h); continue; }
                if (d > range + ReleaseMargin && !h.entering) { Release(h, true); continue; }
                if (h.entering) continue;   // still travelling to the shell this step
                float next = h.zeno.Step(dt, d);
                if (h.frozeIt)
                {
                    Shift(h, -n * (d - next));   // toward you while it creeps in, away if you walked into it
                    Spin(h, dt);
                }
                else if (!h.rb.isKinematic)
                {
                    if (h.free)
                    {
                        // Couldn't be frozen: hold it by its speed instead.
                        Vector3 v = -n * (d - next) / dt;
                        if (v.sqrMagnitude > 9f) v = v.normalized * 3f;
                        h.rb.velocity = v;
                        h.rb.angularVelocity = h.storedAngular * h.clock;
                    }
                    else LimitApproach(h, n, (d - next) / dt);
                }
                if ((tickCount % 6) == 0) Ignore(h.colliders, true, 0f, true);
                Tock(h, dt);
                KeepProjectileAlive(h);
            }

            // 2) New threats crossing the shell this step.
            float itemSpeed = ItemHitSpeed * 0.8f;
            List<Item> items = Item.allActive;
            if (items != null)
                for (int i = 0; i < items.Count; i++)
                {
                    Item item = items[i];
                    if (!item || item.physicBody == null) continue;
                    Rigidbody rb = item.physicBody.rigidBody;
                    if (!rb) continue;
                    if (item.holder) continue;                       // sheathed or worn
                    Vector3 ip = rb.position;
                    // Measured to the tip, not the middle: a spear's point reaches you long before its centre does.
                    ItemParts parts = PartsOf(item, rb);
                    float far = 1.5f + parts.radius + rb.velocity.magnitude * dt * 2f;
                    if ((ip - body.ClosestPoint(ip)).sqrMagnitude > far * far) continue;
                    if (InfinityPlayer.OwnsItem(item)) continue;     // yours: held, thrown or worn
                    // Its sparks and embers are watched closely from now on (they can't wait for the next sweep).
                    InfinityParticles.Watch(item);
                    // Untouchable: nothing of an enemy's (a blade, a shield, a fireball) can physically touch your body while
                    // Infinity is up, held or not; contact comes back half a second after it leaves your surroundings.
                    {
                        Collider[] near = parts.colliders;   // every piece: blade, head, chain, switched off or not
                        // (re-applied every other step: the game switches weapon colliders off and on, and Unity forgets
                        // ignored contacts whenever it does, which is how blades kept landing)
                        if (near.Length > 0) { Ignore(near, true, 0f, (tickCount % 6) == 0); Ignore(near, false, 0.5f); }
                    }
                    if (held.ContainsKey(rb)) continue;
                    if (item.isPenetrating)
                    {
                        // Stuck in you: pop it out. Stuck in anything else: it moves with that.
                        if (StuckInYou(item)) { try { item.FullyUnpenetrate(); Debug.Log("[Infinity] Pushed " + item.name + " out of you"); } catch (Exception) { } }
                        continue;
                    }
                    NoPiercing(item, player);
                    ConsiderItem(rb, item, body, range, dt, itemSpeed);
                }
            List<Creature> creatures = Creature.allActive;
            if (creatures != null)
                for (int i = 0; i < creatures.Count; i++)
                {
                    Creature c = creatures[i];
                    if (!c || c.isPlayer || c.ragdoll == null || c.ragdoll.parts == null) continue;
                    Transform root = c.ragdoll.rootPart ? c.ragdoll.rootPart.transform : c.transform;
                    if ((root.position - body.ClosestPoint(root.position)).sqrMagnitude > 9f) continue;
                    if (BeingHitOrHeldByYou(c, player)) continue;
                    float partSpeed = PartHitSpeed(c);
                    List<RagdollPart> parts = c.ragdoll.parts;
                    for (int k = 0; k < parts.Count; k++)
                    {
                        RagdollPart part = parts[k];
                        if (!part || part.physicBody == null) continue;
                        Rigidbody rb = part.physicBody.rigidBody;
                        if (!rb || held.ContainsKey(rb)) continue;
                        ConsiderPart(rb, part, c, body, range, dt, partSpeed);
                    }
                }
            RestoreIgnores(false);
        }

        private static bool Near(Rigidbody rb, Collider[] cols, Bounds body, float reachThisStep)
        {
            Bounds ob = cols[0].bounds;
            for (int i = 1; i < cols.Length; i++) ob.Encapsulate(cols[i].bounds);
            Vector3 centre = ob.center;
            return (centre - body.ClosestPoint(centre)).magnitude <= ob.extents.magnitude + reachThisStep + 0.1f;
        }

        /// <summary>
        /// This point of it is charged with fire, lightning or gravity (its blade, not its handle): it hurts to touch,
        /// even if it's you doing the touching.
        /// </summary>
        private static bool ImbuedAt(Item item, Vector3 point)
        {
            try
            {
                List<Imbue> imbues = item.imbues;
                if (imbues == null) return false;
                for (int i = 0; i < imbues.Count; i++)
                {
                    Imbue im = imbues[i];
                    if (!im || im.spellCastBase == null || im.energy <= 0.01f || !im.colliderGroup) continue;
                    List<Collider> cols = im.colliderGroup.colliders;
                    if (cols == null) continue;
                    for (int k = 0; k < cols.Count; k++)
                    {
                        Collider c = cols[k];
                        if (c && c.bounds.SqrDistance(point) < 0.0004f) return true;   // within 2cm of the charged part
                    }
                }
            }
            catch (Exception) { }
            return false;
        }

        private static void ConsiderItem(Rigidbody rb, Item item, Bounds body, float range, float dt, float threatSpeed)
        {
            Collider[] cols = Colliders(rb);
            float speed = rb.velocity.magnitude;
            float reachThisStep = range + speed * dt * 1.6f + 0.06f;
            Vector3 n, bodyVel, contact;
            bool hand;
            float d;
            if (cols.Length > 0)
            {
                if (!Near(rb, cols, body, reachThisStep)) return;
                d = Closest(cols, reachThisStep + 0.2f, out n, out bodyVel, out contact, out hand);
            }
            else
            {
                // No live collider (some arrows fly on a raycast): use its centre.
                contact = rb.worldCenterOfMass;
                d = InfinityShell.DistanceWithHitbox(contact, reachThisStep + 0.2f, out n, out bodyVel, out hand);
            }
            // Fast things can cross the whole shell in one step: sweep along their path too.
            if (d > reachThisStep && speed > 4f)
            {
                Vector3 dir = rb.velocity / speed;
                float travel = speed * dt * 1.6f + 0.1f;
                Vector3 from = cols.Length > 0 ? contact : rb.worldCenterOfMass;
                float enter = InfinityShell.RayEnter(from, dir, travel, range);
                if (enter < 0f) return;
                d = range + enter * Mathf.Max(0.2f, -Vector3.Dot(dir, n));
                Vector3 nn, vv; bool hh;
                InfinityShell.DistanceWithHitbox(from + dir * enter, range + 0.3f, out nn, out vv, out hh);
                n = nn; bodyVel = vv; hand = hh;
            }
            if (d > reachThisStep) return;

            Vector3 pointVel = rb.GetPointVelocity(contact);
            ItemMagicProjectile proj = item.GetComponentInChildren<ItemMagicProjectile>();
            bool heldByNpc = item.handlers != null && item.handlers.Count > 0;
            bool flying = item.isThrowed || item.isFlying || pointVel.sqrMagnitude > 1f;
            // A free item lying still can't hurt you (the game only lets held, thrown or moving things hit): walk into
            // it, kick it, pick it up. Anything held by an enemy, thrown or flying can.
            if (!heldByNpc && !flying && !proj) return;
            // Your hands reaching for something never make it a threat (you can still grab an enemy's weapon), only its
            // own motion counts there; anywhere else, running onto a still blade counts. Something that burns or shocks
            // to the touch (a fireball, the charged blade of a weapon) counts however it's closing: your hand pushes it
            // back instead. (You can still take an enemy's charged weapon by its handle.)
            bool harmful = proj || ImbuedAt(item, contact);
            float approach = hand && !harmful ? -Vector3.Dot(pointVel, n) : -Vector3.Dot(pointVel - bodyVel, n);
            bool ownerAttacking = false;
            try
            {
                Creature holder = heldByNpc && item.mainHandler ? item.mainHandler.creature : null;
                ownerAttacking = holder && !holder.isPlayer && holder.brain && holder.brain.isAttacking;
            }
            catch (Exception) { }
            // Mid-attack, any approach at all counts: a slowed blade is still a blade.
            bool threat = approach > (ownerAttacking ? 0.03f : threatSpeed) || (proj && -Vector3.Dot(pointVel, n) > 0.05f);
            // The floor or anything you stand on is never pushed away.
            if (threat && n.y < -0.6f && pointVel.magnitude < 2f) threat = false;
            if (!threat) return;
            if (d > range && d - Mathf.Max(approach, 0.01f) * dt * 1.25f > range) return;   // not reaching the shell this step
            Creature owner = null;
            try
            {
                if (heldByNpc && item.mainHandler && item.mainHandler.creature && !item.mainHandler.creature.isPlayer) owner = item.mainHandler.creature;
                else if (heldByNpc && item.lastHandler && item.lastHandler.creature && !item.lastHandler.creature.isPlayer) owner = item.lastHandler.creature;
            }
            catch (Exception) { }
            Capture(rb, item, null, owner, !heldByNpc, cols, d, approach, range, dt, proj);
        }

        private static void ConsiderPart(Rigidbody rb, RagdollPart part, Creature c, Bounds body, float range, float dt, float threatSpeed)
        {
            Collider[] cols = Colliders(rb);
            if (cols.Length == 0) return;
            float speed = rb.velocity.magnitude;
            if (speed < threatSpeed * 0.9f) return;   // too slow to be a hit whatever direction it's going
            float reachThisStep = range + speed * dt * 1.6f + 0.06f;
            if (!Near(rb, cols, body, reachThisStep)) return;
            Vector3 n, bodyVel, contact;
            bool limb;
            float d = Closest(cols, reachThisStep + 0.2f, out n, out bodyVel, out contact, out limb);
            if (d > reachThisStep) return;
            // A body part counts on its own speed, so you can walk into people and punch them, but their punches,
            // kicks and falling bodies are stopped.
            float approach = -Vector3.Dot(rb.GetPointVelocity(contact), n);
            if (approach <= threatSpeed) return;
            // You're the one closing in (a punch, a kick, a shoulder charge): your hit, let it land.
            float yours = Vector3.Dot(bodyVel, n);
            if (yours >= approach || (limb && yours > StrikeSpeed)) return;
            if (n.y < -0.6f && approach < 2f) return;   // something you're standing on
            if (d > range && d - approach * dt * 1.25f > range) return;
            bool free = c.isKilled || (c.ragdoll && c.ragdoll.state != Ragdoll.State.Standing);
            Capture(rb, null, part, c, free, cols, d, approach, range, dt, null);
        }

        private static void Capture(Rigidbody rb, Item item, RagdollPart part, Creature owner, bool free, Collider[] cols, float d,
            float approach, float range, float dt, ItemMagicProjectile proj)
        {
            var h = new Held { rb = rb, item = item, part = part, owner = owner, free = free, colliders = cols };
            h.pb = item ? item.physicBody : (part ? part.physicBody : null);
            h.storedVelocity = rb.velocity;
            h.storedAngular = rb.angularVelocity;
            h.arrival = Mathf.Max(approach, h.storedVelocity.magnitude * 0.5f, 0.3f);
            if (proj)
            {
                h.projectile = proj;
                h.projHoming = proj.homing; h.projDirected = proj.directedHoming; h.projGuidance = proj.guidanceFunc;
                proj.homing = false; proj.directedHoming = false; proj.guidanceFunc = null;
                InfinityParticles.Watch(proj.effectInstance);
            }
            if (item && !proj) SlowEffects(h);
            Ignore(cols, true);
            if (d > range && free && item)
            {
                // A free thing (arrow, thrown weapon, projectile): put it exactly where its path crosses the shell
                // and stop it there, before the physics step can carry it into you.
                float sp = h.storedVelocity.magnitude;
                if (sp > 1e-3f)
                {
                    Vector3 dir = h.storedVelocity / sp;
                    float cos = Mathf.Max(0.2f, approach / Mathf.Max(sp, 1e-3f));
                    Shift(h, dir * ((d - range) / cos));
                }
                h.zeno = new Halving(range);
                Hold(h);
            }
            else if (d > range)
            {
                // Crossing this step: let it travel exactly to the shell, along its own path, then hold it.
                float t = Mathf.Clamp01((d - range) / Mathf.Max(approach * dt, 1e-4f));
                if (!rb.isKinematic) { rb.velocity = h.storedVelocity * t; rb.angularVelocity = h.storedAngular * t; }
                h.entering = true;
                h.zeno = new Halving(range);
            }
            else
            {
                h.zeno = new Halving(Mathf.Max(d, 0f));
                Hold(h);
            }
            held[rb] = h;
            if (h.owner && !h.free) InfinityStruggle.Engage(h.owner, approach);
        }

        /// <summary>Stop it dead: free things are frozen in place, anything still in someone's grip just loses its speed.</summary>
        private static void Hold(Held h)
        {
            if (!h.rb) return;
            if (!h.rb.isKinematic) { h.rb.velocity = Vector3.zero; h.rb.angularVelocity = Vector3.zero; }
            if (!h.free || h.pb == null || h.frozeIt) return;
            try
            {
                if (forcedFreeze == null)
                    forcedFreeze = typeof(PhysicBody).GetField("_isForcedFreeze", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                bool already = forcedFreeze != null && forcedFreeze.GetValue(h.pb) is bool && (bool)forcedFreeze.GetValue(h.pb);
                if (already) return;   // the game froze it for its own reasons: leave that alone
                h.pb.ForceFreeze();
                h.frozeIt = true;
            }
            catch (Exception)
            {
                // Couldn't freeze it: hold it the old way (no gravity, speed set every step).
                if (h.item && h.rb.useGravity) { h.gravityChanged = true; h.storedGravity = true; h.rb.useGravity = false; }
            }
        }

        private static void Shift(Held h, Vector3 move)
        {
            if (move.sqrMagnitude < 1e-12f || !h.rb) return;
            Vector3 np = h.rb.position + move;
            h.rb.position = np;
            h.rb.transform.position = np;
        }

        /// <summary>A frozen thing keeps turning the way it was, as slowly as its approach now is (a caught axe still spins, slowly).</summary>
        private static void Spin(Held h, float dt)
        {
            Vector3 w = h.storedAngular;
            float rate = w.magnitude * h.clock;
            if (rate < 1e-4f || !h.rb) return;
            Quaternion q = Quaternion.AngleAxis(rate * dt * Mathf.Rad2Deg, w / w.magnitude) * h.rb.rotation;
            h.rb.rotation = q;
            h.rb.transform.rotation = q;
        }

        /// <summary>
        /// Something still in its owner's grip (an enemy's weapon or arm) is never moved by force, so it never tears
        /// out of their hand or shakes: only the part of its speed that would bring it closer than Infinity allows is
        /// taken away. Sideways and away it moves freely, so they can always pull it back.
        /// </summary>
        private static void LimitApproach(Held h, Vector3 n, float allowedIn)
        {
            Vector3 v = h.rb.velocity;
            float inward = -Vector3.Dot(v, n);
            float limit = Mathf.Max(allowedIn, 0f);
            if (inward > limit) h.rb.velocity = v + n * (inward - limit);
        }

        /// <summary>How much of its own spin a caught thing keeps: as slow, compared with how it arrived, as its approach now is.</summary>
        private static void Tock(Held h, float dt)
        {
            float target = h.zeno.Frozen ? ClockFloor : Mathf.Clamp(h.zeno.Speed / Mathf.Max(h.arrival, 0.05f), ClockFloor, 1f);
            h.clock = target + (h.clock - target) * Mathf.Exp(-dt / ClockEase);
            if (h.effects != null)
                for (int i = 0; i < h.effects.Count; i++)
                {
                    ParticleSystem ps = h.effects[i];
                    if (!ps) continue;
                    ParticleSystem.MainModule m = ps.main;
                    m.simulationSpeed = h.effectSpeeds[i] * Mathf.Max(h.clock, ClockFloor);
                }
        }

        /// <summary>A caught arrow's or thrown weapon's embers slow with it (a fireball's fire never does).</summary>
        private static void SlowEffects(Held h)
        {
            var list = new List<ParticleSystem>();
            try
            {
                h.item.GetComponentsInChildren(false, list);
                if (h.item.imbues != null)
                    foreach (Imbue im in h.item.imbues)
                        if (im && im.spellCastBase != null && im.spellCastBase.imbueEffect != null && im.spellCastBase.imbueEffect.effects != null)
                            foreach (Effect e in im.spellCastBase.imbueEffect.effects)
                                if (e) foreach (ParticleSystem ps in e.GetComponentsInChildren<ParticleSystem>()) if (!list.Contains(ps)) list.Add(ps);
            }
            catch (Exception) { }
            if (list.Count == 0) return;
            h.effects = list;
            h.effectSpeeds = new List<float>();
            foreach (ParticleSystem ps in list) h.effectSpeeds.Add(ps.main.simulationSpeed);
        }

        private static void RestoreEffects(Held h)
        {
            if (h.effects == null) return;
            for (int i = 0; i < h.effects.Count; i++)
            {
                ParticleSystem ps = h.effects[i];
                if (!ps) continue;
                ParticleSystem.MainModule m = ps.main;
                m.simulationSpeed = h.effectSpeeds[i];
            }
            h.effects = null;
        }

        // ---------------------------------------------------------------------------------------------
        // After the physics step: nothing may end up closer than Infinity allows (joint forces, your own movement).
        internal static void AfterPhysics()
        {
            if (held.Count == 0) return;
            if (!InfinityState.Active) return;
            float range = InfinitySettings.Range;
            float hard = InfinitySettings.HardStop;
            float fdt = Mathf.Max(Time.fixedDeltaTime, 1e-3f);
            scratch.Clear();
            scratch.AddRange(held.Values);
            for (int i = 0; i < scratch.Count; i++)
            {
                Held h = scratch[i];
                if (!Valid(h)) { Forget(h); continue; }
                Vector3 n, bodyVel, contact;
                bool limb;
                float d = HeldDistance(h, range + 0.5f, out n, out bodyVel, out contact, out limb);
                if (h.entering)
                {
                    h.entering = false;
                    Hold(h);
                    if (d < range) h.zeno = new Halving(Mathf.Max(d, hard));
                }
                // Its allowed distance right now (the halving schedule, never inside the Hard Stop).
                float allowed = Mathf.Max(hard, Mathf.Min(h.zeno.Step(0f, Mathf.Max(d, hard)), range));
                if (d >= allowed - 0.0005f) continue;
                if (h.free || h.frozeIt) Shift(h, n * (allowed - d));
                else if (!h.rb.isKinematic)
                {
                    // In someone's grip: eased back out by its speed, never teleported out of their hand.
                    Vector3 v = h.rb.velocity;
                    float outward = Vector3.Dot(v, n);
                    float need = Mathf.Min((allowed - d) / fdt, 8f);   // firm enough to beat a full swing's follow-through
                    if (outward < need) h.rb.velocity = v + n * (need - outward);
                }
            }
        }

        /// <summary>Distance of a held thing to your body (its centre if it has no live collider, like some arrows).</summary>
        private static float HeldDistance(Held h, float reach, out Vector3 n, out Vector3 bodyVel, out Vector3 contact, out bool limb)
        {
            float d = Closest(h.colliders, reach, out n, out bodyVel, out contact, out limb);
            if (d < float.MaxValue * 0.5f || !h.rb) return d;
            contact = h.rb.worldCenterOfMass;
            return InfinityShell.DistanceWithHitbox(contact, reach, out n, out bodyVel, out limb);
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
                float d = InfinityShell.DistanceWithHitbox(p, reach + c.bounds.extents.magnitude, out n, out v, out hd);
                for (int k = 0; k < 2; k++)
                {
                    Vector3 surface = p - n * d;
                    Vector3 q = ClosestOn(c, surface);
                    Vector3 n2, v2;
                    bool hd2;
                    float d2 = InfinityShell.DistanceWithHitbox(q, reach, out n2, out v2, out hd2);
                    if (d2 < d || k == 0) { d = d2; n = n2; v = v2; p = q; hd = hd2; }
                }
                if (d < best) { best = d; normal = n; bodyVel = v; contact = p; hand = hd; }
            }
            return best;
        }

        private static Vector3 ClosestOn(Collider c, Vector3 p)
        {
            MeshCollider mc = c as MeshCollider;
            if (mc && !mc.convex) return c.bounds.ClosestPoint(p);
            return c.ClosestPoint(p);
        }

        /// <summary>The solid colliders that move with this body.</summary>
        internal static Collider[] CollidersOf(Rigidbody rb)
        {
            return Colliders(rb);
        }

        private static Collider[] Colliders(Rigidbody rb)
        {
            Collider[] cols;
            float stamp;
            if (colliderCache.TryGetValue(rb, out cols) && cols != null && cacheTimes.TryGetValue(rb, out stamp) && Time.time - stamp < 2f) return cols;
            cacheTimes[rb] = Time.time;
            var list = new List<Collider>();
            // Inactive ones too: a weapon's blade collider is often switched off until it swings, and missing it is how
            // blades got through (it was never tracked).
            foreach (Collider c in rb.GetComponentsInChildren<Collider>(true))
                if (c && !c.isTrigger && (c.attachedRigidbody == rb || !c.gameObject.activeInHierarchy || !c.enabled)) list.Add(c);
            // Every collider counts: a blade's edge colliders are small, and leaving them out let some swords through.
            if (list.Count > 48) list.RemoveRange(48, list.Count - 48);
            cols = list.ToArray();
            if (colliderCache.Count > 512) { colliderCache.Clear(); cacheTimes.Clear(); }
            colliderCache[rb] = cols;
            return cols;
        }

        private static bool Valid(Held h)
        {
            if (!h.rb || !h.rb.gameObject.activeInHierarchy) return false;
            if (h.item)
            {
                if (!h.item.gameObject.activeInHierarchy) return false;
                if (InfinityPlayer.OwnsItem(h.item)) return false;   // you took it out of the air
                // Someone grabbed a free thing out of Infinity: it's theirs now (it doesn't stay frozen in their hand).
                if (h.free && h.item.handlers != null && h.item.handlers.Count > 0) return false;
                if (h.item.isPenetrating) return false;
            }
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
                RestoreEffects(h);
                if (h.frozeIt && h.pb != null) h.pb.UnFreeze();
                h.frozeIt = false;
                if (h.gravityChanged && h.rb) h.rb.useGravity = h.storedGravity;
                if (h.projectile)
                {
                    // Its homing stays off: once Infinity has stopped it, it no longer seeks you out.
                    h.projectile.homing = false;
                    h.projectile.directedHoming = false;
                    h.projectile.guidanceFunc = null;
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// Free things (arrows, thrown things, projectiles, falling bodies) carry on at their stored speed. A weapon or
        /// limb still attached to its owner is left to the owner, so a retracting arm is never flung back at you.
        /// </summary>
        private static bool Resumes(Held h)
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
            if (resume && h.rb && !h.rb.isKinematic && Resumes(h))
            {
                h.rb.velocity = h.storedVelocity;
                h.rb.angularVelocity = h.storedAngular;
            }
            // Keep ignoring your body for a moment so a thing sliding past doesn't clip you on the way out; your hands
            // and feet get their contact back at once, so you can hit it straight away.
            Ignore(h.colliders, false, 0.6f);
            FreeLimbs(h.colliders);
        }

        /// <summary>Your strike reached an enemy: let go at once and give its contact with you back, so the hit lands.</summary>
        private static void LetGoForStrike(Held h)
        {
            held.Remove(h.rb);
            RestoreState(h);
            Ignore(h.colliders, false, 0f);
            if (h.owner) InfinityStruggle.Release(h.owner);
        }

        /// <summary>You hit this enemy: none of their body parts stay held (their weapon still can't reach you).</summary>
        private static void LetGoOfParts(Creature c)
        {
            if (!c) return;
            scratch.Clear();
            foreach (Held h in held.Values) if (h.owner == c && h.part) scratch.Add(h);
            for (int i = 0; i < scratch.Count; i++)
            {
                Held h = scratch[i];
                held.Remove(h.rb);
                RestoreState(h);
                Ignore(h.colliders, false, 0f);
            }
            scratch.Clear();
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
                if (resume && h.rb && !h.rb.isKinematic && Resumes(h))
                {
                    h.rb.velocity = h.storedVelocity;
                    h.rb.angularVelocity = h.storedAngular;
                }
            }
            scratch.Clear();
            RestoreIgnores(true);
        }

        /// <summary>
        /// The level is going away or you're leaving this body (a new save, death, a level change): let go of everything
        /// and give every contact and piercing rule back exactly as it was, so nothing carries over to the next body.
        /// </summary>
        internal static void Reset()
        {
            ReleaseAll(false);
            AllowPiercingAgain();
            hitByYou.Clear();
            justHit.Clear();
            colliderCache.Clear();
            cacheTimes.Clear();
            itemParts.Clear();
            bodyColliders.Clear();
            limbColliders.Clear();
            bodyCollidersFor = null;
            bodyCollidersFrame = -1;
            bodySignature = 0;
        }

        // ---------------------------------------------------------------------------------------------
        // Contact switching between held things and your body. Every pair switched off is remembered, so exactly those
        // pairs are switched back on (whatever your body's colliders are by then): nothing is left ignoring anything.
        private static void RefreshBodyColliders(Creature player)
        {
            if (bodyCollidersFor == player && Time.frameCount - bodyCollidersFrame < 45) return;
            if (bodyCollidersFor != player && !ReferenceEquals(bodyCollidersFor, null))
            {
                // A different body (a new save or a new character): nothing held stays tied to the old one.
                ReleaseAll(false);
                AllowPiercingAgain();
            }
            bodyCollidersFor = player;
            bodyCollidersFrame = Time.frameCount;
            bodyColliders.Clear();
            limbColliders.Clear();
            if (!player) { bodySignature = 0; return; }
            int signature = 17;
            try
            {
                foreach (RagdollPart part in player.ragdoll.parts)
                {
                    if (!part || part.colliderGroup == null) continue;
                    bool limb = (part.type & (RagdollPart.Type.LeftHand | RagdollPart.Type.RightHand |
                        RagdollPart.Type.LeftFoot | RagdollPart.Type.RightFoot)) != 0;
                    foreach (Collider c in part.colliderGroup.colliders)
                        if (c && !c.isTrigger && !bodyColliders.Contains(c))
                        {
                            bodyColliders.Add(c);
                            if (limb) limbColliders.Add(c);
                        }
                }
                foreach (Collider c in player.GetComponentsInChildren<Collider>(true))
                    if (c && !c.isTrigger && !bodyColliders.Contains(c)) bodyColliders.Add(c);
                if (player.locomotion && player.locomotion.capsuleCollider && !bodyColliders.Contains(player.locomotion.capsuleCollider))
                    bodyColliders.Add(player.locomotion.capsuleCollider);
            }
            catch (Exception) { }
            for (int i = 0; i < bodyColliders.Count; i++) signature = signature * 31 + bodyColliders[i].GetInstanceID();
            if (signature != bodySignature)
            {
                bodySignature = signature;
                // Your body changed (armour on or off): whatever is held ignores your new colliders too.
                foreach (Held h in held.Values) Ignore(h.colliders, true);
            }
        }

        private static int tickCount;

        private sealed class ItemParts
        {
            public Collider[] colliders;
            public float radius;
            public float madeAt;
        }

        private static readonly Dictionary<Item, ItemParts> itemParts = new Dictionary<Item, ItemParts>();

        /// <summary>Every collider of an item, all its moving pieces included, and how far it reaches from its centre.</summary>
        private static ItemParts PartsOf(Item item, Rigidbody rb)
        {
            ItemParts p;
            float now = Time.time;
            if (itemParts.TryGetValue(item, out p) && now - p.madeAt < 2f) return p;   // looked at again every 2s (weapons change)
            if (p == null) { p = new ItemParts(); if (itemParts.Count > 512) itemParts.Clear(); itemParts[item] = p; }
            var list = new List<Collider>();
            float radius = 0f;
            foreach (Collider c in item.GetComponentsInChildren<Collider>(true))
            {
                if (!c || c.isTrigger) continue;
                list.Add(c);
                Vector3 local = rb.transform.InverseTransformPoint(c.transform.position);
                float r = local.magnitude + c.bounds.extents.magnitude;
                if (r > radius) radius = r;
            }
            p.colliders = list.ToArray();
            p.radius = Mathf.Min(radius, 4f);
            p.madeAt = now;
            return p;
        }

        /// <summary>Why a contact between these two could happen (for the log when a hit gets through).</summary>
        internal static string Diagnose(Collider src, Collider tgt)
        {
            try
            {
                if (!src || !tgt) return "colliders unknown";
                Ignored rec;
                bool recorded = ignoring.TryGetValue(src, out rec);
                bool partner = recorded && rec.partners.Contains(tgt);
                bool inBody = bodyColliders.Contains(tgt);
                bool physicsIgnores = Physics.GetIgnoreCollision(src, tgt);
                Rigidbody rb = src.attachedRigidbody;
                bool cached = rb && colliderCache.ContainsKey(rb) && Array.IndexOf(colliderCache[rb], src) >= 0;
                bool isHeld = rb && held.ContainsKey(rb);
                return "src=" + src.name + "(" + LayerMask.LayerToName(src.gameObject.layer) + (src.isTrigger ? ",trigger" : "") +
                       ") tgt=" + tgt.name + "(" + LayerMask.LayerToName(tgt.gameObject.layer) + ") tracked=" + cached +
                       " recorded=" + recorded + " pairSet=" + partner + " tgtInBody=" + inBody +
                       " physicsIgnoring=" + physicsIgnores + " held=" + isHeld;
            }
            catch (Exception e) { return "diagnose failed: " + e.Message; }
        }

        private static void Ignore(Collider[] cols, bool on, float holdFor = 0f, bool force = false)
        {
            if (cols == null) return;
            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (ReferenceEquals(c, null)) continue;
                Ignored rec;
                if (on)
                {
                    if (!c || !c.enabled || !c.gameObject.activeInHierarchy) continue;   // switched off: done again once it's on
                    if (!ignoring.TryGetValue(c, out rec)) { rec = new Ignored(); ignoring.Add(c, rec); }
                    rec.until = float.MaxValue;
                    // (Re)applied in full: your hands may have been given their contact back early.
                    for (int k = 0; k < bodyColliders.Count; k++)
                    {
                        Collider b = bodyColliders[k];
                        if (!b || b == c || !b.enabled || !b.gameObject.activeInHierarchy) continue;   // switched off: added once it's on
                        if (rec.partners.Contains(b)) { if (force) Physics.IgnoreCollision(c, b, true); continue; }
                        Physics.IgnoreCollision(c, b, true);
                        rec.partners.Add(b);
                    }
                }
                else if (ignoring.TryGetValue(c, out rec))
                {
                    if (holdFor <= 0f) { GiveBack(c, rec); ignoring.Remove(c); }
                    else rec.until = Time.time + holdFor;
                }
            }
        }

        /// <summary>Switch contact back on for exactly the pairs that were switched off.</summary>
        private static void GiveBack(Collider c, Ignored rec)
        {
            if (c)
                foreach (Collider b in rec.partners)
                    if (b) Physics.IgnoreCollision(c, b, false);
            rec.partners.Clear();
        }

        /// <summary>Your hands and feet can touch these again right away.</summary>
        private static void FreeLimbs(Collider[] cols)
        {
            if (cols == null) return;
            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                Ignored rec;
                if (ReferenceEquals(c, null) || !ignoring.TryGetValue(c, out rec)) continue;
                partnerScratch.Clear();
                foreach (Collider b in rec.partners) if (!ReferenceEquals(b, null) && limbColliders.Contains(b)) partnerScratch.Add(b);
                for (int k = 0; k < partnerScratch.Count; k++)
                {
                    Collider b = partnerScratch[k];
                    rec.partners.Remove(b);
                    if (c && b) Physics.IgnoreCollision(c, b, false);
                }
                partnerScratch.Clear();
            }
        }

        private static void RestoreIgnores(bool all)
        {
            if (ignoring.Count == 0) return;
            ignoreScratch.Clear();
            float now = Time.time;
            foreach (KeyValuePair<Collider, Ignored> pair in ignoring)
                if (all || pair.Value.until <= now || !pair.Key) ignoreScratch.Add(pair.Key);
            for (int i = 0; i < ignoreScratch.Count; i++)
            {
                Collider c = ignoreScratch[i];
                Ignored rec;
                if (ignoring.TryGetValue(c, out rec)) GiveBack(c, rec);
                ignoring.Remove(c);
            }
            ignoreScratch.Clear();
        }
    }
}
