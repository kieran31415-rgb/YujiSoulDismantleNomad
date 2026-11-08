#!/usr/bin/env python3
"""Recover original continuous preview, focus Weak and remove Fallen punch boosts."""
from pathlib import Path
r=Path("Shrine/src/src")
def edit(path,old,new):
 p=r/path
 s=p.read_text()
 assert s.count(old)==1,(path,old[:110],s.count(old))
 p.write_text(s.replace(old,new,1))
p="Dismantle/Combat/ShrineDismantleSpell.cs"
# The older live aiming loop already calculates position/pitch/yaw/roll every
# frame. v0.8.43+ disabled it after first hit by branching into a latch.
edit(p,'''            if(latched)
            {
                UpdateLockedWrist(hand);
                return;
            }''',
'''            // Run the ORIGINAL live wrist/hand targeting math on EVERY
            // frame. The former latch forced a static first-hit plane.
            // Keep the same NPC target, but do not freeze the cut position.
            latched=false;''')
# Do not take the successful live surface projection and replace it with a
# static cached body-part preview. Preserve current computed line and impact.
s=(r/p).read_text()
start='''            if(impact.Valid && segment>0 && impact.collider && impact.part)
            {
                anchor=impact.collider;'''
end='''        private void CaptureHandAtLock(RagdollHand hand)'''
assert s.count(start)==1 and s.count(end)==1
a=s.index(start);b=s.index(end,a)
s=s[:a]+'''            // The projected live line/impact above is authoritative.
            // No latching, no cached-line redraw, no position freeze.
        }

'''+s[b:]
(r/p).write_text(s)
edit(p,'''            latched=true;
            CaptureHandAtLock(hand);
            RefreshLatched();
            Debug.Log("[SHRINE] Strong aim fallback: visible NPC-attached "+
                "preview along actual acquisition plane");''',
'''            // Acquisition fallback lasts one frame. Subsequent Tick calls
            // continuously sample the original wrist-controlled surface.
            latched=false;
            Debug.Log("[SHRINE] Strong initial fallback; dynamic aim resumes");''')
# Remove unused latched cache methods and state, cleanup legacy dead code.
s=(r/p).read_text()
a=s.index('''        private void CaptureHandAtLock(RagdollHand hand)''')
b=s.index('''        private static Vector3 CameraPosition(RagdollHand hand)''',a)
s=s[:a]+s[b:]
for line in [
'        private bool latched;\n',
'        private RagdollPart latchedPart;\n',
'        private Vector3 localHit, localNormal, localAxis;\n',
'        private Vector3 baseLocalAxis, baseLocalHit;\n',
'        private Quaternion handAtLockLocal;\n',
'        private bool handLockReady;\n',
'        private readonly Vector3[][] localLines=new Vector3[8][];\n',
]:
 assert line in s,line
 s=s.replace(line,'',1)
s=s.replace('''            latched=false;latchedPart=null;handLockReady=false;
''','',1)
s=s.replace('''            for(int i=0;i<localLines.Length;i++)localLines[i]=null;
''','',1)
s=s.replace('''                latched=false;
                return;''','''                return;''',1)
# Initial fallback uses local cached arrays: retain only the renderer/hit.
s=s.replace('''            latchedPart=part;
            localHit=anchor.transform.InverseTransformPoint(centre);
            localNormal=anchor.transform.InverseTransformDirection(normal);
            localAxis=anchor.transform.InverseTransformDirection(axis);
''','',1)
s=s.replace('''                localLines[0][i]=anchor.transform.InverseTransformPoint(world);''','''                if(lines[0])lines[0].SetPosition(i,world);
                if(outlines[0])outlines[0].SetPosition(i,world);''',1)
s=s.replace('''            localLines[0]=new Vector3[count];
''','',1)
# Remove every stale latch reference: dynamic surface data is authoritative.
s=s.replace('if(!latched)AttachFallback(entry,hand)',
            'if(!impact.Valid)AttachFallback(entry,hand)')
s=s.replace('            latched=false;','')
(r/p).write_text(s)
# Focused, narrow and directly steerable: 4 small cuts per 0.09 s, 4.5deg
# cone. Distant hits rely on a valid native swept collision, not random rolls.
edit(p,'''        private const float LightInterval = 0.17f;''',
       '''        private const float LightInterval = 0.09f;''')
edit(p,'''forward,WeakFocusHits,62f,~0,QueryTriggerInteraction.Ignore);''',
       '''forward,WeakFocusHits,125f,~0,QueryTriggerInteraction.Ignore);''')
start='''                        // Aimable invisible Weak Dismantle, old-style barrage:'''
end='''                        for(int j=0;j<cuts;j++)'''
s=(r/p).read_text();a=s.index(start);b=s.index(end,a)
s=s[:a]+'''                        // Condensed directed stream. Spread is a slight
                        // physical inaccuracy, not a shotgun cloud.
                        Vector3 right=Vector3.ProjectOnPlane(
                            hand.playerHand.transform.right,forward);
                        if(right.sqrMagnitude<.025f)
                            right=Vector3.Cross(forward,Vector3.up);
                        if(right.sqrMagnitude<.025f)
                            right=Vector3.Cross(forward,Vector3.right);
                        right.Normalize();
                        Vector3 up=Vector3.Cross(forward,right).normalized;
                        int cuts=Time.smoothDeltaTime>.033f?3:4;
                        Vector3 focusedPoint;
                        bool hasFocus=TryWeakFocus(
                            hand.playerHand.transform.position,forward,
                            out focusedPoint);
                        int aimedShots=hasFocus?cuts:0;
'''+s[b:]
s=s.replace('''UnityEngine.Random.Range(-.45f,.45f)+
                                    up*UnityEngine.Random.Range(-.55f,.55f)''',
            '''UnityEngine.Random.Range(-.12f,.12f)+
                                    up*UnityEngine.Random.Range(-.12f,.12f)''',1)
s=s.replace('''float maxAngle=(j&1)==0?27f:12f;''',
            '''float maxAngle=(j&1)==0?4.5f:2.3f;''',1)
s=s.replace('''if(Vector3.Dot(travel,forward)<.891f)''',
            '''if(Vector3.Dot(travel,forward)<.98f)''',1)
s=s.replace('''right*UnityEngine.Random.Range(-.08f,.08f)+
                                up*UnityEngine.Random.Range(-.08f,.08f)''',
            '''right*UnityEngine.Random.Range(-.018f,.018f)+
                                up*UnityEngine.Random.Range(-.018f,.018f)''',1)
# For targeted slashes preserve consistent wrist angle (no random 360 roll).
s=s.replace('''float rotation=UnityEngine.Random.Range(-180f,180f);''',
            '''float rotation=hasFocus?0f:UnityEngine.Random.Range(-12f,12f);''',1)
(r/p).write_text(s)

p="Dismantle/Combat/ShrineDismantleProjectile.cs"
edit(p,'''private const float LifeSeconds = 3.2f; // 110m at Weak travel speed''',
       '''private const float LifeSeconds = 5.0f; // full distant Weak trajectory''')
edit(p,'''speed=strong?32f:34f;''','''speed=strong?32f:46f;''')
edit(p,'''UnityEngine.Random.Range(0f,.052f);''',
       '''UnityEngine.Random.Range(0f,.016f);''')
edit(p,'''(Time.smoothDeltaTime>.03f ? .080f : .057f);''',
       '''(Time.smoothDeltaTime>.03f ? .046f : .024f);''')
edit(p,'''halfExtent=new Vector3(.018f,.16f,.025f);''',
       '''halfExtent=new Vector3(.014f,.26f,.035f);''')
edit(p,'''halfExtent=new Vector3(strong?1.20f:.81f,.032f,.035f);''',
       '''halfExtent=new Vector3(strong?1.20f:.28f,.032f,.045f);''')
edit(p,'''if (surfaceAxis.sqrMagnitude < 0.025f) return;
            surfaceAxis.Normalize();''',
       '''if(surfaceAxis.sqrMagnitude<.025f)
                surfaceAxis=Vector3.Cross(surfaceNormal,forward);
            if(surfaceAxis.sqrMagnitude<.025f)
                surfaceAxis=Vector3.Cross(surfaceNormal,Vector3.up);
            if(surfaceAxis.sqrMagnitude<.025f)
                surfaceAxis=Vector3.Cross(surfaceNormal,Vector3.right);
            surfaceAxis.Normalize();''')
edit(p,'''                    CleaveV1Cosmetics.PlayMinorCut(hit.point);
                    CleaveNativeSwordSlash.TrySlash(
                        ref info,.75f,1f,.45f,true);''',
       '''                    CleaveV1Cosmetics.PlayMinorCut(hit.point);
                    bool wounded=CleaveNativeSwordSlash.TrySlash(
                        ref info,.75f,1f,.45f,true);
                    if(!wounded)
                        Debug.LogWarning("[SHRINE] Weak distant contact detected "+
                            "but native wound rejected: "+target.name);''')
p="Dismantle/Combat/ShrineDismantleFlightVisual.cs"
edit(p,'''length=isKarate?2.6f:1.7f;''','''length=isKarate?2.6f:.62f;''')
edit(p,'''width=isKarate?.07f:.045f;''','''width=isKarate?.07f:.025f;''')

p="Shared/ShrineFallenStats.cs"
s=(r/p).read_text()
assert 'private static float StrikeScale' in s
s=s.replace('''        private static float StrikeScale {get{return ShrineIncarnationProgress.Strike;}}
''','',1)
s=s.replace('''        private ShrineFallenPunchImpulse leftImpulse, rightImpulse;
''','',1)
start='''        private readonly List<AttackEntry> attackEntries'''
end='''        internal void SetActive(Creature creature, bool active)'''
assert s.count(start)==1 and s.count(end)==1
a=s.index(start);b=s.index(end,a)
s=s[:a]+s[b:]
s=s.replace('''", native punch impulse x"+StrikeScale+
                ", jump force x"''',
            '''", jump force x"''',1)
a=s.index('''            if (!leftImpulse && creature.handLeft)''')
b=s.index('''            if(!recovery)''',a)
s=s[:a]+'''            // Fallen does NOT modify striking force or fist damage.
'''+s[b:]
a=s.index('''            if (leftImpulse) { leftImpulse.Disable();''')
b=s.index('''            if(recovery)''',a)
s=s[:a]+s[b:]
s=s.replace('''                attackEntries.Clear();
''','',1)
a=s.index('''            foreach (AttackEntry entry in attackEntries)''')
b=s.index('''            owner = null;''',a)
s=s[:a]+s[b:]
s=s.replace('''using System.Collections.Generic;
''','',1)
(r/p).write_text(s)
print("SHRINE v0.8.47 guarded live-preview / focused-Weak / vanilla-strike source applied")
