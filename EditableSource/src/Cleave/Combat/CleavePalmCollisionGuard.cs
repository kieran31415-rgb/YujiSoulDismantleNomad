using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using ShrineNomad;

namespace CleaveNomad
{
    /// <summary>
    /// Owns ONLY hand-to-one-NPC nontrigger collision ignores. Native grab
    /// handles/triggers and collisions with other creatures/the world remain
    /// untouched. Tracks only pairs we changed so existing engine ignores are
    /// not accidentally re-enabled. Release is deferred until separation
    /// when possible to prevent an overlap-restoration push impulse.
    /// </summary>
    public sealed class CleavePalmCollisionGuard : MonoBehaviour
    {
        private struct CollisionPair
        {
            public Collider player;
            public Collider npc;
        }

        private readonly List<CollisionPair> changedPairs = new List<CollisionPair>(128);
        private RagdollHand hand;
        private Creature target;
        private float nextPairRefresh;
        private float restoreDeadline;
        private bool pendingRelease;
        private bool protectionActive;

        public bool Protecting(RagdollHand source, Creature candidate)
        {
            return protectionActive && !pendingRelease && hand == source &&
                target == candidate && target && hand && !hand.grabbedHandle;
        }

        public void Protect(RagdollHand source, Creature creature)
        {
            if (!source || !creature || !source.palmCollider ||
                source.grabbedHandle) { RequestRelease(); return; }

            if (target != creature || hand != source)
            {
                RestoreNow();
                hand = source;
                target = creature;
                nextPairRefresh = -1f;
            }

            pendingRelease = false;
            protectionActive = true;
            if (ShrineNomad.ShrineFocusTime.Now >= nextPairRefresh)
            {
                nextPairRefresh = ShrineNomad.ShrineFocusTime.Now + 0.30f;
                RefreshPairs();
            }
        }

        private void RefreshPairs()
        {
            if (!hand || !target) return;
            // The ragdoll hand and its fingers, NOT the player's torso, arm
            // or held item. Trigger colliders are left untouched to retain
            // the game's native grab-handle detection.
            Collider[] from = hand.GetComponentsInChildren<Collider>(true);
            Collider[] to = target.GetComponentsInChildren<Collider>(true);
            Rigidbody handBody = hand.physicBody != null
                ? hand.physicBody.rigidBody : null;
            for (int i = 0; i < from.Length; i++)
            {
                Collider h = from[i];
                if (!h || !h.enabled || h.isTrigger) continue;
                if (h != hand.palmCollider && handBody &&
                    h.attachedRigidbody != handBody &&
                    !h.transform.IsChildOf(hand.transform)) continue;
                for (int j = 0; j < to.Length; j++)
                {
                    Collider n = to[j];
                    if (!n || !n.enabled || n.isTrigger || h == n) continue;
                    RagdollPart part = n.GetComponentInParent<RagdollPart>();
                    if (!part || !part.ragdoll ||
                        part.ragdoll.creature != target) continue;
                    if (Physics.GetIgnoreCollision(h, n)) continue;
                    Physics.IgnoreCollision(h, n, true);
                    changedPairs.Add(new CollisionPair { player = h, npc = n });
                }
            }
        }

        public void RequestRelease()
        {
            if (!protectionActive || pendingRelease) return;
            pendingRelease = true;
            // The hand might still overlap the flesh when the user lets go.
            // Restore as soon as all hand/NPC bounds clear, or after a short
            // failsafe so missing unload/destroy callbacks cannot leak ignores.
            restoreDeadline = ShrineNomad.ShrineFocusTime.Now + 0.85f;
        }

        private bool PairBoundsClear()
        {
            for (int i = 0; i < changedPairs.Count; i++)
            {
                Collider h = changedPairs[i].player;
                Collider n = changedPairs[i].npc;
                if (h && n && h.enabled && n.enabled &&
                    h.bounds.Intersects(n.bounds)) return false;
            }
            return true;
        }

        private void Update()
        {
            if (!protectionActive) return;
            if (!hand || !target)
            {
                RestoreNow();
                return;
            }
            if (hand.grabbedHandle) RequestRelease();
            if (pendingRelease &&
                (PairBoundsClear() || ShrineNomad.ShrineFocusTime.Now >= restoreDeadline))
                RestoreNow();
        }

        public void RestoreNow()
        {
            for (int i = changedPairs.Count - 1; i >= 0; i--)
            {
                Collider h = changedPairs[i].player;
                Collider n = changedPairs[i].npc;
                if (h && n) Physics.IgnoreCollision(h, n, false);
            }
            changedPairs.Clear();
            protectionActive = false;
            pendingRelease = false;
            hand = null;
            target = null;
            nextPairRefresh = -1f;
        }

        private void OnDisable() { RestoreNow(); }
        private void OnDestroy() { RestoreNow(); }
    }
}
