#!/usr/bin/env python3
"""v0.8.39 Strong: 20% per GRIP press, 60% per real hand swing.
Both cut precisely the previewed part/point/plane. Preview becomes latched
in the target part's local space and follows a moving NPC until release.
Preserves Zandatsu lethal-only and native bleeding from v0.8.36."""
from pathlib import Path
import re
root=Path("Shrine/src/src")
def rep(name,a,b):
    path=root/name;s=path.read_text()
    n=s.count(a);assert n==1,(name,a[:100],n)
    path.write_text(s.replace(a,b,1))
spell="Dismantle/Combat/ShrineDismantleSpell.cs"
rep(spell,"using System;\n","using System;\nusing System.Reflection;\n")
rep(spell,
    "        private bool triggerDown;\n",
    "        private bool triggerDown;\n        private bool gripWasDown;\n        private static bool loggedGripMissing;\n")
rep(spell,
    "            triggerDown=false;\n",
    "            triggerDown=false;\n            gripWasDown=false;\n")
# Read actual Quest controller grab input without relying on the PC SDK's
# field names; reflection only on the controlHand, not the whole XR rig.
rep(spell,
    "        public override void Load(SpellCaster caster)\n",
    """        private static float GripStrength(object controller)
        {
            if(controller==null)return 0f;
            try
            {
                const BindingFlags flags=BindingFlags.Public|
                    BindingFlags.NonPublic|BindingFlags.Instance;
                Type type=controller.GetType();
                string[] values={"gripAxis","grabAxis","grip","gripValue",
                    "grabValue","gripPressed","grabPressed"};
                for(Type t=type;t!=null;t=t.BaseType)
                {
                    foreach(string key in values)
                    {
                        FieldInfo f=t.GetField(key,flags);
                        object v=f!=null?f.GetValue(controller):null;
                        if(v==null)
                        {
                            PropertyInfo p=t.GetProperty(key,flags);
                            if(p!=null && p.GetIndexParameters().Length==0)
                                v=p.GetValue(controller,null);
                        }
                        if(v is bool)return (bool)v?1f:0f;
                        if(v is float)return (float)v;
                        if(v is double)return (float)(double)v;
                    }
                }
            }
            catch(Exception e)
            {
                if(!loggedGripMissing)
                {loggedGripMissing=true;Debug.LogWarning("[SHRINE] Grip read: "+e.Message);}
            }
            return 0f;
        }

        public override void Load(SpellCaster caster)
""")
# Update preview EACH frame to move along target, not to redo the aim.
rep(spell,
    """            if (!ShrineRuntime.CanStrongDismantle) return;
            Vector3 point=hand.PointDir;""",
    """            if (!ShrineRuntime.CanStrongDismantle) return;
            if(preview)preview.Tick(hand,Time.deltaTime);
            float grip=GripStrength(hand.playerHand.controlHand);
            bool gripNow=grip>=.68f;
            if(gripNow && !gripWasDown && now>=nextStrongAt)
            {
                CleaveHitInfo exact;
                if(preview && preview.TryGetImpact(out exact) &&
                   exact.creature==target)
                {
                    if(ShrineDismantleProjectile.TryStrongLocked(exact,.20f,false))
                    {
                        Debug.Log("[SHRINE] Strong GRIP slice: 20% max HP along locked preview");
                        nextStrongAt=now+.34f;
                        mode=CastMode.Spent;
                        preview.Hide();
                        if(pose)pose.Release();
                        gripWasDown=true;
                        return;
                    }
                }
            }
            gripWasDown=gripNow;
            Vector3 point=hand.PointDir;""")
rep(spell,
    "            if (fastFrames==0 && preview) preview.Tick(hand,dt);\n",
    "")
# Never replace the advertised preview with another ray on swing. The
# reacquire fallback was the source of inconsistent cut locations.
start="                if (!frozenCut.Valid || frozenCut.creature!=target)\n                {\n                    // The aim preview can fail"
end="                if (!frozenCut.Valid || frozenCut.creature!=target)\n                {\n                    Debug.LogWarning"
p=root/spell;s=p.read_text()
assert s.count(start)==1 and s.count(end)==1
i=s.index(start);j=s.index(end,i)
s=s[:i]+"""                if(preview)preview.TryGetImpact(out frozenCut);
"""+s[j:]
p.write_text(s)
rep(spell,
    "                ShrineDismantleProjectile.TryStrongLocked(frozenCut);",
    """                ShrineDismantleProjectile.TryStrongLocked(
                    frozenCut,.60f,true);
                Debug.Log("[SHRINE] Strong MOVEMENT slice: 60% max HP, thicker line");""")

# The drawn line is a real locked region of one target collider; it MUST
# move with the body, but not change its cut when the hand/head turns.
rep(spell,
    "        private CleaveHitInfo impact;\n",
    """        private CleaveHitInfo impact;
        private bool latched;
        private RagdollPart latchedPart;
        private Vector3 localHit, localNormal, localAxis;
        private readonly Vector3[][] localLines=new Vector3[8][];
""")
rep(spell,
    "            active=false;\n            impact=default(CleaveHitInfo);\n",
    """            active=false;
            latched=false;latchedPart=null;
            anchor=null;
            for(int i=0;i<localLines.Length;i++)localLines[i]=null;
            impact=default(CleaveHitInfo);
""")
rep(spell,
    "        public void Tick(RagdollHand hand,float dt)\n        {\n",
    """        public void Tick(RagdollHand hand,float dt)
        {
            if(latched)
            {
                RefreshLatched();
                return;
            }
""")
# Freeze line geometry when it FIRST becomes valid, before hand moves or
# target turns. LineRenderer positions are stored in part local coordinates.
anchor_text="""            for(int i=segment;i<lines.Length;i++)
            {
                if(lines[i])lines[i].positionCount=0;
                if(outlines[i])outlines[i].positionCount=0;
            }
        }
        private static Vector3 CameraPosition"""
replace_text="""            for(int i=segment;i<lines.Length;i++)
            {
                if(lines[i])lines[i].positionCount=0;
                if(outlines[i])outlines[i].positionCount=0;
            }
            if(impact.Valid && segment>0)
            {
                anchor=impact.collider;
                latchedPart=impact.part;
                localHit=anchor.transform.InverseTransformPoint(impact.position);
                localNormal=anchor.transform.InverseTransformDirection(impact.outward);
                localAxis=anchor.transform.InverseTransformDirection(impact.surfaceLine);
                for(int k=0;k<lines.Length;k++)
                {
                    int count=lines[k]?lines[k].positionCount:0;
                    if(count<=0)continue;
                    Vector3[] cached=new Vector3[count];
                    for(int j=0;j<count;j++)
                        cached[j]=anchor.transform.InverseTransformPoint(
                            lines[k].GetPosition(j));
                    localLines[k]=cached;
                }
                latched=true;
                Debug.Log("[SHRINE] Strong cut preview LATCHED to NPC part, hand independent");
            }
        }

        private void RefreshLatched()
        {
            if(!active || !target || target.isKilled || !anchor ||
               !latchedPart || !latchedPart.ragdoll ||
               latchedPart.ragdoll.creature!=target)
            {
                Hide();return;
            }
            Transform t=anchor.transform;
            Vector3 point=t.TransformPoint(localHit);
            Vector3 normal=t.TransformDirection(localNormal).normalized;
            Vector3 direction=t.TransformDirection(localAxis).normalized;
            impact=CleaveHitBus.Create(target,latchedPart,anchor,point,
                normal,direction,true);
            for(int i=0;i<lines.Length;i++)
            {
                Vector3[] cached=localLines[i];
                if(cached==null)continue;
                for(int j=0;j<cached.Length;j++)
                {
                    Vector3 world=t.TransformPoint(cached[j]);
                    if(lines[i])lines[i].SetPosition(j,world);
                    if(outlines[i])outlines[i].SetPosition(j,world);
                }
            }
        }
        private static Vector3 CameraPosition"""
rep(spell,anchor_text,replace_text)
rep(spell,
    """        public bool TryGetImpact(out CleaveHitInfo hit)
        {
            hit=impact;""",
    """        public bool TryGetImpact(out CleaveHitInfo hit)
        {
            if(latched)RefreshLatched();
            hit=impact;""")

# Fraction-of-MAX-health, two variants; old helper kept for compatibility.
helper="Shared/ShrineStrongHealthHit.cs"
rep(helper,
    """        internal static bool TryHalfMaxDamage(Creature victim,
            out float damage, out float remaining)
        {
            damage = 0f;""",
    """        internal static bool TryHalfMaxDamage(Creature victim,
            out float damage, out float remaining)
        {
            return TryFractionMaxDamage(victim,.50f,out damage,out remaining);
        }

        internal static bool TryFractionMaxDamage(Creature victim,float fraction,
            out float damage, out float remaining)
        {
            damage = 0f;""")
rep(helper,
    "                damage=max*0.5f;\n",
    "                damage=max*Mathf.Clamp01(fraction);\n")
rep(helper,
    'Debug.Log("[SHRINE] Strong Dismantle damage plan: 50% of " +',
    'Debug.Log("[SHRINE] Strong Dismantle damage plan: fraction " + fraction + " of " +')
proj="Dismantle/Combat/ShrineDismantleProjectile.cs"
rep(proj,
    "        public static bool TryStrongLocked(CleaveHitInfo info)\n",
    """        public static bool TryStrongLocked(CleaveHitInfo info)
        { return TryStrongLocked(info,.60f,true); }
        public static bool TryStrongLocked(CleaveHitInfo info,
            float fraction,bool movement)
""")
rep(proj,
    "            info.visualLengthMultiplier=3.0f;\n",
    """            info.visualLengthMultiplier=movement?3.0f:2.0f;
            info.visualThicknessMultiplier=movement?1.65f:0.85f;
""")
rep(proj,
    "            if (!ShrineStrongHealthHit.TryHalfMaxDamage(info.creature,\n                out nominal, out remaining)) return false;",
    "            if (!ShrineStrongHealthHit.TryFractionMaxDamage(info.creature,\n                fraction,out nominal,out remaining)) return false;")
rep(proj,
    "                        ref info,applied,13.5f,2.5f);",
    "                        ref info,applied,movement?13.5f:9.0f,2.5f);")
hitinfo="Cleave/Combat/CleaveHitInfo.cs"
rep(hitinfo,
    "        public float visualLengthMultiplier;\n",
    """        public float visualLengthMultiplier;
        public float visualThicknessMultiplier; // 0.85x grip vs 1.65x movement
""")
hitbus="Cleave/Combat/CleaveHitBus.cs"
rep(hitbus,
    "                visualLengthMultiplier = 1f\n",
    "                visualLengthMultiplier = 1f,\n                visualThicknessMultiplier = 1f\n")
visuals="Cleave/Effects/CleaveSlashVisuals.cs"
rep(visuals,
    """                MeshRenderer white = AddLayer(root.transform, "RaggedWhiteEdge",
                    outerMesh, whiteMaterial, length,
                    strong ? StrongOutlineWidth : MinorOutlineWidth, 0f);
                MeshRenderer black = AddLayer(root.transform, "BlackInkCore",
                    innerMesh, blackMaterial, length,
                    strong ? StrongBlackWidth : MinorBlackWidth, 0.0015f);""",
    """                float thickness=hit.visualThicknessMultiplier<=0f ? 1f :
                    Mathf.Clamp(hit.visualThicknessMultiplier,.5f,2f);
                MeshRenderer white = AddLayer(root.transform, "RaggedWhiteEdge",
                    outerMesh, whiteMaterial, length,
                    (strong ? StrongOutlineWidth : MinorOutlineWidth)*thickness, 0f);
                MeshRenderer black = AddLayer(root.transform, "BlackInkCore",
                    innerMesh, blackMaterial, length,
                    (strong ? StrongBlackWidth : MinorBlackWidth)*thickness, 0.0015f);""")
print("v0.8.39: target-latched Strong preview follows actual NPC part, grip=20% and swing=60%, exact projected hit and differentiated thickness")
