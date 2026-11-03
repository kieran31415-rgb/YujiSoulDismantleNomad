using System;
using ThunderRoad;
using UnityEngine;

namespace YujiSoulDismantleNomad
{
    /// <summary>
    /// Grip an NPC. The cut is a real Blade & Sorcery Reveal wound using the same
    /// FleshSlash mask as vanilla sword slashes, not a LineRenderer/overlay mesh.
    /// Press the analogue trigger further to add progressively larger wound stamps.
    /// Full pressure attempts the game's own permitted joint dismemberment.
    /// </summary>
    public sealed class SoulDismantleSpell : SpellCastCharge
    {
        public float dismemberThreshold = 0.88f;
        public float secondWoundThreshold = 0.38f;
        public float thirdWoundThreshold = 0.70f;
        public bool requireTriggerForCut = false;
        public string woundEffectId = "YujiSoulDismantleSwordWound";

        private Handle currentHandle;
        private RagdollPart currentPart;
        private NativeSwordWound currentWound;
        private bool severAttempted;
        private bool warnedMissingEffect;

        public override void UpdateCaster()
        {
            base.UpdateCaster();

            RagdollHand hand = spellCaster == null ? null : spellCaster.ragdollHand;
            if (hand == null || hand.playerHand == null || hand.playerHand.controlHand == null)
            {
                ClearGrab();
                return;
            }

            Handle handle = hand.grabbedHandle;
            HandleRagdoll ragdollHandle = handle as HandleRagdoll;
            RagdollPart part = ragdollHandle == null ? null : ragdollHandle.ragdollPart;
            Creature target = part == null || part.ragdoll == null ? null : part.ragdoll.creature;
            if (target == null || target.isKilled ||
                (Player.local != null && target == Player.local.creature))
            {
                ClearGrab();
                return;
            }

            float triggerPressure = Mathf.Clamp01(hand.playerHand.controlHand.useAxis);
            if (currentHandle != handle || currentPart != part)
            {
                currentHandle = handle;
                currentPart = part;
                currentWound = null;
                severAttempted = false;
            }

            // Lazily locate the contact surface, once for each real grip.
            if (currentWound == null && (!requireTriggerForCut || triggerPressure > 0.1f))
            {
                Vector3 gripPoint = hand.grip != null
                    ? hand.grip.position : hand.transform.position;

                Vector3 surface, normal;
                Collider contactCollider;
                FindGrabSurface(part, gripPoint, out surface, out normal, out contactCollider);

                if (contactCollider != null)
                {
                    Vector3 tangent = Vector3.ProjectOnPlane(hand.transform.up, normal).normalized;
                    if (tangent.sqrMagnitude < 0.001f)
                        tangent = Vector3.ProjectOnPlane(hand.transform.right, normal).normalized;
                    if (tangent.sqrMagnitude < 0.001f)
                        tangent = Vector3.Cross(normal, Vector3.up).normalized;

                    currentWound = new NativeSwordWound(part, hand, contactCollider, surface,
                        normal, tangent, woundEffectId);
                    Debug.Log("[YujiSoulDismantleNomad] Gripped NPC " + part.name);
                }
            }

            if (currentWound != null)
            {
                // First is a thin nick. As pressure grows, reproject the same vanilla
                // FleshSlash reveal-mask at larger intensities. No artificial line.
                if (!currentWound.ApplyStage(0, requireTriggerForCut ? 0.10f : 0.0f,
                    0.52f, triggerPressure, hand.transform) && !warnedMissingEffect)
                {
                    Debug.LogWarning("[YujiSoulDismantleNomad] Could not project native slash wound.");
                    warnedMissingEffect = true;
                }
                currentWound.ApplyStage(1, secondWoundThreshold, 0.78f,
                    triggerPressure, hand.transform);
                currentWound.ApplyStage(2, thirdWoundThreshold, 1.0f,
                    triggerPressure, hand.transform);
            }

            if (!severAttempted && triggerPressure >= Mathf.Clamp01(dismemberThreshold))
            {
                severAttempted = true;
                if (!part.sliceAllowed)
                {
                    Debug.Log("[YujiSoulDismantleNomad] Part is not sliceable; wound stays.");
                    return;
                }
                try
                {
                    bool severed = part.TrySlice();
                    RagdollPart linked = part.sliceChildAndDisableSelf;
                    bool headSever = (part.type & (RagdollPart.Type.Head | RagdollPart.Type.Neck)) != 0 ||
                        (linked != null &&
                        (linked.type & (RagdollPart.Type.Head | RagdollPart.Type.Neck)) != 0);
                    bool actuallySevered = severed || part.isSliced ||
                        (linked != null && linked.isSliced);
                    if (headSever && actuallySevered && !target.isKilled)
                    {
                        target.Kill(); // Ensure severing a head or neck is actually fatal.
                        Debug.Log("[YujiSoulDismantleNomad] Head/neck sever: forced kill.");
                    }
                    Debug.Log("[YujiSoulDismantleNomad] Native dismemberment: " + actuallySevered);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[YujiSoulDismantleNomad] Native slice failed: " + ex);
                }
            }
        }

        private static void FindGrabSurface(RagdollPart part, Vector3 grab,
            out Vector3 point, out Vector3 normal, out Collider bestCollider)
        {
            point = grab;
            normal = (grab - part.transform.position).normalized;
            bestCollider = null;
            float bestSquaredDistance = float.MaxValue;
            System.Collections.Generic.List<Collider> colliders = new System.Collections.Generic.List<Collider>();
            if (part.colliderGroup != null && part.colliderGroup.colliders != null)
                colliders.AddRange(part.colliderGroup.colliders);
            colliders.AddRange(part.GetComponentsInChildren<Collider>(true));

            foreach (Collider collider in colliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger ||
                    (collider.GetComponentInParent<RagdollPart>() != part &&
                     (part.colliderGroup == null || part.colliderGroup.colliders == null ||
                      !part.colliderGroup.colliders.Contains(collider)))) continue;

                Vector3 nearest = collider.ClosestPoint(grab);
                float distance = (nearest - grab).sqrMagnitude;
                if (distance >= bestSquaredDistance) continue;
                bestSquaredDistance = distance;
                bestCollider = collider;
                point = nearest;

                Vector3 away = nearest - collider.bounds.center;
                if (away.sqrMagnitude > 0.00001f) normal = away.normalized;
            }
            if (bestCollider == null) Debug.LogWarning("[YujiSoulDismantleNomad] No collider for grabbed part: " + part.name);
            if (normal.sqrMagnitude < 0.001f) normal = part.transform.forward;
        }

        private void ClearGrab()
        {
            currentHandle = null;
            currentPart = null;
            currentWound = null;
            severAttempted = false;
        }

        public override void Unload()
        {
            ClearGrab();
            base.Unload();
        }
    }

    /// <summary>
    /// Projects the game's native sword-cut Reveal mask onto the actual character's
    /// skin/outfit reveal materials. Each stage stamps once at the saved grab spot,
    /// transformed with the ragdoll limb as it moves. No decals are supplied by us.
    /// </summary>
    internal sealed class NativeSwordWound
    {
        private readonly RagdollPart part;
        private readonly Collider hitCollider;
        private readonly ColliderGroup targetGroup;
        private readonly ColliderGroup sourceGroup;
        private readonly Collider sourceCollider;
        private readonly Vector3 localPoint;
        private readonly Vector3 localNormal;
        private readonly Vector3 localTangent;
        private readonly string effectId;
        private int projectedStage = -1;
        private bool loggedFailure;
        private float nextRetryTime;

        public NativeSwordWound(RagdollPart part, RagdollHand hand, Collider collider, Vector3 point,
            Vector3 normal, Vector3 tangent, string effectId)
        {
            this.part = part;
            hitCollider = collider;
            targetGroup = part.colliderGroup;
            sourceGroup = hand != null && hand.colliderGroup != null && hand.colliderGroup.data != null
                ? hand.colliderGroup : null;
            sourceCollider = hand != null ? hand.palmCollider : null;
            localPoint = part.transform.InverseTransformPoint(point);
            localNormal = part.transform.InverseTransformDirection(normal).normalized;
            localTangent = part.transform.InverseTransformDirection(tangent).normalized;
            this.effectId = effectId;
        }

        public bool ApplyStage(int stage, float threshold, float intensity,
            float triggerPressure, Transform caster)
        {
            if (stage <= projectedStage || triggerPressure < threshold) return true;
            if (Time.time < nextRetryTime) return false;
            // If one stage fails, don't spam failed effects each frame. One retry per new
            // pressure step only if the previously missing effect later becomes available.
            EffectData woundData = Catalog.GetData<EffectData>("HitBladeDecalFlesh");
            if (woundData == null) woundData = Catalog.GetData<EffectData>(effectId);
            if (woundData == null || hitCollider == null || targetGroup == null ||
                targetGroup.data == null || targetGroup.collisionHandler == null ||
                !targetGroup.collisionHandler.isRagdollPart)
            {
                ReportFailure("Missing wound catalog, surface collider, or initialized NPC ragdoll collider group.");
                nextRetryTime = Time.time + 1f;
                return false;
            }

            Vector3 point = part.transform.TransformPoint(localPoint);
            Vector3 normal = part.transform.TransformDirection(localNormal).normalized;
            Vector3 tangent = part.transform.TransformDirection(localTangent).normalized;
            if (normal.sqrMagnitude < 0.001f || tangent.sqrMagnitude < 0.001f)
                return false;

            // Reveal effects need a slash collision context so the decal is projected
            // onto the *target* ragdoll's material rather than drawn in world space.
            DamageStruct damage = new DamageStruct(DamageType.Slash, 0f);
            damage.active = true;
            damage.hitRagdollPart = part;
            CollisionInstance collision = new CollisionInstance(damage);
            collision.active = true;
            collision.sourceCollider = sourceCollider;
            collision.sourceColliderGroup = sourceGroup;
            collision.targetCollider = hitCollider;
            collision.targetColliderGroup = targetGroup;
            collision.contactPoint = point;
            collision.contactNormal = normal;
            collision.impactVelocity = tangent * 2.5f;
            collision.intensity = intensity;

            try
            {
                // This is the exact FleshSlash RevealMask used by vanilla sword damage.
                EffectInstance effect = woundData.Spawn(
                    point, Quaternion.LookRotation(normal, tangent),
                    null, collision, true, targetGroup, true, intensity, 1f, null);
                if (effect == null || effect.effects == null || effect.effects.Count == 0)
                {
                    ReportFailure("Vanilla sword wound created no effects. Trying FleshSlash-only data.");
                    EffectData fallbackData = Catalog.GetData<EffectData>(effectId);
                    if (fallbackData != null && fallbackData != woundData)
                        effect = fallbackData.Spawn(point, Quaternion.LookRotation(normal, tangent),
                            null, collision, true, targetGroup, true, intensity, 1f, null);
                }

                if (effect == null || effect.effects == null || effect.effects.Count == 0)
                {
                    ReportFailure("Neither sword wound variant spawned any effects.");
                    nextRetryTime = Time.time + 1f;
                    return false;
                }

                int materialCount = 0, maskCount = 0, revealCount = 0;
                foreach (Effect component in effect.effects)
                {
                    EffectReveal reveal = component as EffectReveal;
                    if (reveal == null) continue;
                    revealCount++;
                    // Read controller count through reflection: the supplied reference pack
                    // doesn't include ThunderRoad.Reveal.dll at compile time.
                    try
                    {
                        var controllerField = typeof(EffectReveal).GetField("revealMaterialControllers");
                        var controllers = controllerField == null ? null
                            : controllerField.GetValue(reveal) as System.Collections.ICollection;
                        if (controllers != null) materialCount += controllers.Count;
                    }
                    catch (Exception) { }
                    if (reveal.maskTexture != null) maskCount++;
                }

                if (revealCount == 0 || materialCount == 0 || maskCount == 0)
                {
                    ReportFailure("Wound not ready: revealEffects=" + revealCount +
                        ", revealMaterials=" + materialCount + ", masks=" + maskCount +
                        ", partRenderers=" + (part.renderers == null ? -1 : part.renderers.Count));
                    nextRetryTime = Time.time + 1f;
                    return false;
                }

                effect.SetCollider(hitCollider);
                if (caster != null) effect.SetSource(caster);
                effect.SetTarget(part.transform);
                effect.SetIntensity(intensity);
                effect.Play();
                projectedStage = stage;
                Debug.Log("[YujiSoulDismantleNomad] Native sword slash projected, stage=" + stage +
                    ", body materials=" + materialCount);
                return true;
            }
            catch (Exception ex)
            {
                ReportFailure("Wound projection exception: " + ex);
                nextRetryTime = Time.time + 1f;
                return false;
            }
        }

        private void ReportFailure(string reason)
        {
            if (loggedFailure) return;
            loggedFailure = true;
            Debug.LogWarning("[YujiSoulDismantleNomad] Native slash failed: " + reason);
        }
    }
}
