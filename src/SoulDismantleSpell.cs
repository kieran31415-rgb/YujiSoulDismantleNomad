using System;
using ThunderRoad;
using UnityEngine;

namespace YujiSoulDismantleNomad
{
    /// <summary>
    /// Independent first-stage, hand-contact Soul Dismantle prototype.
    /// No Zandatsu or original PC mod DLL dependency.
    /// </summary>
    public sealed class SoulDismantleSpell : SpellCastCharge
    {
        public float contactRadius = 0.21f;
        public float scanInterval = 0.04f;
        public float hitCooldown = 0.20f;

        private bool castHeld;
        private bool previousHandValid;
        private Vector3 previousHandPosition;
        private float nextScanTime;
        private float nextHitTime;
        private readonly Collider[] overlapBuffer = new Collider[32];

        public override void Fire(bool active)
        {
            base.Fire(active);
            castHeld = active;
            previousHandValid = false;
            if (active) nextScanTime = 0f;
        }

        public override void UpdateCaster()
        {
            base.UpdateCaster();
            if (!castHeld || spellCaster == null || spellCaster.ragdollHand == null)
            {
                previousHandValid = false;
                return;
            }

            Vector3 handPosition = spellCaster.ragdollHand.transform.position;
            if (!previousHandValid)
            {
                previousHandPosition = handPosition;
                previousHandValid = true;
            }

            if (Time.time < nextScanTime) return;
            nextScanTime = Time.time + Mathf.Max(0.02f, scanInterval);

            int count = Physics.OverlapCapsuleNonAlloc(
                previousHandPosition,
                handPosition,
                Mathf.Max(0.06f, contactRadius),
                overlapBuffer);
            previousHandPosition = handPosition;
            if (Time.time < nextHitTime) return;

            for (int index = 0; index < count; index++)
            {
                Collider hit = overlapBuffer[index];
                if (hit == null) continue;

                RagdollPart part = hit.GetComponentInParent<RagdollPart>();
                if (part == null || part.ragdoll == null) continue;

                Creature target = part.ragdoll.creature;
                if (target == null || target.isKilled) continue;
                if (Player.local != null && target == Player.local.creature) continue;

                nextHitTime = Time.time + Mathf.Max(0.08f, hitCooldown);
                ApplySoulDismantle(part, target);
                break;
            }
        }

        private void ApplySoulDismantle(RagdollPart part, Creature target)
        {
            try
            {
                bool severed = part.sliceAllowed && part.TrySlice();
                if (!severed) target.Kill();
                Debug.Log("[YujiSoulDismantleNomad] Soul Dismantle contact: "
                          + (severed ? "native slice" : "lethal hit"));
            }
            catch (Exception exception)
            {
                Debug.LogError("[YujiSoulDismantleNomad] Contact failed: " + exception);
            }
        }

        public override void Unload()
        {
            castHeld = false;
            previousHandValid = false;
            base.Unload();
        }
    }
}