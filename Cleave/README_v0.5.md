# Cleave v0.5 — collisionless soft contact (Quest test)

Cleave-only replacement for the **existing modified Zandatsu 0.7 bridge**.
Compiles against PC 1.3.2 references; Quest behaviour is not proven by the
build. Preserve v0.4 as a rollback. Changes are on branch
`cleave-v0.5-soft-contact`; the v0.4 and main branches are not changed.

## Interaction

- Selecting Cleave enables passive surface contact, no spell charge effects.
- A hand oriented toward an NPC suppresses **solid** hand-to-that-NPC
  ragdoll collisions as it approaches (within ~15.5 cm) before physical
  impact. NPC grab triggers remain untouched.
- Nearer the body, the physical hand receives a very small, controller-
  limited position adjustment and gentle normal-alignment rotation, rather
  than added acceleration/force/torque. Other game-world collisions remain.
- The GrappleLimb finger pose remains, but curls in as the palm gets close,
  with independent fingertip-gap estimates; there is no physical grip.
- The player can slide, wrist-rotate and pull away; suppression ends on
  release or switching targets. Collision pairs are restored once clear,
  with an 0.85-second safety deadline to prevent permanently disabled pairs.
- Full squeeze cuts ONLY while settled on the NPC (not merely in the
  collision-approach radius), OR while genuinely grabbing a ragdoll handle.
  The wrist-controlled Zandatsu mesh slicing is not changed.

## First test

1. **Backup your current Cleave v0.4.** Replace its Cleave folder with this
   v0.5 folder. Leave the *same* modified Zandatsu 0.7 DLL in place.
2. Select Cleave without squeezing anything. Slowly approach the chest with
   an open palm; compare whether the NPC stays balanced this time.
3. Slide onto arms, thighs and around the torso, with gentle hand tracking.
   Try an NPC that moves or turns while your hand touches them.
4. Test cutting after the palm settles. Test hovering without contact:
   hovering should not cut. Rotate wrist: cut plane should stay correct.
5. Test grabbing an NPC normally: no phantom grip, normal grab still works,
   and cutting while grabbed still works.
6. Pull away, deselect Cleave, and try ordinary physical interactions:
   the NPC should once again respond to contact and grabbing. A temporary
   post-release collision clearance period may be noticeable.

## Known risks

- The physics guard uses `Physics.IgnoreCollision` on hand/NPC solid
  colliders, not a change to NPC collision layers. It attempts to preserve
  engine pre-existing ignored pairs. Native grab triggers are preserved,
  but Quest's internal grab selection may still depend on solid contacts.
- Some **other player arm/camera-body collisions** may still hit an NPC,
  even if the physical hand colliders are suppressed. If the NPC still
  staggers, a short debug log and details of which body region help.
- Restore while still overlapped, especially at the failsafe deadline,
  may cause a final shove. If it does, clearance logic needs refinement.
- If the hand tracks poorly, the new nudge may be too gentle, or internal
  player-controller physics may need a hand visual-only pose solution.
- Hand poses conform to ragdoll colliders rather than skinned flesh.
- No partial cuts, continuous cuts, Ryu multi-cut mode, or settings UI.
