using System;
using ThunderRoad;
using UnityEngine;

namespace YujiSoulDismantleNomad
{
    /// <summary>Grab an NPC with grip, then deepen a cut using analogue trigger pressure.</summary>
    public sealed class SoulDismantleSpell : SpellCastCharge
    {
        public float dismemberThreshold = 0.88f;
        public float initialCutLength = 0.035f;
        public float fullCutLength = 0.12f;
        public float minCutWidth = 0.006f;
        public float maxCutWidth = 0.013f;
        public bool requireTriggerForCut = false;

        private Handle currentHandle;
        private RagdollPart currentPart;
        private SoulCutMark currentMark;
        private bool severAttempted;

        public override void UpdateCaster()
        {
            base.UpdateCaster();
            RagdollHand hand = spellCaster == null ? null : spellCaster.ragdollHand;
            if (hand == null || hand.playerHand == null || hand.playerHand.controlHand == null)
            {
                ClearGrab();
                return;
            }

            // Unlike the old version, do not hit by hand proximity. Require a real grip.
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

            // Analogue Quest controller trigger, separate from the grip control.
            float trigger = Mathf.Clamp01(hand.playerHand.controlHand.useAxis);
            if (currentHandle != handle || currentPart != part)
            {
                currentHandle = handle;
                currentPart = part;
                currentMark = null;
                severAttempted = false;
            }

            if (currentMark == null && (!requireTriggerForCut || trigger > 0.1f))
            {
                Vector3 grab = hand.grip != null ? hand.grip.position : hand.transform.position;
                Vector3 point, normal;
                FindGrabSurface(part, grab, out point, out normal);
                Vector3 tangent = Vector3.ProjectOnPlane(hand.transform.up, normal).normalized;
                if (tangent.sqrMagnitude < 0.01f)
                    tangent = Vector3.ProjectOnPlane(hand.transform.right, normal).normalized;
                if (tangent.sqrMagnitude < 0.01f)
                    tangent = Vector3.Cross(normal, Vector3.up).normalized;

                currentMark = SoulCutMark.Create(part, point, normal, tangent,
                    initialCutLength, fullCutLength, minCutWidth, maxCutWidth);
                Debug.Log("[YujiSoulDismantleNomad] Grip cut on " + part.name);
            }

            if (currentMark != null) currentMark.SetPressure(trigger);

            if (!severAttempted && trigger >= Mathf.Clamp01(dismemberThreshold))
            {
                severAttempted = true;
                if (!part.sliceAllowed)
                {
                    Debug.Log("[YujiSoulDismantleNomad] Body part cannot be severed; leave wound.");
                    return;
                }
                try
                {
                    bool severed = part.TrySlice();
                    Debug.Log("[YujiSoulDismantleNomad] Native dismemberment: " + severed);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[YujiSoulDismantleNomad] Slice failed: " + ex);
                }
            }
        }

        private static void FindGrabSurface(RagdollPart part, Vector3 grab,
            out Vector3 point, out Vector3 normal)
        {
            point = grab;
            normal = (grab - part.transform.position).normalized;
            float best = float.MaxValue;
            Collider[] colliders = part.GetComponentsInChildren<Collider>(true);
            foreach (Collider collider in colliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger ||
                    collider.GetComponentInParent<RagdollPart>() != part) continue;
                Vector3 nearest = collider.ClosestPoint(grab);
                float distance = (nearest - grab).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                point = nearest;
                Vector3 axis = nearest - collider.bounds.center;
                if (axis.sqrMagnitude > 0.00001f) normal = axis.normalized;
            }
            if (normal.sqrMagnitude < 0.01f) normal = part.transform.forward;
        }

        private void ClearGrab()
        {
            currentHandle = null;
            currentPart = null;
            currentMark = null; // Previous marks persist on the NPC after letting go.
            severAttempted = false;
        }

        public override void Unload()
        {
            ClearGrab();
            base.Unload();
        }
    }

    /// <summary>
    /// Small local-space visual slash attached to the grabbed ragdoll part.
    /// This is not a mesh cut: true dismemberment uses the game's TrySlice at supported joints.
    /// </summary>
    public sealed class SoulCutMark : MonoBehaviour
    {
        private LineRenderer line;
        private Vector3 centre;
        private Vector3 normal;
        private Vector3 along;
        private float initialLength, finalLength, initialWidth, finalWidth;
        private Material material;

        public static SoulCutMark Create(RagdollPart part, Vector3 point, Vector3 surfaceNormal,
            Vector3 tangent, float smallLength, float largeLength, float smallWidth, float largeWidth)
        {
            GameObject obj = new GameObject("SoulDismantle_CutMark");
            obj.transform.SetParent(part.transform, false);
            SoulCutMark mark = obj.AddComponent<SoulCutMark>();
            mark.centre = part.transform.InverseTransformPoint(point + surfaceNormal * 0.006f);
            mark.normal = part.transform.InverseTransformDirection(surfaceNormal).normalized;
            mark.along = part.transform.InverseTransformDirection(tangent).normalized;
            mark.initialLength = Mathf.Max(0.01f, smallLength);
            mark.finalLength = Mathf.Max(mark.initialLength, largeLength);
            mark.initialWidth = Mathf.Max(0.002f, smallWidth);
            mark.finalWidth = Mathf.Max(mark.initialWidth, largeWidth);
            mark.Initialize();
            mark.SetPressure(0f);
            return mark;
        }

        private void Initialize()
        {
            line = gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 5;
            line.numCapVertices = 3;
            line.numCornerVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            Color cutColour = new Color(0.34f, 0.015f, 0.02f, 1f);
            line.startColor = cutColour;
            line.endColor = cutColour;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                            Shader.Find("Unlit/Color") ??
                            Shader.Find("Sprites/Default") ??
                            Shader.Find("Standard");
            if (shader != null)
            {
                material = new Material(shader);
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", cutColour);
                if (material.HasProperty("_Color")) material.SetColor("_Color", cutColour);
                line.sharedMaterial = material;
            }
        }

        public void SetPressure(float trigger)
        {
            if (line == null) return;
            float p = Mathf.Clamp01(trigger);
            float length = Mathf.Lerp(initialLength, finalLength, p);
            line.widthMultiplier = Mathf.Lerp(initialWidth, finalWidth, p);
            Vector3 sideways = Vector3.Cross(normal, along).normalized;
            for (int i = 0; i < 5; i++)
            {
                float t = i / 4f - 0.5f;
                float jag = i == 0 || i == 4 ? 0f : (i % 2 == 0 ? -0.06f : 0.075f);
                line.SetPosition(i, centre + along * (t * length) + sideways * (jag * length));
            }
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
        }
    }
}