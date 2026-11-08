#!/usr/bin/env python3
from pathlib import Path
p=Path("Shrine/src/src/Dismantle/Combat/ShrineDismantleSpell.cs")
s=p.read_text()
def rep(a,b):
 global s
 assert s.count(a)==1,(a[:130],s.count(a))
 s=s.replace(a,b,1)
rep("        private readonly ShrineMotion karateMotion=new ShrineMotion();",
"""        private readonly ShrineMotion karateMotion=new ShrineMotion();
        private bool karateTracking, karateHasPrevious;
        private Vector3 karateStart, karatePrevious;
        private float karateStartAt, karatePath, karatePeak;""")
rep("""            karateMotion.Reset();
            lastKarateTick=0f;
            if (pose) pose.Release();""",
"""            karateMotion.Reset();
            lastKarateTick=0f;
            karateTracking=false;karateHasPrevious=false;
            karatePath=0f;karatePeak=0f;
            if (pose) pose.Release();""")
rep("""                    karateMotion.Reset();
                    lastKarateTick=0f;
                }
                triggerDown=false;""",
"""                    karateMotion.Reset();
                    lastKarateTick=0f;
                    karateTracking=false;karateHasPrevious=false;
                }
                triggerDown=false;""")
begin="""                Vector3 handAt=hand.playerHand.transform.position;
                float karateDt=lastKarateTick<=0f?0f:now-lastKarateTick;"""
end="""                return;
            }
            if (mode==CastMode.Barrage)"""
assert s.count(begin)==1 and s.count(end)==1
a=s.index(begin);b=s.index(end,a)
block="""                Vector3 handAt=hand.playerHand.transform.position;
                // Count only actual grip-held hand displacement relative
                // to the PLAYER, never head rotation or controller twist.
                Vector3 relative=handAt-user.transform.position;
                float sampleDt=lastKarateTick<=0f?0f:now-lastKarateTick;
                lastKarateTick=now;
                if(!karateHasPrevious || sampleDt<.002f || sampleDt>.11f)
                {
                    karatePrevious=relative;
                    karateHasPrevious=true;
                    karateTracking=false;
                    return;
                }
                Vector3 step=relative-karatePrevious;
                karatePrevious=relative;
                if(step.magnitude>.20f)
                {karateTracking=false;return;}
                float speed=step.magnitude/sampleDt;
                if(!karateTracking)
                {
                    if(now<nextKarateAt || speed<.95f)return;
                    karateStart=relative-step;
                    karateStartAt=now;
                    karatePath=step.magnitude;
                    karatePeak=speed;
                    karateTracking=true;
                    return;
                }
                karatePath+=step.magnitude;
                karatePeak=Mathf.Max(karatePeak,speed);
                float elapsed=now-karateStartAt;
                Vector3 net=relative-karateStart;
                // Finish at the end of a ~0.2–0.33 second follow-through.
                // The original code fired as soon as 13cm was crossed,
                // often before the hand actually reached the target.
                if(elapsed<.16f || (speed>.58f && elapsed<.33f))
                    return;
                karateTracking=false;
                if(net.magnitude<.24f || karatePath<.28f ||
                   karatePeak<1.0f ||
                   net.magnitude/Mathf.Max(.001f,karatePath)<.72f)
                {
                    nextKarateAt=now+.12f;return;
                }
                Vector3 away=Vector3.ProjectOnPlane(
                    handAt-user.transform.position,Vector3.up);
                if(away.sqrMagnitude<.05f)
                    away=Camera.main?Camera.main.transform.forward:Vector3.forward;
                away.Normalize();
                Vector3 pointing=hand.PointDir;
                Vector3 travel=pointing.sqrMagnitude>.3f
                    ? pointing.normalized : away;
                if(Vector3.Dot(travel,away)<.20f)travel=away;
                Vector3 line=net.normalized;
                travel=Vector3.ProjectOnPlane(travel,line);
                if(travel.sqrMagnitude<.06f)
                    travel=Vector3.ProjectOnPlane(away,line);
                if(travel.sqrMagnitude<.06f)return;
                travel.Normalize();
                line=Vector3.ProjectOnPlane(line,travel).normalized;
                if(line.sqrMagnitude<.09f)return;
                // One slash per grip. The hand position is sampled AFTER
                // completion, and the cut line comes from the full path.
                nextKarateAt=now+.7f;
                mode=CastMode.Spent;
                ShrineDismantleProjectile.SpawnKarate(
                    handAt+travel*.20f,travel,line);
                Debug.Log("[SHRINE] Karate end-of-swing (grip) path="+
                    karatePath.ToString("F2")+"m net="+net.magnitude.ToString("F2")+
                    "m time="+elapsed.ToString("F2")+"s plane="+line);
                if(pose)pose.Release();
"""
s=s[:a]+block+s[b:]
p.write_text(s)
print("0.8.46 Karate requires grip, correct end-of-swing displacement and deliberate follow-through")
