#!/usr/bin/env python3
"""Apply requested v0.8.86 power changes to the exact preserved v0.8.85 source."""
from pathlib import Path
from hashlib import sha256

root=Path("SHRINE_v0885_USER_SOURCE")
checks={
 "src/Shared/ShrineIncarnationProgress.cs":"c765081f362662cf3b07a61506401090361879f906fddf4451ae000e625ed240",
 "src/Shared/ShrineIncarnationAirJumps.cs":"9aee89040757331b88a6bc690a4459d73d19960671da694161e6245491b92ea4",
 "src/Shared/ShrineFallenPunchImpulse.cs":"009ac011dfa5f23452df89507133626786e498c0b92fe4fce4ab985c4dfe8167",
 "src/Shared/ShrinePhysicalContact.cs":"6da0a7c6530cb87289e343446cd397f136c46bcb1e18d7640b51cd6ff259573f",
 "src/Shared/ShrineFocusPlayer.cs":"eca9ba4ffbb12da9ba2329d731d691a7395b783b2175f3eeda992890ae5b2f4a",
}
for name,want in checks.items():
    got=sha256((root/name).read_bytes()).hexdigest()
    if got!=want:raise RuntimeError("Unexpected v0.8.85 source "+name+" "+got)
def change(name,old,new):
    path=root/name
    src=path.read_text()
    assert src.count(old)==1, (name,old[:90],src.count(old))
    path.write_text(src.replace(old,new))
p="src/Shared/ShrineIncarnationProgress.cs"
change(p,"internal static float Strike { get { return 2.5f*fingers; } }",
"""internal static float Strike { get { return 2.5f*fingers; } }
        // Retain speed-driven punch knockback; scale 1F -> 20F from x1 to x5.
        internal static float PunchKnockback { get { return Mathf.Lerp(1f,5f,T); } }""")
change(p,"""internal static float Jump { get { return 2f; } }
        internal static float JumpVelocity""",
"""internal static float Jump { get { return 5f; } } // Ground jump height
        internal static float HyperfocusJump { get { return 10f; } }
        internal static float AirHopHeightScale { get { return 2f; } }
        internal static float JumpVelocity""")
p="src/Shared/ShrinePhysicalContact.cs"
change(p,"internal static bool Apply(Creature player,CollisionInstance contact,float scale,float speed,float maxVelocity)",
"internal static bool Apply(Creature player,CollisionInstance contact,float scale,float speed,float maxVelocity,float knockbackMultiplier=1f)")
change(p,"float change=Mathf.Min(maxVelocity,Mathf.Sqrt(bonus)*(.75f+.16f*speed));",
"""// Multiply knockback ONLY, after the existing speed curve and cap.
            // Damage and kick impulses use their previous values.
            float change=Mathf.Min(maxVelocity,Mathf.Sqrt(bonus)*(.75f+.16f*speed))*
                Mathf.Clamp(knockbackMultiplier,1f,5f);""")
p="src/Shared/ShrineFallenPunchImpulse.cs"
change(p,"if(ShrinePhysicalContact.Apply(player,hit,scale,speed,15f))",
"""if(ShrinePhysicalContact.Apply(player,hit,scale,speed,15f,
                ShrineIncarnationProgress.PunchKnockback))""")
p="src/Shared/ShrineFocusPlayer.cs"
change(p,"        private void Update(){Refresh();}",
"""        // Use the exact native Hyperfocus skill state, even during entry ramp.
        internal static bool IsHyperfocusActive(Creature creature)
        {
            if(!creature || creature.mana==null)return false;
            SpellPowerSlowTime power=creature.mana.GetPowerSlowTime();
            return power!=null && power.hyperFocusSkill!=null &&
                power.hyperFocusSkill.IsActive;
        }
        private void Update(){Refresh();}""")
p="src/Shared/ShrineIncarnationAirJumps.cs"
change(p,"""            // Half the previous air-hop HEIGHT: velocity is multiplied by
            // sqrt(0.5), not 0.5 (height grows with velocity squared).
            float hopSpeed=5.0f*Mathf.Sqrt(ShrineIncarnationProgress.Jump*.5f);""",
"""            // 0.8.85 used 5*sqrt(2*.5)=5m/s for an air-hop.
            // Solve for twice that real peak under current gravity/drag.
            // This is independent of the new 5x/10x GROUND jump.
            float step=Time.fixedDeltaTime/Mathf.Max(.0001f,
                TimeManager.GetTimeStepMultiplier());
            float gravity=Physics.gravity.magnitude*Mathf.Max(.01f,
                current.customGravity!=0f?current.customGravity:1f);
            float drag=current.flyDrag;
            float oldPeak=ShrineJumpMath.Peak(5f,gravity,drag,step);
            float hopSpeed=oldPeak>.001f ? ShrineJumpMath.LaunchForHeight(
                oldPeak*ShrineIncarnationProgress.AirHopHeightScale,
                gravity,drag,step) : 5f*Mathf.Sqrt(2f);""")
change(p,"""            pendingUpwardSpeed=ShrineJumpMath.LaunchForHeight(
                normal*ShrineIncarnationProgress.Jump,gravity,drag,step);""",
"""            float targetHeight=ShrineFocusPlayer.IsHyperfocusActive(owner) ?
                ShrineIncarnationProgress.HyperfocusJump : ShrineIncarnationProgress.Jump;
            pendingUpwardSpeed=ShrineJumpMath.LaunchForHeight(
                normal*targetHeight,gravity,drag,step);""")
assert len(list((root/"src").rglob("*.cs")))==84
print("Applied 0.8.86: 5x punch knockback at 20F; 5x/10x ground jump; 2x air hop")
