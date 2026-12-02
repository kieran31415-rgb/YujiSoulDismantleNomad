using System;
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
        private static float MoveScale {get{return ShrineIncarnationProgress.Move;}}
        private static float LiftForceScale {get{return ShrineIncarnationProgress.Lift;}}
        private Creature owner;
        private CreatureData data;
        private bool applied;
        private Locomotion liveLocomotion;
        private float liveForward, liveBackward, liveStrafe, liveRun, liveCrouch, liveAir;
        private float masterOriginal, masterDesired;
        private FieldInfo masterSpeedField;
        private bool masterSpeedApplied;
        private ShrineIncarnationRecovery recovery;
        private ShrineKickMomentum kickMomentum;
        private ShrineIncarnationAirJumps airJumps;
        private ShrineFocusPlayer focusPhysics;
        private ShrineFocusThrow focusThrow;
        private ShrineFallenPunchImpulse leftFist,rightFist;
        private ShrineFallenKickImpulse kicks;
        private readonly ShrineSpellScaling spellScaling=new ShrineSpellScaling();
        private int fingerSnapshot;
        private int settingsSnapshot;
        private float liveJumpMultiplier;
        private FieldInfo liveJumpMultiplierField;
        private bool nativeJumpApplied;
        private static readonly object JumpHandler = new object();
        private Player activePlayer;
        // v0.8.45: stable handler keys for the engine's own modifier stacks.
        private static readonly object SpeedHandler = new object();
        private static readonly object JointHandler = new object();
        private bool nativeSpeedApplied, nativeJointApplied, nativeJointAttempted, legacyLiftApplied;
        private float diagAt;
        private object oldFallDamage, oldFallDamageScale;
        private System.Reflection.FieldInfo fallDamageField, fallDamageScaleField;

        private float maxPos, maxRot, gripPos, gripRot, climbPos, climbRot;
        private Vector2 posSpring, rotSpring;
        private float forward, backward, strafe, runAdd, crouch, air;
        internal void SetActive(Creature creature, bool active)
        {
            if (!creature || creature.data == null || !active)
            {
                Reset();
                return;
            }
            // Re-applied whenever the fingers OR any CE Reinforcement slider changes, so the BOOK
            // sliders take effect live (punch/kick/lift values are captured when applied).
            if (applied && creature == owner && creature.data == data &&
                fingerSnapshot==ShrineIncarnationProgress.Fingers &&
                settingsSnapshot==ShrineOutputSettings.ReinforcementKey)
            {
                EnsureLiveComponents(creature);
                return;
            }
            Reset();
            owner = creature;
            data = creature.data;
            fingerSnapshot=ShrineIncarnationProgress.Fingers;
            settingsSnapshot=ShrineOutputSettings.ReinforcementKey;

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
            // Do not multiply configuration force caps here. The native
            // creature joint multiplier is attempted on the live creature;
            // its fallback modifies the saved caps, but never both.
            // Never multiply controller GRIP/adhesion forces by 200:
            // doing so outruns Cleave's magnetic follower and breaks grabs.
            // Large lift force caps remain on forceMaxPosition/Rotation.
            data.gripForceMaxPosition = gripPos;
            data.gripForceMaxRotation = gripRot;
            // Climbing and grip retain their stock spring behaviour.
            // Preserve vanilla spring/damping for stable hand attachment.
            data.forcePositionSpringDamper = posSpring;
            data.forceRotationSpringDamper = rotSpring;

            // Do not modify CreatureData locomotion values as well as the
            // live Locomotion speed-modifier stack: the two layers compound.
            // Only the LIVE Locomotion is scaled, with an explicit fallback.

            // Player punch damager data intentionally remains unchanged.
            // ShrinePhysicalContact alone supplies Fallen contact bonuses.

            applied = true;
            EnsureLiveComponents(creature);
            Debug.Log("[SHRINE] Fallen "+fingerSnapshot+
                "F: locomotion x"+MoveScale+", lifting force x"+LiftForceScale+
                ", jump force x"+ShrineIncarnationProgress.Jump+
                ", automatic regen "+(ShrineIncarnationProgress.HealthPerSecond*100f)+
                "%maxHP/s after "+ShrineIncarnationProgress.RegenDelay+"s");
        }

        /// <summary>Set after True Form changes the player's height: re-seating the creature clears the speed
        /// registration on the (unchanged) locomotion, so it is registered again on the next tick.</summary>
        internal static bool SpeedRefreshRequested;

        private void EnsureLiveComponents(Creature creature)
        {
            if (!creature || !applied) return;
            if (SpeedRefreshRequested && liveLocomotion)
            {
                SpeedRefreshRequested=false;
                try
                {
                    if (masterSpeedApplied && masterSpeedField!=null) masterSpeedField.SetValue(liveLocomotion,masterDesired);
                    else if (nativeSpeedApplied) { RemoveNativeSpeed(liveLocomotion); nativeSpeedApplied=TryNativeSpeed(liveLocomotion,MoveScale); }
                    else
                    {
                        liveLocomotion.forwardSpeed=liveForward*MoveScale;liveLocomotion.backwardSpeed=liveBackward*MoveScale;
                        liveLocomotion.strafeSpeed=liveStrafe*MoveScale;liveLocomotion.runSpeedAdd=liveRun*MoveScale;
                        liveLocomotion.crouchSpeed=liveCrouch*MoveScale;
                    }
                    liveLocomotion.horizontalAirSpeed=liveAir*MoveScale;
                    Debug.Log("[SHRINE] Speed x"+MoveScale.ToString("F2")+" re-applied after a height change");
                }
                catch(Exception e){Debug.LogWarning("[SHRINE] Speed re-apply: "+e.Message);}
            }
            // Quest player control may own a different locomotion component
            // from creature.locomotion. Target the actual player locomotion.
            Player player=Player.local;
            Locomotion current = player!=null && player.creature==creature &&
                player.locomotion ? player.locomotion : creature.locomotion;
            if (current && current != liveLocomotion)
            {
                RestoreLive();
                liveLocomotion = current;
                liveForward = current.forwardSpeed;
                liveBackward = current.backwardSpeed;
                liveStrafe = current.strafeSpeed;
                liveRun = current.runSpeedAdd;
                liveCrouch = current.crouchSpeed;
                liveAir = current.horizontalAirSpeed;
                const BindingFlags mf=BindingFlags.Instance|
                    BindingFlags.Public|BindingFlags.NonPublic;
                masterSpeedField=current.GetType().GetField(
                    "globalMoveSpeedMultiplier",mf);
                masterSpeedApplied=false;
                if(masterSpeedField!=null &&
                    masterSpeedField.FieldType==typeof(float))
                {
                    try
                    {
                        masterOriginal=(float)masterSpeedField.GetValue(current);
                        masterDesired=masterOriginal*MoveScale;
                        masterSpeedField.SetValue(current,masterDesired);
                        masterSpeedApplied=true;
                    }
                    catch(Exception error)
                    {
                        Debug.LogWarning("[SHRINE] Player master speed unavailable: "+error.Message);
                        masterSpeedField=null;
                    }
                }
                // Horizontal air control is an independent SDK speed cap.
                // Preserve the captured base and restore on deactivate.
                current.horizontalAirSpeed=liveAir*MoveScale;
                // A direct master multiplier and native speed modifiers are
                // alternative routes. Stacking would square the buff.
                nativeSpeedApplied=!masterSpeedApplied &&
                    TryNativeSpeed(current,MoveScale);
                if(!masterSpeedApplied && !nativeSpeedApplied)
                {
                    current.forwardSpeed = liveForward * MoveScale;
                    current.backwardSpeed = liveBackward * MoveScale;
                    current.strafeSpeed = liveStrafe * MoveScale;
                    current.runSpeedAdd = liveRun * MoveScale;
                    current.crouchSpeed = liveCrouch * MoveScale;
                    current.horizontalAirSpeed = liveAir * MoveScale;
                }
                diagAt = Time.unscaledTime + 1.5f;
                Debug.Log("[SHRINE] Speed x" + MoveScale.ToString("F2") +
                    (masterSpeedApplied ? " via PLAYER locomotion master multiplier (base="+
                    masterOriginal.ToString("F2")+", set="+
                    masterDesired.ToString("F2")+")" :
                    nativeSpeedApplied ? " via native locomotion modifier" :
                    " via native locomotion base-speed fallback") +
                    " playerLocomotion="+(player!=null && current==player.locomotion));
                // The old direct private-field assignment was reset to 1.0
                // by Locomotion.RefreshSpeedModifiers on Quest. Register a
                // dedicated native speed modifier using the jump parameter;
                // do not multiply general walking speed again.
                liveJumpMultiplierField=current.GetType().GetField(
                    "jumpForceMultiplier",BindingFlags.Instance|
                    BindingFlags.NonPublic|BindingFlags.Public);
                liveJumpMultiplier=1f;
                if(liveJumpMultiplierField!=null &&
                    liveJumpMultiplierField.FieldType==typeof(float))
                    liveJumpMultiplier=(float)liveJumpMultiplierField.GetValue(current);
                // Quest proved SetSpeedModifier jump registered but did not
                // alter actual ground takeoff. Avoid stacking two systems.
                // The AirJumps component now owns deterministic physical
                // takeoff scaling (ground and airborne).
                nativeJumpApplied=false;
                liveJumpMultiplierField=null;
                Debug.Log("[SHRINE] Ground jump target HEIGHT x"+
                    ShrineIncarnationProgress.Jump.ToString("F2")+
                    " (takeoff speed x"+
                    ShrineIncarnationProgress.JumpVelocity.ToString("F2")+
                    ") via physics takeoff hook (ground/air)" );
            }
            // Attach after locomotion replacement handling: RestoreLive()
            // destroys transient components when Quest swaps locomotion.
            // This keeps the driver bound to the active Incarnation update
            // path without relying on separate ThunderScript discovery.
            // After possessing a new vessel these still sat on the OLD body (now an NPC): the new body
            // got no regeneration / wound fade, and the old one kept the player's physics helpers.
            Step("physics helpers",()=>{
            DropStale(ref focusPhysics,creature);DropStale(ref focusThrow,creature);DropStale(ref recovery,creature);
            DropStale(ref airJumps,creature);DropStale(ref leftFist,creature);DropStale(ref rightFist,creature);
            DropStale(ref kicks,creature);DropStale(ref kickMomentum,creature);
            if(!focusPhysics)
            {
                focusPhysics=creature.gameObject.AddComponent<ShrineFocusPlayer>();
                focusPhysics.Bind(creature);
            }
            if(!focusThrow)
            {
                focusThrow=creature.gameObject.AddComponent<ShrineFocusThrow>();
                focusThrow.Bind(creature);
            }
            // Only verified closed-fist collisions get the separate strike impulse.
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
            // Closed-fist body-relative strikes only: independent of Cleave
            // open-palm attacks and the existing lift multiplier.
            if(creature.handLeft && !leftFist)
            {
                leftFist=creature.gameObject.AddComponent<ShrineFallenPunchImpulse>();
                leftFist.Bind(creature,creature.handLeft,
                    ShrineIncarnationProgress.Strike);
            }
            if(creature.handRight && !rightFist)
            {
                rightFist=creature.gameObject.AddComponent<ShrineFallenPunchImpulse>();
                rightFist.Bind(creature,creature.handRight,
                    ShrineIncarnationProgress.Strike);
            }
            if(!kickMomentum)
            {
                kickMomentum=creature.gameObject.AddComponent<ShrineKickMomentum>();
                kickMomentum.Bind(creature);
            }
            if(!kicks)
            {
                kicks=creature.gameObject.AddComponent<ShrineFallenKickImpulse>();
                kicks.Bind(creature);
            }
            });
            Step("spell scaling",()=>spellScaling.Update(creature));
            if (!nativeJointAttempted)
            {
                nativeJointAttempted=true;
                nativeJointApplied = TryJointForce(creature, LiftForceScale);
                if(!nativeJointApplied && data!=null)
                {
                    // Exactly one fallback. Keep GRIP and hand springs stock.
                    legacyLiftApplied=true;
                    data.forceMaxPosition=maxPos*LiftForceScale;
                    data.forceMaxRotation=maxRot*LiftForceScale;
                    data.climbingForceMaxPosition=climbPos*LiftForceScale;
                    data.climbingForceMaxRotation=climbRot*LiftForceScale;
                }
                Debug.Log("[SHRINE] Strength multiplier x" + LiftForceScale.ToString("F0") +
                    (nativeJointApplied ? " via native Creature joint force multiplier" :
                    " NOT applied: Creature.AddJointForceMultiplier not found"));
            }
            // Some engine systems refresh the master speed field each
            // frame. Reassert only when overwritten; do not compound it.
            if(masterSpeedApplied && liveLocomotion && masterSpeedField!=null)
            {
                try
                {
                    float currentMaster=(float)masterSpeedField.GetValue(liveLocomotion);
                    if(Mathf.Abs(currentMaster-masterDesired)>.0001f)
                        masterSpeedField.SetValue(liveLocomotion,masterDesired);
                }
                catch(Exception error)
                {
                    Debug.LogWarning("[SHRINE] Master speed write failed: "+error.Message);
                    masterSpeedApplied=false;
                    masterSpeedField=null;
                }
            }
            // Fallback only: Quest resets this field when the native
            // modifier stack refreshes. Reapply without compounding.
            if(!nativeJumpApplied && liveJumpMultiplierField!=null &&
               liveLocomotion)
            {
                try
                {
                    float required=liveJumpMultiplier*
                        ShrineIncarnationProgress.JumpVelocity;
                    float actual=(float)liveJumpMultiplierField.GetValue(liveLocomotion);
                    if(Mathf.Abs(actual-required)>.001f)
                        liveJumpMultiplierField.SetValue(liveLocomotion,required);
                }
                catch(Exception ex)
                {
                    Debug.LogWarning("[SHRINE] Ground jump fallback update: "+
                        ex.Message);
                    liveJumpMultiplierField=null;
                }
            }
            if (diagAt > 0f && Time.unscaledTime >= diagAt)
            {
                diagAt = 0f;
                LogSpeedDiagnostics(creature.locomotion);
            }
            EnableNoFallDamage();
        }


        private static void RemoveNativeJump(Locomotion loco)
        {
            if(!loco)return;
            const BindingFlags flags=BindingFlags.Instance|
                BindingFlags.Public|BindingFlags.NonPublic;
            try
            {
                foreach(MethodInfo method in loco.GetType().GetMethods(flags))
                {
                    if(method.Name!="RemoveSpeedModifier")continue;
                    ParameterInfo[] pars=method.GetParameters();
                    if(pars.Length!=1 || pars[0].ParameterType!=typeof(object))
                        continue;
                    method.Invoke(loco,new object[]{JumpHandler});
                    return;
                }
            }
            catch(Exception ex)
            {Debug.LogWarning("[SHRINE] Restore jump modifier: "+
                ex.GetBaseException().Message);}
        }

        private static bool TryNativeSpeed(Locomotion loco, float scale)
        {
            if (!loco) return false;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic;
            try
            {
                foreach (MethodInfo m in loco.GetType().GetMethods(f))
                {
                    if (m.Name != "SetAllSpeedModifiers") continue;
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length != 2 || p[0].ParameterType != typeof(object) ||
                        p[1].ParameterType != typeof(float)) continue;
                    object outcome=m.Invoke(loco, new object[] { SpeedHandler, scale });
                    if(outcome is bool && !(bool)outcome)continue;
                    return true;
                }
                foreach (MethodInfo m in loco.GetType().GetMethods(f))
                {
                    if (m.Name != "SetSpeedModifier") continue;
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length < 2 || p[0].ParameterType != typeof(object)) continue;
                    object[] args = new object[p.Length];
                    args[0] = SpeedHandler;
                    bool ok = true;
                    for (int i = 1; i < p.Length; i++)
                    {
                        if (p[i].ParameterType == typeof(float))
                            // Parameter 6 is jump in the engine; jump is scaled
                            // separately, so leave it neutral here.
                            args[i] = i <= 5 ? scale : 1f;
                        else if (p[i].HasDefaultValue) args[i] = p[i].DefaultValue;
                        else { ok = false; break; }
                    }
                    if (!ok) continue;
                    object outcome=m.Invoke(loco, args);
                    if(outcome is bool && !(bool)outcome)continue;
                    return true;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SHRINE] Native speed modifier failed: " +
                    e.GetBaseException().Message);
            }
            return false;
        }

        private static void RemoveNativeSpeed(Locomotion loco)
        {
            if (!loco) return;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic;
            try
            {
                foreach (MethodInfo m in loco.GetType().GetMethods(f))
                {
                    if (m.Name != "RemoveSpeedModifier") continue;
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length != 1 || p[0].ParameterType != typeof(object)) continue;
                    m.Invoke(loco, new object[] { SpeedHandler });
                    return;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SHRINE] Remove speed modifier: " + e.GetBaseException().Message);
            }
        }

        private static bool TryJointForce(Creature creature, float scale)
        {
            if (!creature) return false;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic;
            try
            {
                bool added = false;
                foreach (MethodInfo m in creature.GetType().GetMethods(f))
                {
                    if (m.Name != "AddJointForceMultiplier") continue;
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length < 2 || p[0].ParameterType != typeof(object)) continue;
                    object[] args = new object[p.Length];
                    args[0] = JointHandler;
                    bool ok = true;
                    for (int i = 1; i < p.Length; i++)
                    {
                        if (p[i].ParameterType == typeof(float)) args[i] = scale;
                        else if (p[i].HasDefaultValue) args[i] = p[i].DefaultValue;
                        else { ok = false; break; }
                    }
                    if (!ok) continue;
                    object outcome=m.Invoke(creature, args);
                    if(outcome is bool && !(bool)outcome)continue;
                    added = true;
                    break;
                }
                if (added)
                {
                    foreach (MethodInfo m in creature.GetType().GetMethods(f))
                        if (m.Name == "RefreshJointForceMultipliers" &&
                            m.GetParameters().Length == 0)
                        { m.Invoke(creature, null); break; }
                }
                return added;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SHRINE] Joint force multiplier failed: " +
                    e.GetBaseException().Message);
                return false;
            }
        }

        private static void RemoveJointForce(Creature creature)
        {
            if (!creature) return;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic;
            try
            {
                foreach (MethodInfo m in creature.GetType().GetMethods(f))
                {
                    if (m.Name != "RemoveJointForceMultiplier") continue;
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length != 1 || p[0].ParameterType != typeof(object)) continue;
                    m.Invoke(creature, new object[] { JointHandler });
                    break;
                }
                foreach (MethodInfo m in creature.GetType().GetMethods(f))
                    if (m.Name == "RefreshJointForceMultipliers" &&
                        m.GetParameters().Length == 0)
                    { m.Invoke(creature, null); break; }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SHRINE] Remove joint multiplier: " + e.GetBaseException().Message);
            }
        }

        private static void LogSpeedDiagnostics(Locomotion loco)
        {
            if (!loco) return;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic;
            string text = "";
            string[] names = { "forwardSpeed", "forwardSpeedMultiplier",
                "globalMoveSpeedMultiplier", "runSpeedMultiplier", "jumpForceMultiplier" };
            foreach (string name in names)
            {
                FieldInfo field = loco.GetType().GetField(name, f);
                if (field == null) continue;
                try { text += name + "=" + field.GetValue(loco) + " "; }
                catch { }
            }
            Debug.Log("[SHRINE] Speed diagnostics 1.5s after Fallen: " + text +
                "horizontalSpeed=" + loco.horizontalSpeed.ToString("F2"));
        }

        private void EnableNoFallDamage()
        {
            Player current=Player.local;
            if(!current)return;
            if(activePlayer==current)
            {
                // Reassert while active: native skills and other mods may refresh
                // these fields after the initial Incarnation activation.
                if(fallDamageField!=null && fallDamageField.FieldType==typeof(bool))fallDamageField.SetValue(current,false);
                if(fallDamageScaleField!=null && fallDamageScaleField.FieldType==typeof(float))fallDamageScaleField.SetValue(current,0f);
                return;
            }
            RestoreNoFallDamage();
            activePlayer=current;
            const BindingFlags flags=BindingFlags.Static|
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
        {
            if(focusPhysics)UnityEngine.Object.Destroy(focusPhysics);
            focusPhysics=null;
            if(focusThrow)UnityEngine.Object.Destroy(focusThrow);
            focusThrow=null;
            spellScaling.Reset();
            if(recovery){recovery.Disable();UnityEngine.Object.Destroy(recovery);}
            if(airJumps){airJumps.Disable();UnityEngine.Object.Destroy(airJumps);}
            if(kicks){kicks.Disable();UnityEngine.Object.Destroy(kicks);}
            if(kickMomentum)UnityEngine.Object.Destroy(kickMomentum);
            if(leftFist){leftFist.Disable();UnityEngine.Object.Destroy(leftFist);}
            if(rightFist){rightFist.Disable();UnityEngine.Object.Destroy(rightFist);}
            recovery=null;airJumps=null;leftFist=null;rightFist=null;kicks=null;kickMomentum=null;
            RestoreNoFallDamage();
            if (nativeJointApplied) RemoveJointForce(owner);
            nativeJointApplied = false;
            // Leaving The Fallen: rebuild the hand links from the game's live state.
            ShrineHandLinkRepair.Refresh(owner);
            nativeJointAttempted=false;
            if (liveLocomotion)
            {
                if (masterSpeedApplied && masterSpeedField!=null)
                {
                    try {masterSpeedField.SetValue(liveLocomotion,masterOriginal);}
                    catch(Exception e){Debug.LogWarning("[SHRINE] Speed restore: "+e.Message);}
                }
                else if (nativeSpeedApplied) RemoveNativeSpeed(liveLocomotion);
                // Always restore independent airborne control even when the
                // master or native speed stack was used for ground movement.
                liveLocomotion.horizontalAirSpeed=liveAir;
                if(!masterSpeedApplied && !nativeSpeedApplied)
                {
                    liveLocomotion.forwardSpeed = liveForward;
                    liveLocomotion.backwardSpeed = liveBackward;
                    liveLocomotion.strafeSpeed = liveStrafe;
                    liveLocomotion.runSpeedAdd = liveRun;
                    liveLocomotion.crouchSpeed = liveCrouch;
                    liveLocomotion.horizontalAirSpeed = liveAir;
                }
                if(nativeJumpApplied)
                    RemoveNativeJump(liveLocomotion);
                else if(liveJumpMultiplierField!=null)
                    liveJumpMultiplierField.SetValue(liveLocomotion,liveJumpMultiplier);
            }
            liveLocomotion = null;
            nativeSpeedApplied = false;
            masterSpeedApplied=false;
            masterSpeedField=null;
            liveJumpMultiplierField=null;
            nativeJumpApplied=false;
        }

        internal void Reset()
        {
            RestoreLive();
            if (!applied || data == null)
            {
                owner = null;
                data = null;
                applied = false;
                return;
            }
            // Only restore fields this revision actually edited. Do not
            // stomp other mods' changes to idle grip/climb springs.
            if(legacyLiftApplied)
            {
                data.forceMaxPosition=maxPos;
                data.forceMaxRotation=maxRot;
                data.climbingForceMaxPosition=climbPos;
                data.climbingForceMaxRotation=climbRot;
            }
            legacyLiftApplied=false;
            // CreatureData locomotion was not changed; do not overwrite
            // values from another mod or later game-state updates on exit.
            owner = null;
            data = null;
            applied = false;
            Debug.Log("[SHRINE] Restored movement, native jump, fall damage, "+
                "force, punch, regeneration and air-jump settings");
        }
        private static readonly System.Collections.Generic.HashSet<string> stepFailures=new System.Collections.Generic.HashSet<string>();
        /// <summary>R72: each Fallen step is guarded on its own, so one failing step no longer stops every step
        /// after it on every tick; its full error is logged once.</summary>
        private static void Step(string name,Action action)
        {
            try{action();}
            catch(Exception e){if(stepFailures.Add(name))Debug.LogWarning("[SHRINE] Fallen step '"+name+"' failed: "+e);}
        }
        private static void DropStale<T>(ref T component,Creature creature) where T:Component
        {
            if(!component)return;
            if(creature && component.gameObject==creature.gameObject)return;
            try{UnityEngine.Object.Destroy(component);}catch(System.Exception){}
            component=null;
        }
    }
}
