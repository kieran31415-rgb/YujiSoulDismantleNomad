using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Enemy attacks (swords, fists, kicks, lunges) meet Infinity before they meet you. An attack closing on you may only
    /// approach as fast as it could still come to a stop by Infinity's edge, so the nearer it gets the slower it goes:
    /// past the edge it creeps by Infinity's halving and freezes at the Hard Stop. It never touches you.
    ///
    /// It is the attacker who slows, through the same two levers the game's own Slowed status uses (their animation
    /// speed and their footwork), so the weapon stays in their hand, nothing is pushed and nothing shakes. Once an enemy
    /// has pressed in, everything they do close to you is slow (the closer, the slower), so nothing can lunge through
    /// in the moment it takes their body to follow their animation. Held there, they strain against Infinity for NPC
    /// Struggle Time, then give up: the game's own attack cancel, they pull back and choose another attack, which
    /// Infinity slows the same way. Nothing else they do is touched (walking up to you, idling, turning), and your own
    /// hits on them always land.
    /// </summary>
    internal static class InfinityStruggle
    {
        private const float Lead = 0.06f;          // their body follows its animation this late (s): look this far ahead
        private const float Approach = 0.08f;      // outside the edge an attack may close only as fast as its distance / this
        private const float Recover = 0.15f;       // how quickly they get their speed back once nothing presses in (s)
        private const float Floor = 0f;            // at the Hard Stop they stop completely
        private const float MinRead = 0.004f;      // (for reading their speed only: never divide by a full stop)
        private const float Strained = 0.25f;      // held this slow (or slower) while pressing in is straining
        private const float WatchRadius = 3.5f;    // enemies this close to you are watched
        private const float AttackSpeed = 0.25f;   // during an attack, anything of theirs closing faster than this (m/s)
        private const float ThreatSpeed = 1.5f;    // outside an attack, only a real blow (a lunge, a charge)
        private const float Still = 0.003f;        // closing slower than this is a body settling, not pressing (m/s)
        private const float PullBackTime = 1.2f;   // after giving up they pull back freely for this long...
        private const float PullSlack = 0.15f;     // ...and only a real push in (faster than this, m/s) slows them again
        private const float LetGoAfter = 0.3f;     // nothing pressing in for this long and back to full speed: free
        private const float NearSafety = 1.5f;     // how much room the slowness near you leaves for their body's lag
        private const float MinFullSpeed = 1f;     // the slowest an attack of theirs is ever assumed to come (m/s)
        private const float FullSpeedHalfLife = 0.6f;
        private const float SlowZone = 0.7f;       // during an attack, their whole animation slows once anything of theirs is this near (m)

        // What they strike with: head, arms, hands, legs and feet (and whatever they hold).
        private const RagdollPart.Type Strikers = RagdollPart.Type.Head | RagdollPart.Type.LeftArm | RagdollPart.Type.RightArm |
            RagdollPart.Type.LeftHand | RagdollPart.Type.RightHand | RagdollPart.Type.LeftLeg | RagdollPart.Type.RightLeg |
            RagdollPart.Type.LeftFoot | RagdollPart.Type.RightFoot;

        private sealed class Fighter
        {
            public Creature creature;
            public Animator animator;
            public float stored = 1f;       // their animation speed before Infinity touched it
            public float written = -1f;     // what Infinity last set it to (to notice anyone else changing it)
            public float k = 1f;            // how fast Infinity lets them move: 1 = free
            public bool engaged;
            public float lastPress = -10f;
            public float strain;
            public bool straining;
            public float calmUntil = -10f;
            public float pullUntil = -10f;
            public float pushStart = -10f, pushUntil = -10f;   // being eased back out of Infinity after giving up
            public Vector3 pushDir;
            public bool cancelPending;
            public float fullSpeed = MinFullSpeed;   // how fast their attacks come at full speed (m/s), fading
            public bool moveSet;
            public float moveFactor = 1f;
            public int seen;
            // The speeds Infinity let them move at over the last few steps: what their body is doing now is the result of
            // the speed set a moment ago (it follows its animation a little late), not of the one set last step.
            public readonly float[] history = new float[16];
            public int head;

            public Fighter()
            {
                for (int i = 0; i < history.Length; i++) history[i] = 1f;
            }

            public void Push(float value)
            {
                head = (head + 1) % history.Length;
                history[head] = value;
            }

            public float Ago(int steps)
            {
                steps = Mathf.Clamp(steps, 0, history.Length - 1);
                int i = head - steps;
                if (i < 0) i += history.Length;
                return history[i];
            }
        }

        /// <summary>What one step's look at an enemy found.</summary>
        private struct Reading
        {
            public bool press;      // something of theirs is closing faster than Infinity allows
            public bool strong;     // ...and it is a real push, not a drift
            public float need;      // the speed they must be held to (fraction of their speed now)
            public float nearest;   // how close their nearest weapon or limb is to your body (m)
            public float full;      // how fast that push would come at full speed (m/s)
        }

        private struct Pose
        {
            public Vector3 position;
            public Quaternion rotation;
            public int tick;
        }

        private static readonly Dictionary<Creature, Fighter> fighters = new Dictionary<Creature, Fighter>();
        private static readonly List<Fighter> scratch = new List<Fighter>();
        private static readonly Dictionary<Rigidbody, Pose> poses = new Dictionary<Rigidbody, Pose>();
        private static int tick;
        private static bool loggedCancelError;

        internal static bool IsStruggling(Creature c)
        {
            Fighter f;
            return c && fighters.TryGetValue(c, out f) && f.straining;
        }

        // ---------------------------------------------------------------------------------------------
        // Before the physics step.
        internal static void FixedTick()
        {
            tick++;
            Creature player = InfinityPlayer.Creature;
            if (!InfinityState.Active || !InfinityShell.Ready || !player)
            {
                if (fighters.Count > 0) ReleaseAll();
                if (poses.Count > 0) poses.Clear();
                return;
            }
            float dt = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
            float now = Time.time;
            Bounds body = InfinityShell.BodyBounds;
            float range = InfinitySettings.Range, hard = InfinitySettings.HardStop, T = InfinitySettings.HalvingTime;
            int lag = Mathf.RoundToInt(Lead / dt);
            List<Creature> all = Creature.allActive;
            if (all != null)
                for (int i = 0; i < all.Count; i++)
                {
                    Creature c = all[i];
                    if (!c || c.isPlayer || c.isKilled || !c.gameObject.activeInHierarchy) continue;
                    if (c.ragdoll == null || c.ragdoll.parts == null) continue;
                    Ragdoll.State state = c.ragdoll.state;
                    if (state != Ragdoll.State.Standing && state != Ragdoll.State.NoPhysic) continue;   // knocked down, dead, frozen
                    Transform rootT = c.ragdoll.rootPart ? c.ragdoll.rootPart.transform : c.transform;
                    Vector3 root = rootT.position;
                    if ((root - body.ClosestPoint(root)).sqrMagnitude > WatchRadius * WatchRadius) continue;
                    bool attacking = false;
                    try { attacking = c.brain && c.brain.isAttacking; } catch (Exception) { }
                    // You're hitting them or holding them: whatever they do now (that isn't a new attack) is a reaction to you.
                    if (!attacking && InfinityBodies.Exempt(c, player)) continue;
                    Fighter f;
                    fighters.TryGetValue(c, out f);
                    // The speed their body is showing right now was set this many steps ago.
                    float shown = f != null ? f.Ago(lag) : 1f;
                    Reading r = Measure(c, f, shown, attacking, body, range, hard, T, dt);
                    if (f == null)
                    {
                        if (!r.press && !(attacking && r.nearest < SlowZone)) continue;
                        f = new Fighter { creature = c };
                        fighters.Add(c, f);
                    }
                    f.seen = tick;
                    Steer(f, r, attacking, hard, dt, now);
                }
            if ((tick & 511) == 0) PrunePoses();
            // Anyone not looked at this step (out of reach, knocked down, gone, dead, being hit by you): let them go.
            if (fighters.Count == 0) return;
            scratch.Clear();
            foreach (Fighter f in fighters.Values) if (f.seen != tick) scratch.Add(f);
            for (int i = 0; i < scratch.Count; i++) Remove(scratch[i]);
            scratch.Clear();
        }

        /// <summary>
        /// Looks at every weapon and limb of theirs near you: how slow they must be held so none closes faster than
        /// Infinity allows, and how near the nearest one is.
        /// </summary>
        private static Reading Measure(Creature c, Fighter f, float shown, bool attacking, Bounds body, float range, float hard,
            float T, float dt)
        {
            var r = new Reading { need = 1f, nearest = float.MaxValue };
            float k = Mathf.Max(shown, MinRead);
            bool engaged = f != null && f.engaged;
            // Once they've pressed in, their nearest weapon or limb is watched further out (for the slowness near you).
            float watch = engaged ? hard + f.fullSpeed * Lead * NearSafety : 0f;
            if (attacking || engaged) watch = Mathf.Max(watch, SlowZone);
            Item left = null, right = null;
            try
            {
                if (c.equipment)
                {
                    left = c.equipment.GetHeldItem(Side.Left);
                    right = c.equipment.GetHeldItem(Side.Right);
                }
            }
            catch (Exception) { }
            if (left) Source(ItemBody(left), k, engaged, attacking, body, range, hard, T, watch, dt, ref r);
            if (right && right != left) Source(ItemBody(right), k, engaged, attacking, body, range, hard, T, watch, dt, ref r);
            List<RagdollPart> parts = c.ragdoll.parts;
            for (int i = 0; i < parts.Count; i++)
            {
                RagdollPart part = parts[i];
                if (!part || (part.type & Strikers) == 0 || part.physicBody == null) continue;
                Source(part.physicBody.rigidBody, k, engaged, attacking, body, range, hard, T, watch, dt, ref r);
            }
            return r;
        }

        private static Rigidbody ItemBody(Item item)
        {
            try { return item.physicBody != null ? item.physicBody.rigidBody : null; }
            catch (Exception) { return null; }
        }

        private static void Source(Rigidbody rb, float k, bool engaged, bool attacking, Bounds body, float range, float hard,
            float T, float watch, float dt, ref Reading r)
        {
            if (!rb) return;
            Collider[] cols = InfinityBodies.CollidersOf(rb);
            if (cols.Length == 0) return;
            Vector3 linear, angular;
            Motion(rb, dt, out linear, out angular);
            Bounds ob = cols[0].bounds;
            for (int i = 1; i < cols.Length; i++) ob.Encapsulate(cols[i].bounds);
            float extent = ob.extents.magnitude;
            // Roughly how fast it could be coming if Infinity weren't holding them back, and so how far out it matters.
            float speedNow = linear.magnitude + angular.magnitude * extent;
            float full = speedNow / Mathf.Max(k, 0.05f);
            float zone = Mathf.Max(range + full * (Approach + Lead) + 0.12f, watch);
            Vector3 oc = ob.center;
            if ((oc - body.ClosestPoint(oc)).magnitude - extent > zone) return;
            Vector3 n, bodyVel, contact;
            bool limb;
            float d = InfinityBodies.Closest(cols, zone + 0.25f, out n, out bodyVel, out contact, out limb);
            if (d > zone) return;
            if (d < r.nearest) r.nearest = d;
            // Its own approach: how fast it is coming at you (your own movement doesn't count).
            Vector3 pv = linear + Vector3.Cross(angular, contact - rb.worldCenterOfMass);
            float u = -Vector3.Dot(pv, n);
            if (u <= Still) return;
            // Only a blow wakes Infinity: during an attack anything of theirs closing in, otherwise only a fast one.
            if (!engaged && u < (attacking ? AttackSpeed : ThreatSpeed)) return;
            float allowed = Allowed(d - u * Lead, range, hard, T);
            if (u <= allowed) return;
            float req = k * allowed / u;
            if (req < r.need) r.need = req;
            // Its full speed, read only while they're moving fast enough for the reading to mean something (held near
            // still, what's left is their body settling, not their attack).
            if (k >= 0.05f)
            {
                float atFull = Mathf.Min(u / k, 12f);
                if (atFull > r.full) r.full = atFull;
            }
            r.press = true;
            if (u > PullSlack) r.strong = true;
        }

        /// <summary>
        /// Its speed right now. A body moved by physics reports its own; one carried by its animation (an enemy far from
        /// anyone, whose body isn't simulated) is measured from where it was last step.
        /// </summary>
        private static void Motion(Rigidbody rb, float dt, out Vector3 linear, out Vector3 angular)
        {
            if (!rb.isKinematic)
            {
                linear = rb.velocity;
                angular = rb.angularVelocity;
                return;
            }
            linear = Vector3.zero;
            angular = Vector3.zero;
            Transform t = rb.transform;
            Vector3 p = rb.worldCenterOfMass;
            Quaternion q = t.rotation;
            Pose last;
            if (poses.TryGetValue(rb, out last) && last.tick == tick - 1)
            {
                Vector3 v = (p - last.position) / dt;
                if (v.sqrMagnitude < 2500f) linear = v;   // more than 50 m/s is a teleport, not a swing
                Quaternion dq = q * Quaternion.Inverse(last.rotation);
                float angle;
                Vector3 axis;
                dq.ToAngleAxis(out angle, out axis);
                if (angle > 180f) angle -= 360f;
                if (!float.IsNaN(axis.x) && Mathf.Abs(angle) > 1e-3f) angular = axis * (angle * Mathf.Deg2Rad / dt);
            }
            poses[rb] = new Pose { position = p, rotation = q, tick = tick };
        }

        private static readonly List<Rigidbody> poseScratch = new List<Rigidbody>();

        private static void PrunePoses()
        {
            if (poses.Count == 0) return;
            poseScratch.Clear();
            foreach (KeyValuePair<Rigidbody, Pose> pair in poses)
                if (!pair.Key || tick - pair.Value.tick > 4) poseScratch.Add(pair.Key);
            for (int i = 0; i < poseScratch.Count; i++) poses.Remove(poseScratch[i]);
            poseScratch.Clear();
        }

        /// <summary>
        /// How fast something this far from your body (d, metres) may still approach. Inside Infinity's edge it is
        /// Infinity's own creep (half its distance per Rate of Division) and nothing at the Hard Stop; outside, as fast
        /// as it could still slow down to that creep by the edge.
        /// </summary>
        internal static float Allowed(float d, float range, float hard, float T)
        {
            if (d <= hard) return 0f;
            float creep = 0.5f * Mathf.Min(d, range) / T;
            if (d <= range) return creep;
            return creep + (d - range) / Approach;
        }

        /// <summary>
        /// The fastest they may move at all while a weapon or limb of theirs is this near you: slow enough that whatever
        /// their animation does next, their body can't cover the gap to the Hard Stop before Infinity sees it coming.
        /// </summary>
        private static float NearLimit(Fighter f, float nearest, float hard)
        {
            if (nearest >= float.MaxValue * 0.5f) return 1f;
            float room = nearest - hard;
            if (room <= 0f) return Floor;
            return Mathf.Clamp(room / (f.fullSpeed * Lead * NearSafety), Floor, 1f);
        }

        private static void Steer(Fighter f, Reading r, bool attacking, float hard, float dt, float now)
        {
            if (now < f.pushUntil)
            {
                // Giving up: frozen where they are, they're eased straight back out of Infinity; only once their weapon
                // and limbs are clear do they move again (so the attack ending can't sweep through you).
                f.k = Floor;
                f.Push(f.k);
                Write(f);
                StepBack(f, dt, now);
                if (now + dt >= f.pushUntil && r.nearest < 0.3f && now - f.pushStart < 1.2f) f.pushUntil = now + dt * 2f;
                return;
            }
            if (f.pushUntil > 0f)
            {
                f.pushUntil = -10f;
                if (f.cancelPending) CancelAttack(f.creature);
                f.cancelPending = false;
                f.pullUntil = now + PullBackTime;
                f.calmUntil = now + PullBackTime;
            }
            bool pulling = now < f.pullUntil;
            // Pulling back after giving up: only a real push in counts, so the pull back itself is never held.
            bool press = r.press && (!pulling || r.strong);
            f.fullSpeed = Mathf.Max(MinFullSpeed, f.fullSpeed * Mathf.Exp(-dt * 0.6931f / FullSpeedHalfLife));
            if (press)
            {
                f.engaged = true;
                f.lastPress = now;
                if (r.full > f.fullSpeed) f.fullSpeed = r.full;
            }
            float target = press ? Mathf.Max(r.need, Floor) : 1f;
            // Once they've pressed in, anything they do close to you is slow (fading as their last attack's speed is
            // forgotten), so nothing can lunge through in the moment their body takes to follow their animation.
            if (!pulling && f.engaged) target = Mathf.Min(target, NearLimit(f, r.nearest, hard));
            // An attack coming at you slows as a whole the nearer its weapon or limb gets, whatever its speed reads:
            // half-way through the zone it is at half speed, at the Hard Stop it is all but frozen.
            if ((attacking || f.engaged) && r.nearest < SlowZone)
            {
                float t = Mathf.Clamp01((r.nearest - hard) / (SlowZone - hard));
                target = Mathf.Min(target, Mathf.Max(Floor, t * t));
                f.engaged = true;
                f.lastPress = now;
            }
            // No wobble: while their attack is still at you, Infinity never lets them speed back up (speeding up and
            // being slowed again, over and over, is what shook them).
            if (attacking && r.nearest < SlowZone && target > f.k) target = f.k;
            if (target < f.k)
            {
                // Smooth while there's room (no wobble); instant once anything of theirs is close to you.
                if (r.nearest < InfinitySettings.Range + 0.15f || r.press) f.k = target;
                else f.k += (target - f.k) * (1f - Mathf.Exp(-dt / 0.04f));
            }
            else f.k += (target - f.k) * (1f - Mathf.Exp(-dt / Recover));    // speeding back up is gentle
            f.Push(f.k);
            if (!press && f.k > 0.995f && now - f.lastPress > LetGoAfter)
            {
                Remove(f);
                return;
            }
            Write(f);

            // Held against Infinity (their attack stopped at it, or stuck there after it): they strain, then give up.
            bool held = f.engaged && f.k <= Strained;
            if (held)
            {
                if (!f.straining)
                {
                    f.straining = true;
                    if (attacking) Debug.Log("[Infinity] " + Name(f) + " is straining against Infinity");
                }
                f.strain += dt;
                // (no giving up or sliding back: they stay stuck there, unable to reach you)
            }
            else
            {
                f.straining = false;
                f.strain = Mathf.Max(0f, f.strain - dt);
            }
        }

        /// <summary>Put their speed where Infinity wants it: their animation and their footwork together.</summary>
        private static void Write(Fighter f)
        {
            Creature c = f.creature;
            if (!c) return;
            try
            {
                if (!f.animator) f.animator = c.animator;
                Animator a = f.animator;
                if (a)
                {
                    float cur = a.speed;
                    if (f.written < 0f) f.stored = cur;
                    else if (Mathf.Abs(cur - f.written) > 1e-4f) f.stored = cur;   // something else set their speed (a Slowed status): that's their speed now
                    float v = f.stored * f.k;
                    if (Mathf.Abs(v - cur) > 1e-6f) a.speed = v;
                    f.written = v;
                }
                Locomotion loco = c.locomotion;
                if (loco && (!f.moveSet || Mathf.Abs(f.moveFactor - f.k) > 0.04f || (f.k <= 0.008f && f.moveFactor > 0.008f)))
                {
                    loco.SetAllSpeedModifiers(f, f.k);
                    f.moveFactor = f.k;
                    f.moveSet = true;
                }
            }
            catch (Exception) { }
        }

        /// <summary>Give them their speed back exactly as it was (unless something else has changed it since).</summary>
        private static void Free(Fighter f)
        {
            try
            {
                if (f.animator && f.written >= 0f && Mathf.Abs(f.animator.speed - f.written) < 1e-4f) f.animator.speed = f.stored;
            }
            catch (Exception) { }
            try
            {
                if (f.moveSet && f.creature && f.creature.locomotion) f.creature.locomotion.RemoveSpeedModifier(f);
            }
            catch (Exception) { }
            f.written = -1f;
            f.moveSet = false;
            f.k = 1f;
            f.engaged = false;
            f.strain = 0f;
            f.straining = false;
        }

        private static void Remove(Fighter f)
        {
            Free(f);
            if (!ReferenceEquals(f.creature, null)) fighters.Remove(f.creature);
        }

        /// <summary>They can't get through: the attack is called off, they pull back and choose another.</summary>
        private static void GiveUp(Fighter f, float now, bool attacking)
        {
            f.cancelPending = attacking;
            f.pushStart = now;
            f.pushUntil = now + StepBackTime;
            Creature player = InfinityPlayer.Creature;
            Vector3 away = f.creature && player ? f.creature.transform.position - player.transform.position : Vector3.zero;
            away.y = 0f;
            f.pushDir = away.sqrMagnitude > 1e-4f ? away.normalized : (f.creature ? -f.creature.transform.forward : Vector3.zero);
            f.calmUntil = now + StepBackTime + PullBackTime;
            f.strain = 0f;
            f.straining = false;
            if (attacking) Debug.Log("[Infinity] " + Name(f) + " gave up the attack");
        }

        /// <summary>The game's own way of ending an attack early (the one it uses when an attack is interrupted).</summary>
        private static void CancelAttack(Creature c)
        {
            try
            {
                if (!c || !c.brain || c.brain.instance == null) return;
                BrainModuleMelee melee = c.brain.instance.GetModule<BrainModuleMelee>(false);
                if (melee == null || melee.attack == null) return;
                melee.StopAttack(melee, melee.attack, melee.attackCount);
            }
            catch (Exception e)
            {
                if (!loggedCancelError) { loggedCancelError = true; Debug.LogWarning("[Infinity] Could not call off an attack: " + e.Message); }
            }
        }

        private const float StepBackTime = 0.45f;
        private const float StepBackSpeed = 1.6f;   // m/s: about 0.7m over the step back

        private static void StepBack(Fighter f, float dt, float now)
        {
            try
            {
                Creature c = f.creature;
                if (!c || !c.locomotion || c.locomotion.physicBody == null) return;
                Rigidbody rb = c.locomotion.physicBody.rigidBody;
                if (!rb) return;
                float t = Mathf.Clamp01((now - f.pushStart) / StepBackTime);
                float speed = StepBackSpeed * Mathf.Sin(Mathf.PI * Mathf.Min(t, 1f)) * 1.57f;   // eases in and out
                rb.position += f.pushDir * speed * dt;
            }
            catch (Exception) { }
        }

        private static string Name(Fighter f)
        {
            return f.creature ? f.creature.name : "An enemy";
        }

        /// <summary>
        /// One of this enemy's weapons or limbs reached Infinity's edge faster than it should have (it was caught there):
        /// they are stopped where they stand at once, and Infinity steers them from there.
        /// </summary>
        internal static void Engage(Creature c, float approach)
        {
            if (!c || c.isPlayer || c.isKilled) return;
            bool attacking = false;
            try { attacking = c.brain && c.brain.isAttacking; } catch (Exception) { }
            if (!attacking && approach < 3f) return;   // walking into you with a weapon out is not an attack
            Fighter f;
            if (!fighters.TryGetValue(c, out f))
            {
                f = new Fighter { creature = c };
                fighters.Add(c, f);
            }
            f.seen = tick;
            f.engaged = true;
            f.lastPress = Time.time;
            f.pullUntil = -10f;
            if (approach > f.fullSpeed) f.fullSpeed = Mathf.Min(approach, 12f);
            if (f.k > Floor)
            {
                f.k = Floor;
                f.history[f.head] = Floor;
                Write(f);
            }
        }

        /// <summary>You hit them: whatever they were straining at, they react to your hit right away.</summary>
        internal static void Release(Creature c)
        {
            Fighter f;
            if (!c || !fighters.TryGetValue(c, out f)) return;
            Remove(f);
        }

        internal static void ReleaseAll()
        {
            scratch.Clear();
            scratch.AddRange(fighters.Values);
            for (int i = 0; i < scratch.Count; i++) Free(scratch[i]);
            scratch.Clear();
            fighters.Clear();
        }
    }
}
