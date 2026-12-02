using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace Zandatsu
{
    /// <summary>
    /// SHRINE augmentation: plane orders. A spell cut is one PLANE through an enemy and everything already cut off it.
    /// Stock Zandatsu takes one cut per creature at a time and refuses spell cuts (no blade item) while one is being
    /// built, so a second World Cutting Slash drawn across the first was lost on whatever had just been cut off.
    ///
    /// An order stays live for a moment and cuts, as soon as each is free: the creature (what is left of it), and every
    /// piece of that creature the plane crosses, including pieces that are only created while the order is live.
    /// A piece remembers which orders made it, so a plane never cuts again along its own cut face.
    /// No cooldowns, no per-creature limit: two crossing lines through a body give every piece both lines.
    /// </summary>
    public partial class ZandatsuScript
    {
        private static ZandatsuScript live;

        private sealed class PlaneOrder
        {
            public int id;
            public Creature creature;      // may be null (a piece whose creature is gone)
            public Vector3 point, normal;
            public RagdollPart hitPart;
            public Vector3 near;           // pieces must be within reach of this point (reach <= 0: anywhere)
            public float reach;
            public float until;            // real time
            public bool creatureDone;
        }

        private readonly List<PlaneOrder> orders = new List<PlaneOrder>();
        private readonly Dictionary<Creature, HashSet<int>> creatureOrders = new Dictionary<Creature, HashSet<int>>();
        private static int nextOrder = 1;
        private const float OrderSeconds = 2.5f;   // how long a plane waits for busy targets / new pieces
        private const float OrderExtend = 1.5f;    // extra life after each cut it starts

        /// <summary>SHRINE: cut a creature and every piece of it the plane crosses (within reach metres of point; 0 = any).
        /// Returns the order id (> 0), or 0 when Zandatsu is off.</summary>
        public static int CutPlane(Creature creature, RagdollPart hitPart, Vector3 point, Vector3 normal, float reach)
        {
            ZandatsuScript z = live;
            if (z == null || !Enabled || !GoreAllowed || !creature || creature.isPlayer || normal.sqrMagnitude < 1e-8f) return 0;
            return z.AddOrder(creature, hitPart, point, normal.normalized, reach, true);
        }

        /// <summary>SHRINE: cut a loose piece (and its siblings from the same creature the plane crosses, within reach).</summary>
        public static int CutPiecePlane(Component piece, Vector3 point, Vector3 normal, float reach)
        {
            ZandatsuScript z = live;
            if (z == null || !Enabled || !GoreAllowed || !piece || normal.sqrMagnitude < 1e-8f) return 0;
            SlicedPiece p = piece as SlicedPiece ?? piece.GetComponentInParent<SlicedPiece>();
            if (!p || p.IsDead) return 0;
            Creature origin = p.family != null ? p.family.origin : null;
            return z.AddOrder(origin, null, point, normal.normalized, reach > 0f ? reach : 1.5f, false);
        }

        private int AddOrder(Creature creature, RagdollPart hitPart, Vector3 point, Vector3 normal, float reach, bool cutCreature)
        {
            // The same plane twice (two limbs on one slash line) is one order.
            foreach (PlaneOrder o in orders)
                if (o.creature == creature && Mathf.Abs(Vector3.Dot(o.normal, normal)) > 0.999f &&
                    Mathf.Abs(Vector3.Dot(o.normal, point - o.point)) < 0.01f)
                {
                    o.until = Mathf.Max(o.until, Time.unscaledTime + OrderSeconds);
                    if (reach <= 0f) o.reach = 0f;
                    else if (o.reach > 0f) o.reach = Mathf.Max(o.reach, reach + Vector3.Distance(point, o.near));
                    return o.id;
                }
            var order = new PlaneOrder
            {
                id = nextOrder++, creature = creature, hitPart = hitPart, point = point, normal = normal,
                near = point, reach = reach, until = Time.unscaledTime + OrderSeconds, creatureDone = !cutCreature
            };
            orders.Add(order);
            TickOrder(order);   // whatever is free is cut this very frame
            return order.id;
        }

        private HashSet<int> OrdersOf(Creature creature)
        {
            if (!creature) return new HashSet<int>();
            if (!creatureOrders.TryGetValue(creature, out HashSet<int> set)) creatureOrders[creature] = set = new HashSet<int>();
            return set;
        }

        private static HashSet<int> Inherit(HashSet<int> from, int order)
        {
            var set = from != null ? new HashSet<int>(from) : new HashSet<int>();
            if (order > 0) set.Add(order);
            return set;
        }

        private void TickPlaneOrders()
        {
            if (orders.Count == 0)
            {
                if (creatureOrders.Count > 0) creatureOrders.Clear();
                return;
            }
            for (int i = orders.Count - 1; i >= 0; i--)
            {
                PlaneOrder o = orders[i];
                if (Time.unscaledTime > o.until) { orders.RemoveAt(i); continue; }
                TickOrder(o);
            }
            if (creatureOrders.Count > 0)
                foreach (Creature c in new List<Creature>(creatureOrders.Keys))
                    if (!c) creatureOrders.Remove(c);
        }

        private void TickOrder(PlaneOrder o)
        {
            if (!Enabled || !GoreAllowed) return;
            // What is left of the creature: cut as soon as it is not being cut by anything else.
            if (!o.creatureDone)
            {
                Creature c = o.creature;
                if (!c || !c.gameObject.activeInHierarchy) o.creatureDone = true;
                else if (!claimed.Contains(c) && !(c.ragdoll && c.ragdoll.sliceRunning))
                {
                    o.creatureDone = true;
                    OrdersOf(c).Add(o.id);
                    claimed.Add(c);
                    claimedBy[c] = null;
                    // hitPart null = hitBody -1: everything the plane crosses is cut, not only the limb chain that was struck.
                    pending.Add(new PendingCut { creature = c, point = o.point, normal = o.normal, hitPart = null, order = o.id });
                    o.until = Mathf.Max(o.until, Time.unscaledTime + OrderExtend);
                }
            }
            if (!RecutPieces) return;
            // Every piece of it the plane crosses, as soon as that piece is free (also pieces made after the order).
            float reach2 = o.reach > 0f ? o.reach * o.reach : float.MaxValue;
            for (int i = 0; i < SlicedPiece.all.Count; i++)
            {
                SlicedPiece p = SlicedPiece.all[i];
                if (!p || p.IsDead || p.planeOrders.Contains(o.id)) continue;
                if (p.family == null || p.family.origin != o.creature) continue;
                if (o.creature == null && o.reach <= 0f) continue;
                Bounds b = p.WorldBounds();
                if (b.SqrDistance(o.near) > reach2) continue;
                if (!Crosses(b, o.point, o.normal)) continue;
                if (p.busy) continue;   // being cut by another plane: it (or its halves) is cut when free
                p.planeOrders.Add(o.id);
                if (!p.CanBeCut(0f)) continue;   // too small to cut (a sliver): done with it
                CutPiece(p, o.point, o.normal, Vector3.zero, null, -1, 0f, o.id);
                o.until = Mathf.Max(o.until, Time.unscaledTime + OrderExtend);
            }
        }

        private static bool Crosses(Bounds b, Vector3 point, Vector3 normal)
        {
            Vector3 e = b.extents;
            float r = Mathf.Abs(normal.x) * e.x + Mathf.Abs(normal.y) * e.y + Mathf.Abs(normal.z) * e.z;
            return Mathf.Abs(Vector3.Dot(normal, b.center - point)) <= r;
        }
    }
}
