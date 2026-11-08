#!/usr/bin/env python3
"""SHRINE v0.8.43: Visibility is a BOOK option shared by Weak and Karate.
Weak = trigger/palm; Karate = free open-hand physical swing. Neither is a
visibility mode. Both attacks have actual traveling collision planes.
"""
from pathlib import Path
root=Path("Shrine/src/src")

def change(path,old,new):
    p=root/path; s=p.read_text()
    assert s.count(old)==1,(path,"expected exactly one",old[:100],s.count(old))
    p.write_text(s.replace(old,new,1))

def section(path,start,stop,new):
    p=root/path;s=p.read_text()
    assert s.count(start)==1 and s.count(stop)==1,(path,start[:60],stop[:60])
    a=s.index(start);b=s.index(stop,a)
    p.write_text(s[:a]+new+s[b:])

settings=Path("Shrine/additions_v0843/ShrineDismantleVisibility.cs")
assert settings.is_file()
(root/"Dismantle/Combat/ShrineDismantleVisibility.cs").write_text(settings.read_text())

spell="Dismantle/Combat/ShrineDismantleSpell.cs"
change(spell,
    """        private enum CastMode { Idle, Aiming, Barrage, VisibleWeak, Karate, Spent, Blocked }
        private enum Style { InvisibleWeak, VisibleWeak, Karate }
        private static Style selectedStyle=Style.InvisibleWeak;""",
    """        // Gameplay is selected by gesture. Visibility is a BOOK setting.
        private enum CastMode { Idle, Aiming, Barrage, Karate, Spent, Blocked }""")
change(spell,
    """        private bool gripModeDown;
        private float lastGripModeTap=-100f;
""","")
section(spell,
    """            // Karate is a gesture mode: no casting trigger required.""",
    """            if (mode==CastMode.Idle || mode==CastMode.Spent ||""",
    """            // Karate is ALWAYS available from an empty-hand swing when
            // Dismantle is selected. Never selected via a visual option.
            bool triggerPressed=hand.playerHand.controlHand.useAxis>=TriggerGate;
            if(!triggerPressed)
            {
                // Holding grip is for picking objects up, not swinging cuts.
                if(hand.grabbedHandle ||
                   GripStrength(hand.playerHand.controlHand)>=.74f)
                { ResetCasting();return; }

                // Releasing trigger ends the previous Weak/Strong cast.
                // A new empty-hand gesture can arm Karate immediately.
                if(mode!=CastMode.Karate)
                {
                    ResetCasting();
                    mode=CastMode.Karate;
                    nextKarateAt=now+.12f;
                    karateMotion.Reset();
                    lastKarateTick=0f;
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
                    mode=CastMode.Blocked;
                    Vector3 palm=hand.playerHand.transform.position;
                    Vector3 palmFace=hand.PalmDir;
                    if(palmFace.sqrMagnitude<.5f)return;
                    palmFace.Normalize();
                    RaycastHit found;
                    Creature npc;
                    // Back of hand => the EXISTING latched Strong aim.
                    if(TryAcquire(palm,-palmFace,out npc,out found))
                    {
                        target=npc;
                        mode=CastMode.Aiming;
                        strongAcquisition=found;
                        if(preview)preview.Begin(target,found,hand);
                    }
                    else
                    {
                        // Palm forward => Weak barrage, irrespective of
                        // the cosmetic book option.
                        target=null;
                        mode=CastMode.Barrage;
                        nextLightAt=now+.10f;
                    }
                    motion.Reset();
                    worldMotion.Reset();
                    lastTickTime=0f;
                }
            }
""")
section(spell,
    """            if(mode==CastMode.VisibleWeak)
            {""",
    """            if(mode==CastMode.Karate)
            {""",
    """            // Visibility is applied at the projectile spawn, not as a
            // separate casting mode. Both attacks retain their controls.
""")
change(spell,
    """                            ShrineDismantleProjectile.Spawn(start,
                                travel,cutAxis,false);""",
    """                            ShrineDismantleProjectile.SpawnWeak(start,
                                travel,cutAxis);""")
assert "selectedStyle" not in (root/spell).read_text()
assert "gripModeDown" not in (root/spell).read_text()

projectile="Dismantle/Combat/ShrineDismantleProjectile.cs"
change(projectile,
    """        InvisibleWeak,
        VisibleWeak,
        KarateMesh""",
    """        InvisibleWeak,
        VisibleWeak,
        KarateMesh,
        InvisibleKarateMesh""")
change(projectile,
    """            SpawnKind(start,direction,cut,isStrong ?
                ShrineDismantleFlightKind.KarateMesh :
                ShrineDismantleFlightKind.InvisibleWeak);""",
    """            if(isStrong)SpawnKarate(start,direction,cut);
            else SpawnWeak(start,direction,cut);""")
change(projectile,
    """        internal static void SpawnVisibleWeak(Vector3 start,Vector3 direction,Vector3 cut)
        {
            SpawnKind(start,direction,cut,ShrineDismantleFlightKind.VisibleWeak);
        }
        internal static void SpawnKarate(Vector3 start,Vector3 direction,Vector3 cut)
        {
            SpawnKind(start,direction,cut,ShrineDismantleFlightKind.KarateMesh);
        }""",
    """        internal static void SpawnWeak(Vector3 start,Vector3 direction,Vector3 cut)
        {
            SpawnKind(start,direction,cut,
                ShrineDismantleVisibility.VisibleInFlight ?
                    ShrineDismantleFlightKind.VisibleWeak :
                    ShrineDismantleFlightKind.InvisibleWeak);
        }
        internal static void SpawnKarate(Vector3 start,Vector3 direction,Vector3 cut)
        {
            SpawnKind(start,direction,cut,
                ShrineDismantleVisibility.VisibleInFlight ?
                    ShrineDismantleFlightKind.KarateMesh :
                    ShrineDismantleFlightKind.InvisibleKarateMesh);
        }""")
change(projectile,
    """            bool cutting=style==ShrineDismantleFlightKind.KarateMesh;""",
    """            bool cutting=style==ShrineDismantleFlightKind.KarateMesh ||
                style==ShrineDismantleFlightKind.InvisibleKarateMesh;""")
change(projectile,
    """            strong=attackKind==ShrineDismantleFlightKind.KarateMesh;""",
    """            strong=attackKind==ShrineDismantleFlightKind.KarateMesh ||
                attackKind==ShrineDismantleFlightKind.InvisibleKarateMesh;""")
change(projectile,
    """            if(kind!=ShrineDismantleFlightKind.InvisibleWeak)
            {""",
    """            if(kind==ShrineDismantleFlightKind.VisibleWeak ||
               kind==ShrineDismantleFlightKind.KarateMesh)
            {""")
change(projectile,
    """            if(kind==ShrineDismantleFlightKind.KarateMesh)
            {
                // Genuine Zandatsu geometry cut, not a damage-only illusion.""",
    """            if(kind==ShrineDismantleFlightKind.KarateMesh ||
               kind==ShrineDismantleFlightKind.InvisibleKarateMesh)
            {
                // Both karate appearances have the SAME moving hit volume,
                // actual physical swing axis, and Zandatsu mesh cutting.
                // Only visibility and location of the cosmetic slash differ.
                if(kind==ShrineDismantleFlightKind.InvisibleKarateMesh)
                {
                    try {CleaveHitBus.Strong(info);}
                    catch(Exception e)
                    {Debug.LogWarning("[SHRINE] Invisible karate impact: "+e.Message);}
                }
                // Genuine Zandatsu geometry cut, not a damage-only illusion.""")
assert "InvisibleKarateMesh" in (root/projectile).read_text()
assert "ShrineDismantleVisibility.VisibleInFlight" in (root/projectile).read_text()
print("v0.8.43: book visibility toggle controls BOTH attacks; trigger Weak, empty-hand swing Karate, both collide while traveling; no gesture-based visibility switch")
