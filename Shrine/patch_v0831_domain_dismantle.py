#!/usr/bin/env python3
"""Apply v0.8.31 to the exact built v0.8.30 source; assert every mutation."""
from pathlib import Path
root=Path("Shrine/src/src")
def change(file,old,new):
    p=root/file
    s=p.read_text()
    n=s.count(old)
    assert n==1,(file,old[:90],n)
    p.write_text(s.replace(old,new,1))
def alter(file,fn):
    p=root/file
    p.write_text(fn(p.read_text()))
spell="Dismantle/Combat/ShrineDismantleSpell.cs"
change(spell,
    "            bool pressed=hand.playerHand.controlHand.useAxis >= TriggerGate;\n",
    "            bool pressed=hand.playerHand.controlHand.useAxis >= TriggerGate;\n            ShrineDomainGesture.Report(hand, pressed);\n")
change(spell,
    "            if (!pressed)\n            {\n                ResetCasting();\n                return;\n            }\n",
    """            if (!pressed)
            {
                ResetCasting();
                return;
            }
            if (ShrineDomainGesture.IsForming(hand))
            {
                if (pose) pose.Request(hand, true, false, true);
                if (preview) preview.Hide();
                return;
            }
""")
change(spell,
    "            if (pose) pose.Release();\n            if (preview) preview.Hide();\n",
    "            if (trackedHand) ShrineDomainGesture.Release(trackedHand);\n            if (pose) pose.Release();\n            if (preview) preview.Hide();\n")
change(spell,
    """                else if (TryAcquire(palm,palmFace,out npc,out found))
                {
                    target=npc; mode=CastMode.Barrage;
                    barrageColliders=target.GetComponentsInChildren<Collider>();
                    nextLightAt=now+0.20f; // genuinely held, not accidental click
                }""",
    """                else
                {
                    // Weak Dismantle aims from the palm, independent of any
                    // pre-acquired enemy; a real slash travels through space.
                    target=null; mode=CastMode.Barrage;
                    nextLightAt=now+0.13f;
                }""")
change(spell,
    """            if (!target || target.isKilled || target.isPlayer ||
                !target.gameObject.activeInHierarchy)""",
    """            if (mode==CastMode.Aiming && (!target || target.isKilled ||
                target.isPlayer || !target.gameObject.activeInHierarchy))""")
change(spell,
    """                // No auto-target switching, no swing or direction-based cuts.
                Vector3 look=(target.transform.position + Vector3.up*0.95f -
                              hand.playerHand.transform.position).normalized;
                if (Vector3.Dot(hand.PalmDir.normalized,look) >= 0.35f &&
                    now >= nextLightAt)
                {
                    // Claim each slot whether native hit succeeds or fails.
                    nextLightAt=now+LightInterval;
                    ShrineDismantleBarrage.TryLightSlash(target,barrageColliders);
                }""",
    """                // Move a real, visible slash forward in world space.
                Vector3 forward=hand.PalmDir;
                if (forward.sqrMagnitude>0.4f && now>=nextLightAt)
                {
                    nextLightAt=now+LightInterval;
                    forward.Normalize();
                    Vector3 axis=Vector3.ProjectOnPlane(hand.PointDir,forward);
                    if (axis.sqrMagnitude<0.03f)
                        axis=Vector3.ProjectOnPlane(
                            hand.playerHand.transform.right,forward);
                    if (axis.sqrMagnitude>0.03f)
                        ShrineDismantleProjectile.Spawn(
                            hand.playerHand.transform.position+forward*0.17f,
                            forward,axis.normalized,false);
                }""")
# Replace the old surface-wrap-and-chop preview with a single straight chord
# 1.5 cm away from the impact plane. Never bend each sample around the mesh.
def flatten(s):
    a="            Vector3 view=(centre-CameraPosition(hand)).normalized;"
    b="        }\n        private static Vector3 CameraPosition(RagdollHand hand)"
    assert s.count(a)==1 and s.count(b)==1
    start=s.index(a); end=s.index(b,start)
    replacement="""            Vector3 view=(centre-CameraPosition(hand)).normalized;
            if (view.sqrMagnitude<0.5f) view=toward;
            RaycastHit middleHit;
            impact=default(CleaveHitInfo);
            bool found=FindSurface(mid,view,out middleHit);
            if (found)
            {
                RagdollPart part=middleHit.collider.GetComponentInParent<RagdollPart>();
                if (part && part.ragdoll && part.ragdoll.creature==target)
                    impact=CleaveHitBus.Create(target,part,middleHit.collider,
                        middleHit.point,middleHit.normal,tangent,true);
            }
            for(int i=0;i<lines.Length;i++)
            {
                if(lines[i]) lines[i].positionCount=0;
                if(outlines[i]) outlines[i].positionCount=0;
            }
            if (!impact.Valid) return;
            // Fixed plane from ONE surface normal: line cannot wrap around
            // a shoulder, belly, arm, or any collider boundary.
            Vector3 front=middleHit.normal.normalized;
            Vector3 flatCentre=middleHit.point+front*0.015f;
            const float halfLength=1.9f;
            Vector3 a=flatCentre-tangent*halfLength;
            Vector3 b=flatCentre+tangent*halfLength;
            lines[0].positionCount=2;
            outlines[0].positionCount=2;
            lines[0].SetPosition(0,a); lines[0].SetPosition(1,b);
            outlines[0].SetPosition(0,a); outlines[0].SetPosition(1,b);
"""
    return s[:start]+replacement+s[end:]
alter(spell,flatten)
pose="Dismantle/Combat/ShrineDismantleHandPose.cs"
change(pose,"        private bool strong;\n","        private bool strong;\n        private bool sealPose;\n")
change(pose,"        internal void Request(RagdollHand target, bool active, bool heavy)\n",
            "        internal void Request(RagdollHand target, bool active, bool heavy, bool domainSeal=false)\n")
change(pose,"            strong = heavy;\n","            strong = heavy;\n            sealPose = domainSeal;\n")
change(pose,"                hand.poser.UpdatePoseThumb(0.06f);\n",
            "                hand.poser.UpdatePoseThumb(sealPose ? 0.92f : 0.06f);\n")
change(pose,"                hand.poser.UpdatePoseIndex(0.0f);\n",
            "                hand.poser.UpdatePoseIndex(sealPose ? 0.97f : 0f);\n")
change(pose,"                hand.poser.UpdatePoseRing(strong ? 0.0f : 0.88f);\n",
            "                hand.poser.UpdatePoseRing(sealPose ? 0f : (strong ? 0f : 0.88f));\n")
change(pose,"                hand.poser.UpdatePoseLittle(strong ? 0.0f : 0.88f);\n",
            "                hand.poser.UpdatePoseLittle(sealPose ? 1f : (strong ? 0f : 0.88f));\n")
projectile="Dismantle/Combat/ShrineDismantleProjectile.cs"
# Versioned v0.8.30 projectile: all effects are reused.
change(projectile,"        private bool strong;\n","        private bool strong;\n        private LineRenderer flightLine;\n")
change(projectile,
            "            // No rendered projectile: only its invisible collision plane.\n",
            """            if (!heavy)
            {
                Shader shader=Shader.Find("Sprites/Default");
                if (!shader) shader=Shader.Find("Unlit/Transparent");
                if (shader)
                {
                    flightLine=gameObject.AddComponent<LineRenderer>();
                    flightLine.sharedMaterial=new Material(shader);
                    flightLine.sharedMaterial.color=new Color(0.015f,0.015f,0.015f,0.95f);
                    flightLine.useWorldSpace=true;
                    flightLine.startWidth=0.012f;
                    flightLine.endWidth=0.006f;
                    flightLine.positionCount=2;
                    RenderFlight();
                }
            }
""")
change(projectile,
            "            if (closest >= 0)\n            {\n                AttemptImpact(Hits[closest]);\n                Destroy(gameObject);\n                return;\n            }\n            previous += forward * distance;\n            transform.position = previous;\n",
            """            // Environment competes with enemy surfaces in travel order.
            // An intervening wall must block a slash rather than be ignored.
            int solid=-1;
            float solidDistance=float.MaxValue;
            for(int i=0;i<n;i++)
            {
                Collider collider=Hits[i].collider;
                if (!collider || collider.isTrigger) continue;
                Creature creature=collider.GetComponentInParent<Creature>();
                if (creature && creature.isPlayer) continue;
                if (collider.GetComponentInParent<RagdollPart>()) continue;
                if (Hits[i].distance<solidDistance)
                { solidDistance=Hits[i].distance;solid=i; }
            }
            if (solid>=0 && (closest<0 || solidDistance<=nearest))
            {
                if (!strong) ShrineWorldScorch.Mark(Hits[solid].collider,
                    Hits[solid].point,Hits[solid].normal,cutAxis);
                Destroy(gameObject);
                return;
            }
            if (closest >= 0)
            {
                AttemptImpact(Hits[closest]);
                Destroy(gameObject);
                return;
            }
            previous += forward * distance;
            transform.position = previous;
            if (flightLine) RenderFlight();
""")
change(projectile,
            "        public static bool TryStrongLocked(CleaveHitInfo info)\n",
            """        private void RenderFlight()
        {
            if (!flightLine) return;
            Vector3 axis=Vector3.ProjectOnPlane(cutAxis,forward);
            if (axis.sqrMagnitude<0.02f) axis=Vector3.up;
            axis.Normalize();
            flightLine.SetPosition(0,previous-axis*0.32f);
            flightLine.SetPosition(1,previous+axis*0.32f);
        }
        private void OnDestroy()
        {
            if (flightLine && flightLine.sharedMaterial)
                UnityEngine.Object.Destroy(flightLine.sharedMaterial);
        }
        public static bool TryStrongLocked(CleaveHitInfo info)
""")
change(projectile,"            info.visualLengthMultiplier=1.5f;\n",
            "            info.visualLengthMultiplier=3.0f;\n")
change(projectile,
            """            try
            {
                return ZandatsuScript.TryCleave(info.creature,info.part,
                    info.position,info.surfaceLine,info.outward);
            }""",
            """            // Primary contextual 50 damage hit, preserving native flesh
            // wounds, bleed and original Zandatsu sever attempt afterward.
            bool dealt=false;
            try { dealt=CleaveNativeSwordSlash.TrySlash(ref info,50f,4f,2f); }
            catch(Exception damageError)
            { Debug.LogWarning("[SHRINE] Strong 50 damage: "+damageError.Message); }
            try
            {
                bool severed=ZandatsuScript.TryCleave(info.creature,info.part,
                    info.position,info.surfaceLine,info.outward);
                return severed || dealt;
            }""")
change(projectile,
            "            info.visualLengthMultiplier = 1.5f;\n",
            "            info.visualLengthMultiplier = strong ? 3f : 1.5f;\n")
change(projectile,
            """                if (strong)
                    landed = ZandatsuScript.TryCleave(target, part,
                        hit.point, surfaceAxis, surfaceNormal);
                else
                    landed = CleaveNativeSwordSlash.TrySlash(ref info, 3f,
                        2.5f, 1.5f);""",
            """                if (strong)
                    landed = TryStrongLocked(info);
                else
                    landed = CleaveNativeSwordSlash.TrySlash(ref info, 0.75f,
                        1f, 0.45f, true);""")
# Preserve every Cleave attack's own scale; only >1x Dismantle multipliers grow.
change("Cleave/Effects/CleaveSlashVisuals.cs",
       "length *= Mathf.Clamp(hit.visualLengthMultiplier, 1f, 1.5f);",
       "length *= Mathf.Clamp(hit.visualLengthMultiplier, 1f, 3.0f);")
change("Shared/ShrineAbilityGate.cs",
       "            modRoot = modData != null ? modData.fullPath : null;\n",
       "            modRoot = modData != null ? modData.fullPath : null;\n            ShrineDomainGesture.Configure(modRoot);\n")
change("Shared/ShrineAbilityGate.cs",
       "            ShrineRuntime.Reset();\n            if (markings != null) markings.Reset();\n            markings = null;",
       "            ShrineDomainGesture.Reset();\n            ShrineRuntime.Reset();\n            if (markings != null) markings.Reset();\n            markings = null;")
addition=Path("Shrine/additions_v0831/ShrineDomainSystems.cs")
assert addition.is_file()
(root/"Shared/ShrineDomainSystems.cs").write_text(addition.read_text())
print("v0.8.31 domain gesture, traveling weak, strong 50, flat preview compiled source patched")
