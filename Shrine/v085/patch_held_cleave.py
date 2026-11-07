"""SHRINE v0.8.5: held-trigger hand-sweep dismemberment.
Deliberately leave existing double-tap Strong and stationary Weak cadence intact.
"""
from pathlib import Path
p=Path("Shrine/src/src/Cleave/Combat/CleaveSpell.cs")
s=p.read_text()
def swap(old,new):
    global s
    assert s.count(old)==1,(old[:140],s.count(old))
    s=s.replace(old,new)
swap("        private readonly Collider[] scatterCandidates = new Collider[96];",
"""        private readonly Collider[] scatterCandidates = new Collider[96];
        private readonly RaycastHit[] sweepHits = new RaycastHit[64];""")
swap("            previousTrackedPalm = palm;",
"""            // Retain the previous actual controller position for swept contact.
            Vector3 sweepFrom = hasPreviousPalm ? previousTrackedPalm : palm;
            previousTrackedPalm = palm;""")
swap("""            // Each hold tracks one creature; cadence begins with its first hit.""",
"""            // A held trigger plus a physical hand sweep is a mesh-cut gesture.
            // Don't require magnetic attachment or a fresh trigger press: the
            // swept palm must actually intersect an NPC ragdoll collider.
            // Preserve stationary Weak Cleave and double-tap Strong unchanged.
            if (minorEnabled && !hand.grabbedHandle && ShrineRuntime.CanStrong &&
                Time.time >= nextFullCut &&
                smoothedPalmVelocity.magnitude >= 0.65f &&
                TryHeldSweepCleave(sweepFrom,palm,fingerAxis))
            {
                nextFullCut = Time.time + Mathf.Max(0.25f,minFullCutInterval);
                ResetMinorHold();
                DropContact();
                reattachAfter = Time.time + Mathf.Max(0.10f,reattachmentLockout);
                return;
            }

            // Each hold tracks one creature; cadence begins with its first hit.""")
needle="        private static RagdollPart GrabbedNpcPart(RagdollHand hand)"
assert s.count(needle)==1
methods="""        // Only contact with an actual living NPC ragdoll can queue a
        // Zandatsu dismemberment. Swept sphere prevents skipping thin limbs
        // when the controller crosses them between Quest render frames.
        private bool TryHeldSweepCleave(Vector3 start,Vector3 end,Vector3 cutAxis)
        {
            Vector3 displacement=end-start;
            float length=displacement.magnitude;
            if(length<0.002f || cutAxis.sqrMagnitude<0.25f) return false;
            Vector3 direction=displacement/length;
            int hits=Physics.SphereCastNonAlloc(start,0.085f,direction,
                sweepHits,length,~0,QueryTriggerInteraction.Ignore);
            // Resolve nearest physical contact first, avoiding arbitrary
            // targets behind the first ragdoll.
            for(int i=0;i<hits;i++)
                for(int j=i+1;j<hits;j++)
                    if(sweepHits[j].distance<sweepHits[i].distance)
                    { RaycastHit tmp=sweepHits[i];sweepHits[i]=sweepHits[j];sweepHits[j]=tmp; }
            for(int i=0;i<hits;i++)
            {
                RaycastHit hit=sweepHits[i];
                if(TryHeldSweepCollider(hit.collider,hit.point,hit.normal,cutAxis))
                    return true;
            }
            // SphereCast can omit colliders already overlapping its origin.
            // Endpoint overlap handles hand-on-skin sweeps without magnetism.
            int count=Physics.OverlapSphereNonAlloc(end,0.085f,
                candidates,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                Collider c=candidates[i];
                candidates[i]=null;
                if(!c)continue;
                Vector3 surface=c.ClosestPoint(end);
                Vector3 outward=end-surface;
                if(outward.sqrMagnitude<0.0001f)
                    outward=end-c.bounds.center;
                if(outward.sqrMagnitude<0.0001f)
                    outward=-direction;
                if(TryHeldSweepCollider(c,surface,outward.normalized,cutAxis))
                    return true;
            }
            return false;
        }

        private bool TryHeldSweepCollider(Collider c,Vector3 point,
            Vector3 normal,Vector3 cutAxis)
        {
            if(!c || !c.enabled || c.isTrigger ||
                !c.GetComponentInParent<ColliderGroup>())return false;
            RagdollPart part=c.GetComponentInParent<RagdollPart>();
            if(!part || !part.ragdoll)return false;
            Creature target=part.ragdoll.creature;
            if(!target || target.isPlayer || target.isKilled ||
                !target.gameObject.activeInHierarchy)return false;
            if(normal.sqrMagnitude<0.1f) return false;
            if(!ZandatsuScript.TryCleave(target,part,point,
                cutAxis.normalized,normal.normalized)) return false;
            CleaveV1Cosmetics.PlayCut(point);
            CleaveHitBus.Strong(CleaveHitBus.Create(target,part,c,point,
                normal.normalized,cutAxis.normalized,true));
            Debug.Log("[SHRINE v0.8.5] Held hand sweep queued mesh cut: "+part.name);
            return true;
        }

"""
s=s.replace(needle,methods+needle)
assert s.count("TryHeldSweepCleave(")==2
assert "strongTapRequested" in s and "minor.TryStrike" in s
p.write_text(s)
print("v0.8.5: real swept-ragdoll contact under held trigger queues Zandatsu mesh cut")
