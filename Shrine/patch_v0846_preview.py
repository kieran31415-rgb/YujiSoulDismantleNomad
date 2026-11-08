#!/usr/bin/env python3
from pathlib import Path
p=Path("Shrine/src/src/Dismantle/Combat/ShrineDismantleSpell.cs")
s=p.read_text()
def rep(a,b):
 global s
 assert s.count(a)==1,(a[:130],s.count(a))
 s=s.replace(a,b,1)
rep("        private Vector3 localHit, localNormal, localAxis;",
"""        private Vector3 localHit, localNormal, localAxis;
        private Vector3 baseLocalAxis, baseLocalHit;
        private Quaternion handAtLockLocal;
        private bool handLockReady;""")
rep("            latched=false;latchedPart=null;",
    "            latched=false;latchedPart=null;handLockReady=false;")
rep("""            if(latched)
            {
                RefreshLatched();
                return;
            }""",
"""            if(latched)
            {
                UpdateLockedWrist(hand);
                return;
            }""")
rep("""            latched=true;
            RefreshLatched();
            Debug.Log("[SHRINE] Strong aim fallback:""",
"""            latched=true;
            CaptureHandAtLock(hand);
            RefreshLatched();
            Debug.Log("[SHRINE] Strong aim fallback:""")
rep("""                latched=true;
                RefreshLatched();
                Debug.Log("[SHRINE] Strong preview locked to NPC body part");""",
"""                latched=true;
                CaptureHandAtLock(hand);
                RefreshLatched();
                Debug.Log("[SHRINE] Strong preview locked to NPC body part");""")
rep("        private void RefreshLatched()\n",
"""        private void CaptureHandAtLock(RagdollHand hand)
        {
            if(!anchor || !hand || !hand.playerHand)return;
            Transform t=anchor.transform;
            baseLocalHit=localHit;
            baseLocalAxis=localAxis.normalized;
            handAtLockLocal=Quaternion.Inverse(t.rotation)*
                hand.playerHand.transform.rotation;
            handLockReady=true;
        }

        private void UpdateLockedWrist(RagdollHand hand)
        {
            if(!active || !anchor || !hand || !hand.playerHand ||
               !latchedPart || !target || target.isKilled)
            {Hide();return;}
            if(!handLockReady)CaptureHandAtLock(hand);
            Transform t=anchor.transform;
            Quaternion current=Quaternion.Inverse(t.rotation)*
                hand.playerHand.transform.rotation;
            Quaternion rotationDelta=current*Quaternion.Inverse(handAtLockLocal);
            Vector3 desired=Vector3.ProjectOnPlane(
                rotationDelta*baseLocalAxis,localNormal);
            if(desired.sqrMagnitude>.015f)
                localAxis=Vector3.Slerp(localAxis,desired.normalized,
                    Mathf.Clamp01(Time.deltaTime*24f)).normalized;
            localHit=baseLocalHit;
            Vector3 centre=t.TransformPoint(localHit);
            Vector3 axis=t.TransformDirection(localAxis).normalized;
            Vector3 normal=t.TransformDirection(localNormal).normalized;
            const int samples=17;
            if(lines[0])lines[0].positionCount=samples;
            if(outlines[0])outlines[0].positionCount=samples;
            for(int j=0;j<samples;j++)
            {
                float length=(j-(samples-1)*.5f)*.065f;
                Vector3 point=centre+axis*length+normal*.023f;
                if(lines[0])lines[0].SetPosition(j,point);
                if(outlines[0])outlines[0].SetPosition(j,point);
            }
            for(int i=1;i<lines.Length;i++)
            {
                if(lines[i])lines[i].positionCount=0;
                if(outlines[i])outlines[i].positionCount=0;
            }
            // The damage plane is always the EXACT previewed plane.
            impact=CleaveHitBus.Create(target,latchedPart,anchor,
                centre,normal,axis,true);
        }

        private void RefreshLatched()
""")
rep("""            if(latched)RefreshLatched();
            hit=impact;""",
"""            hit=impact;""")
p.write_text(s)
print("0.8.46 Strong preview remains attached to NPC and rotates with player's actual wrist")
