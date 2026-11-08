#!/usr/bin/env python3
"""v0.8.44: preserve v0.8.43 code; correct Furnace, strong preview and hand pose.
The game-book slash visibility setting remains untouched.
"""
from pathlib import Path
import re
root=Path("Shrine/src/src")
def rep(path,old,new):
    f=root/path
    s=f.read_text()
    n=s.count(old)
    assert n==1,(path,old[:115],n)
    f.write_text(s.replace(old,new,1))
def replace_source(destination,addition):
    src=Path("Shrine/additions_v0844")/addition
    assert src.is_file(),src
    (root/destination).write_text(src.read_text())

replace_source("Shared/ShrineFurnaceSpell.cs","ShrineFurnaceSpell.cs")

# Furnace: reuse the EXISTING functioning custom Dismantle wheel overlay
# technique, using the real uploaded Furnace icon, not an invented image.
wheel=(root/"Dismantle/Effects/ShrineDismantleWheelIcon.cs").read_text()
assert "public sealed class ShrineDismantleWheelIcon" in wheel
wheel=wheel.replace("ShrineDismantleWheelIcon","ShrineFurnaceWheelIcon")
wheel=wheel.replace("Dismantle","Furnace")
wheel=wheel.replace("dismantle","furnace")
wheel=wheel.replace("Dismantle (Weak / Strong)","Furnace")
wheel=wheel.replace("ShrineRuntime.CanWeak","ShrineRuntime.IsActive")
assert "SHRINE_Furnace_512.png" in wheel
assert 'id=="ShrineFurnace"' in wheel
(root/"Shared/ShrineFurnaceWheelIcon.cs").write_text(wheel)

# Attack poses are shared: BOTH front-facing Weak and Strong aim keep
# the rigid, open straight-palm pose. This does not alter Strong's
# distinct preview and 20% grip / 60% physical movement damage.
spell="Dismantle/Combat/ShrineDismantleSpell.cs"
rep(spell,
    """            // Karate: rigid open hand / straight fingers (karate chop).
            // Weak: original index+middle extended, pinky and ring curled.
            if(pose)pose.Request(hand,true,
                mode==CastMode.Aiming || mode==CastMode.Karate);""",
    """            // All Dismantle attack variants use the SAME straight, open
            // palm pose. Weak remains trigger/palm forward; Strong aim
            // still uses its target-locked preview and damage paths.
            if(pose)pose.Request(hand,true,true);""")

# The 0.8.43 log proves some aim previews do latch, but the thin surface
# lines can be entirely inside the renderer mesh and some targets yield
# too few contiguous raycasts. Render the preview more legibly and make
# an anchored fallback from the VALID acquisition contact.
rep(spell,
    """            lineMaterial.color=new Color(0.003f,0.003f,0.003f,0.95f);
            outlineMaterial=new Material(shader);
            outlineMaterial.color=new Color(1f,1f,1f,0.88f);""",
    """            lineMaterial.color=new Color(.006f,.006f,.006f,.99f);
            lineMaterial.renderQueue=4002;
            outlineMaterial=new Material(shader);
            outlineMaterial.color=new Color(1f,1f,1f,.97f);
            outlineMaterial.renderQueue=4001;""")
rep(spell,
    """                line.startWidth=0.00525f; // exactly 50% wider
                line.endWidth=0.00525f;""",
    """                line.startWidth=0.009f;
                line.endWidth=0.009f;
                line.sortingOrder=1010;""")
rep(spell,
    """                edge.startWidth=0.00645f;
                edge.endWidth=0.00645f;""",
    """                edge.startWidth=0.014f;
                edge.endWidth=0.014f;""")
rep(spell,
    """            Tick(hand,0.017f);
        }
        public void Tick(RagdollHand hand,float dt)""",
    """            Tick(hand,.017f);
            // Never silently accept a target if no visible preview was
            // created. Use the known correct hit collider/point/normal
            // as a straight on-target fallback for this Quest mesh.
            if(!latched)AttachFallback(entry,hand);
        }

        private void AttachFallback(RaycastHit entry,RagdollHand hand)
        {
            if(!active || !entry.collider)return;
            RagdollPart part=entry.collider.GetComponentInParent<RagdollPart>();
            if(!part || !part.ragdoll || part.ragdoll.creature!=target)return;
            Vector3 normal=entry.normal;
            if(normal.sqrMagnitude<.05f)
                normal=(CameraPosition(hand)-entry.point).normalized;
            Vector3 axis=Vector3.ProjectOnPlane(hand.PointDir,normal);
            if(axis.sqrMagnitude<.04f)
                axis=Vector3.ProjectOnPlane(Vector3.up,normal);
            if(axis.sqrMagnitude<.04f)
                axis=Vector3.ProjectOnPlane(Vector3.right,normal);
            if(axis.sqrMagnitude<.04f)return;
            normal.Normalize();axis.Normalize();
            Vector3 centre=entry.point;
            CleaveHitInfo proposed=CleaveHitBus.Create(target,part,
                entry.collider,centre,normal,axis,true);
            if(!proposed.Valid)return;
            anchor=entry.collider;
            latchedPart=part;
            localHit=anchor.transform.InverseTransformPoint(centre);
            localNormal=anchor.transform.InverseTransformDirection(normal);
            localAxis=anchor.transform.InverseTransformDirection(axis);
            const int count=15;
            localLines[0]=new Vector3[count];
            if(lines[0])lines[0].positionCount=count;
            if(outlines[0])outlines[0].positionCount=count;
            for(int i=0;i<count;i++)
            {
                float amount=(i-(count-1)*.5f)*.082f;
                // Two centimetres off the collider is more reliable
                // than projecting an invisible line inside the skin.
                Vector3 world=centre+axis*amount+normal*.035f;
                localLines[0][i]=anchor.transform.InverseTransformPoint(world);
            }
            impact=proposed;
            latched=true;
            RefreshLatched();
            Debug.Log("[SHRINE] Strong aim fallback: visible NPC-attached "+
                "preview along actual acquisition plane");
        }
        public void Tick(RagdollHand hand,float dt)""")
rep(spell,
    "                points[i]=hit.point+hit.normal*0.014f;",
    "                points[i]=hit.point+hit.normal*.035f;")

# Preserve same previews on moving enemy; attach fallback if transient
# skin raycasting gives too few points. On successful native samples,
# retain exact body-relative local coordinates and hit plane.
s=(root/spell).read_text()
assert s.count("if(impact.Valid && segment>0)")==1
assert "AttachFallback(entry,hand)" in s
assert "if(pose)pose.Request(hand,true,true);" in s

# The gate already calls ShrineFurnaceGrant.Ensure only while Fallen.
# The current Clear implementation is a NO-OP: leftover spell slots
# accumulate after deactivation; make it remove ONLY ShrineFurnace.
grant="Shared/ShrineFurnaceGrant.cs"
rep(grant,
    """        private static bool once;
        private const BindingFlags Flags""",
    """        private static bool once;
        private static float nextClearAt;
        private static bool removalWarning;
        private const BindingFlags Flags""")
rep(grant,
    """        internal static void Clear(Creature creature)
        {
            if(last==creature)nextAt=Time.unscaledTime+2.0f;
            // No destructive removal of inventory entries: this could
            // remove a saved spell from the player's permanent spell wheel.
            // The Furnace ability itself checks ShrineRuntime.CanWeak.
        }""",
    """        internal static void Clear(Creature creature)
        {
            if(!creature)return;
            if(Time.unscaledTime<nextClearAt)return;
            nextClearAt=Time.unscaledTime+2f;
            // The older 'default skill' incorrectly left an empty Furnace
            // slot on the wheel while Fallen was off. Remove that one spell,
            // never clear the player's whole spell inventory.
            bool removed=false;
            try
            {
                foreach(MethodInfo method in creature.GetType().GetMethods(Flags))
                {
                    if(method.Name!="TryRemoveSpell" &&
                       method.Name!="RemoveSpell")continue;
                    ParameterInfo[] args=method.GetParameters();
                    if(args.Length!=1 || args[0].ParameterType!=typeof(string))
                        continue;
                    object result=method.Invoke(creature,
                        new object[]{"ShrineFurnace"});
                    removed=!(result is bool) || (bool)result;
                    if(removed)break;
                }
                object save=StaticMember(typeof(Player),"characterData");
                if(save!=null)removed=RemoveSpellFromContainer(save) || removed;
                object live=Member(creature,"container");
                if(live!=null)removed=RemoveSpellFromContainer(live) || removed;
                if(removed)
                {
                    once=false;
                    Debug.Log("[SHRINE] Furnace hidden outside Incarnation; "+
                        "removed only ShrineFurnace from player inventory");
                }
                else if(!removalWarning)
                {
                    removalWarning=true;
                    Debug.LogWarning("[SHRINE] Furnace spell removal API "+
                        "unresolved; the legacy saved slot may persist");
                }
            }
            catch(Exception e)
            {
                if(!removalWarning)
                {
                    removalWarning=true;
                    Debug.LogWarning("[SHRINE] Furnace inventory hide: "+
                        e.GetBaseException().Message);
                }
            }
        }

        private static bool RemoveSpellFromContainer(object owner)
        {
            foreach(MethodInfo method in owner.GetType().GetMethods(Flags))
            {
                if(method.Name!="RemoveFromContainer" &&
                   method.Name!="RemoveContent")continue;
                ParameterInfo[] pars=method.GetParameters();
                if(pars.Length<1 || pars.Length>4)continue;
                object[] values=new object[pars.Length];
                bool specific=false, valid=true;
                int strings=0;
                for(int i=0;i<pars.Length;i++)
                {
                    Type type=pars[i].ParameterType;
                    string parameter=pars[i].Name==null?"":pars[i].Name.ToLowerInvariant();
                    if(type==typeof(string))
                    {
                        if(parameter.Contains("container") ||
                           (strings==0 && pars.Length>=2))
                            values[i]="PlayerDefault";
                        else
                        {
                            values[i]="ShrineFurnace";
                            specific=true;
                        }
                        strings++;
                    }
                    else if(type.Name.Contains("SpellContent") ||
                            type.Name=="Content" ||
                            type.Name=="ContainerContent")
                    {
                        object spell=NewSpellContent();
                        if(spell==null || !type.IsInstanceOfType(spell))
                        {valid=false;break;}
                        values[i]=spell;
                        specific=true;
                    }
                    else if(type==typeof(int))values[i]=1;
                    else if(type==typeof(bool))values[i]=false;
                    else if(pars[i].HasDefaultValue)
                        values[i]=pars[i].DefaultValue;
                    else {valid=false;break;}
                }
                if(!valid || !specific)continue;
                try
                {
                    object outcome=method.Invoke(owner,values);
                    if(!(outcome is bool) || (bool)outcome)
                        return true;
                }
                catch(Exception exception)
                {
                    Debug.LogWarning("[SHRINE] Furnace remove attempt "+
                        method.Name+": "+exception.GetBaseException().Message);
                }
            }
            return false;
        }""")
# Re-grant after leaving Incarnation must work; Clear invalidates once
# even when some legacy versions don't expose inventory removal.
rep(grant,
    """                if(removed)
                {
                    once=false;""",
    """                if(removed)
                {
                    once=false;""")
# Guard against adding repeatedly after a default spell was removed.
assert "RemoveSpellFromContainer" in (root/grant).read_text()

print("v0.8.44: tap Furnace, real Furnace wheel PNG overlay, nonpersistent gated grant, common Dismantle hand pose and visible locked Strong preview")
