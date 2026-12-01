using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Backs up the physical blocking: while Infinity is up, damage that has to physically reach you (a weapon, a body,
    /// a spell, fire, lightning, an explosion) is cancelled before it's applied, and harmful statuses those things leave
    /// (burning, shock, slow) are removed. Damage with no physical source, like falling, still counts.
    /// </summary>
    internal static class InfinityDamageGuard
    {
        private static Creature hooked;
        private static readonly Creature.DamageEvent handler = OnDamage;
        private static float nextStatusScan, nextHookCheck;
        private static FieldInfo handlersField, damageEventField;
        private static int blocked, leaked;
        private static readonly Dictionary<string, float> statusLogged = new Dictionary<string, float>();

        internal static void Tick()
        {
            Creature player = InfinityPlayer.Creature;
            if (player != hooked)
            {
                Unhook();
                if (player) { HookFirst(player); hooked = player; }
            }
            else if (player && Time.unscaledTime >= nextHookCheck)
            {
                // Stay first in line: if another listener before us throws, the game never reaches the rest.
                nextHookCheck = Time.unscaledTime + 1f;
                if (!IsFirst(player)) HookFirst(player);
            }
            if (player && InfinityState.Active && Time.unscaledTime >= nextStatusScan)
            {
                nextStatusScan = Time.unscaledTime + 0.1f;
                StripStatuses(player);
            }
        }

        private static void Unhook()
        {
            if (hooked)
            {
                try { hooked.OnDamageEvent -= handler; } catch (Exception) { }
            }
            hooked = null;
        }

        private static FieldInfo DamageField
        {
            get
            {
                if (damageEventField == null)
                    damageEventField = typeof(Creature).GetField("OnDamageEvent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return damageEventField;
            }
        }

        /// <summary>Put our check at the front of the player's damage listeners.</summary>
        private static void HookFirst(Creature player)
        {
            try
            {
                FieldInfo f = DamageField;
                if (f != null)
                {
                    Delegate current = f.GetValue(player) as Delegate;
                    Delegate rest = current != null ? Delegate.RemoveAll(current, handler) : null;
                    f.SetValue(player, Delegate.Combine(handler, rest));
                    return;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Infinity] Damage hook (first in line) failed: " + e.Message); }
            try { player.OnDamageEvent -= handler; player.OnDamageEvent += handler; } catch (Exception) { }
        }

        private static bool IsFirst(Creature player)
        {
            try
            {
                FieldInfo f = DamageField;
                if (f == null) return true;
                Delegate current = f.GetValue(player) as Delegate;
                if (current == null) return false;
                Delegate[] list = current.GetInvocationList();
                return list.Length > 0 && list[0].Equals(handler);
            }
            catch (Exception) { return true; }
        }

        private static void OnDamage(CollisionInstance ci, EventTime time)
        {
            if (ci == null || !InfinityState.Active) return;
            if (time == EventTime.OnEnd)
            {
                // A hit reached you while Infinity was up: say exactly what it was, so it can be fixed.
                leaked++;
                if (leaked <= 20)
                {
                    string what = "unknown";
                    try { what = Describe(ci) + ", " + ci.damageStruct.damageType + ", " + ci.damageStruct.damage.ToString("0.0") + " damage"; } catch (Exception) { }
                    Debug.LogWarning("[Infinity] A hit got through Infinity: " + what);
                }
                return;
            }
            if (time != EventTime.OnStart) return;
            bool block, withStatus = false;
            try { block = ShouldBlock(ci, out withStatus); }
            catch (Exception) { block = false; }
            if (!block) return;
            ci.damageStruct.active = false;
            ci.ignoreDamage = true;
            blocked++;
            if (blocked <= 5 || blocked % 50 == 0)
                Debug.Log("[Infinity] Stopped a hit (" + ci.damageStruct.damageType + ", " + Describe(ci) + ")");
            // It came with a burn or shock: take that off right now rather than at the next sweep.
            if (withStatus)
            {
                Creature player = InfinityPlayer.Creature;
                if (player) StripStatuses(player);
            }
        }

        private static string Describe(CollisionInstance ci)
        {
            try
            {
                if (ci.sourceColliderGroup)
                {
                    CollisionHandler ch = ci.sourceColliderGroup.collisionHandler;
                    if (ch && ch.item) return ch.item.name;
                    if (ch && ch.ragdollPart) return ch.ragdollPart.name;
                    return ci.sourceColliderGroup.name;
                }
                if (ci.casterHand) return "spell";
                if (ci.damageStruct.isStatus) return "status";
                if (ci.damageStruct.damager) return ci.damageStruct.damager.name;
            }
            catch (Exception) { }
            return "no source";
        }

        private static bool ShouldBlock(CollisionInstance ci, out bool withStatus)
        {
            withStatus = false;
            ColliderGroup source = ci.sourceColliderGroup;
            if (source)
            {
                CollisionHandler ch = source.collisionHandler;
                if (ch)
                {
                    if (ch.item) return !InfinityPlayer.OwnsItem(ch.item);
                    if (ch.ragdollPart)
                    {
                        Creature c = ch.ragdollPart.ragdoll ? ch.ragdollPart.ragdoll.creature : null;
                        return !(c && c.isPlayer);
                    }
                }
                return !InfinityPlayer.OwnsTransform(source.transform);
            }
            if (ci.casterHand)
            {
                Creature c = ci.casterHand.mana ? ci.casterHand.mana.creature : null;
                return !(c && c.isPlayer);
            }
            Damager damager = ci.damageStruct.damager;
            if (damager && damager.collisionHandler)
            {
                if (damager.collisionHandler.item) return !InfinityPlayer.OwnsItem(damager.collisionHandler.item);
                RagdollPart part = damager.collisionHandler.ragdollPart;
                if (part) return !(part.ragdoll && part.ragdoll.creature && part.ragdoll.creature.isPlayer);
                return true;
            }
            if (ci.damageStruct.isStatus) return true;
            DamageType type = ci.damageStruct.damageType;
            if (type == DamageType.Fire || type == DamageType.Lightning) return true;
            // Some attacks hand out their damage with no source at all, right after putting a burn or shock on you
            // (the game's Molten Arc sparks: 0.2 damage + Burning per spark). A sourceless hit that arrives while an
            // enemy's burn or shock is on you is part of that attack. Falling, drowning and the like still count.
            Creature player = InfinityPlayer.Creature;
            if (player && HasEnemyStatus(player)) { withStatus = true; return true; }
            return false;   // nothing reached you physically (falling, scripted damage)
        }

        private static readonly string[] Harmful = { "burn", "electro", "shock", "slow", "poison", "bleed", "freez", "frost", "stun" };

        private static bool IsHarmful(Status s)
        {
            if (s == null || s.data == null) return false;
            if (s.data is StatusDataBurning || s.data is StatusDataElectrocute || s.data is StatusDataSlowed) return true;
            string id = (s.data.id ?? "").ToLowerInvariant();
            for (int k = 0; k < Harmful.Length; k++) if (id.Contains(Harmful[k])) return true;
            return false;
        }

        /// <summary>An enemy's burn, shock or other harmful status is on you right now.</summary>
        private static bool HasEnemyStatus(Creature player)
        {
            List<IStatus> statuses = null;
            try { statuses = player.Statuses; } catch (Exception) { }
            if (statuses == null) return false;
            for (int i = 0; i < statuses.Count; i++)
            {
                Status s = statuses[i] as Status;
                if (IsHarmful(s) && !FromPlayer(s)) return true;
            }
            return false;
        }

        private static void StripStatuses(Creature player)
        {
            List<IStatus> statuses = null;
            try { statuses = player.Statuses; } catch (Exception) { }
            if (statuses == null || statuses.Count == 0) return;
            List<StatusData> remove = null;
            for (int i = 0; i < statuses.Count; i++)
            {
                Status s = statuses[i] as Status;
                if (!IsHarmful(s) || FromPlayer(s)) continue;
                if (remove == null) remove = new List<StatusData>();
                if (!remove.Contains(s.data)) remove.Add(s.data);
            }
            if (remove == null) return;
            for (int i = 0; i < remove.Count; i++)
            {
                try
                {
                    player.Clear(remove[i]);
                    float last;
                    string id = remove[i].id ?? "status";
                    if (!statusLogged.TryGetValue(id, out last) || Time.unscaledTime - last > 10f)
                    {
                        statusLogged[id] = Time.unscaledTime;
                        Debug.Log("[Infinity] Kept " + id + " off you");
                    }
                }
                catch (Exception e) { Debug.LogWarning("[Infinity] Could not clear status " + remove[i].id + ": " + e.Message); }
            }
        }

        /// <summary>Every source of this status is you (your own spell or item).</summary>
        private static bool FromPlayer(Status s)
        {
            try
            {
                if (handlersField == null)
                    handlersField = typeof(Status).GetField("handlers", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                IDictionary dict = handlersField != null ? handlersField.GetValue(s) as IDictionary : null;
                if (dict == null || dict.Count == 0) return false;
                foreach (object key in dict.Keys)
                    if (!IsPlayerThing(key)) return false;
                return true;
            }
            catch (Exception) { return false; }
        }

        private static bool IsPlayerThing(object o)
        {
            if (o == null) return false;
            Creature c = o as Creature;
            if (c) return c.isPlayer;
            Item item = o as Item;
            if (item) return InfinityPlayer.OwnsItem(item);
            RagdollHand hand = o as RagdollHand;
            if (hand) return InfinityPlayer.IsPlayerHand(hand);
            SpellCaster caster = o as SpellCaster;
            if (caster) return caster.mana && caster.mana.creature && caster.mana.creature.isPlayer;
            SpellCastData spell = o as SpellCastData;
            if (spell != null)
            {
                SpellCastCharge charge = spell as SpellCastCharge;
                if (charge != null && charge.spellCaster) return charge.spellCaster.mana && charge.spellCaster.mana.creature && charge.spellCaster.mana.creature.isPlayer;
                return false;
            }
            Component comp = o as Component;
            if (comp) return InfinityPlayer.OwnsTransform(comp.transform);
            return false;
        }
    }
}
