# SHRINE Beta: handoff notes for the next session

Read this first. It records what the earlier sessions learned, what the user decided, and what not to undo.
Current version: **R37 (ModVersion 0.9.0.37)**. Branch: `shrine-r33-build` of `YujiSoulDismantleNomad`
(this repo's `main` is a different mod and is not touched).

## 1. Layout and build

- `EditableSource/`: C# project `Shrine.csproj` (net472, LangVersion 9), sources in `src/`, game reference DLLs
  in `references/` (ThunderRoad, Unity modules, Zandatsu). No BasSDK needed.
- `ShrineBeta/`: the installable mod folder (manifest.json, Spells/*.json, Sounds/*.wav, Assets/, CONTROLS.md,
  ShrineNomad.dll, SHA256SUMS.json). The user installs it as `Mods/ShrineBeta/`.
- **Compiling:** push to `shrine-r33-build`. `.github/workflows/shrine-build.yml` restores, builds and copies
  `ShrineNomad.dll` into `ShrineBeta/`, refreshes `SHA256SUMS.json`, and commits them back with
  `[skip ci]` (also `EditableSource/build.log`). Pull afterwards to get the DLL. Artifacts are NOT used: the
  account's Actions artifact storage quota is full.
  - Check a run: `gh api "repos/kieran31415-rgb/yujisouldismantlenomad/actions/runs?branch=shrine-r33-build" --jq '.workflow_runs[0]|[.status,.conclusion]'`
  - On failure: `gh api repos/kieran31415-rgb/yujisouldismantlenomad/actions/jobs/<job id>/logs | grep error`
  - Push from a shallow clone with `git -c push.negotiate=true push`.
  - The sessions could not create new GitHub repos (403); only existing ones are pushable.
- Locally there is no .NET SDK and package installs are blocked, so CI is the only compiler.
- `tools/` (repo root) holds the pre-push checkers used so far; run them before pushing:
  - `tools/cscheck.py <files>`: brace/paren/string balance (ignore its "possible missing ;" noise).
  - `tools/refcheck.py EditableSource/src`: every `OurClass.Member` reference exists.
  - `tools/aritycheck.py EditableSource/src | grep <MethodName>`: argument counts for our methods.
  - `tools/netmeta.py <dll> <TypeName>` / `--find <member>`: dumps real ThunderRoad/Unity API signatures from
    the reference DLLs. **Verify every new game API this way before using it.**
- Deliver to the user as two zips: `SHRINE_Beta_R##_COMPILED.zip` (just `ShrineBeta/`) and
  `SHRINE_Beta_R##_EDITABLE_SOURCE.zip` (`EditableSource/` + `ShrineBeta/`). Bump `ModVersion` each release.

## 2. The user

- Wants brief replies. Sends long feature lists; implement all of them, then compile.
- Tests on Quest (performance matters: no hundreds of rigidbodies, no per-frame heavy allocations).
- Sends game logs (`Player.log`-style). **Read them**: they decide input mappings and bugs (see 6).
- Says "trigger" loosely: for Karate (grip held, trigger released) "let go of trigger" meant **let go of the grip**.
- Uses JJK references (Sukuna/Yuji). Make the attack look and behave like the reference, not something adjacent.
  The omnidirectional "Soul Dismantle" attempt in R36 "missed the mark" and was removed: don't bring it back
  unless asked.
- Don't put copyrighted manga images in the mod; hand signs are poses (see 5).

## 3. Code map (namespace ShrineNomad unless noted; Cleave files are namespace CleaveNomad)

- BOOK options (all `public static` fields with `[ModOption]` attributes; values saved by option NAME):
  - `Shared/ShrineFingerSettings.cs`: **The Fallen's Incarnation** (Finger Count, Stat Increase, Mark Visibility,
    Dismantle/Cleave/Furnace Needs The Fallen, Enable Incarnation Ritual, Unlimited Incarnation).
  - `Shared/ShrineAttackSettings.cs`: **Shrine**, damage mode per attack (Regular / Skin Deep Only / One Shot) via
    `enum ShrineAttack`; `ShrineTechniqueDamage.Hit(..., attack)` applies it.
  - `Shared/ShrineAppearanceSettings.cs`: **Shrine's Appearance** (Combined Shrine, Yuji Visuals, Scissor
    Spiderweb, Karate Hand Sign = ON by default).
  - `Dismantle/Combat/ShrineDismantleVisibility.cs`: **Visuals** (Visual Style Simple/Impact/High VFX, default
    High VFX; Big Cleave Effect; Hand Shockwave; Dismantle Speed % default 150; Show Dismantle Slashes; Surface
    Cuts; Slash Colour). Cleave Scissor Preview is no longer an option (comes with Yuji Visuals).
  - `Shared/ShrineFurnaceSettings.cs`: **Furnace Functionality** (Simplistic Furnace ON; Without Conditions
    Yes/No, default Yes).
  - `Shared/ShrineOutputSettings.cs`: **CE Reinforcement & Output** (CE master 0-100 scales every body boost,
    six stat sliders 0-100, Double Jumps, RCT, Perception, CT, Amplified Spell Output).
  - Binding Vow, Barrier Settings, Restoration, Voice Lines: older categories, reordered.
  - Category order numbers must match wherever a category is declared. Renaming an option resets its saved value
    (done on purpose once: "Visual Intensity" became "Visual Style" so High VFX became everyone's default).
- `Shared/ShrineRuntime.cs`: `IsActive` (The Fallen) and `DismantleOn/CleaveOn/FurnaceOn` (technique usable =
  Fallen on OR its "Needs The Fallen" off). Use these, not `IsActive`, for technique gates.
- `Shared/ShrineAbilityGate.cs`: per-frame ThunderScript; grants wheel skills, stat layer, markings, Combined
  Shrine swap tick, VFX driver. `RemoveSkill` only removes entries that are present (removing can unload a hand).
- `Dismantle/Combat/ShrineDismantleSpell.cs`: all Dismantle input (barrage, strong flick, grip cut, Karate, hand
  sign, claw sign). `ShrineDismantleProjectile.cs` flight/hits. `ShrineHandSignSlash.cs` the big
  level slash. `ShrineClawVolley.cs` claw volley + wheel lock.
  `ShrineDismantleHandPose.cs` finger poses.
- `Cleave/Combat/CleaveSpell.cs`, `Cleave/Effects/*`: Cleave, slash flashes, scissor preview, Yuji scissor cut.
- `Shared/ShrineSpiderweb.cs`: Spiderweb (Cleave trigger held on the floor) incl. the scissor variant.
- `Shared/ShrineFurnaceSpell.cs`, `ShrineFurnaceVisuals.cs`, `ShrineFlameArrow.cs`, `ShrineFurnaceArrow.cs`.
- `Shared/ShrineTechniqueDamage.cs`: damage pipeline and `ShrineTechniqueCutQueue` (Zandatsu cut queue).
- `Shared/ShrineVfx.cs`: Visual Style system. One driver draws every effect in two dynamic meshes; recipes
  (OnStrong via CleaveHitBus, WeakHit, Launch, Flight, SurfaceCut, Sign*, Web*, Fire*, Swap, DiceLattice).
  `Shared/ShrineInk.cs`: ink stroke/scissor glyph helpers.
- `Shared/ShrineInputGuard.cs`: telekinesis off with our spells, spell-wheel latch, claw wheel intercept.
- `Shared/ShrinePermanentIncarnation.cs`: the finger soul transfer (Unlimited Incarnation via `Locked`).

## 4. Features as the user specified them (keep these)

- **Hand sign (big Dismantle):** Karate (grip held, trigger released), hand still (~7cm body-relative drift
  allowed) for 0.5s forms it; it keeps charging while held up to 2.5s. Width 0.5s=7.5m, 1s=25m, 2.5s=100m
  (and 50% thicker). Rumble climbs to 100% at 2.5s. The completion VFX plays ONLY at 2.5s. It launches ONLY when
  the grip is released (no chop release, no auto release). Level, can't be tilted, widens in flight, passes
  through walls, 2000 damage (CT Output applies), damage mode "Hand Sign Dismantle". No circles round the hand.
- **Claw sign (held-up weak dismantle):** Dismantle, palm facing UP, trigger press forms the sign; it stays after
  the trigger is released. The spell-wheel button (controller **alternateUsePressed**) fires 3 Weak Dismantles at
  the gaze, no cooldown. That hand's spell wheel is disabled while held (`SpellCaster.DisableSpellWheel`).
  Ends on palm twisted down (dot < -0.35) or a second trigger press.
- Cube execution was removed in R38 at the user's request.
- **Spiderweb:** hold 0.5s, then a 0.32s cut phase, then activation (debris, scars, slow motion). Regular: white
  lines turn black from the centre. Scissor/Yuji: dashed lines are marked during the hold, then thin scissors
  (same line weight as the enemy scissors: blade .0055m) cut along them; activation when they finish.
- **Combined Shrine:** Cleave + Dismantle as one wheel entry ("Shrine"); double-tap grip swaps (loads a cloned
  `SpellCastData`). Furnace separate.
- **Yuji Visuals:** Cleave scissor preview + scissor-cut flash on landing; scissor spiderweb.
- **Visual Style:** Impact = impact frames, rings, dust, thump sound, rumble; landed Cleave flash 2x life and 80%
  longer; Dismantle body cuts 80% longer life. High VFX = Impact + sparks, blood mist, fracture cuts,
  after-images, denser domain, etc. Big Cleave Effect: Cleave 2x life, 2x length, 2x thickness (stacks).
  Hand Shockwave off removes the High VFX flash/ring at the hand on launches.
- **Furnace:** Simplistic = trigger tap lights the ready fire on that hand (not on equip); other hand grips it,
  pulls back, releases. Without Conditions (default Yes) skips Cleave/Dismantle marks and the attacker limit.
  The launched arrow is a slender needle lance (`ShrineFlameArrow.Build(..., flight:true)`).
- **Damage modes:** Skin Deep never kills (floors at 1 HP) and never cuts anything off; One Shot always lethal.
- Dismantle projectile speed = original x `DismantleSpeed`% (default 150).

- **Sukuna's True Form (R38, `Shared/ShrineTrueForm.cs`):** option in The Fallen's Incarnation; only while The Fallen
  is on AND Finger Count is 20 (`ShrineTrueForm.Wanted`). Built at runtime on the player's own body, no costume:
  lower arms = every SkinnedMeshRenderer's arm triangles (vertices >=50% weighted to the upper-arm subtree,
  re-weighted to arm bones only) cloned onto duplicate bones that copy the real arm bones' world pose each
  LateUpdate (order 31000) shifted 0.16 model-m down / 0.03 in, scaled by `emerge` (0.7s). Clones join the source's
  LODGroup level and copy its property blocks every 0.1s (that's how the skin ink/bands appear on them).
  Stomach mouth + face growth/eyes/eyelid are real model geometry (Assets/TrueForm/*.mesh: "SHTF",v1,count,
  indices, then x,y,h,nx,ny,nz,u,v floats; x=lateral(right), y=height, both relative to the model eye centre in
  model metres, h=height above the model's own blurred skin field). At runtime h is added to the player's own
  skin field (same blur), placed in the skin mesh's bind-pose frame (eye centre + axes snapped from centerEyes,
  scale = morphology.eyesHeight/1.753), skinned with the nearest skin vertex's weights. A belly hole (ellipse
  0.12x0.065 at -0.595, after red-green subdividing the area to ~6mm triangles, all attributes/blend shapes
  carried) is cut in every renderer through the torso bone (new mesh swapped in,
  `ShrineTrueForm.Unwrap` keeps the markings from reading it as a wardrobe change). Markings swap to
  `arms_single_thick_trueform.png` / `face_no_forehead_trueform.png` / `front_no_stomach_trueform.png`.
  Lip patch texture skin is normalised to grey 0.55; runtime tint = body skin median / 0.55. The left extra eye
  is `Shared/ShrineExtraEye.cs`: the player's own left CreatureEye geometry (skinned tris >=35% on eye-part bones,
  other bones remapped rigidly to the offset head space; plus MeshRenderers under eye bones) copied onto bones
  under a head-child offset (x0.72, 22deg roll, 21mm down, 7mm out, cheek lift). Shown whenever True Form + 20
  fingers; lids slerp to `curves.TimeToQuaternion(1)` (closed) while The Fallen is off. Extraction scripts are not in the repo; the
  model was `sukuna_no_wheel_no_weapons.glb`. Untested in game: check `[SHRINE TrueForm] built:` log line.

- **BOOK menu (R38 layout, user-specified order):** The Fallen (0) / Incarnation (1) / Shrine Appearance (2) /
  Visuals (3) / CE Reinforcement & Output (4) / Barrier Settings (5) / Sandbox (6: Finger Count, Furnace options, then
  the six damage modes) / Voice Lines (7). Removed options keep their fields as fixed defaults (Movement..Jump, RCT,
  Perception=CE Reinforcement, Dismantle Speed 150, Karate Hand Sign, Scissor Spiderweb, Restoration always on).
  Three "Needs The Fallen" became one "Shrine Without The Fallen". `Shared/ShrineMenuStyle.cs` restyles only our
  page via `UIModsMenu.OnModMenuOpened` + reflection (no UnityEngine.UI/TMP references): RawImage background
  (Assets/UI/menu_background.jpg, darkened + vignette), large panels -> 20% black, all text blood red.

- **R38 test-2 fixes:** True Form rebuilt every second (VFX renderer skipped by Build but counted by Stale) -> one
  `Usable()` rule; hole tessellation only splits triangles the ellipse edge crosses; stomach lip patch outer ring
  (r>=0.6) is a second submesh drawn with the torso's OWN skin material + texture coords sampled from the body
  (SurfaceGrid now stores UVs) so the mouth is moulded in. Extra eyes rewritten (`ShrineExtraEye.cs`): both sides,
  BOOK > The Fallen > Sukuna's Eyes, always shown, procedural lids (sphere shells, head skin material, cheek UVs by
  4-nearest IDW) + Sprites/Default crease line; lids open with The Fallen; right one hidden in True Form.
  Markings: ShrineSkinInk steps aside (clears its blocks) when a renderer's mesh is replaced by a garment and
  rebinds instantly when the skin mesh returns; garment swaps no longer count as stale. New
  `front_sukuna_v0838.png` (abdomen strokes to the waist, Front include down to z 1.05, also on Legs) and
  `side_deltoid_circle_v0838.png` projected along the deltoid normal (centre (+-.30,.04,1.632), normal (+-.70,0,.71)).
  Menu: `ShrineMenuStyle` animation (1s normal, black circle, art rises, labels slide via TMP margin), JJK font via
  TMP_FontAsset.CreateFontAsset(path,...) by reflection (TMP 3.2.0-pre.9 per SDK), colour held every frame.
  Combined Shrine uses Icons/SHRINE_Combined_*.png.

- **R38 test-3:** extra eyes REMOVED at the user's request (ShrineExtraEye deleted). Mouth: no model skin at all;
  hole = model lip line (0.097x0.036); body skin within 1.75 radii subdivided and displaced (roll in 13mm at the
  edge, 4.2mm lip ridge) with local normals; only the model's mouth interior (h<-2mm), teeth and tongue are used,
  depth x0.4 clamped to 5.5cm and deep parts drawn 30% toward the middle (the tongue had come out of the back).
  Lower arms: empty per-material blocks are no longer copied (they hid the renderer-wide skin tint -> lighter arms);
  probe usage copied. Stomach marks: `front_sukuna_v0839.png` brush strokes flicked up/out at the top, straight
  down, tapering (user reference).

- **R38 test-4:** teeth/tongue exported RIGID (h relative to the model skin at the mouth centre) and placed with
  one depth (grid at mouth centre), x/y/h x0.88; all stomach h<0 x0.5. Cavity = lip-patch tris with h<-2mm inside
  ellipse .13x.06. Sculpted-skin normals slerped by displacement (no ring). Stomach marks `front_sukuna_v0840.png`
  (65% long, 80% wide); True Form texture = chest marks only. Menu circle inside a RectMask2D clip frame.
  (A 7ft True Form via Creature.SetHeight was tried and REMOVED in test 5: it wrecked the VR avatar.)
- **R38 test-5:** lower-hand casting (`ShrineTrueForm.LowerHandCasting`): upper hand grabbing + spell equipped ->
  caster.magicSource moved to a proxy on the lower hand copy, ClearDisallowCasting each frame, trigger -> Fire/FireAxis;
  restored on release/teardown. Menu: circle behind the labels (clip frame first sibling, art second), labels switch
  to red/JJK font as the circle edge passes their position, art rises after the circle fills the page.

- **R38 test-6:** height re-added the way the game's own `ConsoleCommands.SetPlayerHeight` does it (IL read with
  tools/ilcalls.py): ReleaseCreature, calibration.height=h, SetHeight(h), SetCreature(c,false),
  SetHeightOffset(heightOffset+(h-old)); undone the same way. Sukuna hair: `ShrineTrueForm.AddHair` builds swept
  blades + a hair-textured cap on the head mesh's scalp (hairline 7cm above eyes front / 6cm below back), texture
  Assets/TrueForm/hair_sukuna.png, cloned skin shader; player hair renderers hidden. Closed domain shell:
  `Enclosure()` raycasts walls (shrinks radius) and the highest floor up to knee height (flat underside).

## 5. Hand poses (poser can only CURL fingers 0..1, not spread them)

- Claw sign: thumb 0, index 0, middle 0 (index and middle fully extended), ring .24, little .34.
- Big hand sign: thumb .34, index 0, middle 0, ring .30, little .46 (blended in over the 0.5s formation).
- The user's descriptions include splay/V-gaps that the poser cannot do; say so rather than pretending.

## 6. Lessons from the logs (do not regress)

- **"cast" (`controlHand.castPressed`) fires on the TRIGGER in this user's bindings.** The wheel button is
  `alternateUsePressed`. R36 read castPressed and every trigger press fired a volley and ended the sign.
- The claw originally required the trigger held; with the trigger down the wheel button did nothing.
- **Cut queue:** corpses kept only their latest waiting cut (replaced) and loose pieces a single waiting cut,
  spaced 0.2-0.25s, so spammed slashes landed about 1 in 5. Now FIFO queues (128), 0.05s spacing. Don't
  reintroduce replacement or long spacing. Living enemies still only get sliced on the killing hit (by design).
- Two "mod conflict" logs from other players simply had no SHRINE in the loaded-mods list: the folder was not at
  `Mods/ShrineBeta/manifest.json` (usually nested after unzipping). Check the "Loaded mod folder" lines first.
- Log lines are prefixed `[SHRINE]`; the version line is "SHRINE Beta x.y.z loaded".

## 7. Gotchas

- `using System` + `using UnityEngine` makes `Random` and `Object` ambiguous: write `UnityEngine.Random` /
  `UnityEngine.Object`.
- Effects that use `ShrineDomainShared.MakeMaterial` can have their material destroyed when the domain ends:
  always `if(!mat) mat=MakeMaterial(...)` before drawing.
- `Graphics.DrawMesh` uses the mesh at render time: never reuse one Mesh for two different draws in a frame.
- Hit visuals: Cleave hits have `visualLengthMultiplier <= 1.01`; Dismantle hits are larger. `ShrineVfx.OnStrong`
  de-duplicates double announcements of the same creature within 0.06s.
- Quest physics LOD sleeps distant ragdolls: test creature colliders directly (as `ShrineCollisionResolver`
  and `ShrineHandSignSlash` do), not only Physics queries.
- Time: game logic uses `ShrineFocusTime.Now/Delta` (handles Hyperfocus compensation).
- Sounds must be 44.1kHz 16-bit mono PCM WAV (`ShrineSoundBank`). Added: `impact-thump.wav`, `slash-heavy-low.wav`.

## 8. Open items

- R38 test 1 (log Y4ZMKH): URP/Lit drew magenta on Quest -> pieces now clone the skin material; arm rig is not
  parented under the ragdoll arm bone (only 2 bones found, stumps) -> arm bones also matched by ragdoll parts and
  names; mouth was at the belt -> now 37% hips->neck, k=1.633*span; VFX renderers skipped.
- True Form (R38) is otherwise untested in game: placement/scale of the mouth and face growth, the lit shader it found
  (log "lit shader:"), skin tone match, first-person hiding (copies layer + shadowCastingMode of the skin).

- The user's message "the hand sign that forms while you're charging this," was cut off and never clarified.
- Unlimited Incarnation (second soul transfer after one completes) is untested in game.
- If `alternateUsePressed` is not the user's wheel button, the claw falls back to firing when the wheel appears;
  confirm with a log.
