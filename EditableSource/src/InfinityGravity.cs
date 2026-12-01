using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using ThunderRoad.Skill.Spell;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Gravity can't push you. While Infinity is up an enemy's gravity push (from their hand, or the slam of a gravity
    /// staff) never finds you: the layers only your body is on are taken out of what their spell reaches, and anything
    /// of yours it still finds (what you're holding) is taken off its list before it acts. Everything else in its way is
    /// pushed as usual. Their gravity can't leave you floating either: that is kept off you with the other statuses (see
    /// <see cref="InfinityDamageGuard"/>). Your own gravity is never touched.
    /// </summary>
    internal static class InfinityGravity
    {
        private sealed class Hooked
        {
            public SpellCastGravity spell;
            public int originalMask;
            public bool masked;
            public bool listening;   // a hand's spell: its pushes are filtered before they act
            public int seen;
        }

        private static readonly Dictionary<SpellCastGravity, Hooked> hooked = new Dictionary<SpellCastGravity, Hooked>();
        private static readonly List<SpellCastGravity> gone = new List<SpellCastGravity>();
        private static readonly SpellCastGravity.PushEvent filter = OnPush;
        private static FieldInfo pushField, dualField;
        private static float nextScan;
        private static int scan;
        private static int bodyMask = -1;
        private static GameObject blankHolder;
        private static Collider blank;
        private static int passed;

        internal static void Tick()
        {
            bool up = InfinityState.Active && InfinityPlayer.Creature;
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.5f;
                Scan();
            }
            if (hooked.Count == 0) return;
            if (bodyMask < 0) bodyMask = LayerMask.GetMask(new[] { "Avatar", "PlayerHandAndFoot", "PlayerLocomotion" });
            foreach (Hooked h in hooked.Values) Mask(h, up);
        }

        /// <summary>Every enemy gravity spell around: in their hands, and in the weapons they hold.</summary>
        private static void Scan()
        {
            scan++;
            List<Creature> list = Creature.allActive;
            if (list != null)
                for (int i = 0; i < list.Count; i++)
                {
                    Creature c = list[i];
                    if (!c || c.isPlayer) continue;
                    try
                    {
                        if (c.mana)
                        {
                            if (c.mana.casterLeft) Hook(c.mana.casterLeft.spellInstance as SpellCastGravity, true);
                            if (c.mana.casterRight) Hook(c.mana.casterRight.spellInstance as SpellCastGravity, true);
                        }
                        if (c.equipment)
                        {
                            HookImbues(c.equipment.GetHeldItem(Side.Left));
                            HookImbues(c.equipment.GetHeldItem(Side.Right));
                        }
                    }
                    catch (Exception) { }
                }
            if (hooked.Count == 0) return;
            gone.Clear();
            foreach (KeyValuePair<SpellCastGravity, Hooked> pair in hooked)
                if (pair.Value.seen != scan) gone.Add(pair.Key);
            for (int i = 0; i < gone.Count; i++)
            {
                Unhook(hooked[gone[i]]);
                hooked.Remove(gone[i]);
            }
            gone.Clear();
        }

        private static void HookImbues(Item item)
        {
            if (!item || item.imbues == null) return;
            for (int i = 0; i < item.imbues.Count; i++)
            {
                Imbue imbue = item.imbues[i];
                if (imbue) Hook(imbue.spellCastBase as SpellCastGravity, false);
            }
        }

        private static void Hook(SpellCastGravity spell, bool inHand)
        {
            if (spell == null) return;
            Hooked h;
            if (!hooked.TryGetValue(spell, out h))
            {
                h = new Hooked { spell = spell };
                hooked.Add(spell, h);
            }
            h.seen = scan;
            if (inHand && !h.listening)
            {
                Listen(spell, true);
                h.listening = true;
            }
        }

        private static void Unhook(Hooked h)
        {
            Mask(h, false);
            if (h.listening) Listen(h.spell, false);
            h.listening = false;
        }

        /// <summary>The layers only your body is on are out of their reach while Infinity is up, and given back after.</summary>
        private static void Mask(Hooked h, bool up)
        {
            SpellCastGravity spell = h.spell;
            if (spell == null) return;
            try
            {
                int mask = spell.pushLayerMask;
                if (up && bodyMask > 0)
                {
                    if (!h.masked) { h.originalMask = mask; h.masked = true; }
                    int want = h.originalMask & ~bodyMask;
                    if (mask != want) spell.pushLayerMask = want;
                }
                else if (h.masked)
                {
                    if (mask == (h.originalMask & ~bodyMask)) spell.pushLayerMask = h.originalMask;   // unless something else changed it since
                    h.masked = false;
                }
            }
            catch (Exception) { }
        }

        /// <summary>Our filter goes first in line for their pushes, so nothing else acts on you before it.</summary>
        private static void Listen(SpellCastGravity spell, bool on)
        {
            if (pushField == null)
                pushField = typeof(SpellCastGravity).GetField("OnPushEvent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (dualField == null)
                dualField = typeof(SpellCastGravity).GetField("OnDualPushEvent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Put(spell, pushField, on, false);
            Put(spell, dualField, on, true);
        }

        private static void Put(SpellCastGravity spell, FieldInfo field, bool on, bool dual)
        {
            try
            {
                if (field != null)
                {
                    Delegate current = field.GetValue(spell) as Delegate;
                    Delegate rest = current != null ? Delegate.RemoveAll(current, filter) : null;
                    field.SetValue(spell, on ? Delegate.Combine(filter, rest) : rest);
                    return;
                }
            }
            catch (Exception) { }
            try
            {
                if (dual) { spell.OnDualPushEvent -= filter; if (on) spell.OnDualPushEvent += filter; }
                else { spell.OnPushEvent -= filter; if (on) spell.OnPushEvent += filter; }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// Their push is about to act on everything it found: anything of yours on that list is swapped for an empty
        /// stand-in the push skips (it only acts on things with a physics body), so it never reaches you.
        /// </summary>
        private static void OnPush(SpellCastGravity spell, Vector3 direction, Collider[] colliders, int count)
        {
            try
            {
                if (!InfinityState.Active || colliders == null) return;
                Creature caster = spell != null && spell.spellCaster && spell.spellCaster.mana ? spell.spellCaster.mana.creature : null;
                if (caster && caster.isPlayer) return;   // your own push
                Creature player = InfinityPlayer.Creature;
                if (!player) return;
                int n = Mathf.Min(count, colliders.Length);
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    Collider c = colliders[i];
                    if (!c || !Yours(c, player)) continue;
                    colliders[i] = Blank;
                    any = true;
                }
                if (any)
                {
                    passed++;
                    if (passed <= 5 || passed % 50 == 0) Debug.Log("[Infinity] An enemy's gravity push passed you by");
                }
            }
            catch (Exception) { }
        }

        private static bool Yours(Collider c, Creature player)
        {
            Rigidbody rb = c.attachedRigidbody;
            Transform t = rb ? rb.transform : c.transform;
            if (t.IsChildOf(player.transform)) return true;
            RagdollPart part = t.GetComponentInParent<RagdollPart>();
            if (part && part.ragdoll && part.ragdoll.creature && part.ragdoll.creature.isPlayer) return true;
            Item item = t.GetComponentInParent<Item>();
            if (item && InfinityPlayer.OwnsItem(item)) return true;
            if (t.GetComponentInParent<Player>()) return true;   // your footing (the locomotion body)
            return false;
        }

        private static Collider Blank
        {
            get
            {
                if (!blank)
                {
                    blankHolder = new GameObject("Infinity_GravityBlank");
                    UnityEngine.Object.DontDestroyOnLoad(blankHolder);
                    blankHolder.SetActive(false);
                    blank = blankHolder.AddComponent<SphereCollider>();
                }
                return blank;
            }
        }

        /// <summary>Everything given back exactly as it was (the level is going away).</summary>
        internal static void Reset()
        {
            foreach (Hooked h in hooked.Values) Unhook(h);
            hooked.Clear();
            bodyMask = -1;
        }
    }
}
