#!/usr/bin/env python3
"""SHRINE v0.8.37: dense long-range invisible Weak cone, triple Strong wound
length, half-width true circumferential thigh and ankle skin bands.
Strictly additive onto v0.8.36; do not modify Cleave or Domain.
"""
from pathlib import Path
root=Path("Shrine/src/src")
def replace(file,old,new):
    p=root/file
    s=p.read_text()
    n=s.count(old)
    assert n==1,(file,old[:110],n)
    p.write_text(s.replace(old,new,1))

spell="Dismantle/Combat/ShrineDismantleSpell.cs"
replace(spell,
    "        private const float TriggerGate = 0.55f;",
    """        private const float TriggerGate = 0.55f;
        private static readonly RaycastHit[] WeakFocusHits=new RaycastHit[96];

        /// <summary>
        /// A limited number of the invisible cuts in every wide barrage aim
        /// roughly toward a REAL NPC in the direction of the hand. The rest
        /// keep their independently randomized 48-degree trajectories.
        /// This is a one-time palm-based departure vector, NOT homing.
        /// Without a few focused cuts even hundreds of rays spread over a
        /// 48-degree cone almost never meet a distant body.
        /// </summary>
        private static bool TryWeakFocus(Vector3 palm,Vector3 forward,
            out Vector3 focus)
        {
            focus=Vector3.zero;
            int count=Physics.SphereCastNonAlloc(palm+forward*.19f,1.5f,
                forward,WeakFocusHits,25f,~0,QueryTriggerInteraction.Ignore);
            float score=float.MaxValue;
            for(int i=0;i<count;i++)
            {
                Collider c=WeakFocusHits[i].collider;
                if(!c)continue;
                RagdollPart part=c.GetComponentInParent<RagdollPart>();
                if(!part || !part.ragdoll || !part.ragdoll.creature ||
                   !c.GetComponentInParent<ColliderGroup>())continue;
                Creature npc=part.ragdoll.creature;
                if(npc.isPlayer || npc.isKilled ||
                   !npc.gameObject.activeInHierarchy)continue;
                Vector3 at=c.bounds.center;
                Vector3 aim=at-palm;
                if(aim.sqrMagnitude<1f)continue;
                float alignment=Vector3.Dot(forward,aim.normalized);
                if(alignment<.78f)continue;
                float cost=(1f-alignment)*18f+aim.magnitude*.012f;
                if(cost>=score)continue;
                score=cost;focus=at;
            }
            return score<float.MaxValue;
        }""")
replace(spell,
    """                        int cuts=UnityEngine.Random.Range(3,6);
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
                        }""",
    """                        // 10x the original v0.8.35 shot count. Every
                        // projectile is invisible until it ACTUALLY contacts
                        // an enemy (same native cut/blood visuals as before).
                        // Adaptive low-FPS count protects the Quest headset.
                        int cuts=Time.smoothDeltaTime>.033f
                            ? UnityEngine.Random.Range(24,35)
                            : UnityEngine.Random.Range(38,54);
                        Vector3 focusedPoint;
                        bool hasFocus=TryWeakFocus(
                            hand.playerHand.transform.position,forward,
                            out focusedPoint);
                        int aimedShots=hasFocus
                            ? UnityEngine.Random.Range(4,8) : 0;
                        for(int j=0;j<cuts;j++)
                        {
                            Vector3 travel;
                            if(j<aimedShots)
                            {
                                // A few deliberately aimable distant hits:
                                // converge only toward the NPC directly in
                                // the palm-forward field, with jitter.
                                // Not a lock-on, never tracks after firing.
                                Vector3 jitter=right*UnityEngine.Random.Range(-.45f,.45f)+
                                    up*UnityEngine.Random.Range(-.55f,.55f);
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
                                float maxAngle=(j&1)==0?48f:19f;
                                float angle=maxAngle*
                                    Mathf.Sqrt(UnityEngine.Random.value)*
                                    Mathf.Deg2Rad;
                                Vector3 radial=Mathf.Cos(azimuth)*right+
                                    Mathf.Sin(azimuth)*up;
                                travel=(forward*Mathf.Cos(angle)+
                                    radial*Mathf.Sin(angle)).normalized;
                            }
                            if(Vector3.Dot(travel,forward)<.669f)
                                continue;
                            float rotation=UnityEngine.Random.Range(-180f,180f);
                            Vector3 baseAxis=Vector3.ProjectOnPlane(axis,travel);
                            if(baseAxis.sqrMagnitude<.02f)
                                baseAxis=Vector3.ProjectOnPlane(right,travel);
                            if(baseAxis.sqrMagnitude<.02f)continue;
                            Vector3 cutAxis=Quaternion.AngleAxis(rotation,travel)*
                                baseAxis.normalized;
                            Vector3 start=hand.playerHand.transform.position+
                                travel*.17f+
                                right*UnityEngine.Random.Range(-.08f,.08f)+
                                up*UnityEngine.Random.Range(-.08f,.08f);
                            ShrineDismantleProjectile.Spawn(start,
                                travel,cutAxis,false);
                        }""")

projectile="Dismantle/Combat/ShrineDismantleProjectile.cs"
replace(projectile,
    "        private float expiry;\n",
    """        private float expiry;
        private float weakLastPhysicsAt, weakNextPhysicsAt;
""")
replace(projectile,
    "            expiry=Time.time+LifeSeconds;\n",
    """            expiry=Time.time+LifeSeconds;
            weakLastPhysicsAt=Time.time;
            weakNextPhysicsAt=Time.time+
                UnityEngine.Random.Range(0.0f,0.052f); // stagger physics load
""")
replace(projectile,
    """            float distance = speed * Mathf.Clamp(Time.deltaTime, 0f, 0.05f);""",
    """            // The 10x-denser Weak barrage would be expensive if EACH
            // projectile BoxCast ran at 72Hz. Weak projectiles instead
            // accumulate travelled distance and cast at ~17Hz (or 12Hz
            // during an FPS dip). Swept BoxCast retains accurate travel
            // through terrain and enemy surfaces without tunnelling.
            float elapsed=Time.deltaTime;
            if(!strong)
            {
                float now=Time.time;
                if(now<weakNextPhysicsAt)return;
                elapsed=now-weakLastPhysicsAt;
                weakLastPhysicsAt=now;
                weakNextPhysicsAt=now+
                    (Time.smoothDeltaTime>.03f ? .080f : .057f);
            }
            float distance=speed*Mathf.Clamp(elapsed,0f,
                strong ? .05f : .17f);""")
assert "LineRenderer" not in (root/projectile).read_text(), \
    "No lines of any kind may render along Weak's projectile path"

# The LONG flesh wound is a distinct native Dismantle effect, not the
# Cleave shader or the white-edged flying hit: selector already uses >=4f.
# Raise the requested authored multiplier in code as well as the JSON.
replace(projectile,
    "ref info,applied,4.5f,2.5f);",
    "ref info,applied,13.5f,2.5f);")
rings="Shared/ShrineLegBandProjector.cs"
replace(rings,
    "            float thickness=thigh ? .086f : .062f;",
    "            float thickness=thigh ? .043f : .031f;")
print("v0.8.37 applied: 38-53 invisible cuts/burst, multi-tier 48-degree coverage; "+
      "staggered ~17Hz swept physics, 13.5x native wound, half-width rings")
