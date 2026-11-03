# Yuji Soul Dismantle — experimental Nomad port

This repository is for a **first test**, not a verified playable mod.

The spell is standalone: it does not use the Zandatsu DLL or the original PC Shrine mod's frameworks. It tries a normal Blade & Sorcery dismemberment on hand contact while holding the cast trigger; if that fails, it attempts a lethal hit.

The [Actions](../../actions) workflow compiles the C# and packages a ZIP containing only the game's runtime mod files. It obtains PC 1.3.2 DLLs supplied in a linked package as **compilation references only**. This does not prove the resulting assembly will load on Quest/Nomad 1.3.2.

A successful build uploads a ZIP under the run's **Artifacts** section. The spell and wheel registration still need testing on Quest.


## 0.2.0 grip + pressure experimental test
Select Soul Dismantle, grab an NPC body part using the same hand's **grip**, then gradually pull the **trigger**. A simple dark slash line appears on the part at its approximate grab location, and grows as you squeeze. At ~88% trigger pressure the spell attempts one native joint slice (`TrySlice`) if `sliceAllowed`. Releasing the grab lets you repeat on another body part. No instant-kill fallback on unsliceable parts. **This only works at game-supported sever points and does NOT cut the mesh at arbitrary grab coordinates.** Wound line is a prototype visual, not a real skinned-mesh decal. This version is compiled using the supplied PC reference DLLs, so Quest load/runtime remains unverified.

## v0.3.0 — native sword wounds (experimental, not tested on Quest)
This replaces the former LineRenderer wound with the game's own *FleshSlash RevealMask* used by swords. It creates wounds directly on the NPC's reveal materials, through the same `EffectModuleReveal` type used in vanilla `HitBladeDecalFlesh`. No custom textures or overlaid lines. We include a minimal effect JSON pointing to Warpfrog's original mask address; if it is missing, we attempt to use the built-in HitBladeDecalFlesh effect.

While gripping a living NPC: the initial nick is projected once. At ~38% and ~70% trigger pressure the spell reapplies a larger native slash mark at the same saved point. At ~88% pressure it attempts to sever the grabbed body part through the native joint slicing system. No lethal fallback on unsliceable regions.

**Caveats:** contact location is approximated from the NPC's ragdoll collider; it is not a precise point on the skinned mesh. Wound projection, material filters, and controller behaviour are unverified on Quest and could require corrections with logs. The base compile-time reference assemblies are supplied PC references, not confirmed Nomad runtime DLLs. Source remains isolated from Zandatsu, Midas, and original PC Yuji dependencies.

## v0.3.1 Quest bugfix test (compiled, not on-device verified)
User report from v0.3.0: native TrySlice could remove a head while leaving NPC alive, and FleshSlash wound never rendered. Updated: head/neck dismemberment calls Creature.Kill() explicitly *after a confirmed successful slice*. For visuals, selects the original built-in HitBladeDecalFlesh first; falls back to our FleshSlash-only effect, supplies source + target collision groups, finds the RagdollPart ColliderGroup's actual colliders, increases initial wound strength, and validates that EffectReveal has a nonempty list of reveal materials and a non-null mask before playing. Debug failures are prefixed [YujiSoulDismantleNomad] for easier diagnosis.

**Important**: A cloud compile is not proof that the on-Quest wound shader/projector renders. If wounds are still missing, share the log lines prefixed [YujiSoulDismantleNomad]. Do not run multiple Yuji versions at once.
