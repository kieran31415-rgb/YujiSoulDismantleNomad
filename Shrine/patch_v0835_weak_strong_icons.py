#!/usr/bin/env python3
"""SHRINE v0.8.35: wide randomized Weak cone, reliable Strong and world-stable wheel."""
from pathlib import Path
root=Path("Shrine/src/src")
def replace(path, old, new):
    p=root/path
    s=p.read_text()
    n=s.count(old)
    assert n==1, (path,old[:130],n)
    p.write_text(s.replace(old,new,1))

spell="Dismantle/Combat/ShrineDismantleSpell.cs"
# Broaden actual 3D flight direction, not just the cut-plane roll.
replace(spell,
    """                        Vector3 across=Vector3.Cross(forward,axis).normalized;
                        int cuts=UnityEngine.Random.Range(2,4);
                        for(int j=0;j<cuts;j++)
                        {
                            Vector3 cutAxis=Quaternion.AngleAxis(
                                UnityEngine.Random.Range(-34f,34f),forward)
                                *axis.normalized;
                            Vector3 start=hand.playerHand.transform.position+
                                forward*0.17f+
                                axis.normalized*UnityEngine.Random.Range(-.11f,.11f)+
                                across*UnityEngine.Random.Range(-.11f,.11f);
                            ShrineDismantleProjectile.Spawn(start,
                                forward,cutAxis,false);
                        }""",
    """                        // True cone spread: flight directions diverge by
                        // up to 48 degrees, horizontally AND vertically.
                        // Each cut plane independently rolls through 360
                        // degrees, so there is no artificial upward bias.
                        Vector3 right=Vector3.ProjectOnPlane(
                            hand.playerHand.transform.right,forward);
                        if(right.sqrMagnitude<.025f)
                            right=Vector3.Cross(forward,Vector3.up);
                        if(right.sqrMagnitude<.025f)
                            right=Vector3.Cross(forward,Vector3.right);
                        right.Normalize();
                        Vector3 up=Vector3.Cross(forward,right).normalized;
                        int cuts=UnityEngine.Random.Range(3,6);
                        for(int j=0;j<cuts;j++)
                        {
                            float azimuth=UnityEngine.Random.Range(0f,360f)*
                                Mathf.Deg2Rad;
                            float angle=48f*Mathf.Sqrt(UnityEngine.Random.value)*
                                Mathf.Deg2Rad;
                            Vector3 radial=Mathf.Cos(azimuth)*right+
                                Mathf.Sin(azimuth)*up;
                            Vector3 travel=(forward*Mathf.Cos(angle)+
                                radial*Mathf.Sin(angle)).normalized;
                            float rotation=UnityEngine.Random.Range(-180f,180f);
                            Vector3 cutAxis=Quaternion.AngleAxis(rotation,travel)*
                                Vector3.ProjectOnPlane(axis,travel).normalized;
                            if(cutAxis.sqrMagnitude<.02f)
                                cutAxis=Quaternion.AngleAxis(rotation,travel)*right;
                            Vector3 start=hand.playerHand.transform.position+
                                travel*.17f+
                                right*UnityEngine.Random.Range(-.08f,.08f)+
                                up*UnityEngine.Random.Range(-.08f,.08f);
                            ShrineDismantleProjectile.Spawn(start,
                                travel,cutAxis,false);
                        }""")
# Conserve controller-hand motion requirement but make it achievable on Quest.
# v0.8.27 uses compact spacing in some builds; patch numeric C# values
# with guarded, whitespace-insensitive regular expressions.
import re
def rx(path, pattern, after, expected=1):
    p=root/path
    src=p.read_text()
    changed,n=re.subn(pattern,after,src,flags=re.M)
    assert n==expected,(path,pattern,n)
    p.write_text(changed)
rx(spell,r'(StrongSwingSpeed\s*=\s*)[0-9.]+f',r'\g<1>0.95f')
rx(spell,r'(StrongSwingTravel\s*=\s*)[0-9.]+f',r'\g<1>0.065f')
rx(spell,r'(StrongSwingFrames\s*=\s*)\d+',r'\g<1>2')
rx(spell,r'(bool\s+coherentHandSwing\s*=\s*physicalSpeed\s*>=\s*)[0-9.]+f',
   r'\g<1>0.85f')
rx(spell,r'(bool\s+fastHandSwing\s*=\s*physicalSpeed\s*>=\s*)[0-9.]+f',
   r'\g<1>1.20f')
rx(spell,r'(motion\.InstantaneousSpeed\s*>=\s*)2\.20f',r'\g<1>1.40f')
rx(spell,r'(relativeSpeed\s*>=\s*)1\.20f',r'\g<1>0.85f')
rx(spell,r'(Vector3\.Dot\(relVelocity\.normalized,handVelocity\.normalized\)\s*>=\s*)0\.50f',
   r'\g<1>0.35f',2)
rx(spell,r'(else\s+if\s*\(\s*fastFrames\s*>\s*0\s*&&\s*relativeSpeed\s*>=\s*)0\.90f',
   r'\g<1>0.70f')
rx(spell,r'(physicalSpeed\s*>=\s*)0\.75f',r'\g<1>0.65f')
rx(spell,r'(Vector3\.Dot\(relVelocity\.normalized,handVelocity\.normalized\)\s*>=\s*)0\.45f',
   r'\g<1>0.30f')
# Store the real hit from initial Strong acquisition for a reliable fallback.
replace(spell,
    "        private CleaveHitInfo frozenCut;",
    "        private CleaveHitInfo frozenCut;\n        private RaycastHit strongAcquisition;")
replace(spell,
    "            frozenCut=default(CleaveHitInfo);\n            lastTickTime=0f;",
    "            frozenCut=default(CleaveHitInfo);\n            strongAcquisition=default(RaycastHit);\n            lastTickTime=0f;")
replace(spell,
    "                    target=npc; mode=CastMode.Aiming;",
    "                    target=npc; mode=CastMode.Aiming;\n                    strongAcquisition=found;")
replace(spell,
    "int n=Physics.SphereCastNonAlloc(palm+facing*0.06f,0.23f,",
    "int n=Physics.SphereCastNonAlloc(palm+facing*0.06f,0.36f,")
replace(spell,
    """            if (fastFrames >= StrongSwingFrames &&
                Vector3.Distance(relativeHand,fastStartTip)>=StrongSwingTravel &&
                now>=nextStrongAt && frozenCut.Valid &&
                frozenCut.creature==target)
            {""",
    """            if (fastFrames >= StrongSwingFrames &&
                Vector3.Distance(relativeHand,fastStartTip)>=StrongSwingTravel &&
                now>=nextStrongAt && target && !target.isKilled)
            {
                if (!frozenCut.Valid || frozenCut.creature!=target)
                {
                    // The aim preview can fail to return a clean surface
                    // mid-swing. Reacquire the CURRENT NPC part, or use the
                    // actual original target collision; never invent a hit.
                    RaycastHit found=strongAcquisition;
                    Creature current=null;
                    RaycastHit refreshed;
                    if(TryAcquire(hand.playerHand.transform.position,
                        -hand.PalmDir,out current,out refreshed) && current==target)
                        found=refreshed;
                    if(found.collider)
                    {
                        RagdollPart actual=found.collider.GetComponentInParent<RagdollPart>();
                        if(actual && actual.ragdoll &&
                            actual.ragdoll.creature==target)
                        {
                            Vector3 normal=found.normal;
                            if(normal.sqrMagnitude<.02f)
                                normal=-(target.transform.position-
                                    hand.playerHand.transform.position).normalized;
                            Vector3 tangent=Vector3.ProjectOnPlane(point,normal);
                            if(tangent.sqrMagnitude<.025f)
                                tangent=Vector3.ProjectOnPlane(
                                    hand.playerHand.transform.right,normal);
                            if(tangent.sqrMagnitude>.025f)
                                frozenCut=CleaveHitBus.Create(target,actual,
                                    found.collider,found.point,normal.normalized,
                                    tangent.normalized,true);
                        }
                    }
                }
                if (!frozenCut.Valid || frozenCut.creature!=target)
                {
                    Debug.LogWarning("[SHRINE] Strong swing detected but no valid NPC cut plane");
                    mode=CastMode.Spent;
                    if(preview)preview.Hide();
                    if(pose)pose.Release();
                    return;
                }""")
# End existing Strong TryStrongLocked exactly once after normal validation.
projectile="Dismantle/Combat/ShrineDismantleProjectile.cs"
replace(projectile,
    "bool dealt=ShrineStrongHealthHit.Apply(info.creature,50f);",
    "bool shouldFinish=ShrineStrongHealthHit.WouldKill(info.creature,50f);\n            bool dealt=ShrineStrongHealthHit.Apply(info.creature,50f);")
replace(projectile,
    """                bool severed=ZandatsuScript.TryCleave(info.creature,info.part,
                    info.position,info.surfaceLine,info.outward);
                return severed || dealt;""",
    """                bool severed=ZandatsuScript.TryCleave(info.creature,info.part,
                    info.position,info.surfaceLine,info.outward);
                if(shouldFinish && dealt && info.creature &&
                    !info.creature.isKilled)
                    ShrineStrongHealthHit.Finish(info.creature,info.collider,info.part);
                return severed || dealt;""")

# Wheel icons: stop billboarding toward the HMD on EVERY frame.
# Custom icon texture and size remain unchanged. UI root gets separately
# world-locked while open, so icons stay aligned with their native orb.
for file, objectName, secondName in [
    ("Cleave/Effects/CleaveV1Cosmetics.cs","iconObject","secondIconObject"),
    ("Dismantle/Effects/ShrineDismantleWheelIcon.cs","overlay","secondOverlay"),
    ("Dismantle/Effects/ShrineFallenWheelIcon.cs","overlay","secondOverlay")
]:
    path=root/file
    s=path.read_text()
    anchor="        private const float WheelReleaseFade = 0.27f;"
    # Cleave has a comment immediately above but same declaration.
    assert s.count(anchor)==1,(file,"fade constant missing")
    s=s.replace(anchor,
        """        private Quaternion fixedFirstFacing, fixedSecondFacing;
        private Transform capturedFirstOrb, capturedSecondOrb;
        private bool capturedFirst, capturedSecond;
"""+anchor,1)
    # Exact current source has this same logic but slightly differing spacing.
    import re
    for side,name in (("First",objectName),("Second",secondName)):
        if side=="First":
            patterns=[
                r"""\biconObject\.transform\.rotation\s*=\s*
\s*Quaternion\.LookRotation\(facing,\s*camera\.transform\.up\);""",
                r"""\boverlay\.transform\.rotation\s*=\s*Quaternion\.LookRotation\(facing,\s*
?\s*camera\.transform\.up\);""",
            ]
            ident="targetOrb"
        else:
            patterns=[
                r"""\bsecondIconObject\.transform\.rotation\s*=\s*
\s*Quaternion\.LookRotation\(facing,\s*camera\.transform\.up\);""",
                r"""\bsecondOverlay\.transform\.rotation\s*=\s*Quaternion\.LookRotation\(facing,\s*
?\s*camera\.transform\.up\);""",
            ]
            ident="secondTargetOrb"
        matched=[]
        for pat in patterns:
            matched+=list(re.finditer(pat,s,re.M))
        assert len(matched)==1,(file,side,len(matched))
        m=matched[0]
        snippet="""if (!capturedSIDE || capturedSIDEOrb!=ORB)
            {
                fixedSIDEFacing=Quaternion.LookRotation(facing,Vector3.up);
                capturedSIDEOrb=ORB;
                capturedSIDE=true;
            }
            NAME.transform.rotation=fixedSIDEFacing;"""
        snippet=snippet.replace("SIDE",side).replace("ORB",ident).replace("NAME",name)
        s=s[:m.start()]+snippet+s[m.end():]
    # Reset orientation latch when the icon has fully faded, so reopening
    # gets a NEW initial camera-facing orientation once, not every frame.
    if objectName=="iconObject":
        hidden1="if (iconObject.activeSelf) iconObject.SetActive(false);"
        hidden2="if (secondIconObject.activeSelf) secondIconObject.SetActive(false);"
    else:
        hidden1="if (overlay.activeSelf) overlay.SetActive(false);"
        hidden2="if (secondOverlay.activeSelf) secondOverlay.SetActive(false);"
    assert s.count(hidden1)>=1,(file,"first hidden",s.count(hidden1))
    assert s.count(hidden2)>=1,(file,"second hidden",s.count(hidden2))
    s=s.replace(hidden1,hidden1+"\n                capturedFirst=false;capturedFirstOrb=null;")
    s=s.replace(hidden2,hidden2+"\n                capturedSecond=false;capturedSecondOrb=null;")
    path.write_text(s)

# Add conservative world-anchor to entire spell wheel (both hands) only.
lock=Path("Shrine/additions_v0835/ShrineWheelWorldLock.cs")
assert lock.is_file(), "Missing world-lock source"
(root/"Shared/ShrineWheelWorldLock.cs").write_text(lock.read_text())
print("v0.8.35: independent 48-degree travel cone; 360-degree cut orientations; "+
      "Strong 50 HP hit fallback and native lethal finish; wheel anchored in world")
