using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>The player's creature and what counts as "yours": body, held and thrown items, own spells.</summary>
    internal static class InfinityPlayer
    {
        internal static Creature Creature
        {
            get
            {
                Creature c = Player.currentCreature;
                if (c) return c;
                Player p = Player.local;
                return p ? p.creature : null;
            }
        }

        internal static bool IsPlayer(Creature c) { return c && c.isPlayer; }

        internal static bool IsPlayerHand(RagdollHand hand) { return hand && hand.creature && hand.creature.isPlayer; }

        /// <summary>Items you're holding, holding with telekinesis, wearing in a holder, or last threw.</summary>
        internal static bool OwnsItem(Item item)
        {
            if (!item) return false;
            try
            {
                if (item.mainHandler && IsPlayerHand(item.mainHandler)) return true;
                List<RagdollHand> handlers = item.handlers;
                if (handlers != null)
                    for (int i = 0; i < handlers.Count; i++)
                        if (IsPlayerHand(handlers[i])) return true;
                if (item.isTelekinesisGrabbed && item.tkHandlers != null)
                    for (int i = 0; i < item.tkHandlers.Count; i++)
                    {
                        SpellCaster caster = item.tkHandlers[i];
                        if (caster && caster.mana && caster.mana.creature && caster.mana.creature.isPlayer) return true;
                    }
                Holder holder = item.holder;
                for (int depth = 0; holder && depth < 6; depth++)
                {
                    if (holder.creature && holder.creature.isPlayer) return true;
                    holder = holder.parentHolder;
                }
                // Thrown by you: the last hand on it was yours and nobody has touched it since.
                if (item.lastHandler && IsPlayerHand(item.lastHandler) &&
                    (item.handlers == null || item.handlers.Count == 0)) return true;
            }
            catch (System.Exception) { }
            return false;
        }

        /// <summary>A transform belongs to you (your body, your hands' spell orbs, your held items).</summary>
        internal static bool OwnsTransform(Transform t)
        {
            if (!t) return false;
            Creature player = Creature;
            if (!player) return false;
            if (t.IsChildOf(player.transform)) return true;
            Item item = t.GetComponentInParent<Item>();
            if (item && OwnsItem(item)) return true;
            Creature c = t.GetComponentInParent<Creature>();
            if (c && c.isPlayer) return true;
            return false;
        }
    }
}
