using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Cleave 1.3 — instantaneous, surface-conforming black slash with a crisp
    /// white outline. The projector is IDENTICAL to the one the persistent
    /// red wound uses, so Minor Cleave's transient effect traces the wound
    /// itself rather than a screen-facing plane or an arbitrary line.
    ///
    /// Strong Cleave uses the very same wrist-to-fingers surface axis passed
    /// to Zandatsu, at 4x the minor core width. The queued Strong slash is
    /// frozen in world space when the body is about to split.
    /// </summary>
    public sealed class CleaveSlashVisuals : ThunderScript
    {
        private sealed class Flash
        {
            public GameObject outline;
            public GameObject core;
            public float endTime;
            public bool strong;
        }

        private readonly List<Flash> active = new List<Flash>(16);
        private const float Lifetime = 0.155f;
        private const int MaximumSimultaneous = 18;

        // metres — small enough to read as a cut rather than a laser beam
        private const float MinorBlackWidth = 0.012f;
        private const float MinorOutlineWidth = 0.018f;
        private const float StrongBlackWidth = 0.050f;
        private const float StrongOutlineWidth = 0.065f;

        // White and black are intentionally unlit with NO glow, trails,
        // moving wipe, particles or other animated components.
        private static readonly Color WhiteEdge = new Color(1f, 1f, 1f, 0.98f);
        private static readonly Color BlackCore = new Color(0f, 0f, 0f, 1f);

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            CleaveHitBus.MinorLanded += OnMinor;
            CleaveHitBus.StrongQueued += OnStrong;
        }

        private void OnMinor(CleaveHitInfo hit)
        {
            if (!hit.Valid) return;
            Show(hit, false);
        }

        private void OnStrong(CleaveHitInfo hit)
        {
            if (!hit.Valid) return;
            Show(hit, true);
        }

        private void Show(CleaveHitInfo hit, bool strong)
        {
            // The event supplies the already-projected wound geometry.
            // Minor flashes follow EXACTLY the same weighted skin triangles
            // as their red scars and bleeding origins. No duplicate scan.
            CleaveSkinTrace skin = !strong ? hit.skinTrace : null;
            CleaveSurfaceStroke stroke = hit.colliderTrace;
            if ((skin == null || !skin.Valid) && stroke == null) return;

            try
            {
                float outlineWidth = strong
                    ? StrongOutlineWidth : MinorOutlineWidth;
                float coreWidth = strong
                    ? StrongBlackWidth : MinorBlackWidth;

                // The wider white ribbon is immediately behind a slightly
                // raised black ribbon, leaving a genuine border on both sides.
                GameObject outline = skin != null && skin.Valid
                    ? skin.Ribbon(outlineWidth, WhiteEdge, 0.0070f,
                        "MinorCleaveSkinnedWhiteEdge")
                    : CleaveStrokeProjector.Ribbon(stroke,
                        outlineWidth, WhiteEdge, 0.0070f,
                        strong ? "StrongCleaveWhiteCutEdge" :
                                 "MinorCleaveWhiteCutEdge");
                if (!outline) return;

                GameObject core = skin != null && skin.Valid
                    ? skin.Ribbon(coreWidth, BlackCore, 0.0084f,
                        "MinorCleaveSkinnedBlackCut")
                    : CleaveStrokeProjector.Ribbon(stroke,
                        coreWidth, BlackCore, 0.0084f,
                        strong ? "StrongCleaveBlackCut" :
                                 "MinorCleaveBlackCut");
                if (!core)
                {
                    UnityEngine.Object.Destroy(outline);
                    return;
                }

                // Transparent rendering order must be explicit on Quest;
                // otherwise Unity may draw the white layer over the black.
                Renderer outerRenderer = outline.GetComponent<Renderer>();
                Renderer innerRenderer = core.GetComponent<Renderer>();
                if (outerRenderer && outerRenderer.sharedMaterial)
                    outerRenderer.sharedMaterial.renderQueue = 4000;
                if (innerRenderer && innerRenderer.sharedMaterial)
                    innerRenderer.sharedMaterial.renderQueue = 4001;

                if (strong)
                {
                    // Zandatsu can delete/rebuild this ragdoll collider a
                    // fraction of a second after claiming the cut. Keep the
                    // flash at its original actual intersection position,
                    // rather than letting the renderer get destroyed with
                    // the cut-off physics part.
                    outline.transform.SetParent(null, true);
                    core.transform.SetParent(null, true);
                }

                if (active.Count >= MaximumSimultaneous)
                {
                    Kill(active[0]);
                    active.RemoveAt(0);
                }

                active.Add(new Flash
                {
                    outline = outline,
                    core = core,
                    endTime = Time.time + Lifetime,
                    strong = strong
                });
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.3] Slash overlay unavailable: " +
                    error.Message);
            }
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Flash flash = active[i];
                if (Time.time < flash.endTime &&
                    flash.outline && flash.core) continue;
                Kill(flash);
                active.RemoveAt(i);
            }
        }

        private static void Kill(Flash flash)
        {
            if (flash == null) return;
            if (flash.outline) UnityEngine.Object.Destroy(flash.outline);
            if (flash.core) UnityEngine.Object.Destroy(flash.core);
        }

        public override void ScriptUnload()
        {
            CleaveHitBus.MinorLanded -= OnMinor;
            CleaveHitBus.StrongQueued -= OnStrong;
            foreach (Flash flash in active) Kill(flash);
            active.Clear();
            base.ScriptUnload();
        }
    }
}
