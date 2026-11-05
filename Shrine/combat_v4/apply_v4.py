"""Apply SHRINE Combat v4 gameplay changes AFTER the v3 source cleanup.

This operates on readable C# in Shrine/src/src; it does not alter Zandatsu
and it fails if the expected clean baseline changed.
"""
from pathlib import Path
import shutil
import sys

root = Path(sys.argv[1])
if not (root / "Dismantle/Combat/ShrineDismantleSpell.cs").exists():
    raise SystemExit("Expected cleaned combat source tree")

def patch(relative, old, new):
    p = root / relative
    s = p.read_text()
    n = s.count(old)
    if n != 1:
        raise RuntimeError(f"{relative}: expected exactly one match, got {n}: {old[:100]!r}")
    p.write_text(s.replace(old, new))

patch("Cleave/Combat/CleaveSpell.cs",
      "public float minorInterval = 0.25f;",
      "public float minorInterval = 1f / 6f;")
patch("Cleave/Combat/CleaveSpell.cs",
      "// After one uninterrupted second of Light Cleave against an NPC,",
      "// After 0.5 uninterrupted seconds of Light Cleave against an NPC,")
patch("Cleave/Combat/CleaveSpell.cs",
      "public float minorScatterDelay = 1.0f;",
      "public float minorScatterDelay = 0.5f;")
patch("Cleave/Combat/CleaveMinor.cs",
      "5%-97.9% = repeated weak slashes (4 per second while held on a target).",
      "5%-97.9% = repeated weak slashes (6 per second while held on a target).")
patch("Cleave/Combat/CleaveMinor.cs",
      "public float slashIntervalSeconds = 0.25f;",
      "public float slashIntervalSeconds = 1f / 6f;")
patch("Cleave/Combat/CleaveMinor.cs",
      "bypasses the 4Hz rate limit.",
      "bypasses the six-per-second rate limit.")
patch("Cleave/Combat/CleaveMinor.cs",
      "Mathf.Clamp(slashIntervalSeconds, 0.18f, 0.75f)",
      "Mathf.Clamp(slashIntervalSeconds, 1f / 6f, 0.75f)")
patch("Cleave/Effects/CleaveSlashVisuals.cs",
      "                            MinorMinimumLength, MinorMaximumLength);",
      """                            MinorMinimumLength, MinorMaximumLength);
                // Dismantle reuses the same impact ribbon but is 50% longer.
                // Cleave always has a multiplier of one. This does not change
                // slash duration, collision reach, or native wound length.
                length *= Mathf.Clamp(hit.visualLengthMultiplier, 1f, 1.5f);""")
patch("Cleave/Effects/CleaveSlashVisuals.cs",
      "// after one second; regular Light Cleave stays as-is.",
      "// after 0.5 seconds; regular Light Cleave stays as-is.")
patch("Cleave/Combat/CleaveHitInfo.cs",
      "public bool scattered;",
      """public bool scattered;
        // Cosmetic-only: the Dismantle impact ribbon is 1.5x Cleave length.
        public float visualLengthMultiplier;""")
patch("Cleave/Combat/CleaveHitBus.cs",
      "scattered = scattered\n",
      "scattered = scattered,\n                visualLengthMultiplier = 1f\n")
patch("Dismantle/Combat/ShrineDismantleProjectile.cs",
      """if (!info.Valid) return;
            // Cleave's existing animated""",
      """if (!info.Valid) return;
            info.visualLengthMultiplier = 1.5f;
            // Cleave's existing animated""")
patch("Dismantle/Motion/ShrineMotion.cs",
      "private Vector3 smoothedVelocity;",
      """private Vector3 smoothedVelocity;
        private float instantaneousSpeed;""")
patch("Dismantle/Motion/ShrineMotion.cs",
      "public Vector3 Velocity { get { return smoothedVelocity; } }",
      """public Vector3 Velocity { get { return smoothedVelocity; } }
        public float InstantaneousSpeed { get { return instantaneousSpeed; } }""")
patch("Dismantle/Motion/ShrineMotion.cs",
      "smoothedVelocity = Vector3.zero;\n        }",
      "smoothedVelocity = Vector3.zero;\n            instantaneousSpeed = 0f;\n        }")
patch("Dismantle/Motion/ShrineMotion.cs",
      "smoothedVelocity = Vector3.zero;\n                totalTravel = 0f;",
      "smoothedVelocity = Vector3.zero;\n                instantaneousSpeed = 0f;\n                totalTravel = 0f;")
patch("Dismantle/Motion/ShrineMotion.cs",
      "totalTravel += displacement.magnitude;\n            smoothedVelocity",
      "totalTravel += displacement.magnitude;\n            instantaneousSpeed = displacement.magnitude / deltaTime;\n            smoothedVelocity")
patch("Dismantle/Combat/ShrineDismantleSpell.cs",
      """    /// <summary>ONE spell-wheel entry. Weak mode: partial trigger + two-finger
    /// display pose, minimal flick. Strong: firm trigger + open hand display,
    /// 10+ fingers and deliberate swing. Quest Touch does NOT supply true
    /// independent ring/pinky tracking; trigger selects a visual casting pose.</summary>""",
      """    /// <summary>ONE spell-wheel entry. The trigger only arms the spell;
    /// hand-motion SPEED (not pressure) selects a weak or strong slash.
    /// Gentle motion produces Weak even at 100% trigger; a fast full swing
    /// produces Strong. Quest Touch controllers do not have independent
    /// ring/pinky tracking; the visual pose follows movement classification.</summary>""")
patch("Dismantle/Combat/ShrineDismantleSpell.cs",
      """        private bool lastHeavy;
        private float nextWeakShot,nextStrongShot,lastTickTime,pressedSince;""",
      """        private const float WeakMinSpeed = 0.075f;
        private const float WeakMinTravel = 0.012f;
        private const float StrongMinSpeed = 0.32f;
        private const float StrongMinTravel = 0.050f;
        private float nextWeakShot,nextStrongShot,lastTickTime,pressedSince;""")
patch("Dismantle/Combat/ShrineDismantleSpell.cs",
      """            // Selecting Strong must NOT accidentally emit Weak during a trigger hold.
            bool heavy=trigger>=0.80f && ShrineRuntime.CanStrongDismantle;
            if (!held || heavy != lastHeavy)
            {
                pressedSince=now; motion.Reset(); lastTickTime=0f;
            }
            held=true; lastHeavy=heavy;
            if (pose) pose.Request(hand,true,heavy);
            // Actual fingertip travel, NOT where the hand is pointing.""",
      """            // Pressure is only the enable gate. Do NOT reset the trajectory
            // or change mode when the player squeezes harder.
            if (!held)
            {
                pressedSince=now; motion.Reset(); lastTickTime=0f;
            }
            held=true;
            // Actual fingertip travel, NOT where the hand is pointing.""")
patch("Dismantle/Combat/ShrineDismantleSpell.cs",
      """            motion.Step(tip,dt);
            if (now-pressedSince<0.035f) return;
            if (now<(heavy ? nextStrongShot : nextWeakShot)) return;
            Vector3 swingAxis;
            if (!motion.TryGetCutAxis(heavy ? 0.32f : 0.075f,
                                      heavy ? 0.050f : 0.012f,out swingAxis)) return;
            // Look direction carries the invisible slash out into the world.""",
      """            motion.Step(tip,dt);
            // A fast stroke needs more travel to qualify for Strong. Do not
            // emit Weak halfway through that same fast stroke merely because
            // the short Weak travel threshold was reached first.
            bool fastStroke = motion.InstantaneousSpeed >= StrongMinSpeed ||
                              motion.Velocity.magnitude >= StrongMinSpeed;
            if (pose) pose.Request(hand, true, fastStroke);
            if (now-pressedSince<0.035f) return;
            Vector3 swingAxis = Vector3.zero;
            bool heavy = ShrineRuntime.CanStrongDismantle &&
                motion.TryGetCutAxis(StrongMinSpeed,StrongMinTravel,out swingAxis);
            if (!heavy)
            {
                if (fastStroke) return;
                if (!motion.TryGetCutAxis(WeakMinSpeed,WeakMinTravel,
                                           out swingAxis)) return;
            }
            if (now<(heavy ? nextStrongShot : nextWeakShot)) return;
            // Look direction carries the invisible slash out into the world.""")

newIcon = Path("Shrine/combat_v4/ShrineDismantleWheelIcon.cs")
if not newIcon.is_file():
    raise RuntimeError("Dedicated Dismantle wheel overlay missing")
destination = root / "Dismantle/Effects/ShrineDismantleWheelIcon.cs"
destination.parent.mkdir(parents=True, exist_ok=True)
shutil.copy2(newIcon, destination)
sources = list(root.rglob("*.cs"))
assert len(sources) == 23, len(sources)
assert "trigger>=0.80f" not in (root / "Dismantle/Combat/ShrineDismantleSpell.cs").read_text()
print("SHRINE Combat v4 patch applied, 23 human-readable C# files")
