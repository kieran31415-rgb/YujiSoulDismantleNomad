# Cleave v0.3 — open-palm surface adhesion experiment

**Compiled does not mean Quest-tested.** The Cleave v0.2 + Zandatsu 0.7.0 modified DLLs were reported to perform real cuts and respond to wrist rotation on the user's standalone Quest. v0.3 focuses on the contact/adhesion defects reported next.

## Changes since v0.2
- Uses NPC ragdoll **body colliders** (head, trunk, limbs), NOT HandleRagdoll or grabbedHandle. Neither gripping nor a neck grab is required in source.
- Uses Collider.ClosestPoint and proximity/facing scoring instead of making an exact collider.Raycast intersection mandatory.
- Palm surface anchor updates as the hand slides or NPC moves; uses the **tracked hand** to determine when to detach, so an attracted virtual hand cannot keep itself stuck.
- Adds one mild, clamped force follower per spell hand in FixedUpdate (default 18 N max). No ConfigurableJoint/FixedJoint, no world-space hand teleport and no grab manipulation.
- Small optional torque encourages palm-facing alignment without locking twist. Cut orientation is derived from the tracked controller's wrist/finger axis rather than the physically corrected virtual hand.
- Releases on withdrawal, tracking loss, target despawn, spell unload, or during an actual queued cut.
- Does not change the modified Zandatsu TryCleave cutting algorithm or cut plane math.

## Not yet in v0.3
- No hand/finger pose override or guaranteed flat fingers.
- No minor-wound pressure feature, hold mode, settings menu, sounds, or polished feedback.
- Body-surface detection uses the game's **physics collider approximations**, not a skinned-rendered-mesh raycast; some gaps between colliders may still require tuning.
- Quest physics response, hand alignment, CPU cost and crash resistance are NOT verified.

## Install/test order
1. Back up your confirmed working previous mod packages and save data. Never install two Zandatsu DLL versions simultaneously.
2. **If the modified Zandatsu 0.7.0 from the successful v0.2 test is already installed, leave it in place.** Replace only the Cleave mod folder with the v0.3 ZIP. Do not remove the unchanged Zandatsu bridge DLL.
3. On a safe in-game NPC, select Cleave and *without pressing grip*, approach the **forearm**, **chest**, **back**, **thigh**, and **neck** with the open palm.
4. Before cutting, slide across a body surface, gently move the NPC, and pull the physical controller away. The hand should follow mildly and release easily; **do not jerk the controller**.
5. Full squeeze at the surface to test one Zandatsu mesh slice. Release below 65% before another squeeze. Rotate the wrist to check the cut angle.
6. If the hand jitters, is pinned, the arm stretches abnormally, an area cannot be contacted, or the spell crashes, stop and report the region and action. Logs include `[Cleave v0.3]`.

## Adjustment fields
Configurable through Spell_Cleave.json:
- `searchRadius` (0.19 m): broadphase search around tracked palm.
- `attachDistance` (0.11 m): maximum NPC collider separation for contact.
- `releaseDistance` (0.18 m): tracked-controller distance that releases adhesion.
- `adhesionNormalSpring` (100 N/m) and `adhesionTangentSpring` (24 N/m): skin-normal attraction and weak lateral following.
- `adhesionMaximumForce` (18 N) and `adhesionDamping` (7): conservative movement.
- `palmFlattenTorque` (2.2): low-priority face-normal alignment, wrist roll remains free.

Keep the known-good compiled v0.2 Cleave ZIP as a quick rollback. All files are staged only on the private `cleave-zandatsu-build` branch; main has not been edited.
