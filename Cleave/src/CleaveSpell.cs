using System;
using ThunderRoad;
using UnityEngine;
using Zandatsu;

namespace CleaveNomad
{
    // First integration experiment: only full-pressure, palm-contact mesh slicing.
    // Minor wounds, adhesion, settings UI and audio are NOT implemented yet.
    public sealed class CleaveSpell : SpellCastCharge
    {
        public float fullPressureThreshold = 0.90f;
        public float rearmPressureThreshold = 0.65f;
        public float contactDistance = 0.065f;
        public float contactSearchRadius = 0.105f;
        public float rayStartBehindPalm = 0.12f;
        public float rayLength = 0.24f;
        public float minFullCutInterval = 0.45f;

        private readonly Collider[] candidates = new Collider[48];
        private bool armed = true;
        private float nextFullCut;
        private float blockedUntil;

        public override void UpdateCaster()
        {
            base.UpdateCaster();
            try { UpdateCleave(); }
            catch (Exception e)
            {
                blockedUntil = Time.time + 2f;
                Debug.LogError("[Cleave] Update error (temporarily disabled): " + e);
            }
        }

        private void UpdateCleave()
        {
            if (Time.time < blockedUntil || spellCaster == null) return;
            RagdollHand hand = spellCaster.ragdollHand;
            if (hand == null || hand.palmCollider == null || hand.playerHand == null) return;

            float pressure = Mathf.Clamp01(hand.playerHand.controlHand.useAxis);
            if (pressure <= rearmPressureThreshold) armed = true;
            if (!armed || pressure < fullPressureThreshold) return;
            armed = false; // one attempt per squeeze, even on a miss
            if (Time.time < nextFullCut) return;

            Vector3 inward = hand.PalmDir;
            Vector3 fingerAxis = hand.PointDir;
            if (inward.sqrMagnitude < 0.5f || fingerAxis.sqrMagnitude < 0.5f) return;
            inward.Normalize();
            Vector3 palmCenter = hand.palmCollider.bounds.center;

            int count = Physics.OverlapSphereNonAlloc(palmCenter, contactSearchRadius,
                candidates, ~0, QueryTriggerInteraction.Ignore);
            Ray ray = new Ray(palmCenter - inward * rayStartBehindPalm, inward);
            Creature closestCreature = null;
            RagdollPart closestPart = null;
            Vector3 closestPoint = Vector3.zero;
            Vector3 closestNormal = Vector3.zero;
            float bestDistance = Mathf.Max(0.01f, contactDistance);

            for (int i = 0; i < count; i++)
            {
                Collider candidate = candidates[i];
                candidates[i] = null;
                if (candidate == null || !candidate.enabled || candidate.isTrigger ||
                    candidate == hand.palmCollider) continue;
                RagdollPart part = candidate.GetComponentInParent<RagdollPart>();
                if (part == null || part.ragdoll == null) continue;
                Creature creature = part.ragdoll.creature;
                if (creature == null || creature.isPlayer || !creature.gameObject.activeInHierarchy) continue;

                RaycastHit hit;
                if (!candidate.Raycast(ray, out hit, rayLength)) continue;
                float distance = Vector3.Distance(palmCenter, hit.point);
                if (distance >= bestDistance) continue;
                if (Vector3.Dot(inward, -hit.normal) < 0.55f) continue;
                closestCreature = creature;
                closestPart = part;
                closestPoint = hit.point;
                closestNormal = hit.normal;
                bestDistance = distance;
            }

            if (closestCreature == null) return;
            bool queued = ZandatsuScript.TryCleave(closestCreature, closestPart,
                closestPoint, fingerAxis, closestNormal);
            if (queued)
            {
                nextFullCut = Time.time + Mathf.Max(0.25f, minFullCutInterval);
                Debug.Log("[Cleave] Full-pressure Zandatsu cut queued at " + closestPart.name);
            }
        }

        public override void Unload()
        {
            armed = true;
            nextFullCut = 0f;
            blockedUntil = 0f;
            base.Unload();
        }
    }
}
