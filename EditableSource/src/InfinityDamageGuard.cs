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
        private static Creature.DamageEvent handler;
        private static float nextStatusScan;
        private static FieldInfo handlersField;
        private static int blocked;

        internal static void Tick()
        {
            Creature player = InfinityPlayer.Creature;
            if (player != hooked)
            {
                Unhook();
                if (player)
                {
                    handler = OnDamage;
                    player.OnDamageEvent += handler;
                    hooked = player;
                }
            }
            if (player && InfinityState.Active && Time.unscaledTime >= nextStatusScan)
            {
                nextStatusScan = Time.unscaledTime + 0.1f;
                StripStatuses(player);
            }
        }

        private static void Unhook()
        {
            if (hooked && handler != null)
            {
                try { hooked.OnDamageEvent -= handler; } catch (Exception) { }
            }
            hooked = null;
        }

        private static void OnDamage(CollisionInstance ci, EventTime time)
        {
            if (time != EventTime.OnStart || ci == null) return;
            if (!InfinityState.Active) return;
            bool block;
            try { block = ShouldBlock(ci); }
            catch (Exception) { block = false; }
            if (!block) return;
            ci.damageStruct.active = false;
            ci.ignoreDamage = true;
            blocked++;
            if (blocked <= 5 || blocked % 50 == 0)
                Debug.Log("[Infinity] Stopped a hit (" + ci.damageStruct.damageType + ", " + Describe(ci) + ")");
        }

        private static string Describe(CollisionInstance ci)
        {
            try
            {
                if (ci.sourceColliderGroup) return ci.sourceColliderGroup.name;
                if (ci.casterHand) return "spell";
                if (ci.damageStruct.isStatus) return "status";
            }
            catch (Exception) { }
            return "source";
        }

        private static bool ShouldBlock(CollisionInstance ci)
        {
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
            return false;   // nothing reached you physically (falling, scripted damage)
        }

        private static readonly string[] Harmful = { "burn", "electro", "shock", "slow", "poison", "bleed", "freez", "frost", "stun" };

        private static void StripStatuses(Creature player)
        {
            List<IStatus> statuses = null;
            try { statuses = player.Statuses; } catch (Exception) { }
            if (statuses == null || statuses.Count == 0) return;
            List<StatusData> remove = null;
            for (int i = 0; i < statuses.Count; i++)
            {
                Status s = statuses[i] as Status;
                if (s == null || s.data == null) continue;
                string id = (s.data.id ?? "").ToLowerInvariant();
                bool harmful = s.data is StatusDataBurning || s.data is StatusDataElectrocute || s.data is StatusDataSlowed;
                for (int k = 0; !harmful && k < Harmful.Length; k++) if (id.Contains(Harmful[k])) harmful = true;
                if (!harmful || FromPlayer(s)) continue;
                if (remove == null) remove = new List<StatusData>();
                remove.Add(s.data);
            }
            if (remove == null) return;
            for (int i = 0; i < remove.Count; i++)
            {
                try { player.Clear(remove[i]); Debug.Log("[Infinity] Kept " + remove[i].id + " off you"); }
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
