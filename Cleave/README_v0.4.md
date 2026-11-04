# Cleave v0.4 — passive palm adhesion experiment (Quest not yet tested)

This is a **Cleave-only replacement** that targets the **same already-working
modified Zandatsu 0.7.0**. The mesh-cut call and wrist-driven plane calculation
are retained from v0.3; no Zandatsu source changes were made for v0.4.

### Intended behaviour
- Selecting Cleave immediately enables body-surface detection and adhesion.
  Pressing the trigger is **not needed** to stick.
- When the tracked palm touches NPC physics colliders, a follower gives a
  soft, moving surface anchor and the built-in **GrappleLimb** hand pose blends
  partially, with independent fingertip gap-based curl values.
- Pulling the real controller away, removing the spell, grabbing something
  normally, or losing the NPC releases the passive follower.
- **Cutting requires either sustained soft adhesion (minimum 75 ms at the
  surface) or an actual native NPC grab.** Hovering near an NPC is insufficient.
- Full squeeze at >=90% queues one true arbitrary-plane Zandatsu mesh slice;
  release below 65% to rearm. The controller wrist still sets the cutting
  plane. No minor cuts or continuous slicing have been implemented.
- No charge effects, forced ChargeOpen/ChargeClose hand poses, or calls to
  SpellCastCharge.Fire/UpdateCaster's charging animation. The wheel icon
  remains available.

### Differences from the unsuccessful v0.3 adhesion
- A selection-scoped Update driver does not require the trigger.
- Mass-independent, capped hand acceleration replaces weak absolute force.
- A *tiny clamped* physics MovePosition assists the hand when player tracking
  overrides the attraction. This is not a hard grab/joint. The tracked hand
  remains free and pulling away always wins.
- A small normal-alignment adjustment leaves wrist roll free.
- Native RagdollHandPoser SetTargetPose + five independent UpdatePoseX
  controls provide visible finger curl; curved limb colliders encourage
  greater curl than flatter regions.
- A collider-to-collider slide within the same creature preserves attachment.

### Test procedure (back up your v0.3 first)
1. Back up v0.3 and install the v0.4 Cleave mod folder in its place.
   Keep your existing **modified Zandatsu 0.7.0**. Do not install two
   Zandatsu versions simultaneously.
2. Select Cleave and **do not hold the trigger**. Approach a torso with
   the open palm. Watch the fingers and palm, and move your hand slowly.
3. Try a forearm and thigh. Do the fingertips follow the curved surface?
   Can the palm slide while NPC moves?
4. Pull the physical controller away, and deselect Cleave. The hand should
   stop following immediately; native finger tracking should return.
5. While hovering 10–15 cm from the NPC without contact, fully squeeze.
   It should **not** cut. Then establish adhesion for ~0.1 s and squeeze.
   It should cut using the usual wrist angle.
6. Try a normal **native NPC grab** and full squeeze: that should still cut,
   without an adhesive constraint fighting the ordinary grip.
7. If the hand snaps violently, stretches your arm, enters an endless pose,
   or causes NPC physics instability, stop the test and restore v0.3.

### Notes
- Quest runtime not verified; compiled desktop references are NOT a Quest test.
- Hand pose conforming uses game physics colliders, not exact rendered skin
  geometry. Fingers may still float/clamp at some irregular surfaces.
- If GrappleLimb is not present on a particular Quest install, the log
  says '[Cleave v0.4] Missing hand pose' and adhesion cannot authorize
  cutting; ordinary native grabbing remains valid.
- Intentionally preserves Zandatsu's original geometry code and v0.3
  contact point, to minimize cutting regression.
- Source and Actions build are isolated on branch cleave-v0.4-adhesion.
