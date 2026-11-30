using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// An enemy whose attack Infinity stops keeps pushing: their animation holds in that attack (barely creeping
    /// forward, so their arm keeps straining against the shell) for NPC Struggle Time, then they give up and carry on.
    /// </summary>
    internal static class InfinityStruggle
    {
        private sealed class Fighter
        {
            public Creature creature;
            public Animator animator;
            public float storedSpeed;
            public float start;
            public bool frozen;
            public float gaveUpUntil;
            public float lastHeld;
        }

        private const float StrainSpeed = 0.04f;
        private static readonly Dictionary<Creature, Fighter> fighters = new Dictionary<Creature, Fighter>();
        private static readonly List<Creature> scratch = new List<Creature>();

        internal static bool IsStruggling(Creature c)
        {
            Fighter f;
            return c && fighters.TryGetValue(c, out f) && f.frozen;
        }

        /// <summary>One of this enemy's weapons or limbs was just stopped by Infinity.</summary>
        internal static void Engage(Creature c, float approach)
        {
            if (!c || c.isPlayer || c.isKilled) return;
            bool attacking = false;
            try { attacking = c.brain != null && c.brain.isAttacking; } catch (Exception) { }
            if (!attacking && approach < 3f) return;   // walking into you with a weapon out is not an attack
            Fighter f;
            if (!fighters.TryGetValue(c, out f))
            {
                f = new Fighter { creature = c };
                fighters.Add(c, f);
            }
            f.lastHeld = Time.time;
            if (f.frozen || Time.time < f.gaveUpUntil) return;
            float limit = InfinitySettings.Struggle;
            if (limit <= 0f) return;
            Animator a = null;
            try { a = c.animator; } catch (Exception) { }
            if (!a) return;
            f.animator = a;
            f.storedSpeed = a.speed;
            if (f.storedSpeed <= StrainSpeed) f.storedSpeed = 1f;
            a.speed = StrainSpeed;
            f.start = Time.time;
            f.frozen = true;
            Debug.Log("[Infinity] " + c.name + " is straining against Infinity");
        }

        internal static void Tick()
        {
            if (fighters.Count == 0) return;
            float now = Time.time;
            bool up = InfinityState.Active;
            scratch.Clear();
            foreach (KeyValuePair<Creature, Fighter> pair in fighters) scratch.Add(pair.Key);
            for (int i = 0; i < scratch.Count; i++)
            {
                Creature c = scratch[i];
                Fighter f = fighters[c];
                if (!c || c.isKilled || !up)
                {
                    Unfreeze(f);
                    fighters.Remove(c);
                    continue;
                }
                if (f.frozen)
                {
                    bool stillBlocked = InfinityBodies.IsHeldBy(c);
                    if (stillBlocked) f.lastHeld = now;
                    bool timeUp = now - f.start >= InfinitySettings.Struggle;
                    bool slippedOff = now - f.lastHeld > 0.4f;
                    if (timeUp || slippedOff)
                    {
                        Unfreeze(f);
                        f.gaveUpUntil = now + 1.2f;   // let the attack finish before they can try again
                    }
                    else if (f.animator && f.animator.speed != StrainSpeed) f.animator.speed = StrainSpeed;
                }
                else if (now > f.gaveUpUntil + 5f) fighters.Remove(c);
            }
        }

        private static void Unfreeze(Fighter f)
        {
            if (!f.frozen) return;
            f.frozen = false;
            try { if (f.animator) f.animator.speed = f.storedSpeed; } catch (Exception) { }
        }

        internal static void ReleaseAll()
        {
            foreach (Fighter f in fighters.Values) Unfreeze(f);
            fighters.Clear();
        }
    }
}
