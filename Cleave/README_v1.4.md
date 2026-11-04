# Cleave 1.4 — Skin-Anchored Minor Wounds
### Isolated Quest test; not runtime-verified

This is a **replacement Cleave folder**, not a separate spell. Back up your
known-good V.1 and V1.3.1; replace ONLY the existing Cleave folder with
the 1.4 build. Keep your current modified Zandatsu 0.7.0.

## What changed from 1.3.1

A successful Minor Cleave now creates ONE shared spatial wound trace. The
trace is built by projecting 13 points of the wrist-directed slash onto the
NPC's current skinned renderer triangles, rather than independently onto
the oversized physics collider.

For a readable, weighted character mesh:
- The closest visible skin/clothing renderer and triangles are selected
  near the contact point, avoiding the back side of the body.
- Triangle barycentric positions and top-four bone weights are retained
  from the original mesh; wounds deform with animation using Unity skinning,
  *without* baking a full NPC mesh every frame.
- The red mark and white-edged black slash use the exact same skin triangles.
  There is no independent second projection for the flash.
- Bleeding originates from the bone-weighted midpoint of that same wound,
  rather than from a rigid ragdoll part.
- Overhangs are truncated at discontinuities instead of projecting lines
  across unrelated limbs.
- Game object/mesh count stays bounded by the original effect caps.
- Source vertex/bone-weight arrays are cached and cleared on unload.

If the game's source mesh isn't CPU-readable, has no compatible bone weights,
is too dense, or lies too far from the hit point, the system automatically
falls back to the previous version's SINGLE shared collider-space trace.
This is deliberate: old visuals are safer than a falsely placed skin mark.

## What did NOT change

- Minor Cleave remains 20%–97%, about 3.5 slashes/second, and calls native
  health/slash damage and hit-stun without additional ragdoll impulses.
- Strong Cleave remains at 98% (full-feeling squeeze), retains the Zandatsu
  durability-bypass mesh slicing and only releases magnetic adhesion after a
  successful queued cut; one attempt per squeeze.
- The v1.3.1 rearm threshold (12%), Quest sound, spell wheel icon, ordinary
  grab and magnetic hold are unchanged.
- No extra mod dependencies or shader bundles.

## Important technical limitation

**This does NOT cut real geometry out of the NPC's skinned mesh.**
Minor Cleave is still non-dismembering by design: it applies game health
damage and renders a precisely skinned, localized *surface injury*. The
original material/texture beneath it is unmodified. ThunderRoad's own
native wound-reveal system isn't bypassed or replaced.

The surface marking is skin-accurate only where the mesh is readable. If
the fallback is used, placement remains a collider approximation. Compiling
against PC 1.3.2 references does not demonstrate that these renderers will
work on Quest.

## Test carefully

1. Test single Minor cuts on bare forearm, chest, shoulder, thigh.
2. Watch the red wound while the NPC bends their arm and turns. It should
   travel with skin, not remain attached to the old physics capsule.
3. Repeat slashes (a few seconds), and check blood originates at the mark.
4. Check the black/white flash appears exactly on the red line, not nearby.
5. Test clothing/armoured NPCs and note if the fallback looks misaligned.
6. Test a 98% Strong Cleave — it should behave exactly as 1.3.1.
7. Deselect, despawn, respawn NPCs. Observe frame rate and for stuck marks.
8. If issues appear, restore the saved 1.3.1 Cleave folder. Leave the
   previously known-good V.1 and Zandatsu unchanged.

A supported future upgrade could connect the same surface trace into
ThunderRoad's own Reveal mask/decal system, but this version deliberately
does not assume native masked materials can be edited through Nomad's DLL
without their required shader/asset data.
