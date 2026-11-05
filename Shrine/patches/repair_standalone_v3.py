#!/usr/bin/env python3
"""Apply standalone v3 changes after repair_standalone_v2.py; no progression content."""
from pathlib import Path
import sys
s=Path(sys.argv[1])
def replace(path,old,new):
    p=s/path;t=p.read_text()
    if t.count(old)!=1:raise RuntimeError(f"{path}: expected 1 occurrence of {old[:55]!r}, found {t.count(old)}")
    p.write_text(t.replace(old,new,1))

p=s/"ShrineDismantleSpell.cs"
t=p.read_text()
start=t.index("        internal void SelectedTick()")
end=t.index("        public override void Unload()",start)
body="""        internal void SelectedTick()
        {
            if (spellCaster == null || !object.ReferenceEquals(spellCaster.spellInstance, this))
            {
                if (pose) pose.Release();
                motion.Reset(); held=false; lastTickTime=0f;
                return;
            }
            if (lastFrame == Time.frameCount) return;
            lastFrame=Time.frameCount;
            RagdollHand hand=spellCaster.ragdollHand;
            if (!hand || !hand.playerHand || hand.playerHand.controlHand == null) return;
            if (trackedHand != hand)
            {
                trackedHand=hand; motion.Reset(); held=false; lastTickTime=0f;
            }
            float now=Time.unscaledTime;
            float trigger=Mathf.Clamp01(hand.playerHand.controlHand.useAxis);
            bool pressed=trigger>=0.12f && ShrineRuntime.CanWeak && !hand.grabbedHandle;
            if (!pressed)
            {
                if (pose) pose.Release();
                motion.Reset(); held=false; lastTickTime=0f;
                return;
            }
            // Selecting Strong must NOT accidentally emit Weak during a trigger hold.
            bool heavy=trigger>=0.80f && ShrineRuntime.CanStrongDismantle;
            if (!held || heavy != lastHeavy)
            {
                pressedSince=now; motion.Reset(); lastTickTime=0f;
            }
            held=true; lastHeavy=heavy;
            if (pose) pose.Request(hand,true,heavy);
            // Actual fingertip travel, NOT where the hand is pointing.
            Vector3 finger=hand.PointDir;
            if (finger.sqrMagnitude<0.3f) return;
            finger.Normalize();
            Vector3 tip=hand.playerHand.transform.position+finger*0.13f;
            float dt=lastTickTime<=0f ? 0f : now-lastTickTime;
            lastTickTime=now;
            motion.Step(tip,dt);
            if (now-pressedSince<0.035f) return;
            if (now<(heavy ? nextStrongShot : nextWeakShot)) return;
            Vector3 swingAxis;
            if (!motion.TryGetCutAxis(heavy ? 0.32f : 0.075f,
                                      heavy ? 0.050f : 0.012f,out swingAxis)) return;
            // Look direction carries the invisible slash out into the world.
            // The hand's real swing supplies its cutting axis.
            Vector3 forward;
            Camera camera=Camera.main;
            if (camera) forward=camera.transform.forward;
            else if (Player.local!=null && Player.local.creature)
                forward=Player.local.creature.transform.forward;
            else return;
            if (forward.sqrMagnitude<0.3f) return;
            forward.Normalize();
            Vector3 cutAxis=Vector3.ProjectOnPlane(swingAxis,forward);
            if (cutAxis.sqrMagnitude<0.03f) return;
            cutAxis.Normalize();
            Vector3 origin=tip+forward*0.07f;
            ShrineDismantleProjectile.Spawn(origin,forward,cutAxis,heavy);
            if (heavy) nextStrongShot=now+0.675f;
            else nextWeakShot=now+0.14f;
            motion.Reset(); lastTickTime=0f;
        }
"""
t=t[:start]+body+t[end:]
p.write_text(t)
motion=s/"ShrineMotion.cs"
t=motion.read_text()
t=t.replace("        private Vector3 previous;","        private Vector3 previous;\n        private Vector3 start;")
t=t.replace("            hasPrevious = false;","            hasPrevious = false;\n            start = Vector3.zero;",1)
old="                previous = palm;\n                hasPrevious = true;"
if t.count(old)!=2:raise RuntimeError("Motion origin count")
t=t.replace(old,"                previous = palm;\n                start = palm;\n                hasPrevious = true;")
old="""            if (smoothedVelocity.magnitude < minSpeed || totalTravel < minTravel)
                return false;
            axis.Normalize();"""
new="""            Vector3 netDisplacement=previous-start;
            if (smoothedVelocity.magnitude<minSpeed ||
                netDisplacement.magnitude<minTravel ||
                Vector3.Dot(netDisplacement,smoothedVelocity)<=0f) return false;
            axis.Normalize();"""
if t.count(old)!=1:raise RuntimeError("Motion detector not found")
motion.write_text(t.replace(old,new))
proj=s/"ShrineDismantleProjectile.cs"
t=proj.read_text()
t=t.replace("new RaycastHit[48]","new RaycastHit[128]")
t=t.replace("        private static Material sharedEdge;\n","")
t=t.replace("        private static Material sharedBlack;\n","")
t=t.replace("        private LineRenderer outside;\n","")
t=t.replace("        private LineRenderer inside;\n","")
a=t.index("        private void Begin(")
b=t.index("        private void Update()",a)
t=t[:a]+"""        private void Begin(Vector3 start,Vector3 direction,Vector3 cut,bool heavy)
        {
            forward=direction;
            cutAxis=Vector3.ProjectOnPlane(cut,direction).normalized;
            previous=start;
            strong=heavy;
            speed=heavy ? 30f : 23f;
            expiry=Time.time+LifeSeconds;
            // No rendered projectile: only its invisible collision plane.
        }

"""+t[b:]
a=t.index("            // Nonalloc sweep")
b=t.index("            if (closest >= 0)",a)
t=t[:a]+"""            // Wide invisible cutting plane along the direction the fingers moved.
            Quaternion plane=Quaternion.LookRotation(forward,cutAxis);
            Vector3 halfExtent=new Vector3(0.018f,strong ? 0.35f : 0.16f,0.025f);
            int n=Physics.BoxCastNonAlloc(previous,halfExtent,forward,Hits,plane,
                                          distance,~0,QueryTriggerInteraction.Ignore);
            int closest=-1;
            float nearest=float.MaxValue;
            for(int i=0;i<n;i++)
            {
                Collider collider=Hits[i].collider;
                if (!collider) continue;
                RagdollPart part=collider.GetComponentInParent<RagdollPart>();
                if (!part || !part.ragdoll || !part.ragdoll.creature) continue;
                Creature npc=part.ragdoll.creature;
                if (npc.isPlayer || npc.isKilled || !npc.gameObject.activeInHierarchy) continue;
                if (!collider.GetComponentInParent<ColliderGroup>()) continue;
                if (Hits[i].distance>=nearest) continue;
                closest=i;nearest=Hits[i].distance;
            }
"""+t[b:]
t=t.replace("            Draw(previous);\n","")
if "LineRenderer" in t or "Draw(" in t:raise RuntimeError("Visible line survived")
proj.write_text(t)
replace("ShrineSpellIcons.cs",
    'string path = Path.Combine(root, "Icons/SHRINE_" + name + "_512.png");',
    'string path = Path.Combine(root, "Icons/SHRINE_" + name + "_1024.png");\n                if (!File.Exists(path)) path = Path.Combine(root, "Icons/SHRINE_" + name + "_512.png");')
replace("ShrineSpellIcons.cs","new Vector2(0.5f, 0.5f), 100f);",
        "new Vector2(0.5f, 0.5f), texture.width * (100f / 512f));")
replace("ShrineDismantleSpell.cs","hand.poser.SetTargetWeight(0f, false);",
        "hand.poser.SetTargetWeight(0.95f, false);")
replace("ShrineCombatTestGrant.cs","[SHRINE COMBAT TEST] v2 loaded.",
        "[SHRINE COMBAT TEST] v3 loaded.")
print("v3: no line renderers; movement cut axes, view-forward projectile; preserved Cleave and visual hand poses")
