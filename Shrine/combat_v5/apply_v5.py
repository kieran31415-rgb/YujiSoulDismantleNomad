"""SHRINE combat v5 gesture update. Run after the v4 clean-source patch."""
from pathlib import Path
import sys
root=Path(sys.argv[1])
def rep(path,a,b):
 p=root/path
 s=p.read_text()
 n=s.count(a)
 expected=2 if a.startswith('                motion.Reset(); held=false; lastTickTime=0f;') else 1
 if n!=expected: raise RuntimeError(f"{path}: expected {expected} anchor matches, got {n}: {a[:80]!r}")
 p.write_text(s.replace(a,b))

c="Cleave/Combat/CleaveSpell.cs"
rep(c,'''        public float fullPressureThreshold = 0.98f;
        public float minorPressureThreshold = 0.05f;''','''        // The trigger is binary; squeeze depth never changes cut strength.
        public float activationThreshold = 0.12f;
        public float doubleTapWindow = 0.30f;
        public float inwardSwingMinSpeed = 1.0f;
        public float inwardSwingMinComponent = 0.75f;''')
rep(c,'''        // Require a near-complete release after Strong Cleave, matching
        // Minor Cleave's same-squeeze lockout.
        public float rearmPressureThreshold = 0.12f;''','''        // Only one Strong Cleave is attempted per double-tap or inward stroke.''')
rep(c,'''        private bool armed = true;''','''        private bool triggerPreviouslyHeld;
        private float lastTriggerPress = -100f;
        private float triggerPressAt = -100f;
        private bool strongTapRequested;
        private bool suppressWeakUntilRelease;
        private float pendingInwardSwingUntil = -100f;
        private Vector3 smoothedPalmVelocity;''')
rep(c,'''                hasPreviousPalm = false;
            }

            // Calibrate''','''                hasPreviousPalm = false;
                smoothedPalmVelocity = Vector3.zero;
                triggerPreviouslyHeld = false;
                lastTriggerPress = -100f;
                pendingInwardSwingUntil = -100f;
                strongTapRequested = false;
                suppressWeakUntilRelease = false;
            }

            // Calibrate''')
rep(c,'''            if (hasPreviousPalm && dt > 0.001f && dt < 0.15f)
                movement = Vector3.ClampMagnitude((palm - previousTrackedPalm) / dt, 5f);
            previousTrackedPalm = palm;''','''            if (hasPreviousPalm && dt > 0.001f && dt < 0.15f)
            {
                movement = Vector3.ClampMagnitude((palm - previousTrackedPalm) / dt, 5f);
                smoothedPalmVelocity = Vector3.Lerp(smoothedPalmVelocity,
                    movement, Mathf.Clamp01(dt * 15f));
            }
            else smoothedPalmVelocity = Vector3.zero;
            previousTrackedPalm = palm;''')
rep(c,'''                            contact = found;
                            hasContact = true;
                            // Call only on the successful attachment edge,''','''                            contact = found;
                            hasContact = true;
                            // A contact-edge swing is Strong ONLY if the
                            // controller really travelled INTO the NPC surface.
                            // Sideways repositioning cannot qualify.
                            if (hand.playerHand.controlHand.useAxis >= activationThreshold &&
                                movement.magnitude >= inwardSwingMinSpeed &&
                                smoothedPalmVelocity.magnitude >= inwardSwingMinSpeed * 0.80f &&
                                Vector3.Dot(movement, -found.outward.normalized) >=
                                    inwardSwingMinComponent &&
                                Vector3.Dot(smoothedPalmVelocity,
                                    -found.outward.normalized) >=
                                    inwardSwingMinComponent * 0.75f)
                                pendingInwardSwingUntil = Time.time + 0.18f;
                            // Call only on the successful attachment edge,''')
a='''            // v1.1: Minor Cleave is a distinct optional system; full-pressure
            // Zandatsu and its successful-release logic are untouched.
            minor.minorPressureThreshold = Mathf.Clamp(minorPressureThreshold, 0.02f, 0.50f);
            minor.strongPressureThreshold = fullPressureThreshold;
            minor.reenablePressure = rearmPressureThreshold;
            minor.slashIntervalSeconds = minorInterval;'''
b='''            // Detect discrete presses, never analogue pressure strength.
            bool triggerHeld = pressure >= activationThreshold;
            bool triggerEdge = triggerHeld && !triggerPreviouslyHeld;
            if (triggerEdge)
            {
                strongTapRequested = Time.time - lastTriggerPress <=
                    Mathf.Clamp(doubleTapWindow, 0.18f, 0.45f);
                lastTriggerPress = Time.time;
                triggerPressAt = Time.time;
            }
            if (!triggerHeld)
            {
                strongTapRequested = false;
                suppressWeakUntilRelease = false;
                pendingInwardSwingUntil = -100f;
            }
            triggerPreviouslyHeld = triggerHeld;
            minor.slashIntervalSeconds = minorInterval;'''
rep(c,a,b)
rep(c,'''            minor.ObservePressure(pressure);

            // Count only continuous light-trigger contact with the SAME''','''            // A first tap remains silent for the double-tap recognition
            // window; continuous-contact timing still starts immediately.
            bool isDoubleTapPending = triggerHeld &&
                Time.time - triggerPressAt < doubleTapWindow;
            bool strongGesture = triggerHeld &&
                (strongTapRequested || Time.time <= pendingInwardSwingUntil) &&
                !suppressWeakUntilRelease;
            bool minorEnabled = triggerHeld && !isDoubleTapPending &&
                !strongGesture && !suppressWeakUntilRelease;
            // CleaveMinor sees a virtual binary input: pressure no longer
            // selects attack strength, even when the controller is at 100%.
            minor.ObservePressure(minorEnabled ? 0.5f : 0f);

            // Count only continuous trigger contact with the SAME''')
rep(c,'''            // creature. Taking the hand away, deselecting the spell, changing
            // target, or squeezing Strong Cleave starts the clock again.
            // The contact itself is validated every frame, not just at 4Hz.''','''            // creature. The short double-tap detection window does not
            // postpone the half-second flurry timer.''')
rep(c,'''            bool holdingMinor = minor.IsHeld(pressure) && minorTarget &&
                !minorTarget.isKilled && minorTarget.gameObject.activeInHierarchy;
            if (!holdingMinor)''','''            bool holdingMinor = triggerHeld && !suppressWeakUntilRelease &&
                minorTarget && !minorTarget.isKilled &&
                minorTarget.gameObject.activeInHierarchy;
            if (!holdingMinor)''')
rep(c,'''            if (holdingMinor && minor.CanStrike(pressure))''','''            if (holdingMinor && minorEnabled && minor.CanStrike(0.5f))''')
a='''            if (pressure <= rearmPressureThreshold) armed = true;
            if (!armed || pressure < fullPressureThreshold ||
                Time.time < nextFullCut) return;
            if (!ShrineRuntime.CanStrong) return; // Strong requires five fingers

            // Pre-held trigger stays armed until it reaches a *real* attachment
            // or native grab. Do not consume it simply from proximity.'''
b='''            if (!strongGesture || Time.time < nextFullCut) return;
            if (!ShrineRuntime.CanStrong) return;

            // A double tap needs real contact. Inward-swing detection is
            // performed only at a newly captured NPC surface.'''
rep(c,a,b)
rep(c,'''            armed = false; // one real cut attempt per squeeze
            // This remains''','''            strongTapRequested = false;
            pendingInwardSwingUntil = -100f;
            suppressWeakUntilRelease = true;
            // This remains''')
rep(c,'''            armed = true;
            minor.Reset();''','''            triggerPreviouslyHeld = false;
            lastTriggerPress = -100f;
            triggerPressAt = -100f;
            strongTapRequested = false;
            suppressWeakUntilRelease = false;
            pendingInwardSwingUntil = -100f;
            smoothedPalmVelocity = Vector3.zero;
            minor.Reset();''')
# Correct a v4 limitation: if strong is triggered by the second press, do
# not reset target's contact clock at the recognition delay.
rep(c,'''            // Selection alone enables the magnetic grip; the trigger is reserved
        // for Strong Cleave. No charging pose or charge effects.''','''            // Selection enables magnetic grip; trigger enables Cleave.
        // Double tap or an inward swing selects Strong. No charge effects.''') if False else None

m="Cleave/Combat/CleaveMinor.cs"
rep(m,'''    /// Version 1.1: pressure-driven Minor Cleave.
    /// 5%-97.9% = repeated weak slashes (6 per second while held on a target).
    /// >=98% = one Strong Cleave request via the existing spell bridge.
    /// A full squeeze suppresses minor slashes until a genuine full release,
    /// preventing noisy hits after the user backs off the strong threshold.''','''    /// Binary trigger Minor Cleave; strength is gesture-selected by CleaveSpell.
    /// Runs at up to six native slashes per second on a valid attached target.
    /// The numeric input is internal enable/disable, not controller pressure.''')
# Dismantle: require net travel 10cm, smoothed 0.8m/s for three updates,
# remove strong detection based on a SINGLE instantaneous speed spike.
d="Dismantle/Combat/ShrineDismantleSpell.cs"
rep(d,'''        private const float StrongMinSpeed = 0.32f;
        private const float StrongMinTravel = 0.050f;''','''        private const float StrongMinSpeed = 0.80f;
        private const float StrongMinTravel = 0.10f;
        private int sustainedFastFrames;''')
rep(d,'''            motion.Reset(); held=false; lastFrame=-1; trackedHand=null;''','''            motion.Reset(); held=false; sustainedFastFrames=0;
            lastFrame=-1; trackedHand=null;''')
rep(d,'''                motion.Reset(); held=false; lastTickTime=0f;
                return;''','''                motion.Reset(); held=false; lastTickTime=0f;
                sustainedFastFrames=0;
                return;''')
rep(d,'''                trackedHand=hand; motion.Reset(); held=false; lastTickTime=0f;''','''                trackedHand=hand; motion.Reset(); held=false;
                lastTickTime=0f; sustainedFastFrames=0;''')
rep(d,'''                pressedSince=now; motion.Reset(); lastTickTime=0f;''','''                pressedSince=now; motion.Reset(); lastTickTime=0f;
                sustainedFastFrames=0;''')
rep(d,'''            bool fastStroke = motion.InstantaneousSpeed >= StrongMinSpeed ||
                              motion.Velocity.magnitude >= StrongMinSpeed;
            if (pose) pose.Request(hand, true, fastStroke);''','''            // A single controller-tracking spike cannot qualify for Strong.
            bool fastStroke = motion.Velocity.magnitude >= StrongMinSpeed;
            sustainedFastFrames = fastStroke ? sustainedFastFrames + 1 : 0;
            if (pose) pose.Request(hand, true, sustainedFastFrames >= 3);''')
rep(d,'''            bool heavy = ShrineRuntime.CanStrongDismantle &&
                motion.TryGetCutAxis(StrongMinSpeed,StrongMinTravel,out swingAxis);''','''            bool heavy = ShrineRuntime.CanStrongDismantle &&
                sustainedFastFrames >= 3 &&
                motion.TryGetCutAxis(StrongMinSpeed,StrongMinTravel,out swingAxis);''')
rep(d,'''                if (fastStroke) return;''','''                // Don't fire Weak halfway through a fast intentional swing.
                if (fastStroke || motion.InstantaneousSpeed >= 1.2f) return;''')
rep(d,'''            motion.Reset(); lastTickTime=0f;
        }
        public override void Unload()''','''            motion.Reset(); lastTickTime=0f;
            sustainedFastFrames=0;
        }
        public override void Unload()''')
rep(d,'''            trackedHand=null;motion.Reset();lastTickTime=0f;held=false;''','''            trackedHand=null;motion.Reset();lastTickTime=0f;held=false;
            sustainedFastFrames=0;''')
# The wheel quad currently shows the supplied icon mirror-reversed.
i="Dismantle/Effects/ShrineDismantleWheelIcon.cs"
rep(i,'''                new Vector2(0,0), new Vector2(1,0),
                new Vector2(1,1), new Vector2(0,1)''','''                new Vector2(1,0), new Vector2(0,0),
                new Vector2(0,1), new Vector2(1,1)''')
assert 'minorScatterRadius = 0.26f' in (root/c).read_text()
assert 'minorScatterDelay = 0.5f' in (root/c).read_text()
assert 'minorInterval = 1f / 6f' in (root/c).read_text()
assert 'StrongMinSpeed = 0.80f' in (root/d).read_text()
assert len(list(root.rglob("*.cs")))==23
print("v5 gesture controls, 26cm scatter, Dismantle 0.8m/s and UV mirror fix applied.")
