# Cleave v0.6 — Magnetic Grip (Quest TEST; not Quest verified)

**Install the Cleave ZIP only.** Keep the same previously tested modified
Zandatsu 0.7.0 DLL; no Zandatsu slicing algorithm was changed. Back up v0.5
and v0.4. This is an isolated experimental branch.

## Intended interaction

- Select Cleave: no trigger or grip is needed to start magnetic contact.
- Touch or *brush* an NPC body with your palm or fingertips. Broad nearby
  collider search covers limbs, torso, head, neck and back, without a
  palm-facing alignment requirement. Simply hovering at longer distances
  does not trigger a cut.
- On capture, the hand follows a point fixed to the moving NPC body, clamping
  the **virtual palm** just outside that surface instead of letting it drift
  through like v0.5. It is not a real ThunderRoad grabbedHandle.
- Finger curl remains per finger, using the game's GrappleLimb pose and
  closest fingertip-to-ragdoll-collider distances; limbs get a stronger wrap.
- Pull the physical controller away from the skin or off the body to release
  instantly. A 140 ms anti-bounce window avoids immediate reattachment.
- **Strong Cleave activates at >=85% trigger**, rearms at <=75%:
  - Touch, then squeeze -> strong cut
  - Squeeze first, touch -> strong cut once attachment settles (~40 ms)
  - One actual cut attempt per squeeze. Preheld trigger is NOT consumed on
    hover or an invalid contact; failure to queue a slice does not release.
- After a *successful queued magnetic cut*, the hand releases at once and
  cannot magnetically reattach for at least 180 ms.
- Normal grip-button grabbing is separate and takes priority. A successful
  Strong Cleave while naturally grabbing DOES NOT call UnGrab or alter
  the game's native grab handle.
- The successful wrist-controlled, arbitrary-angle Zandatsu mesh-cut bridge
  remains intact.

## Physics and the no-phasing tradeoff

This prototype uses a strong *surface-space clamp* on the player's virtual
hand. It temporarily suppresses **solid collisions only between that hand
and the attached NPC** so the hand's own magnetic motion won't punch or
stagger that NPC. It keeps grab triggers active, and attempts to restore the
precise ignored pairs once the hand has separated (with a safety deadline).
The clamped hand should visually stay at the skin rather than passing through
it, but this is not a literal impenetrable colliding constraint and can
still clip with abrupt movement or unusual ragdoll poses. The player
controller's hand physics may fight MovePosition on Quest; only an in-game
test can establish that it feels right. Finger conforming is collider-based,
not skinned-mesh-level finger IK.

## Recommended test order

1. Back up your existing Cleave install. Replace ONLY the Cleave folder
   with this v0.6 build, keep modified Zandatsu 0.7.0 as is.
2. Without touching any buttons, sweep your hand past a forearm, chest,
   shoulder and back; check that capture is early and doesn't need aiming.
3. Push your real controller gently *toward/into* the NPC after attachment.
   The VIRTUAL palm should remain outside the body, not phase through it.
4. Pull the real controller away. Check that magnetic hold ends without a
   grip button and does not immediately reacquire.
5. Test fingers around thin limb and flat chest; check finger pose reset on
   release or spell deselection.
6. Pre-hold trigger above 85%, then brush NPC. One cut should occur on
   settled attachment. Keep holding: there should be no second cut.
7. Release below 75%, touch again, and cut once more.
8. Attach, rotate wrist, squeeze. Check the arbitrary cutting plane.
9. Use the grip button for normal NPC grabbing. Trigger a cut while
   genuinely grabbing: the mod should **not** release your native grip.
10. After de-selecting Cleave, check normal hand physics and grabbing are
    restored, and see whether NPCs stagger when approached or detached.

## Known limitations

- Build success against PC references does not establish Quest runtime
  compatibility, natural appearance, collision safety, or native-grab
  interoperability. Report what happens rather than assuming correctness.
- Hovered fingertip pose may trigger a capture earlier than intended if
  physical finger colliders remain near an NPC. This should be tuned on Quest.
- The hand may visibly lag one or two physics frames while snapping to the
  target; if it does, the game's player-hand controller may need a different
  integration point or a visual-only hand presentation.
- A delayed collision-restore fallback can still create an impulse if the
  hand remains overlapped for too long.
- No partial cuts or continuous Strong Cleave while trigger stays held.
