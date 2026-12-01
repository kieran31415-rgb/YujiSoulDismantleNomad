using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// An enemy whose attack Infinity stops can't force it through. Their attack slows to a stop as it meets the shell
    /// and the whole attacker holds there, frozen mid-attack (one piece: weapon still in hand, no shaking), for NPC
    /// Struggle Time. Then they give up: the attack is cancelled with the game's own attack stop, so they pull back to
    /// their stance and pick another attack, which Infinity stops the same way. Hit them yourself and they react at once.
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
            public float calmUntil;     // gave up: left alone while they pull back
            public float lastHeld;
        }

        private const float StopTime = 0.07f;       // how quickly a caught attack slows to a standstill (seconds)
        private const float PullBackTime = 1.2f;    // after giving up, how long they get to pull back untouched
        private static readonly Dictionary<Creature, Fighter> fighters = new Dictionary<Creature, Fighter>();
        private static readonly List<Creature> scratch = new List<Creature>();
        private static bool loggedCancelError;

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
            if (f.frozen || Time.time < f.calmUntil) return;
            if (InfinitySettings.Struggle <= 0f)
            {
                // No struggling at all: the attack is called off the moment it meets Infinity.
                CancelAttack(c);
                f.calmUntil = Time.time + PullBackTime;
                return;
            }
            Animator a = null;
            try { a = c.animator; } catch (Exception) { }
            if (!a) return;
            f.animator = a;
            f.storedSpeed = a.speed;
            if (f.storedSpeed <= 0.05f) f.storedSpeed = 1f;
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
                    if (InfinityBodies.IsHeldBy(c)) f.lastHeld = now;
                    float t = now - f.start;
                    if (t >= InfinitySettings.Struggle)
                    {
                        GiveUp(f);
                        continue;
                    }
                    if (now - f.lastHeld > 0.4f)
                    {
                        // They pulled away on their own (their attack ended): just let them carry on.
                        Unfreeze(f);
                        f.calmUntil = now + 0.3f;
                        continue;
                    }
                    // The attack slows to a stop as it meets the shell, then holds there, still.
                    float speed = t >= StopTime * 5f ? 0f : f.storedSpeed * Mathf.Exp(-t / StopTime);
                    if (f.animator && f.animator.speed != speed) f.animator.speed = speed;
                }
                else if (now > f.calmUntil + 5f) fighters.Remove(c);
            }
        }

        /// <summary>They can't get through: the attack is called off, they pull back and choose another.</summary>
        private static void GiveUp(Fighter f)
        {
            CancelAttack(f.creature);
            Unfreeze(f);
            f.calmUntil = Time.time + PullBackTime;
            Debug.Log("[Infinity] " + (f.creature ? f.creature.name : "An enemy") + " gave up the attack");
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

        /// <summary>You hit them: whatever they were straining at, they react to your hit right away.</summary>
        internal static void Release(Creature c)
        {
            Fighter f;
            if (!c || !fighters.TryGetValue(c, out f) || !f.frozen) return;
            Unfreeze(f);
            f.calmUntil = Time.time + 0.5f;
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
