from pathlib import Path
import json, sys

def swap(s,old,new):
    assert s.count(old)==1, ("replacement count",s.count(old),old[:100])
    return s.replace(old,new)

def source():
    p=Path("Shrine/src/src/Cleave/Combat/CleaveSpell.cs")
    s=p.read_text()
    s=swap(s,"""        public float doubleTapWindow = 0.30f;
        public float inwardSwingMinSpeed = 1.0f;
        public float inwardSwingMinComponent = 0.75f;""","""        public float doubleTapWindow = 0.25f;
        public float weakHoldSeconds = 0.12f;""")
    s=swap(s,"per double-tap or inward stroke","per valid double-tap")
    s=swap(s,"""        private bool triggerPreviouslyHeld;
        private float lastTriggerPress = -100f;
        private bool strongTapRequested;
        private bool suppressWeakUntilRelease;
        private float pendingInwardSwingUntil = -100f;""","""        private bool triggerPreviouslyHeld;
        private float triggerPressedAt = -100f;
        private float lastTapReleasedAt = -100f;
        private bool secondTapOfPair;
        private bool strongTapRequested;
        private float strongRequestUntil = -100f;
        private bool suppressWeakUntilRelease;""")
    s=swap(s,"""                triggerPreviouslyHeld = false;
                lastTriggerPress = -100f;
                pendingInwardSwingUntil = -100f;
                strongTapRequested = false;
                suppressWeakUntilRelease = false;""","""                ResetTriggerGesture();""")
    a=s.index("                            // A contact-edge swing is Strong ONLY if the")
    b=s.index("                            // Call only on the successful attachment edge,",a)
    s=s[:a]+s[b:]
    old="""            // Detect discrete presses, never analogue pressure strength.
            bool triggerHeld = pressure >= activationThreshold;
            bool triggerEdge = triggerHeld && !triggerPreviouslyHeld;
            if (triggerEdge)
            {
                strongTapRequested = Time.time - lastTriggerPress <=
                    Mathf.Clamp(doubleTapWindow, 0.18f, 0.45f);
                lastTriggerPress = Time.time;
            }
            if (!triggerHeld)
            {
                strongTapRequested = false;
                suppressWeakUntilRelease = false;
                pendingInwardSwingUntil = -100f;
            }
            triggerPreviouslyHeld = triggerHeld;"""
    new="""            // A tap is inert. The first short press arms a double-tap;
            // a genuine hold starts Weak, and never arms Strong on release.
            bool triggerHeld = pressure >= activationThreshold;
            bool triggerEdge = triggerHeld && !triggerPreviouslyHeld;
            float minimumHold = Mathf.Clamp(weakHoldSeconds, 0.08f, 0.25f);
            if (triggerEdge)
            {
                secondTapOfPair = Time.time - lastTapReleasedAt <=
                    Mathf.Clamp(doubleTapWindow, 0.18f, 0.45f);
                strongTapRequested = secondTapOfPair;
                strongRequestUntil = secondTapOfPair ? Time.time + 0.25f : -100f;
                triggerPressedAt = Time.time;
                lastTapReleasedAt = -100f;
            }
            if (!triggerHeld)
            {
                if (triggerPreviouslyHeld)
                {
                    bool quickTap = Time.time - triggerPressedAt < minimumHold;
                    lastTapReleasedAt = quickTap && !secondTapOfPair
                        ? Time.time : -100f;
                }
                strongTapRequested = false;
                strongRequestUntil = -100f;
                secondTapOfPair = false;
                suppressWeakUntilRelease = false;
            }
            // Prevent queued Strong attacks long after the second press.
            if (Time.time > strongRequestUntil) strongTapRequested = false;
            triggerPreviouslyHeld = triggerHeld;"""
    s=swap(s,old,new)
    s=swap(s,"""            // Weak Cleave MUST start on the first real attached trigger frame.
            // A subsequent fast second tap may still request Strong Cleave,
            // but its recognition window never delays the FIRST weak hit.
            bool strongGesture = triggerHeld &&
                (strongTapRequested || Time.time <= pendingInwardSwingUntil) &&
                !suppressWeakUntilRelease;
            bool minorEnabled = triggerHeld &&
                !strongGesture && !suppressWeakUntilRelease;""","""            // Weak requires a hold; the second double-tap press is Strong-only.
            bool strongGesture = triggerHeld && strongTapRequested &&
                !suppressWeakUntilRelease;
            bool minorEnabled = triggerHeld && !secondTapOfPair &&
                Time.time - triggerPressedAt >= minimumHold &&
                !suppressWeakUntilRelease;""")
    s=swap(s,"""            strongTapRequested = false;
            pendingInwardSwingUntil = -100f;
            suppressWeakUntilRelease = true;""","""            strongTapRequested = false;
            strongRequestUntil = -100f;
            suppressWeakUntilRelease = true;""")
    s=swap(s,"""            triggerPreviouslyHeld = false;
            lastTriggerPress = -100f;
            strongTapRequested = false;
            suppressWeakUntilRelease = false;
            pendingInwardSwingUntil = -100f;
            smoothedPalmVelocity = Vector3.zero;""","""            ResetTriggerGesture();
            smoothedPalmVelocity = Vector3.zero;""")
    s=swap(s,"""        private void ResetMinorHold()
        {""","""        private void ResetTriggerGesture()
        {
            triggerPreviouslyHeld = false;
            triggerPressedAt = -100f;
            lastTapReleasedAt = -100f;
            secondTapOfPair = false;
            strongTapRequested = false;
            strongRequestUntil = -100f;
            suppressWeakUntilRelease = false;
        }

        private void ResetMinorHold()
        {""")
    for old in ("pendingInwardSwingUntil","lastTriggerPress","inwardSwingMinSpeed","inwardSwingMinComponent"):
        assert old not in s,old
    assert "Time.time - triggerPressedAt >= minimumHold" in s
    assert "secondTapOfPair" in s
    assert "ZandatsuScript.TryCleave" in s
    p.write_text(s)
    print("Cleave v0.8.0 state machine patched")

def catalog():
    p=Path("build/Shrine/Spells/Spell_Cleave.json")
    j=json.loads(p.read_text())
    assert j["id"]=="CleaveNomad"
    j["wheelDisplayName"]="Cleave (Hold / Double Tap)"
    j["castDescription"]=("During The Fallen: hold trigger at least 0.12s for repeated Weak Cleave; "
                          "double-tap within 0.25s for one Strong Cleave; single taps do nothing.")
    for key in ("fullPressureThreshold","rearmPressureThreshold","minorPressureThreshold",
                "inwardSwingMinSpeed","inwardSwingMinComponent"):
        j.pop(key,None)
    j["activationThreshold"]=0.12
    j["weakHoldSeconds"]=0.12
    j["doubleTapWindow"]=0.25
    p.write_text(json.dumps(j,indent=2)+"\n")
    p=Path("build/Shrine/Items/Item_Spell_Cleave.json")
    j=json.loads(p.read_text())
    assert j["id"]=="SpellCleaveNomad"
    j["description"]="The Fallen ability: hold for Weak barrage; double-tap for Strong. Single tap: no attack."
    p.write_text(json.dumps(j,indent=2)+"\n")
    print("Cleave v0.8.0 catalog controls applied")

if __name__=="__main__":
    assert sys.argv[1] in ("source","catalog")
    source() if sys.argv[1]=="source" else catalog()
