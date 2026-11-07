from pathlib import Path
import hashlib
p=Path("Shrine/src/src/Dismantle/Combat/ShrineDismantleSpell.cs")
s=p.read_text()
# v0.8.26 retains the Strong Dismantle source from v0.8.23.
assert hashlib.sha256(s.encode()).hexdigest()=="25e4f168cd2bc2504ca7b43fdb3084c5d32cc9233cf0fd7504b47dd001e884c4", "Unexpected Strong Dismantle source; abort."
def replace(a,b):
    global s
    assert s.count(a)==1,(a,s.count(a))
    s=s.replace(a,b,1)
replace("private ShrineMotion motion = new ShrineMotion();",
        "private ShrineMotion motion = new ShrineMotion();\n        private ShrineMotion worldMotion = new ShrineMotion();")
replace("private const float StrongSwingSpeed = 0.90f;", "private const float StrongSwingSpeed = 1.55f;")
replace("private const float StrongSwingTravel = 0.085f;", "private const float StrongSwingTravel = 0.13f;")
replace("private const int StrongSwingFrames = 2;", "private const int StrongSwingFrames = 3;")
replace("motion.Reset();\n            if (pose) pose.Release();",
        "motion.Reset();\n            worldMotion.Reset();\n            if (pose) pose.Release();")
replace("motion.Reset();lastTickTime=0f;", "motion.Reset();worldMotion.Reset();lastTickTime=0f;")
replace("""            Vector3 tip=hand.playerHand.transform.position+point.normalized*0.13f;
            float dt=lastTickTime<=0f ? 0f : now-lastTickTime;
            lastTickTime=now;
            motion.Step(tip,dt);
            // Preview updates while aiming slowly, then freezes on a *real*
            // sustained swing. That keeps the announced cut plane stable.
            bool swingSpeed=motion.Velocity.magnitude >= StrongSwingSpeed ||
                (motion.InstantaneousSpeed >= 1.50f && motion.Velocity.magnitude >= 0.55f);""",
"""            // Only physical tracked-hand translation counts, not aimed-point
            // rotation, headset drift, or character locomotion.
            Vector3 handPosition=hand.playerHand.transform.position;
            Transform reference=Camera.main ? Camera.main.transform :
                (Player.local != null && Player.local.creature ?
                    Player.local.creature.transform : null);
            if (!reference)
            {
                motion.Reset();
                worldMotion.Reset();
                fastFrames=0;
                frozenCut=default(CleaveHitInfo);
                return;
            }
            Quaternion inverseYaw=Quaternion.Inverse(
                Quaternion.Euler(0f,reference.eulerAngles.y,0f));
            Vector3 relativeHand=inverseYaw*(handPosition-reference.position);
            float dt=lastTickTime<=0f ? 0f : now-lastTickTime;
            lastTickTime=now;
            motion.Step(relativeHand,dt);
            worldMotion.Step(handPosition,dt);
            Vector3 relVelocity=motion.Velocity;
            Vector3 handVelocity=worldMotion.Velocity;
            float relativeSpeed=relVelocity.magnitude;
            float physicalSpeed=handVelocity.magnitude;
            // Both body-relative and physical hand motion must be coherent.
            bool coherentHandSwing=physicalSpeed>=1.15f &&
                relativeSpeed>=StrongSwingSpeed &&
                Vector3.Dot(relVelocity.normalized,handVelocity.normalized)>=0.50f;
            bool fastHandSwing=physicalSpeed>=1.65f &&
                motion.InstantaneousSpeed>=2.20f &&
                relativeSpeed>=1.20f &&
                Vector3.Dot(relVelocity.normalized,handVelocity.normalized)>=0.50f;
            bool swingSpeed=coherentHandSwing || fastHandSwing;""")
replace("fastStartTip=tip;","fastStartTip=relativeHand;")
replace("else if (fastFrames > 0 && motion.Velocity.magnitude >= 0.40f)",
"""else if (fastFrames > 0 && relativeSpeed >= 0.90f &&
                     physicalSpeed >= 0.75f &&
                     Vector3.Dot(relVelocity.normalized,handVelocity.normalized) >= 0.45f)""")
replace("Vector3.Distance(tip,fastStartTip)>=StrongSwingTravel",
        "Vector3.Distance(relativeHand,fastStartTip)>=StrongSwingTravel")
p.write_text(s)
print("Updated v0.8.27 Strong Dismantle hand-relative detector",hashlib.sha256(s.encode()).hexdigest())
