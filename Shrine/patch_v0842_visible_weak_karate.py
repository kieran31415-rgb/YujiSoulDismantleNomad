#!/usr/bin/env python3
"""v0.8.42: selectable invisible/visible Weak and genuine palm-karate
mesh-cut projectiles. Apply to exact patched v0.8.41 source.
Double-tap FREE hand grip (trigger released) to cycle three modes.
"""
from pathlib import Path
root=Path("Shrine/src/src")
def rep(name,a,b):
    p=root/name
    s=p.read_text()
    n=s.count(a)
    assert n==1,(name,a[:115],n)
    p.write_text(s.replace(a,b,1))
def slice_replace(name,begin,end,replacement):
    p=root/name;s=p.read_text()
    assert s.count(begin)==1,(name,begin[:80],s.count(begin))
    assert s.count(end)==1,(name,end[:80],s.count(end))
    a=s.index(begin);b=s.index(end,a)
    p.write_text(s[:a]+replacement+s[b:])

p="Dismantle/Combat/ShrineDismantleProjectile.cs"
rep(p,
    "namespace ShrineNomad\n{\n",
    """namespace ShrineNomad
{
    internal enum ShrineDismantleFlightKind
    {
        InvisibleWeak,
        VisibleWeak,
        KarateMesh
    }

""")
rep(p,
    "        private bool strong;\n",
    """        private bool strong;
        private ShrineDismantleFlightKind kind;
        private ShrineDismantleFlightVisual flyingArt;
""")
slice_replace(p,
    """        public static void Spawn(Vector3 start, Vector3 direction, Vector3 cut,
            bool isStrong)
        {""",
    """        private void Retire()
        {""",
    """        // Preserve existing callers; new modes use explicit typed entrypoints.
        public static void Spawn(Vector3 start, Vector3 direction, Vector3 cut,
            bool isStrong)
        {
            SpawnKind(start,direction,cut,isStrong ?
                ShrineDismantleFlightKind.KarateMesh :
                ShrineDismantleFlightKind.InvisibleWeak);
        }

        internal static void SpawnVisibleWeak(Vector3 start,Vector3 direction,Vector3 cut)
        {
            SpawnKind(start,direction,cut,ShrineDismantleFlightKind.VisibleWeak);
        }
        internal static void SpawnKarate(Vector3 start,Vector3 direction,Vector3 cut)
        {
            SpawnKind(start,direction,cut,ShrineDismantleFlightKind.KarateMesh);
        }
        private static void SpawnKind(Vector3 start,Vector3 direction,Vector3 cut,
            ShrineDismantleFlightKind style)
        {
            bool cutting=style==ShrineDismantleFlightKind.KarateMesh;
            if(!ShrineRuntime.CanWeak || (cutting && !ShrineRuntime.CanStrongDismantle))
                return;
            if(direction.sqrMagnitude<.4f || cut.sqrMagnitude<.05f)return;
            ShrineDismantleProjectile projectile=null;
            if(!cutting)
            {
                while(WeakPool.Count>0 && !projectile)
                {
                    ShrineDismantleProjectile old=WeakPool.Pop();
                    if(old && old.gameObject && !old.gameObject.activeSelf)
                        projectile=old;
                }
            }
            GameObject go;
            if(projectile)go=projectile.gameObject;
            else
            {
                go=new GameObject(cutting ? "SHRINE Flying Karate Mesh Cut" :
                    "SHRINE Moving Weak Dismantle");
                projectile=go.AddComponent<ShrineDismantleProjectile>();
            }
            go.transform.position=start;
            projectile.Begin(start,direction.normalized,cut.normalized,style);
            go.SetActive(true);
        }

        private void Begin(Vector3 start,Vector3 direction,Vector3 cut,
            ShrineDismantleFlightKind attackKind)
        {
            kind=attackKind;
            strong=attackKind==ShrineDismantleFlightKind.KarateMesh;
            forward=direction;
            cutAxis=Vector3.ProjectOnPlane(cut,direction).normalized;
            previous=start;
            speed=strong?32f:34f;
            expiry=Time.time+LifeSeconds;
            weakLastPhysicsAt=Time.time;
            weakNextPhysicsAt=Time.time+
                UnityEngine.Random.Range(0f,.052f);
            if(kind!=ShrineDismantleFlightKind.InvisibleWeak)
            {
                if(!flyingArt)
                    flyingArt=gameObject.AddComponent<ShrineDismantleFlightVisual>();
                flyingArt.Configure(strong,forward,cutAxis);
            }
            else if(flyingArt) flyingArt.Hide();
        }

""")
# New flying slash is a broad HORIZONTAL cutting span in its local X,
# correctly aligned to hand travel. Existing invisible BoxCast stays intact.
rep(p,
    """            Quaternion plane=Quaternion.LookRotation(forward,cutAxis);
            Vector3 halfExtent=new Vector3(0.018f,strong ? 0.35f : 0.16f,0.025f);""",
    """            Quaternion plane;
            Vector3 halfExtent;
            if(kind==ShrineDismantleFlightKind.InvisibleWeak)
            {
                plane=Quaternion.LookRotation(forward,cutAxis);
                halfExtent=new Vector3(.018f,.16f,.025f);
            }
            else
            {
                Vector3 axisUp=Vector3.Cross(forward,cutAxis);
                if(axisUp.sqrMagnitude<.02f)axisUp=Vector3.up;
                plane=Quaternion.LookRotation(forward,axisUp.normalized);
                // Actual local X spans the VISIBLE mesh, not its thin edge.
                halfExtent=new Vector3(strong?1.20f:.81f,.032f,.035f);
            }""")
# On visible weak: no black/white slash flash on the struck NPC.
# Keep native physical flesh wound, its own blood, and cut sound.
rep(p,
    """            // Cleave's exact slash ribbon and impact audio were already played
            // once at contact; no late replay after Zandatsu part destruction.
            if (!landed) return;""",
    """            // Exactly one contact. The flying slash itself disappears.
            if (!landed) return;""")
start="""            // Cleave's existing animated black/white slash and matching cut audio
            // are contact cosmetics, NOT damage."""
end="""            // Exactly one contact. The flying slash itself disappears."""
replacement="""            if(kind==ShrineDismantleFlightKind.KarateMesh)
            {
                // Genuine Zandatsu geometry cut, not a damage-only illusion.
                // The mesh cutting plane is the recorded hand TRANSLATION,
                // projected into the ACTUAL contacted body surface.
                try
                {
                    bool severed=ZandatsuScript.TryCleave(target,part,
                        hit.point,surfaceAxis,surfaceNormal);
                    if(severed)
                        CleaveV1Cosmetics.PlayCut(hit.point);
                    else
                        Debug.LogWarning("[SHRINE] Karate slash contacted a "+
                            "mesh but Zandatsu rejected this surface/part");
                }
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE] Karate mesh-cut failure: "+e.Message);
                }
                return;
            }
            if(kind==ShrineDismantleFlightKind.VisibleWeak)
            {
                // Same native weak damage/blood/skin wound as invisible
                // Weak Dismantle. NO CleaveHitBus.Minor, so there is no
                // second black/white slash spawning on the enemy.
                try
                {
                    CleaveV1Cosmetics.PlayMinorCut(hit.point);
                    CleaveNativeSwordSlash.TrySlash(
                        ref info,.75f,1f,.45f,true);
                }
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE] Flying weak contact: "+e.Message);
                }
                return;
            }
            // Only the original invisible mode draws on-target hit ribbons.
            try
            {
                CleaveHitBus.Minor(info);
                CleaveV1Cosmetics.PlayMinorCut(hit.point);
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] Invisible weak impact VFX: "+e.Message);
            }
            try
            {
                CleaveNativeSwordSlash.TrySlash(ref info,.75f,1f,.45f,true);
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] Invisible weak wound: "+e.Message);
            }
"""
slice_replace(p,start,end,replacement)
rep(p,
    """            // Exactly one contact. The flying slash itself disappears.
            if (!landed) return;""",
    """            // Single validated impact; no second target or repeat.""")

# SPELL / HAND MODES
p="Dismantle/Combat/ShrineDismantleSpell.cs"
rep(p,
    "private enum CastMode { Idle, Aiming, Barrage, Spent, Blocked }",
    """private enum CastMode { Idle, Aiming, Barrage, VisibleWeak, Karate, Spent, Blocked }
        private enum Style { InvisibleWeak, VisibleWeak, Karate }
        private static Style selectedStyle=Style.InvisibleWeak;""")
rep(p,
    "        private bool triggerDown;\n",
    """        private bool triggerDown;
        private bool gripModeDown;
        private float lastGripModeTap=-100f;
        private float nextKarateAt;
        private float lastKarateTick;
        private readonly ShrineMotion karateMotion=new ShrineMotion();
""")
rep(p,
    "            motion.Reset();\n            worldMotion.Reset();",
    """            motion.Reset();
            worldMotion.Reset();
            karateMotion.Reset();
            lastKarateTick=0f;""")
# grip cycle only when the hand is free and trigger is NOT pressed;
# no accidental slash during switching. Strong's in-trigger grip stays intact.
rep(p,
    """            bool pressed=hand.playerHand.controlHand.useAxis >= TriggerGate;
            if (!pressed)
            {
                ResetCasting();
                return;
            }""",
    """            // Karate is a gesture mode: no casting trigger required.
            // Only the ordinary invisible/visible Weak modes need trigger.
            bool triggerPressed=hand.playerHand.controlHand.useAxis >= TriggerGate;
            if(!triggerPressed)
            {
                bool gripped=!hand.grabbedHandle &&
                    GripStrength(hand.playerHand.controlHand)>=.74f;
                if(gripped && !gripModeDown)
                {
                    if(now-lastGripModeTap<.43f)
                    {
                        selectedStyle=(Style)(((int)selectedStyle+1)%3);
                        lastGripModeTap=-100f;
                        Debug.Log("[SHRINE] Dismantle flight style = "+selectedStyle+
                            "; double-tap free grip to cycle");
                        try
                        {
                            hand.playerHand.controlHand.HapticShort(
                                selectedStyle==Style.Karate?.42f:.22f);
                        } catch(Exception) {}
                    }
                    else lastGripModeTap=now;
                }
                gripModeDown=gripped;
                if(selectedStyle!=Style.Karate || gripped)
                {
                    ResetCasting();
                    return;
                }
            }
            else gripModeDown=false;""")
# New press checks selected mode first, preserves precision Strong on
# back-facing palm while invisible/visible weak is selected.
rep(p,
    """                if (TryAcquire(palm,-palmFace,out npc,out found))
                {
                    target=npc; mode=CastMode.Aiming;
                    strongAcquisition=found;
                    if (preview) preview.Begin(target,found,hand);
                }
                // Palm toward target => independent light barrage mode.
                else
                {
                    // Weak Dismantle aims from the palm, independent of any
                    // pre-acquired enemy; a real slash travels through space.
                    target=null; mode=CastMode.Barrage;
                    nextLightAt=now+0.13f;
                }""",
    """                if(selectedStyle==Style.Karate)
                {
                    mode=CastMode.Karate;
                    nextKarateAt=now+.12f;
                    karateMotion.Reset();
                    lastKarateTick=0f;
                }
                else if(TryAcquire(palm,-palmFace,out npc,out found))
                {
                    target=npc;mode=CastMode.Aiming;
                    strongAcquisition=found;
                    if(preview)preview.Begin(target,found,hand);
                }
                else
                {
                    target=null;
                    mode=selectedStyle==Style.VisibleWeak ?
                        CastMode.VisibleWeak : CastMode.Barrage;
                    nextLightAt=now+.10f;
                }""")
rep(p,
    "            if (pose) pose.Request(hand,true,mode==CastMode.Barrage);\n",
    """            // Karate: rigid open hand / straight fingers (karate chop).
            // Weak: original index+middle extended, pinky and ring curled.
            if(pose)pose.Request(hand,true,
                mode==CastMode.Aiming || mode==CastMode.Karate);
            if(mode==CastMode.VisibleWeak)
            {
                Vector3 forward=hand.PalmDir;
                if(forward.sqrMagnitude>.4f && now>=nextLightAt)
                {
                    nextLightAt=now+.19f;
                    forward.Normalize();
                    Vector3 axis=Vector3.ProjectOnPlane(
                        hand.playerHand.transform.right,forward);
                    if(axis.sqrMagnitude<.04f)
                        axis=Vector3.ProjectOnPlane(
                            hand.playerHand.transform.up,forward);
                    if(axis.sqrMagnitude>.04f)
                        ShrineDismantleProjectile.SpawnVisibleWeak(
                            hand.playerHand.transform.position+forward*.19f,
                            forward,axis.normalized);
                }
                return;
            }
            if(mode==CastMode.Karate)
            {
                Creature user=Player.local==null?null:Player.local.creature;
                if(!user)return;
                Vector3 handAt=hand.playerHand.transform.position;
                float karateDt=lastKarateTick<=0f?0f:now-lastKarateTick;
                lastKarateTick=now;
                // Body-relative hand TRANSLATION, not HMD yaw or wrist
                // rotation. Swing down => vertical travel axis.
                karateMotion.Step(handAt-user.transform.position,karateDt);
                Vector3 swingAxis;
                if(now<nextKarateAt ||
                   !karateMotion.TryGetCutAxis(.92f,.13f,out swingAxis))
                    return;
                Vector3 outward=hand.PointDir.normalized;
                Vector3 away=Vector3.ProjectOnPlane(
                    handAt-user.transform.position,Vector3.up);
                if(away.sqrMagnitude<.06f)
                    away=Camera.main?Camera.main.transform.forward:Vector3.forward;
                away.Normalize();
                // Pointed straight ahead launches ahead; a down-pointing
                // hand still sends its VERTICAL cut away from the body.
                if(outward.sqrMagnitude<.5f ||
                   Vector3.Dot(outward,away)<.28f)
                    outward=away;
                Vector3 travel=Vector3.ProjectOnPlane(outward,swingAxis);
                if(travel.sqrMagnitude<.06f)
                    travel=Vector3.ProjectOnPlane(away,swingAxis);
                if(travel.sqrMagnitude<.06f)return;
                travel.Normalize();
                Vector3 line=Vector3.ProjectOnPlane(swingAxis,travel);
                if(line.sqrMagnitude<.06f)return;
                nextKarateAt=now+.38f;
                karateMotion.Reset();
                lastKarateTick=0f;
                ShrineDismantleProjectile.SpawnKarate(
                    handAt+travel*.24f,travel,line.normalized);
                Debug.Log("[SHRINE] Physical karate-chop mesh-cut launched along "+
                    line.normalized.ToString("F2"));
                return;
            }
""")
# Integrate new source
src=Path("Shrine/additions_v0842/ShrineDismantleFlightVisual.cs")
assert src.is_file()
(root/"Dismantle/Combat/ShrineDismantleFlightVisual.cs").write_text(src.read_text())
print("v0.8.42: 3 selectable styles; airborne original slash mesh; true hand-axis karate Zandatsu; no extra on-target weak ribbon")
