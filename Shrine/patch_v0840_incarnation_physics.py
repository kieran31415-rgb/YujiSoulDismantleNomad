#!/usr/bin/env python3
"""v0.8.40 verified ThunderRoad 1.3.2 locomotion and healing integration.
Applied after all existing v0.8.39 source patches.
"""
from pathlib import Path
root=Path("Shrine/src/src")
def rep(path,a,b):
    p=root/path;s=p.read_text();n=s.count(a)
    assert n==1,(path,a[:100],n)
    p.write_text(s.replace(a,b,1))
stats="Shared/ShrineFallenStats.cs"
rep(stats,
"""        private const float MoveScale = 1.75f;
        private const float LiftForceScale = 200f;
        private const float StrikeScale = 7.5f;""",
"""        private static float MoveScale {get{return ShrineIncarnationProgress.Move;}}
        private static float LiftForceScale {get{return ShrineIncarnationProgress.Lift;}}
        private static float StrikeScale {get{return ShrineIncarnationProgress.Strike;}}""")
rep(stats,
"        private ShrineFallenPunchImpulse leftImpulse, rightImpulse;",
"""        private ShrineFallenPunchImpulse leftImpulse, rightImpulse;
        private ShrineIncarnationRecovery recovery;
        private ShrineIncarnationAirJumps airJumps;
        private int fingerSnapshot;
        private float liveJumpMultiplier;
        private FieldInfo liveJumpMultiplierField;
        private Player activePlayer;
        private object oldFallDamage, oldFallDamageScale;
        private System.Reflection.FieldInfo fallDamageField, fallDamageScaleField;""")
rep(stats,
"""            if (applied && creature == owner && creature.data == data)
            {
                EnsureLiveComponents(creature);
                return;
            }""",
"""            if (applied && creature == owner && creature.data == data &&
                fingerSnapshot==ShrineIncarnationProgress.Fingers)
            {
                EnsureLiveComponents(creature);
                return;
            }""")
rep(stats,
"            owner = creature;\n            data = creature.data;",
"""            owner = creature;
            data = creature.data;
            fingerSnapshot=ShrineIncarnationProgress.Fingers;""")
rep(stats,
"""                current.horizontalAirSpeed = liveAir * MoveScale;
                Debug.Log("[SHRINE] Scaled live Locomotion on Fallen activation.");""",
"""                current.horizontalAirSpeed = liveAir * MoveScale;
                // 1.3.2 SDK: native base jump is jumpGroundForce multiplied by
                // jumpForceMultiplier. Only scale the multiplier ONCE.
                // SDK 1.3.2 jumpForceMultiplier is a private field.
                liveJumpMultiplierField=current.GetType().GetField(
                    "jumpForceMultiplier",BindingFlags.Instance|
                    BindingFlags.NonPublic|BindingFlags.Public);
                if(liveJumpMultiplierField!=null &&
                    liveJumpMultiplierField.FieldType==typeof(float))
                {
                    liveJumpMultiplier=(float)liveJumpMultiplierField.GetValue(current);
                    liveJumpMultiplierField.SetValue(current,liveJumpMultiplier*
                        ShrineIncarnationProgress.Jump);
                }
                else Debug.LogWarning("[SHRINE] Private jump multiplier not found");
                Debug.Log("[SHRINE] Scaled native live locomotion and jumpForceMultiplier; "+
                    "jump strength x"+ShrineIncarnationProgress.Jump.ToString("F2"));""")
rep(stats,
"""            if (!leftImpulse && creature.handLeft)
            {
                leftImpulse = creature.handLeft.gameObject.AddComponent<ShrineFallenPunchImpulse>();
                leftImpulse.Bind(creature, creature.handLeft);
            }""",
"""            if (!leftImpulse && creature.handLeft)
            {
                leftImpulse = creature.handLeft.gameObject.AddComponent<ShrineFallenPunchImpulse>();
                leftImpulse.Bind(creature, creature.handLeft,
                    ShrineIncarnationProgress.Strike);
            }""")
rep(stats,
"""            if (!rightImpulse && creature.handRight)
            {
                rightImpulse = creature.handRight.gameObject.AddComponent<ShrineFallenPunchImpulse>();
                rightImpulse.Bind(creature, creature.handRight);
            }""",
"""            if (!rightImpulse && creature.handRight)
            {
                rightImpulse = creature.handRight.gameObject.AddComponent<ShrineFallenPunchImpulse>();
                rightImpulse.Bind(creature, creature.handRight,
                    ShrineIncarnationProgress.Strike);
            }
            if(!recovery)
            {
                recovery=creature.gameObject.AddComponent<ShrineIncarnationRecovery>();
                recovery.Bind(creature);
            }
            if(!airJumps)
            {
                airJumps=creature.gameObject.AddComponent<ShrineIncarnationAirJumps>();
                airJumps.Bind(creature);
            }
            EnableNoFallDamage();""")
rep(stats,
"        private void RestoreLive()\n        {",
"""        private void EnableNoFallDamage()
        {
            Player current=Player.local;
            if(!current)return;
            if(activePlayer==current)return;
            RestoreNoFallDamage();
            activePlayer=current;
            const BindingFlags flags=BindingFlags.Instance|
                BindingFlags.Public|BindingFlags.NonPublic;
            fallDamageField=typeof(Player).GetField("fallDamage",flags);
            fallDamageScaleField=typeof(Player).GetField("fallDamageScale",flags);
            if(fallDamageField!=null)
            {
                oldFallDamage=fallDamageField.GetValue(current);
                if(fallDamageField.FieldType==typeof(bool))
                    fallDamageField.SetValue(current,false);
            }
            if(fallDamageScaleField!=null)
            {
                oldFallDamageScale=fallDamageScaleField.GetValue(current);
                if(fallDamageScaleField.FieldType==typeof(float))
                    fallDamageScaleField.SetValue(current,0f);
            }
            Debug.Log("[SHRINE] Incarnation uses native Player fallDamage=false / scale=0");
        }
        private void RestoreNoFallDamage()
        {
            if(activePlayer)
            {
                try
                {
                    if(fallDamageField!=null && oldFallDamage!=null)
                        fallDamageField.SetValue(activePlayer,oldFallDamage);
                    if(fallDamageScaleField!=null && oldFallDamageScale!=null)
                        fallDamageScaleField.SetValue(activePlayer,oldFallDamageScale);
                }
                catch(Exception e)
                {Debug.LogWarning("[SHRINE] Restoring fall damage: "+e.Message);}
            }
            activePlayer=null;
            fallDamageField=null;fallDamageScaleField=null;
            oldFallDamage=null;oldFallDamageScale=null;
        }

        private void RestoreLive()
        {""")
rep(stats,
"""            leftImpulse = null;
            rightImpulse = null;
            if (liveLocomotion)""",
"""            leftImpulse = null;
            rightImpulse = null;
            if(recovery){recovery.Disable();UnityEngine.Object.Destroy(recovery);}
            if(airJumps){airJumps.Disable();UnityEngine.Object.Destroy(airJumps);}
            recovery=null;airJumps=null;
            RestoreNoFallDamage();
            if (liveLocomotion)""")
rep(stats,
"""                liveLocomotion.horizontalAirSpeed = liveAir;
            }
            liveLocomotion = null;""",
"""                liveLocomotion.horizontalAirSpeed = liveAir;
                if(liveJumpMultiplierField!=null)
                    liveJumpMultiplierField.SetValue(liveLocomotion,liveJumpMultiplier);
            }
            liveLocomotion = null;
            liveJumpMultiplierField=null;""")
rep(stats,
"""            Debug.Log("[SHRINE] Fallen x1.75 live movement, x200 lift, x7.5 punch knockback target");""",
"""            Debug.Log("[SHRINE] Fallen "+fingerSnapshot+
                "F: locomotion x"+MoveScale+", lifting force x"+LiftForceScale+
                ", native punch impulse x"+StrikeScale+
                ", jump force x"+ShrineIncarnationProgress.Jump+
                ", automatic regen "+(ShrineIncarnationProgress.HealthPerSecond*100f)+
                "%maxHP/s after "+ShrineIncarnationProgress.RegenDelay+"s");""")
rep(stats,
"""            Debug.Log("[SHRINE] Restored original player movement, force and attack settings");""",
"""            Debug.Log("[SHRINE] Restored movement, native jump, fall damage, "+
                "force, punch, regeneration and air-jump settings");""")
# punch collision impulse: use actual skill value, not a constant x7.5.
punch="Shared/ShrineFallenPunchImpulse.cs"
rep(punch,
"        private const float LaunchSpeed = 15f; // approximate 2m/s normal * 7.5",
"""        private float launchSpeed=15f; // ~2m/s baseline * finger-scaled punch""")
rep(punch,
"        internal void Bind(Creature creature, RagdollHand ragdollHand)\n",
"        internal void Bind(Creature creature, RagdollHand ragdollHand,\n            float strikeMultiplier)\n")
rep(punch,
"            player = creature;\n            hand = ragdollHand;",
"""            player = creature;
            hand = ragdollHand;
            launchSpeed=2f*Mathf.Clamp(strikeMultiplier,2f,7.5f);""")
rep(punch,
" * LaunchSpeed;",
" * launchSpeed;")
for filename in ("ShrineIncarnationProgress.cs","ShrineIncarnationRecovery.cs",
                 "ShrineIncarnationAirJumps.cs"):
    src=Path("Shrine/additions_v0840")/filename
    assert src.is_file(),src
    (root/"Shared"/filename).write_text(src.read_text())
print("SHRINE v0.8.40: native locomotion jumps and speed scaling, no fall damage, "+
      "native health regeneration, unlimited 0.3s air hops, punch impulse and state restoration")
