using System;
using System.Reflection;
using ThunderRoad;
using UnityEngine;
using CleaveNomad;

namespace ShrineNomad
{
    /// <summary>Deliberate per-press mode latch. Quest controller finger poses
    /// are simulated visually; back of hand faces a target for Strong aim,
    /// palm faces a target for Light barrage. Never change modes mid-press.</summary>
    public sealed class ShrineDismantleSpell : SpellCastCharge
    {
        // Gameplay is selected by gesture. Visibility is a BOOK setting.
        private enum CastMode { Idle, Aiming, Barrage, Karate, Spent, Blocked, Claw }
        private CastMode mode;
        private ShrineDismantleSelectionDriver driver;
        private ShrineDismantleHandPose pose;
        private ShrineDismantleAimPreview preview;
        private RagdollHand trackedHand;
        private Creature target;
        private Collider[] barrageColliders;
        private ShrineMotion motion = new ShrineMotion();
        private ShrineMotion worldMotion = new ShrineMotion();
        private bool triggerDown;
        private float nextKarateAt;
        private float lastKarateTick;
        private bool karateTracking, karateHasPrevious;
        private Vector3 karateStart, karatePrevious;
        private float karatePath, karatePeak;
        // Karate hand sign (Shrine's Appearance): grip held and the hand kept still for the first second.
        private float karateBegan;
        private bool signAnchorSet, signFailed, signFormed;
        private Vector3 signAnchor;
        // R33: the sign forms after 0.5s of stillness and keeps charging while held, up to 2.5s
        // (0.5s = 7.5m wide, 1s = 25m, 2.5s = 100m and 50% thicker; it releases itself at 2.5s).
        private const float SignFormSeconds = .5f, SignMaxSeconds = 2.5f;
        // R46: past 2.5s a second charge (the chant) runs to 5s; letting go after that is the World Cutting Slash.
        // R51: after the 2.5s sign, the line shows 3.5s later (6s) and the slash is fully charged 5s later (7.5s).
        // R58/R59: Sandbox > Time Needed For WCS sets the total (0.5-7.5s, 6s by default); the chant starts at a third of it
        // (at most at the sign's 2.5s maximum) and the line shows at 80% of it.
        private static float WorldSlashSeconds{get{return ShrineAttackSettings.WcsSeconds;}}
        private static float WorldChantSeconds{get{return Mathf.Min(SignMaxSeconds,WorldSlashSeconds/3f);}}
        private static float WorldLineSeconds{get{return WorldSlashSeconds*.8f;}}
        private int chantBeat;
        private bool worldReady;
        // R64: the Waffle - with the World Cutting Slash charged, holding the trigger too grows it into a 60x60m grid
        // of World Cutting Slashes 1.5m apart over 4s; letting go of both trigger and grip launches it.
        private const float WaffleSeconds=4f;
        // R66: the Cube - grip, then hold the trigger 0.2s with the hand down at your side.
        private const float CubeHold=.2f;
        private float cubeHoldStart=-1f;
        private bool cubeDone;
        // R67: the Karate barrage - with the Karate sign formed (hand out, not at your side), holding the trigger
        // fires a stream of separate Karate Dismantles at where you look, each cut at a random angle.
        private const float BarrageRate=8f,BarrageSpreadDegrees=4.5f;
        private float nextBarrageShot;
        private bool barrageOn;
        private readonly System.Random barrageRandom=new System.Random();
        private bool waffleCharging,waffleReady;
        private float waffleBegan;
        private const float SignStillTolerance = .07f;   // metres the hand may drift (body-relative) while forming
        private float nextSignBuzz;
        private bool signFull;   // reached 2.5s: the completion effect has played
        // Held-up barrage sign (claw): entered by a trigger press with the palm up, then held WITHOUT the
        // trigger. It ends when the hand twists down past the palm-down limit or the trigger is pressed again.
        private bool clawArmed, clawTriggerHeld;
        private const float ClawPalmDownLimit = -.35f;
        private bool gripWasDown;
        private static bool loggedGripMissing;
        private float lastTickTime, nextLightAt, nextStrongAt;
        private CleaveHitInfo frozenCut;
        private RaycastHit strongAcquisition;
        private int fastFrames; // unused legacy state; retained until next cleanup
        private Vector3 lastBodyRelativeVelocity;
        private bool hasBodyRelativeVelocity;
        private float lastStrongImpulseWarning;
        private int lastFrame=-1;
        private int weakShotsSent,weakShotsTotal;
        private float weakShotDamage;
        // Higher than v5 0.8m/s to prevent accidental swipes during fine aim.
        private const float StrongSwingSpeed = 0.65f;
        private const float StrongSwingTravel = 0.038f;
        private const int StrongSwingFrames = 2;
        private const float LightInterval = 0.10f;
        private const float TriggerGate = 0.55f;
        /// <summary>Weak's departure direction may be slightly focused toward
        /// a real visible body. This changes initial aim only, never hit order.</summary>
        private static bool TryWeakFocus(Vector3 palm,Vector3 forward,
            out Vector3 focus)
        {
            focus=Vector3.zero;
            if(ShrineNativeTargeting.TryFocus(palm,forward,out focus))return true;
            Camera eye=Camera.main;
            return eye && Vector3.Dot(eye.transform.forward,forward)>.970f &&
                ShrineNativeTargeting.TryAimPoint(
                    eye.transform.position+eye.transform.forward*.08f,
                    eye.transform.forward,125f,out focus);
        }

        private static float GripStrength(object controller)
        {
            if(controller==null)return 0f;
            try
            {
                const BindingFlags flags=BindingFlags.Public|
                    BindingFlags.NonPublic|BindingFlags.Instance;
                Type type=controller.GetType();
                string[] values={"gripAxis","grabAxis","grip","gripValue",
                    "grabValue","gripPressed","grabPressed"};
                for(Type t=type;t!=null;t=t.BaseType)
                {
                    foreach(string key in values)
                    {
                        FieldInfo f=t.GetField(key,flags);
                        object v=f!=null?f.GetValue(controller):null;
                        if(v==null)
                        {
                            PropertyInfo p=t.GetProperty(key,flags);
                            if(p!=null && p.GetIndexParameters().Length==0)
                                v=p.GetValue(controller,null);
                        }
                        if(v is bool)return (bool)v?1f:0f;
                        if(v is float)return (float)v;
                        if(v is double)return (float)(double)v;
                    }
                }
                if(!loggedGripMissing)
                {
                    loggedGripMissing=true;
                    string found="";
                    for(Type t=type;t!=null;t=t.BaseType)
                    {
                        foreach(FieldInfo f in t.GetFields(flags))
                            if(f.Name.IndexOf("grip",StringComparison.OrdinalIgnoreCase)>=0 ||
                               f.Name.IndexOf("grab",StringComparison.OrdinalIgnoreCase)>=0)
                                found+=f.Name+":"+f.FieldType.Name+" ";
                        foreach(PropertyInfo q in t.GetProperties(flags))
                            if(q.Name.IndexOf("grip",StringComparison.OrdinalIgnoreCase)>=0 ||
                               q.Name.IndexOf("grab",StringComparison.OrdinalIgnoreCase)>=0)
                                found+=q.Name+":"+q.PropertyType.Name+" ";
                    }
                    Debug.LogWarning("[SHRINE] Grip input field not found on "+
                        type.Name+". Candidates: "+found);
                }
            }
            catch(Exception e)
            {
                if(!loggedGripMissing)
                {loggedGripMissing=true;Debug.LogWarning("[SHRINE] Grip read: "+e.Message);}
            }
            return 0f;
        }

        public override void Load(SpellCaster caster)
        {
            base.Load(caster);
            ResetCasting();
            if (driver) UnityEngine.Object.Destroy(driver);
            if (pose) { pose.Release(); UnityEngine.Object.Destroy(pose); }
            if (preview) UnityEngine.Object.Destroy(preview.gameObject);
            if (!caster) return;
            ShrineDomainController.Ensure();
            driver=caster.gameObject.AddComponent<ShrineDismantleSelectionDriver>();
            driver.Bind(this,caster);
            pose=caster.gameObject.AddComponent<ShrineDismantleHandPose>();
            GameObject go=new GameObject("SHRINE Dismantle Aim Line");
            preview=go.AddComponent<ShrineDismantleAimPreview>();
        }
        public override void Fire(bool active) { }
        public override void FireAxis(float axis) { }
        public override void UpdateCaster() { SelectedTick(); }

        private void ResetCasting()
        {
            if(mode==CastMode.Karate){ShrineHandSignState.Stop();ShrineWorldWarp.End();ShrineWorldWaffle.End();}
            worldReady=false;chantBeat=0;
            waffleCharging=false;waffleReady=false;
            mode=CastMode.Idle;
            target=null;
            barrageColliders=null;
            weakShotsSent=0;weakShotsTotal=0;weakShotDamage=0f;
            triggerDown=false;
            gripWasDown=false;
            fastFrames=0;
            hasBodyRelativeVelocity=false;
            lastBodyRelativeVelocity=Vector3.zero;
            frozenCut=default(CleaveHitInfo);
            strongAcquisition=default(RaycastHit);
            lastTickTime=0f;
            motion.Reset();
            worldMotion.Reset();
            lastKarateTick=0f;
            karateTracking=false;karateHasPrevious=false;
            karatePath=0f;karatePeak=0f;
            signAnchorSet=false;signFailed=false;signFormed=false;signFull=false;
            clawArmed=false;clawTriggerHeld=false;
            if (pose) pose.Release();
            if (preview) preview.Hide();
        }

        internal void SelectedTick()
        {
            if (spellCaster == null ||
                !object.ReferenceEquals(spellCaster.spellInstance,this) ||
                !ShrineRuntime.DismantleOn)
            {
                ResetCasting(); return;
            }
            if (lastFrame==Time.frameCount) return;
            lastFrame=Time.frameCount;
            RagdollHand hand=spellCaster.ragdollHand;
            if (!hand || !hand.playerHand ||
                hand.playerHand.controlHand==null ||
                (hand.grabbedHandle && mode!=CastMode.Aiming) ||
                ShrineNomad.ShrineInputGuard.Blocked(hand))   // menu / spell wheel input never casts
            {
                ResetCasting(); return;
            }
            // Malevolent Shrine: suppress ordinary casts while the hands hold a
            // two-handed seal, and actually REQUEST the domain finger pose.
            // ResetCasting releases the previous gesture, so it must come first.
            if(ShrineDomainController.SuppressDismantle(hand))
            {
                ResetCasting();
                if(pose&&hand.caster!=null&&hand.caster.spellInstance is ShrineDismantleSpell &&
                    hand.playerHand.controlHand.useAxis>=TriggerGate)
                    pose.Request(hand,true,false,true);
                return;
            }
            if (trackedHand!=hand) { ResetCasting();trackedHand=hand; }
            float now=Time.unscaledTime;
            // Karate is ALWAYS available from an empty-hand swing when
            // Dismantle is selected. Never selected via a visual option.
            bool triggerPressed=hand.playerHand.controlHand.useAxis>=TriggerGate;
            if(TickWaffle(hand,triggerPressed,now))return;
            if(TickCube(hand,triggerPressed,now))return;
            if(TickKarateBarrage(hand,triggerPressed,now))return;
            if(clawArmed)
            {
                // R34 fix: the claw used to need the trigger held, so it ended the moment the trigger was let go
                // and the wheel button (pressed with the trigger down) never fired: logs showed only
                // "Claw sign" entries and no volley. Now it is a held sign without the trigger.
                if(triggerPressed && !clawTriggerHeld)
                {
                    // Trigger pressed again: the sign ends, and this press does nothing else.
                    ResetCasting();
                    triggerDown=true;mode=CastMode.Blocked;
                    ShrineVfx.Haptic(hand,.2f);
                    Debug.Log("[SHRINE] Claw sign ended (trigger pressed again)");
                    return;
                }
                clawTriggerHeld=triggerPressed;
                Vector3 facing=hand.PalmDir;
                if(facing.sqrMagnitude>.5f && Vector3.Dot(facing.normalized,Vector3.up)<ClawPalmDownLimit)
                {
                    ResetCasting();
                    if(triggerPressed){triggerDown=true;mode=CastMode.Blocked;}
                    Debug.Log("[SHRINE] Claw sign ended (hand twisted down)");
                    return;
                }
                mode=CastMode.Claw;
                if(pose)pose.Request(hand,true,true,false,false,0f,true);
                ShrineClawVolley.Hold(hand);
                return;
            }
            if(!triggerPressed)
            {
                // v0.8.45: Karate needs GRIP held (trigger released) while
                // Dismantle is selected. Hysteresis keeps a swing from
                // dropping out when the grip eases slightly mid-chop.
                float karateGrip=GripStrength(hand.playerHand.controlHand);
                bool gripHeld=mode==CastMode.Karate
                    ? karateGrip>=.45f : karateGrip>=.68f;
                if(hand.grabbedHandle || !gripHeld)
                {
                    // A formed hand sign fires when the grip is let go.
                    if(mode==CastMode.Karate && signFormed && !hand.grabbedHandle)FireHandSign(hand,now);
                    ResetCasting();return;
                }

                // Releasing trigger ends the previous Weak/Strong cast.
                // A new empty-hand gesture can arm Karate immediately.
                if(mode!=CastMode.Karate)
                {
                    ResetCasting();
                    mode=CastMode.Karate;
                    nextKarateAt=now+.12f;
                    lastKarateTick=0f;
                    karateTracking=false;karateHasPrevious=false;
                    karateBegan=now;
                    ShrineVfx.Caster(hand);
                }
                triggerDown=false;
            }
            else
            {
                // Switching from karate gesture to trigger casting never
                // fires a karate cut accidentally.
                if(mode==CastMode.Karate) ResetCasting();
                if(!triggerDown)
                {
                    triggerDown=true;
                    ShrineVfx.Caster(hand);
                    mode=CastMode.Blocked;
                    Vector3 palm=hand.playerHand.transform.position;
                    Vector3 palmFace=hand.PalmDir;
                    if(palmFace.sqrMagnitude<.5f)return;
                    palmFace.Normalize();
                    // Palm facing up: the claw sign (wheel button fires 3 Weak Dismantles).
                    if(Vector3.Dot(palmFace,Vector3.up)>.6f)
                    {
                        mode=CastMode.Claw;
                        clawArmed=true;clawTriggerHeld=true;
                        ShrineVfx.Haptic(hand,.35f);
                        Debug.Log("[SHRINE] Claw sign held: press the spell-wheel button to fire 3 Weak Dismantles "+
                            "(twist the hand down or press the trigger again to end it)");
                        return;
                    }
                    Collider found;
                    Vector3 contact;
                    Creature npc;
                    // Strong hand sign stays unchanged. A real native NPC
                    // collider can be selected beyond Quest physics LOD range.
                    if(TryAcquire(palm,-palmFace,out npc,out found,out contact))
                    {
                        target=npc;
                        mode=CastMode.Aiming;
                        if(preview)preview.Begin(target,found,contact,hand);
                    }
                    else
                    {
                        // Palm forward => Weak barrage, irrespective of
                        // the cosmetic book option.
                        target=null;
                        mode=CastMode.Barrage;
                        nextLightAt=now+.10f;
                        weakShotsSent=0;
                        weakShotsTotal=ShrineTechniqueDamage.WeakCount;
                        weakShotDamage=ShrineTechniqueDamage.WeakHP;
                        Debug.Log("[SHRINE] Weak barrage "+weakShotsTotal+
                            " individual cuts at "+weakShotDamage.ToString("F2")+" HP, "+
                            ShrineIncarnationProgress.Fingers+" fingers");
                    }
                    motion.Reset();
                    worldMotion.Reset();
                    lastTickTime=0f;
                }
            }
            if (mode==CastMode.Idle || mode==CastMode.Spent ||
                mode==CastMode.Blocked) return;
            if (mode==CastMode.Aiming && (!target ||
                target.isPlayer || !target.gameObject.activeInHierarchy))
            {
                mode=CastMode.Spent;
                if (preview) preview.Hide();
                if (pose) pose.Release();
                return;
            }
            // All Dismantle attack variants use the SAME straight, open
            // palm pose. Weak remains trigger/palm forward; Strong aim
            // still uses its target-locked preview and damage paths.
            if(pose)pose.Request(hand,true,true,false,mode==CastMode.Aiming,
                mode==CastMode.Karate ? SignPinch(now) : 0f, mode==CastMode.Claw);
            if(mode==CastMode.Claw){ShrineClawVolley.Hold(hand);return;}
            // Visibility is applied at the projectile spawn, not as a
            // separate casting mode. Both attacks retain their controls.
            if(mode==CastMode.Karate)
            {
                Creature user=Player.local==null?null:Player.local.creature;
                if(!user)return;
                Vector3 handAt=hand.playerHand.transform.position;
                TickHandSign(hand,user,handAt,now);
                // Count only actual grip-held hand displacement relative
                // to the PLAYER, never head rotation or controller twist.
                Vector3 relative=handAt-user.transform.position;
                float sampleDt=lastKarateTick<=0f?0f:now-lastKarateTick;
                lastKarateTick=now;
                if(!karateHasPrevious || sampleDt<.002f || sampleDt>.16f)
                {
                    karatePrevious=relative;
                    karateHasPrevious=true;
                    karateTracking=false;
                    return;
                }
                Vector3 step=relative-karatePrevious;
                karatePrevious=relative;
                if(step.magnitude>.27f)
                {karateTracking=false;return;}
                float speed=step.magnitude/sampleDt;
                if(!karateTracking)
                {
                    // A fast, committed chop rather than a slow flick.
                    if(now<nextKarateAt || speed<.92f)return;
                    Debug.Log("[SHRINE] Karate physical swing started, speed="+
                        speed.ToString("F2")+"m/s");
                    karateStart=relative-step;
                    karatePath=step.magnitude;
                    karatePeak=speed;
                    karateTracking=true;
                    return;
                }
                karatePath+=step.magnitude;
                karatePeak=Mathf.Max(karatePeak,speed);
                Vector3 net=relative-karateStart;
                // Use the committed hand swing as the activation gesture.
                // The CUT TARGET is chosen independently from camera gaze.
                if(net.magnitude<.115f || karatePath<.15f)
                    return;
                karateTracking=false;
                if(karatePeak<.98f ||
                   net.magnitude/Mathf.Max(.001f,karatePath)<.39f)
                {
                    Debug.Log("[SHRINE] Karate swing rejected: net="+
                        net.magnitude.ToString("F2")+"m path="+
                        karatePath.ToString("F2")+"m peak="+
                        karatePeak.ToString("F2")+"m/s");
                    nextKarateAt=now+.12f;return;
                }
                // A formed hand sign only releases when the grip is let go: chops are ignored while it is held.
                if(signFormed){nextKarateAt=now+.12f;return;}
                // Preserve gaze targeting but orient the SLASH by the true
                // hand swing, not by yaw or an arbitrary screen-horizontal axis.
                Camera eye=Camera.main;
                Vector3 travel=eye?eye.transform.forward:user.transform.forward;
                if(travel.sqrMagnitude<.2f)travel=user.transform.forward;
                travel.Normalize();
                Vector3 line=Vector3.ProjectOnPlane(net,travel);
                if(line.sqrMagnitude<.018f)
                    line=Vector3.ProjectOnPlane(hand.PointDir,travel);
                if(line.sqrMagnitude<.018f)
                    line=Vector3.ProjectOnPlane(hand.PalmDir,travel);
                if(line.sqrMagnitude<.018f)
                    line=Vector3.ProjectOnPlane(eye?eye.transform.up:Vector3.up,travel);
                if(line.sqrMagnitude<.018f)
                    line=Vector3.ProjectOnPlane(Vector3.up,travel);
                if(line.sqrMagnitude<.018f)
                    line=Vector3.Cross(travel,Vector3.right);
                line.Normalize();
                // The previous 20cm head-offset launched the 2.6m-wide
                // physics sweep inside the player. Start outside the body.
                Vector3 launch=(eye?eye.transform.position:handAt)+travel*.72f;
                Vector3 gazeOrigin=(eye?eye.transform.position:handAt)+travel*.035f;
                nextKarateAt=now+.7f;
                mode=CastMode.Spent;
                // The invisible attack resolves the looked-at RagdollPart
                // immediately, so missing one fast projectile physics tick
                // cannot silently lose its target-anchored slice decal.
                bool struck=!ShrineDismantleVisibility.VisibleInFlight &&
                    ShrineDismantleProjectile.TryKarateGazeImpact(
                        gazeOrigin,travel,line);
                if(!struck)
                    ShrineDismantleProjectile.SpawnKarate(launch,travel,line);
                ShrineVfx.Launch(launch,travel,true,hand);
                Debug.Log("[SHRINE] Karate gaze direction="+travel+
                    " directNPC="+struck+" swing="+
                    karatePath.ToString("F2")+"m");
                if(pose)pose.Release();
                return;
            }
            if (mode==CastMode.Barrage)
            {
                // Move a real, visible slash forward in world space.
                Vector3 forward=hand.PalmDir;
                if (forward.sqrMagnitude>0.4f && now>=nextLightAt &&
                    weakShotsSent<weakShotsTotal)
                {
                    nextLightAt=now+LightInterval;
                    forward.Normalize();
                    Vector3 axis=Vector3.ProjectOnPlane(hand.PointDir,forward);
                    if (axis.sqrMagnitude<0.03f)
                        axis=Vector3.ProjectOnPlane(
                            hand.playerHand.transform.right,forward);
                    if (axis.sqrMagnitude>0.03f)
                    {
                        // Condensed directed stream. Spread is a slight
                        // physical inaccuracy, not a shotgun cloud.
                        Vector3 right=Vector3.ProjectOnPlane(
                            hand.playerHand.transform.right,forward);
                        if(right.sqrMagnitude<.025f)
                            right=Vector3.Cross(forward,Vector3.up);
                        if(right.sqrMagnitude<.025f)
                            right=Vector3.Cross(forward,Vector3.right);
                        right.Normalize();
                        Vector3 up=Vector3.Cross(forward,right).normalized;
                        const int cuts=1;
                        Vector3 focusedPoint;
                        bool hasFocus=TryWeakFocus(
                            hand.playerHand.transform.position,forward,
                            out focusedPoint);
                        int aimedShots=hasFocus?cuts:0;
                        for(int j=0;j<cuts;j++)
                        {
                            Vector3 travel;
                            if(j<aimedShots)
                            {
                                // A few deliberately aimable distant hits:
                                // converge only toward the NPC directly in
                                // the palm-forward field, with jitter.
                                // Not a lock-on, never tracks after firing.
                                Vector3 jitter=right*UnityEngine.Random.Range(-.025f,.025f)+
                                    up*UnityEngine.Random.Range(-.025f,.025f);
                                travel=(focusedPoint+jitter-
                                    hand.playerHand.transform.position).normalized;
                            }
                            else
                            {
                                float azimuth=UnityEngine.Random.Range(0f,360f)*
                                    Mathf.Deg2Rad;
                                // Half blanket the entire original 48-degree
                                // cone; half densely fill its inner 19 degrees
                                // so the attack still lands from far away.
                                float maxAngle=(weakShotsSent&1)==0?4.5f:2.3f;
                                float angle=maxAngle*
                                    Mathf.Sqrt(UnityEngine.Random.value)*
                                    Mathf.Deg2Rad;
                                Vector3 radial=Mathf.Cos(azimuth)*right+
                                    Mathf.Sin(azimuth)*up;
                                travel=(forward*Mathf.Cos(angle)+
                                    radial*Mathf.Sin(angle)).normalized;
                            }
                            if(Vector3.Dot(travel,forward)<.98f)
                                continue;
                            // Random cut ORIENTATION, not random aim.
                            // World vertical is a stable orthogonal seed;
                            // a uniformly random roll produces horizontal,
                            // diagonal and vertical marks regardless of
                            // how the controller/wrist is rotated.
                            Vector3 baseAxis=Vector3.ProjectOnPlane(
                                Vector3.up,travel);
                            if(baseAxis.sqrMagnitude<.02f)
                                baseAxis=Vector3.ProjectOnPlane(
                                    Vector3.right,travel);
                            if(baseAxis.sqrMagnitude<.02f)continue;
                            Vector3 cutAxis=Quaternion.AngleAxis(
                                UnityEngine.Random.Range(-180f,180f),travel)*
                                baseAxis.normalized;
                            Vector3 start=hand.playerHand.transform.position+
                                travel*.17f+
                                right*UnityEngine.Random.Range(-.018f,.018f)+
                                up*UnityEngine.Random.Range(-.018f,.018f);
                            ShrineDismantleProjectile.SpawnWeak(start,
                                travel,cutAxis,weakShotDamage);
                            ShrineVfx.Launch(start,travel,false,hand);
                        }
                        // Keep the gesture and ordinary Weak-only visual unchanged.
                        // Held trigger sustains subsequent barrages indefinitely;
                        // each shot retains the normal 100 ms spacing, so there
                        // is no unbounded concurrent projectile creation.
                        weakShotsSent++;
                        if(weakShotsSent>=weakShotsTotal)
                        {
                            weakShotsSent=0;
                            // Next volley uses the live finger-test settings.
                            weakShotsTotal=ShrineTechniqueDamage.WeakCount;
                            weakShotDamage=ShrineTechniqueDamage.WeakHP;
                        }
                    }
                }
                return;
            }

            if (!ShrineRuntime.DismantleOn) return;
            if(preview)preview.Tick(hand,ShrineNomad.ShrineFocusTime.Delta);
            float grip=GripStrength(hand.playerHand.controlHand);
            bool gripNow=grip>=.68f;
            if(gripNow && !gripWasDown && now>=nextStrongAt)
            {
                CleaveHitInfo exact;
                if(preview && preview.TryGetImpact(out exact) &&
                   exact.creature==target)
                {
                    if(ShrineDismantleProjectile.TryStrongLocked(exact,.20f,false))
                    {
                        Debug.Log("[SHRINE] Grip slice: lighter 150 HP-at-20F grip cut; preview retained");
                        nextStrongAt=now+.34f;
                        // Grip is a repeatable light cut, not the finishing flick.
                        motion.Reset();
                        hasBodyRelativeVelocity=false;
                        lastTickTime=0f;
                        gripWasDown=true;
                        return;
                    }
                }
            }
            bool gripChanged=gripNow!=gripWasDown;
            gripWasDown=gripNow;
            if(gripNow || gripChanged)
            {
                // Grip squeeze/release movement must not become a heavy flick.
                motion.Reset();hasBodyRelativeVelocity=false;lastTickTime=0f;
                return;
            }
            Vector3 point=hand.PointDir;
            if (point.sqrMagnitude<0.4f) return;
            // Use acceleration of the hand relative to the PLAYER BODY,
            // not world velocity or headset motion. Moving the whole body
            // together with the hand must not trip the attack.
            Vector3 handPosition=hand.playerHand.transform.position;
            Creature owner=Player.local==null?null:Player.local.creature;
            if(!owner)return;
            Vector3 bodyRelative=Quaternion.Inverse(owner.transform.rotation)*
                (handPosition-owner.transform.position);
            float dt=lastTickTime<=0f?0f:now-lastTickTime;
            lastTickTime=now;
            if(dt<=.002f || dt>.10f)
            {
                hasBodyRelativeVelocity=false;
                motion.Reset();
                return;
            }
            motion.Step(bodyRelative,dt);
            Vector3 velocity=motion.Velocity;
            if(!hasBodyRelativeVelocity)
            {
                lastBodyRelativeVelocity=velocity;
                hasBodyRelativeVelocity=true;
                return;
            }
            float acceleration=(velocity-lastBodyRelativeVelocity).magnitude/dt;
            lastBodyRelativeVelocity=velocity;
            // A single quick acceleration is sufficient. No world-speed,
            // travel-distance, direction agreement or consecutive-frame gate.
            const float StrongBodyAcceleration=7.0f;
            if(acceleration<StrongBodyAcceleration || now<nextStrongAt)
                return;
            CleaveHitInfo impact;
            if(!preview || !preview.TryGetImpact(out impact) ||
               !impact.Valid || impact.creature!=target)
            {
                // Preserve the live preview and never spend the attack if
                // the enemy animation invalidated the impact for one frame.
                if(now-lastStrongImpulseWarning>.8f)
                {
                    lastStrongImpulseWarning=now;
                    Debug.LogWarning("[SHRINE] Strong body acceleration "+
                        acceleration.ToString("F1")+
                        " m/s2, awaiting live NPC cut plane");
                }
                return;
            }
            nextStrongAt=now+.80f;
            if(ShrineDismantleProjectile.TryStrongLocked(impact,.60f,true))
            {
                Debug.Log("[SHRINE] Strong BODY ACCELERATION slice: "+
                    acceleration.ToString("F1")+" m/s2");
                mode=CastMode.Spent;
                preview.Hide();
                if(pose)pose.Release();
            }
        }

        // ---- Karate hand sign ------------------------------------------------------------------------
        /// <summary>How far the pinched sign has formed (0 = open Karate palm, 1 = the full sign).</summary>
        private float SignPinch(float now)
        {
            if(signFormed)return 1f;
            if(signFailed || !ShrineAppearanceSettings.KarateHandSign)return 0f;
            // The fingers draw together over the half second it takes to form.
            return Mathf.Clamp01((now-karateBegan)/SignFormSeconds)*.85f;
        }

        /// <summary>Karate's first second: a still hand forms the sign; any real movement makes it an ordinary chop.</summary>
        private void TickHandSign(RagdollHand hand,Creature user,Vector3 handAt,float now)
        {
            if(!ShrineAppearanceSettings.KarateHandSign){signFailed=true;signFormed=false;return;}
            Vector3 sign=SignPoint(hand);
            float held=now-karateBegan;
            if(signFormed)
            {
                ShrineHandSignState.Charging(hand,held,AimingForward(hand),true);
                if(held>=WorldChantSeconds && ShrineAttackSettings.WorldSlashAllowed)
                {
                    // The second charge: three chant beats (Scale of the Dragon, Recoil, Twin Meteors), the hand
                    // shaking harder and harder; at 5s the space round the hand starts to split.
                    float over=WorldSlashSeconds>WorldChantSeconds?Mathf.InverseLerp(WorldChantSeconds,WorldSlashSeconds,held):1f;
                    int beat=Mathf.Min(3,Mathf.FloorToInt(over*3f+.0001f));
                    if(beat>chantBeat){chantBeat=beat;ShrineVfx.WorldChant(sign,hand,beat);}
                    // Shakes while charging; silent once fully charged (it shakes again when shot).
                    if(!worldReady && now>=nextSignBuzz)
                    {
                        nextSignBuzz=now+Mathf.Lerp(.06f,.025f,over);
                        ShrineVfx.Haptic(hand,1f);
                    }
                    ShrineVfx.WorldCharge(sign,hand,over,worldReady);
                    if(held>=WorldLineSeconds)   // the white line the cut will take
                        ShrineWorldWarp.Hold(hand,Mathf.InverseLerp(WorldLineSeconds,WorldSlashSeconds,held),worldReady);
                    if(held>=WorldSlashSeconds && !worldReady)
                    {
                        worldReady=true;ShrineVfx.WorldReady(sign,hand);
                        Debug.Log("[SHRINE] World Cutting Slash ready: let go of the grip to release");
                    }
                    return;
                }
                // Still charging: the rumble climbs to 100% at 2.5s.
                if(now>=nextSignBuzz)
                {
                    nextSignBuzz=now+.08f;
                    ShrineVfx.Haptic(hand,Mathf.Lerp(.2f,1f,Mathf.InverseLerp(SignFormSeconds,SignMaxSeconds,held)));
                }
                ShrineVfx.SignArmed(sign,hand.PalmDir);
                // Fully charged: the completion effect plays once; it stays at full size until you let go.
                if(held>=SignMaxSeconds && !signFull){signFull=true;ShrineVfx.SignFormed(sign,hand);}
                return;
            }
            if(signFailed)return;
            // Body-relative, so walking or turning with the hand held still still counts as still.
            Vector3 local=Quaternion.Inverse(user.transform.rotation)*(handAt-user.transform.position);
            if(!signAnchorSet){signAnchor=local;signAnchorSet=true;}
            if((local-signAnchor).magnitude>SignStillTolerance){signFailed=true;return;}
            float progress=held/SignFormSeconds;
            ShrineHandSignState.Charging(hand,held,AimingForward(hand));
            if(progress<1f){ShrineVfx.SignCharge(sign,hand.PalmDir,progress,hand);return;}
            signFormed=true;chantBeat=0;worldReady=false;
            nextSignBuzz=0f;
            ShrineVfx.Haptic(hand,.5f);
            Debug.Log("[SHRINE] Karate hand sign formed: keep holding to grow it (max 2.5s), let go of the grip to release");
        }

        /// <summary>R64: the Waffle. Returns true while it owns the hand (charging or charged), so the ordinary
        /// trigger and grip handling (which would cancel the sign on a trigger press) is skipped.</summary>
        private bool TickWaffle(RagdollHand hand,bool triggerPressed,float now)
        {
            if(mode!=CastMode.Karate || !signFormed || !worldReady || !ShrineAttackSettings.WorldSlashAllowed)
            {waffleCharging=false;waffleReady=false;return false;}
            bool gripOn=!hand.grabbedHandle && GripStrength(hand.playerHand.controlHand)>=.45f;
            if(!waffleCharging && !waffleReady)
            {
                if(!(triggerPressed && gripOn))return false;
                waffleCharging=true;waffleBegan=now;nextSignBuzz=0f;
                Debug.Log("[SHRINE] Waffle charging: keep holding the trigger for "+WaffleSeconds+"s");
            }
            // Both let go: it launches (the plain World Cutting Slash if the grid had not finished growing).
            if(!triggerPressed && !gripOn){FireHandSign(hand,now);ResetCasting();return true;}
            if(waffleCharging)
            {
                float progress=Mathf.Clamp01((now-waffleBegan)/WaffleSeconds);
                if(!triggerPressed && progress<1f)
                {
                    // Trigger let go early with the grip still held: back to the charged World Cutting Slash.
                    waffleCharging=false;ShrineWorldWaffle.End();
                    Debug.Log("[SHRINE] Waffle cancelled (trigger let go before it finished)");
                    return false;
                }
                if(now>=nextSignBuzz){nextSignBuzz=now+Mathf.Lerp(.07f,.03f,progress);ShrineVfx.Haptic(hand,Mathf.Lerp(.4f,1f,progress));}
                ShrineWorldWaffle.Hold(hand,progress,false);
                if(progress>=1f)
                {
                    waffleCharging=false;waffleReady=true;
                    ShrineVfx.WorldReady(SignPoint(hand),hand);
                    Debug.Log("[SHRINE] Waffle ready: let go of trigger and grip to launch it");
                }
            }
            if(waffleReady)ShrineWorldWaffle.Hold(hand,1f,true);
            // Keep the sign and the World Cutting Slash's line up while the grid grows.
            ShrineHandSignState.Charging(hand,now-karateBegan,AimingForward(hand),true);
            ShrineWorldWarp.Hold(hand,1f,true);
            if(pose)pose.Request(hand,true,true,false,false,1f,false);
            return true;
        }

        /// <summary>R66: the Cube. Grip held (the Karate hand), then the trigger held 0.2s with the hand down at your
        /// side: whoever you look at is diced (ShrineCube). It owns the rest of that trigger press either way, so it never
        /// falls through into the ordinary trigger casts. A charged World Cutting Slash takes the Waffle instead.</summary>
        private bool TickCube(RagdollHand hand,bool triggerPressed,float now)
        {
            if(!triggerPressed){cubeHoldStart=-1f;cubeDone=false;return false;}
            if(cubeDone)return true;
            if(mode!=CastMode.Karate || hand.grabbedHandle)return false;
            if(GripStrength(hand.playerHand.controlHand)<.45f || !HandAtSide(hand)){cubeHoldStart=-1f;return false;}
            if(cubeHoldStart<0f){cubeHoldStart=now;ShrineVfx.Haptic(hand,.15f);}
            if(now-cubeHoldStart<CubeHold)return true;
            cubeDone=true;
            bool cast=ShrineCube.TryCast(hand);
            if(cast){ResetCasting();cubeDone=true;}
            return true;
        }

        /// <summary>R67: the Karate barrage. Owns the trigger while the formed sign is held out (not at your side,
        /// not with the World Cutting Slash charged - that is the Waffle): 8 Karate Dismantles a second for as long as
        /// the trigger is held, each aimed within 4.5 degrees of your gaze and cut at a random angle. Letting go of
        /// the trigger stops it; the sign stays up.</summary>
        private bool TickKarateBarrage(RagdollHand hand,bool triggerPressed,float now)
        {
            if(!triggerPressed || mode!=CastMode.Karate || !signFormed || worldReady || hand.grabbedHandle ||
               GripStrength(hand.playerHand.controlHand)<.45f || HandAtSide(hand))
            {
                if(barrageOn){barrageOn=false;Debug.Log("[SHRINE] Karate barrage stopped");}
                return false;
            }
            if(!barrageOn){barrageOn=true;nextBarrageShot=now;Debug.Log("[SHRINE] Karate barrage: "+BarrageRate+" Karate Dismantles a second");}
            Camera eye=Camera.main;
            if(eye)
            {
                int guard=0;
                while(now>=nextBarrageShot && guard++<3)
                {
                    nextBarrageShot+=1f/BarrageRate;
                    if(now-nextBarrageShot>.5f)nextBarrageShot=now+1f/BarrageRate;
                    FireBarrageShot(hand,eye);
                }
            }
            ShrineHandSignState.Charging(hand,now-karateBegan,AimingForward(hand),true);
            if(pose)pose.Request(hand,true,true,false,false,1f,false);
            return true;
        }
        private float BR(){return (float)barrageRandom.NextDouble();}
        private void FireBarrageShot(RagdollHand hand,Camera eye)
        {
            Vector3 look=eye.transform.forward;
            // where: within the spread cone round the gaze; how: a random cut angle round that direction
            Vector3 perp=Vector3.Cross(look,Vector3.up);if(perp.sqrMagnitude<.01f)perp=eye.transform.right;
            Vector3 travel=Quaternion.AngleAxis(BR()*360f,look)*(Quaternion.AngleAxis(Mathf.Sqrt(BR())*BarrageSpreadDegrees,perp.normalized)*look);
            travel.Normalize();
            Vector3 line=Quaternion.AngleAxis(BR()*180f,travel)*Vector3.ProjectOnPlane(Vector3.up,travel).normalized;
            if(line.sqrMagnitude<.5f)line=Vector3.ProjectOnPlane(eye.transform.right,travel).normalized;
            Vector3 launch=eye.transform.position+travel*.72f;
            Vector3 gazeOrigin=eye.transform.position+travel*.035f;
            bool struck=!ShrineDismantleVisibility.VisibleInFlight &&
                ShrineDismantleProjectile.TryKarateGazeImpact(gazeOrigin,travel,line);
            if(!struck)ShrineDismantleProjectile.SpawnKarate(launch,travel,line);
            ShrineVfx.Launch(launch,travel,true,hand);
        }

        /// <summary>The hand hanging down by your hip: below the chest, beside the body and not pushed forward
        /// (measured from your head, turned with it).</summary>
        private static bool HandAtSide(RagdollHand hand)
        {
            Camera cam=Camera.main;
            if(!cam || !hand || !hand.playerHand)return false;
            Quaternion yaw=Quaternion.Euler(0f,cam.transform.eulerAngles.y,0f);
            Vector3 local=Quaternion.Inverse(yaw)*(hand.playerHand.transform.position-cam.transform.position);
            return local.y<-.40f && local.y>-1.30f && Mathf.Abs(local.x)<.50f && local.z<.25f && local.z>-.35f;
        }

        /// <summary>The hand held out in front, pointing roughly where you look (clearly aiming).</summary>
        private static bool AimingForward(RagdollHand hand)
        {
            Camera eye=Camera.main;
            if(!eye || !hand)return false;
            Vector3 toHand=hand.playerHand.transform.position-eye.transform.position;
            return Vector3.Dot(toHand,eye.transform.forward)>.25f && Vector3.Dot(hand.PointDir.normalized,eye.transform.forward)>.45f;
        }

        /// <summary>The cut line for a charged sign: along the flat of the hand (level for a flat hand, vertical
        /// for a hand on its side), square to the travel direction. Level when aiming is off.</summary>
        private static Vector3 SignAxis(RagdollHand hand,Vector3 travel)
        {
            if(ShrineAppearanceSettings.AimHandSign && hand)
            {
                Vector3 a=Vector3.Cross(hand.PalmDir,travel);
                a=Vector3.ProjectOnPlane(a,travel);
                if(a.sqrMagnitude>.04f)return a.normalized;
            }
            return Vector3.zero;   // level (worked out by the slash)
        }

        /// <summary>Between the thumb and index tips (the pinch), else the palm.</summary>
        private static Vector3 SignPoint(RagdollHand hand)
        {
            try
            {
                RagdollHand.Finger index=hand.GetFinger(HandPoseData.FingerType.Index);
                RagdollHand.Finger thumb=hand.GetFinger(HandPoseData.FingerType.Thumb);
                if(index!=null && index.tip && thumb!=null && thumb.tip)
                    return (index.tip.position+thumb.tip.position)*.5f;
            }
            catch(Exception){}
            return ShrineDomainShared.Palm(hand);
        }

        /// <summary>Releases the hand sign: a level 25m Dismantle along the gaze (never tilted by the hand).</summary>
        private void FireHandSign(RagdollHand hand,float now)
        {
            float rawHeld=now-karateBegan;
            float held=Mathf.Clamp(rawHeld,SignFormSeconds,SignMaxSeconds);
            bool world=worldReady && ShrineAttackSettings.WorldSlashAllowed && rawHeld>=WorldSlashSeconds;
            bool waffle=world && waffleReady;
            signFormed=false;signFailed=true;worldReady=false;chantBeat=0;
            waffleCharging=false;waffleReady=false;
            ShrineHandSignState.Stop();
            if(world)ShrineWorldWarp.Release();else ShrineWorldWarp.End();
            if(waffle)ShrineWorldWaffle.Release();else ShrineWorldWaffle.End();
            Creature user=Player.local==null?null:Player.local.creature;
            Camera eye=Camera.main;
            Vector3 travel=eye?eye.transform.forward:(user?user.transform.forward:hand.PointDir);
            if(travel.sqrMagnitude<.2f)return;
            travel.Normalize();
            Vector3 origin=eye?eye.transform.position:hand.playerHand.transform.position;
            Vector3 aim=SignAxis(hand,travel);
            if(world)
            {
                nextKarateAt=now+1.5f;
                mode=CastMode.Spent;
                if(pose)pose.Release();
                if(waffle)ShrineWorldSlash.LaunchWaffle(origin,travel,aim,hand);
                else ShrineWorldSlash.Launch(origin,travel,aim,hand);
                return;
            }
            ShrineHandSignSlash.Launch(origin+travel*1.1f,travel,hand,
                ShrineHandSignSlash.WidthForHold(held),ShrineHandSignSlash.ThicknessForHold(held),aim);
            nextKarateAt=now+.9f;
            mode=CastMode.Spent;
            if(pose)pose.Release();
            Debug.Log("[SHRINE] Karate hand sign released after "+held.ToString("F2")+"s: "+
                ShrineHandSignSlash.WidthForHold(held).ToString("F1")+"m level Dismantle along "+travel.ToString("F2"));
        }

        private static bool TryAcquire(Vector3 palm,Vector3 facing,
            out Creature creature,out Collider collider,out Vector3 contact)
        {
            creature=null;collider=null;contact=Vector3.zero;
            ShrineCollisionResolver.Hit hit=ShrineCollisionResolver.Trace(
                palm+facing.normalized*.06f,facing,110f,.13f,.025f,true);
            if(hit.kind!=ShrineCollisionResolver.Kind.Creature)return false;
            creature=hit.creature;collider=hit.collider;contact=hit.point;
            return true;
        }
        public override void Unload()
        {
            ResetCasting();
            if (pose) { UnityEngine.Object.Destroy(pose);pose=null; }
            if (preview) { UnityEngine.Object.Destroy(preview.gameObject);preview=null; }
            if (driver) { UnityEngine.Object.Destroy(driver);driver=null; }
            trackedHand=null;
            base.Unload();
        }
    }

    /// <summary>Surface-projected visualization on actual NPC ragdoll
    /// colliders. Collision surfaces approximate rather than equal skin mesh;
    /// gameplay uses exactly the central selected contact point/axis.</summary>
    internal sealed class ShrineDismantleAimPreview : MonoBehaviour
    {
        private Creature target;
        private Collider anchor;
        private Vector3 localAnchor;
        private Vector3 anchorFace;
        private float neutralYaw,neutralPitch,neutralRoll;
        private float smoothX,smoothY,smoothRoll;
        private float previewNextAt;
        private CleaveHitInfo impact;
        private readonly LineRenderer[] lines=new LineRenderer[8];
        private readonly LineRenderer[] outlines=new LineRenderer[8];
        private static readonly RaycastHit[] SurfaceHits=new RaycastHit[96];
        private Material lineMaterial;
        private Material outlineMaterial;
        private bool active;
        private const int Samples=25;
        private readonly Vector3[] points=new Vector3[Samples];
        private readonly bool[] valid=new bool[Samples];

        private void Awake()
        {
            Shader shader=Shader.Find("Sprites/Default");
            if (!shader) shader=Shader.Find("Unlit/Transparent");
            if (!shader) shader=Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!shader) { Debug.LogWarning("[SHRINE] No preview shader");return; }
            Debug.Log("[SHRINE] Strong preview shader: "+shader.name);
            lineMaterial=new Material(shader);
            lineMaterial.color=new Color(.006f,.006f,.006f,.99f);
            lineMaterial.renderQueue=4002;
            outlineMaterial=new Material(shader);
            outlineMaterial.color=new Color(.95f,.96f,1f,.85f);
            outlineMaterial.renderQueue=4001;
            for(int i=0;i<lines.Length;i++)
            {
                GameObject child=new GameObject("Wound preview segment "+i);
                child.transform.SetParent(transform,false);
                LineRenderer line=child.AddComponent<LineRenderer>();
                line.sharedMaterial=lineMaterial;
                line.useWorldSpace=true;
                // Lens-shaped ink stroke: needle-sharp ends, a full belly - like a fresh cut.
                line.widthCurve=new AnimationCurve(new Keyframe(0f,.05f),new Keyframe(.18f,.7f),new Keyframe(.5f,1f),new Keyframe(.82f,.7f),new Keyframe(1f,.05f));
                line.widthMultiplier=.0055f;
                line.alignment=LineAlignment.View;
                line.sortingOrder=1010;
                line.numCornerVertices=2;
                line.numCapVertices=1;
                line.positionCount=0;
                lines[i]=line;
                GameObject border=new GameObject("Fine white outline "+i);
                border.transform.SetParent(transform,false);
                LineRenderer edge=border.AddComponent<LineRenderer>();
                edge.sharedMaterial=outlineMaterial;
                edge.useWorldSpace=true;
                edge.widthCurve=new AnimationCurve(new Keyframe(0f,.1f),new Keyframe(.18f,.75f),new Keyframe(.5f,1f),new Keyframe(.82f,.75f),new Keyframe(1f,.1f));
                edge.widthMultiplier=.009f;
                edge.alignment=LineAlignment.View;
                edge.numCornerVertices=4;
                edge.numCapVertices=4;
                edge.positionCount=0;
                // Thin silver hairline behind ink: clean, readable in VR.
                // Both follow identical projected sample points.
                edge.sortingOrder=line.sortingOrder-1;
                outlines[i]=edge;
            }
        }
        public void Hide()
        {
            active=false;
            anchor=null;
            impact=default(CleaveHitInfo);
            for(int i=0;i<lines.Length;i++) {
                if(lines[i]) lines[i].positionCount=0;
                if(outlines[i]) outlines[i].positionCount=0;
            }
        }
        public void Begin(Creature creature,RaycastHit entry,RagdollHand hand)
        { Begin(creature,entry.collider,entry.point,hand); }
        public void Begin(Creature creature,Collider entry,Vector3 point,RagdollHand hand)
        {
            Hide();
            if (!creature || !entry || !hand) return;
            target=creature;
            anchor=entry;
            localAnchor=anchor.transform.InverseTransformPoint(anchor.bounds.center);
            smoothX=smoothY=smoothRoll=0f;
            Vector3 centre=anchor.transform.TransformPoint(localAnchor);
            Vector3 toward=(centre-hand.playerHand.transform.position).normalized;
            Vector3 right=Vector3.Cross(Vector3.up,toward).normalized;
            if (right.sqrMagnitude<0.05f) right=Vector3.right;
            Vector3 up=Vector3.Cross(toward,right).normalized;
            Vector3 back=(-hand.PalmDir).normalized;
            neutralYaw=Mathf.Atan2(Vector3.Dot(back,right),
                Vector3.Dot(back,toward))*Mathf.Rad2Deg;
            neutralPitch=Mathf.Atan2(Vector3.Dot(back,up),
                Vector3.Dot(back,toward))*Mathf.Rad2Deg;
            Vector3 finger=Vector3.ProjectOnPlane(hand.PointDir,toward);
            anchorFace=finger.sqrMagnitude>0.01f ? finger.normalized : up;
            neutralRoll=Vector3.SignedAngle(up,anchorFace,toward);
            active=true;
            previewNextAt=-100f;
            Tick(hand,.017f);
            // Never silently accept a target if no visible preview was
            // created. Use the known correct hit collider/point/normal
            // as a straight on-target fallback for this Quest mesh.
            if(!impact.Valid)AttachFallback(entry,point,hand);
        }

        private void AttachFallback(Collider entry,Vector3 point,RagdollHand hand)
        {
            if(!active || !entry)return;
            RagdollPart part=entry.GetComponentInParent<RagdollPart>();
            if(!part || !part.ragdoll || part.ragdoll.creature!=target)return;
            Vector3 normal=(CameraPosition(hand)-point).normalized;
            if(normal.sqrMagnitude<.05f)
                normal=(hand.transform.position-entry.bounds.center).normalized;
            Vector3 axis=Vector3.ProjectOnPlane(hand.PointDir,normal);
            if(axis.sqrMagnitude<.04f)
                axis=Vector3.ProjectOnPlane(Vector3.up,normal);
            if(axis.sqrMagnitude<.04f)
                axis=Vector3.ProjectOnPlane(Vector3.right,normal);
            if(axis.sqrMagnitude<.04f)return;
            normal.Normalize();axis.Normalize();
            Vector3 centre=entry.enabled?entry.ClosestPoint(point):point;
            if(!entry.enabled)centre=entry.bounds.center;
            CleaveHitInfo proposed=CleaveHitBus.Create(target,part,
                entry,centre,normal,axis,true);
            if(!proposed.Valid)return;
            anchor=entry;
            const int count=15;
            if(lines[0])lines[0].positionCount=count;
            if(outlines[0])outlines[0].positionCount=count;
            for(int i=0;i<count;i++)
            {
                float amount=(i-(count-1)*.5f)*.082f;
                // Two centimetres off the collider is more reliable
                // than projecting an invisible line inside the skin.
                Vector3 world=centre+axis*amount+normal*.020f;
                if(lines[0])lines[0].SetPosition(i,world);
                if(outlines[0])outlines[0].SetPosition(i,world);
            }
            impact=proposed;
            // Acquisition fallback lasts one frame. Subsequent Tick calls
            // continuously sample the original wrist-controlled surface.

            Debug.Log("[SHRINE] Strong initial fallback; dynamic aim resumes");
        }
        public void Tick(RagdollHand hand,float dt)
        {
            // After acquisition, the cut remains on the same target body
            // part even when either the target or caster moves. Avoid
            // sampling a different plane every frame or following the HMD.
            // Run the ORIGINAL live wrist/hand targeting math on EVERY
            // frame. The former latch forced a static first-hit plane.
            // Keep the same NPC target, but do not freeze the cut position.

            if (!active || !target || !anchor || !hand ||
                !target.gameObject.activeInHierarchy)
            {
                Hide();return;
            }
            Vector3 centre=anchor.transform.TransformPoint(localAnchor);
            Vector3 toward=(centre-hand.playerHand.transform.position).normalized;
            if (toward.sqrMagnitude<0.5f) {Hide();return;}
            Vector3 right=Vector3.Cross(Vector3.up,toward).normalized;
            if (right.sqrMagnitude<0.05f) right=Vector3.right;
            Vector3 up=Vector3.Cross(toward,right).normalized;
            Vector3 back=(-hand.PalmDir).normalized;
            // Turning your hand toward yourself cancels the preview; it does
            // not silently switch to light barrage or generate a weak slash.
            if (Vector3.Dot(back,toward)<0.28f)
            {
                for(int i=0;i<lines.Length;i++) {
                    if(lines[i])lines[i].positionCount=0;
                    if(outlines[i])outlines[i].positionCount=0;
                }
                impact=default(CleaveHitInfo);
                return;
            }
            float yaw=Mathf.Atan2(Vector3.Dot(back,right),
                Vector3.Dot(back,toward))*Mathf.Rad2Deg;
            float pitch=Mathf.Atan2(Vector3.Dot(back,up),
                Vector3.Dot(back,toward))*Mathf.Rad2Deg;
            Vector3 finger=Vector3.ProjectOnPlane(hand.PointDir,toward);
            float roll=finger.sqrMagnitude>0.01f
                ? Vector3.SignedAngle(up,finger.normalized,toward) : neutralRoll;
            float aimX=Mathf.Clamp(Mathf.DeltaAngle(neutralYaw,yaw)*0.018f,-0.48f,0.48f);
            float aimY=Mathf.Clamp(Mathf.DeltaAngle(neutralPitch,pitch)*0.023f,-0.82f,0.82f);
            float aimRoll=Mathf.DeltaAngle(neutralRoll,roll);
            float lerp=Mathf.Clamp01(Mathf.Max(dt,0.005f)*13f);
            smoothX=Mathf.Lerp(smoothX,aimX,lerp);
            smoothY=Mathf.Lerp(smoothY,aimY,lerp);
            smoothRoll=Mathf.LerpAngle(smoothRoll,aimRoll,lerp);
            if (Time.unscaledTime<previewNextAt) return;
            previewNextAt=Time.unscaledTime+0.035f;
            Vector3 mid=centre+right*smoothX+up*smoothY;
            Vector3 tangent=(right*Mathf.Cos(smoothRoll*Mathf.Deg2Rad)+
                             up*Mathf.Sin(smoothRoll*Mathf.Deg2Rad)).normalized;
            Vector3 view=(centre-CameraPosition(hand)).normalized;
            if (view.sqrMagnitude<0.5f) view=toward;
            const float step=0.054f;
            int half=Samples/2;
            impact=default(CleaveHitInfo);
            Vector3 normalAtCentre=Vector3.zero;
            RaycastHit centreHit;
            if(FindSurface(mid,view,out centreHit))
                normalAtCentre=centreHit.normal.normalized;
            int nearest=int.MaxValue;
            // Restored old surface-following aim line; edge limits prevent
            // large jumps and the black ribbon wrapping all around a body.
            for(int i=0;i<Samples;i++)
            {
                RaycastHit hit;
                Vector3 ideal=mid+tangent*((i-half)*step);
                valid[i]=FindSurface(ideal,view,out hit);
                if(!valid[i])continue;
                if(normalAtCentre.sqrMagnitude>.5f &&
                    Vector3.Dot(normalAtCentre,hit.normal.normalized)<.70f)
                {
                    valid[i]=false;
                    continue;
                }
                points[i]=hit.point+hit.normal*.020f;
                int err=Math.Abs(i-half);
                if(err>=nearest)continue;
                RagdollPart part=hit.collider.GetComponentInParent<RagdollPart>();
                if(!part || !part.ragdoll || part.ragdoll.creature!=target)continue;
                CleaveHitInfo candidate=CleaveHitBus.Create(target,part,
                    hit.collider,hit.point,hit.normal,tangent,true);
                if(!candidate.Valid)continue;
                impact=candidate;
                nearest=err;
            }
            int segment=0;
            // Keep the two cleanest continuous sections; discard fragments.
            for(int i=0;i<Samples && segment<2;)
            {
                if(!valid[i]){i++;continue;}
                int from=i;
                while(i<Samples && valid[i] &&
                    (i==from || Vector3.Distance(points[i-1],points[i])<.085f))
                    i++;
                int n=i-from;
                if(n<3){if(i==from)i++;continue;}
                LineRenderer line=lines[segment];
                LineRenderer border=outlines[segment];
                segment++;
                line.positionCount=n;
                border.positionCount=n;
                for(int k=0;k<n;k++)
                {
                    line.SetPosition(k,points[from+k]);
                    border.SetPosition(k,points[from+k]);
                }
            }
            for(int i=segment;i<lines.Length;i++)
            {
                if(lines[i])lines[i].positionCount=0;
                if(outlines[i])outlines[i].positionCount=0;
            }
            // Distant Quest NPC LOD may have native ColliderGroup components
            // but no physics Raycast hit. Preserve the live wrist plane using
            // a real collider, never an arbitrary damage-only target.
            if(!impact.Valid && anchor)
                AttachFallback(anchor,anchor.transform.TransformPoint(localAnchor),hand);
        }

        private static Vector3 CameraPosition(RagdollHand hand)
        {
            Camera cam=Camera.main;
            return cam ? cam.transform.position : hand.playerHand.transform.position;
        }
        private bool FindSurface(Vector3 ideal,Vector3 look,out RaycastHit closest)
        {
            closest=default(RaycastHit);
            Ray ray=new Ray(ideal-look*1.15f,look);
            int count=Physics.RaycastNonAlloc(ray,SurfaceHits,2.3f,~0,
                QueryTriggerInteraction.Ignore);
            float min=float.MaxValue;
            for(int i=0;i<count;i++)
            {
                Collider c=SurfaceHits[i].collider;
                if (!c)continue;
                RagdollPart part=c.GetComponentInParent<RagdollPart>();
                if (!part || !part.ragdoll || part.ragdoll.creature!=target)continue;
                if (!c.GetComponentInParent<ColliderGroup>())continue;
                if (SurfaceHits[i].distance>=min)continue;
                min=SurfaceHits[i].distance;
                closest=SurfaceHits[i];
            }
            return min<float.MaxValue;
        }
        public bool TryGetImpact(out CleaveHitInfo hit)
        {
            hit=impact;
            // A sleeping distant collider may not respond to FindSurface.
            // Keep the actual native part, not a fabricated target, as backup.
            return active && hit.Valid && hit.creature==target;
        }
        private void OnDestroy()
        {
            if (lineMaterial) UnityEngine.Object.Destroy(lineMaterial);
            if (outlineMaterial) UnityEngine.Object.Destroy(outlineMaterial);
        }
    }

    /// <summary>Eight real native sword hits per second on ONE locked NPC.
    /// Native blade wounds, not Zandatsu mesh cutting, so no limb severing.</summary>
    internal static class ShrineDismantleBarrage
    {
        public static bool TryLightSlash(Creature creature,Collider[] colliders,bool domainVisualOnly=false)
        {
            if (!creature || colliders==null || colliders.Length==0 ||
                !creature.gameObject.activeInHierarchy)return false;
            bool bloodStarted=false;
            for(int attempt=0;attempt<24;attempt++)
            {
                Collider c=colliders[UnityEngine.Random.Range(0,colliders.Length)];
                if(!c || !c.enabled || c.isTrigger ||
                    !c.GetComponentInParent<ColliderGroup>())continue;
                RagdollPart part=c.GetComponentInParent<RagdollPart>();
                if(!part || !part.ragdoll || part.ragdoll.creature!=creature)continue;
                Bounds bounds=c.bounds;
                Vector3 outward=UnityEngine.Random.onUnitSphere;
                Vector3 start=bounds.center+outward*(bounds.extents.magnitude+0.40f);
                RaycastHit surface;
                if(!c.Raycast(new Ray(start,-outward),out surface,
                    bounds.extents.magnitude*2f+0.85f))continue;
                Vector3 axis=Vector3.Cross(surface.normal,
                    UnityEngine.Random.onUnitSphere);
                if (axis.sqrMagnitude<0.05f)continue;
                axis.Normalize();
                CleaveHitInfo hit=CleaveHitBus.Create(creature,part,c,
                    surface.point,surface.normal,axis,false,true);
                if (!hit.Valid)continue;
                hit.visualLengthMultiplier=1.5f;
                hit.visualThicknessMultiplier=1.5f;
                if(domainVisualOnly)
                {
                    if(!bloodStarted){CleaveNativeBleeding.TryBleed(hit,2.5f);bloodStarted=true;}
                    if(ShrineDomainSkinCuts.TryReveal(hit))return true;
                    continue;
                }
                bool landed=false;
                try
                {
                    // Explicitly show the game's DEEP native flesh reveal.
                    // Damage remains 0.75HP; this cannot dismember.
                    bool revealed;
                    ShrineFurnaceMarks.MarkDismantle(hit.creature);
                    landed=CleaveNativeSwordSlash.TrySlashWithReveal(
                        ref hit,0.75f,9f,2.5f,out revealed,false);
                    // The sword adapter may damage health even when its
                    // reveal catalog item failed to paint Quest skin.
                    // Attempt the dedicated native skin-reveal effect once,
                    // using the actual touched ragdoll part and collision.
                    if(!revealed)revealed=ShrineDomainSkinCuts.TryReveal(hit);
                    if(revealed)
                    {
                        CleaveHitBus.Minor(hit);
                        CleaveV1Cosmetics.PlayMinorCut(hit.position);
                        return true;
                    }
                    // Do not apply repeated HP hits if reveal alone failed.
                    if(landed)return false;
                }
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE] Light Dismantle hit: "+e.Message);
                }
                // On failure continue searching real ragdoll surfaces;
                // v0.8.86 stopped after the first unsuccessful collider.
            }
            return false;
        }
    }
}
