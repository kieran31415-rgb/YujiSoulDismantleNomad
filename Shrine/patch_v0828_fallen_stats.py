from pathlib import Path
p=Path("Shrine/src/src/Shared/ShrineAbilityGate.cs")
s=p.read_text()
def rep(a,b):
 global s
 assert s.count(a)==1,(a,s.count(a))
 s=s.replace(a,b,1)
rep("private ShrineFallenMarkings markings;","private ShrineFallenMarkings markings;\n        private ShrineFallenStats fallenStats;")
rep("if (markings != null) markings.Reset();\n            markings = new ShrineFallenMarkings();",
    "if (markings != null) markings.Reset();\n            if (fallenStats != null) fallenStats.Reset();\n            markings = new ShrineFallenMarkings();\n            fallenStats = new ShrineFallenStats();")
rep("                player = current;\n                ShrineRuntime.Reset();",
    "                if (fallenStats != null) fallenStats.Reset();\n                player = current;\n                ShrineRuntime.Reset();")
rep("            bool active = ShrineRuntime.IsActive;\n",
    """            bool active = ShrineRuntime.IsActive;
            // Never allow modifier failure to break spell-wheel or marking updates.
            try { if (fallenStats != null) fallenStats.SetActive(player, active); }
            catch (Exception exception)
            {
                Debug.LogWarning("[SHRINE] Fallen stats unavailable: " + exception.Message);
            }
""")
rep("            if (markings != null) markings.Reset();\n            markings = null;",
    "            if (fallenStats != null) fallenStats.Reset();\n            fallenStats = null;\n            if (markings != null) markings.Reset();\n            markings = null;")
p.write_text(s)
Path("Shrine/src/src/Shared/ShrineFallenStats.cs").write_text(r'''using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Standalone combat-test 20-finger Fallen power. Applied only while Fallen.
    /// BasSDK 1.3 player configuration force fields are the source of truth.
    /// Real lifting mass cannot be equated directly with raw force multipliers.
    /// </summary>
    internal sealed class ShrineFallenStats
    {
        private const float MoveScale = 1.75f;
        private const float LiftForceScale = 200f;
        private const float StrikeScale = 7.5f;
        private Creature owner;
        private CreatureData data;
        private bool applied;

        private float maxPos, maxRot, gripPos, gripRot, climbPos, climbRot;
        private Vector2 posSpring, rotSpring;
        private float forward, backward, strafe, runAdd, crouch, air;
        private readonly List<AttackEntry> attackEntries = new List<AttackEntry>();

        private struct AttackEntry
        {
            public CreatureData.PartData part;
            public DamagerData original;
        }

        // Shallow copies keep the engine's other DamagerData configuration
        // exactly intact. Clone tiers separately to avoid mutating global
        // Punch damager values used by NPCs or other mods.
        private static T ShallowCopy<T>(T source) where T : class
        {
            if (source == null) return null;
            MethodInfo memberwise = typeof(object).GetMethod(
                "MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
            return (T)memberwise.Invoke(source, null);
        }

        private static DamagerData BuildStrike(DamagerData source)
        {
            DamagerData result = ShallowCopy(source);
            if (result == null) return null;
            result.addForce = source.addForce * StrikeScale;
            if (source.tiers != null)
            {
                result.tiers = new DamagerData.Tier[source.tiers.Length];
                for (int i = 0; i < result.tiers.Length; i++)
                {
                    result.tiers[i] = ShallowCopy(source.tiers[i]);
                    if (result.tiers[i] != null)
                        result.tiers[i].damageMultiplier *= StrikeScale;
                }
            }
            return result;
        }

        internal void SetActive(Creature creature, bool active)
        {
            if (!creature || creature.data == null || !active)
            {
                Reset();
                return;
            }
            if (applied && creature == owner && creature.data == data) return;
            Reset();
            owner = creature;
            data = creature.data;

            maxPos = data.forceMaxPosition;
            maxRot = data.forceMaxRotation;
            gripPos = data.gripForceMaxPosition;
            gripRot = data.gripForceMaxRotation;
            climbPos = data.climbingForceMaxPosition;
            climbRot = data.climbingForceMaxRotation;
            posSpring = data.forcePositionSpringDamper;
            rotSpring = data.forceRotationSpringDamper;
            forward = data.locomotionForwardSpeed;
            backward = data.locomotionBackwardSpeed;
            strafe = data.locomotionStrafeSpeed;
            runAdd = data.locomotionRunSpeedAdd;
            crouch = data.locomotionCrouchSpeed;
            air = data.locomotionAirSpeed;

            // 20 fingers: up to 200x maximum applied force in lifting,
            // grabbing, climbing and torque. Scale spring position stiffness
            // too; do not scale damping as strongly because that can destabilize.
            data.forceMaxPosition = maxPos * LiftForceScale;
            data.forceMaxRotation = maxRot * LiftForceScale;
            data.gripForceMaxPosition = gripPos * LiftForceScale;
            data.gripForceMaxRotation = gripRot * LiftForceScale;
            data.climbingForceMaxPosition = climbPos * LiftForceScale;
            data.climbingForceMaxRotation = climbRot * LiftForceScale;
            data.forcePositionSpringDamper = new Vector2(posSpring.x * LiftForceScale, posSpring.y * 4f);
            data.forceRotationSpringDamper = new Vector2(rotSpring.x * LiftForceScale, rotSpring.y * 4f);

            data.locomotionForwardSpeed = forward * MoveScale;
            data.locomotionBackwardSpeed = backward * MoveScale;
            data.locomotionStrafeSpeed = strafe * MoveScale;
            data.locomotionRunSpeedAdd = runAdd * MoveScale;
            data.locomotionCrouchSpeed = crouch * MoveScale;
            data.locomotionAirSpeed = air * MoveScale;

            // Player-only punch descriptor, NOT the global Punch catalog.
            // The SDK player Ragdoll PartData points to a resolved attack
            // DamagerData. Runtime rebinding must be confirmed on Quest.
            if (data.ragdollData != null && data.ragdollData.parts != null)
            {
                foreach (CreatureData.PartData part in data.ragdollData.parts)
                {
                    if (part == null || part.bodyAttackDamagerData == null) continue;
                    if ((part.bodyPartTypes & (RagdollPart.Type.LeftHand | RagdollPart.Type.RightHand)) == 0) continue;
                    DamagerData original = part.bodyAttackDamagerData;
                    attackEntries.Add(new AttackEntry { part = part, original = original });
                    part.bodyAttackDamagerData = BuildStrike(original);
                }
            }

            applied = true;
            Debug.Log("[SHRINE] Fallen 20-finger power: movement x1.75, physics-force ceiling x200, punch descriptor x7.5");
        }

        internal void Reset()
        {
            if (!applied || data == null)
            {
                attackEntries.Clear();
                owner = null;
                data = null;
                applied = false;
                return;
            }
            data.forceMaxPosition = maxPos;
            data.forceMaxRotation = maxRot;
            data.gripForceMaxPosition = gripPos;
            data.gripForceMaxRotation = gripRot;
            data.climbingForceMaxPosition = climbPos;
            data.climbingForceMaxRotation = climbRot;
            data.forcePositionSpringDamper = posSpring;
            data.forceRotationSpringDamper = rotSpring;
            data.locomotionForwardSpeed = forward;
            data.locomotionBackwardSpeed = backward;
            data.locomotionStrafeSpeed = strafe;
            data.locomotionRunSpeedAdd = runAdd;
            data.locomotionCrouchSpeed = crouch;
            data.locomotionAirSpeed = air;
            foreach (AttackEntry entry in attackEntries)
                if (entry.part != null) entry.part.bodyAttackDamagerData = entry.original;
            attackEntries.Clear();
            owner = null;
            data = null;
            applied = false;
            Debug.Log("[SHRINE] Restored original player movement, force and attack settings");
        }
    }
}
''')
print('Added isolated Fallen stat component and lifecycle hooks')
