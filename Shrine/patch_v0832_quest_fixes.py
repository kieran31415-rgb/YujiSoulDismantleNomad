#!/usr/bin/env python3
"""v0.8.32 guarded corrections on top of the compiled v0.8.31 source."""
from pathlib import Path
root=Path("Shrine/src/src")
def change(file,old,new):
    p=root/file
    s=p.read_text()
    n=s.count(old)
    assert n==1,(file,old[:110],n)
    p.write_text(s.replace(old,new,1))
def alter(file,fn):
    p=root/file
    p.write_text(fn(p.read_text()))

# The NPC's 50-damage synthetic collision can throw while the game's
# onCreatureKill hook checks a missing player attribution. Never call it for
# Strong Dismantle; retain original reliable Zandatsu cut logic.
projectile="Dismantle/Combat/ShrineDismantleProjectile.cs"
change(projectile,
    """            // Primary contextual 50 damage hit, preserving native flesh
            // wounds, bleed and original Zandatsu sever attempt afterward.
            bool dealt=false;
            try { dealt=CleaveNativeSwordSlash.TrySlash(ref info,50f,4f,2f); }
            catch(Exception damageError)
            { Debug.LogWarning("[SHRINE] Strong 50 damage: "+damageError.Message); }""",
    """            // v0.8.31 log proved synthetic 50-damage collisions fail inside
            // the game's onCreatureKill player-attribution handler.
            // Subtract up to 50 real HP without a fabricated collision event.
            bool dealt=ShrineStrongHealthHit.Apply(info.creature,50f);""")
change(projectile,
       'flightLine.sharedMaterial.color=new Color(0.015f,0.015f,0.015f,0.95f);',
       'flightLine.sharedMaterial.color=new Color(0.95f,0.96f,1f,0.22f); // brief anime-light glint, NEVER a black streak')
change(projectile,"flightLine.startWidth=0.012f;","flightLine.startWidth=0.0025f;")
change(projectile,"flightLine.endWidth=0.006f;","flightLine.endWidth=0.0015f;")
change(projectile,
    """                if (!strong) ShrineWorldScorch.Mark(Hits[solid].collider,
                    Hits[solid].point,Hits[solid].normal,cutAxis);
                Destroy(gameObject);""",
    """                // No black burnt wall mark for Weak Dismantle.
                // The slash still travels and collides with the environment.
                Destroy(gameObject);""")
change(projectile,
    "flightLine.SetPosition(0,previous-axis*0.32f);",
    "flightLine.SetPosition(0,previous-axis*0.26f);")
change(projectile,
    "flightLine.SetPosition(1,previous+axis*0.32f);",
    "flightLine.SetPosition(1,previous+axis*0.26f);")
# Original Strong aim system samples the real surface. Restore it in place
# of v0.8.31's rigid floating two-point line, while limiting discontinuities.
spell="Dismantle/Combat/ShrineDismantleSpell.cs"
def restore_preview(s):
    a="            Vector3 view=(centre-CameraPosition(hand)).normalized;"
    b="        }\n        private static Vector3 CameraPosition(RagdollHand hand)"
    assert s.count(a)==1 and s.count(b)==1
    start=s.index(a);end=s.index(b,start)
    replacement="""            Vector3 view=(centre-CameraPosition(hand)).normalized;
            if (view.sqrMagnitude<0.5f) view=toward;
            const float step=0.054f;
            int half=Samples/2;
            impact=default(CleaveHitInfo);
            Vector3 normalAtCentre=Vector3.zero;
            RaycastHit centreHit;
            if(FindSurface(mid,view,out centreHit))
                normalAtCentre=centreHit.normal.normalized;
            int nearest=int.MaxValue;
            // Restored old surface-following aim line; edge limits prevent
            // large jumps and the black ribbon wrapping all around a body.
            for(int i=0;i<Samples;i++)
            {
                RaycastHit hit;
                Vector3 ideal=mid+tangent*((i-half)*step);
                valid[i]=FindSurface(ideal,view,out hit);
                if(!valid[i])continue;
                if(normalAtCentre.sqrMagnitude>.5f &&
                    Vector3.Dot(normalAtCentre,hit.normal.normalized)<.70f)
                {
                    valid[i]=false;
                    continue;
                }
                points[i]=hit.point+hit.normal*0.014f;
                int err=Math.Abs(i-half);
                if(err>=nearest)continue;
                RagdollPart part=hit.collider.GetComponentInParent<RagdollPart>();
                if(!part || !part.ragdoll || part.ragdoll.creature!=target)continue;
                CleaveHitInfo candidate=CleaveHitBus.Create(target,part,
                    hit.collider,hit.point,hit.normal,tangent,true);
                if(!candidate.Valid)continue;
                impact=candidate;
                nearest=err;
            }
            int segment=0;
            // Keep the two cleanest continuous sections; discard fragments.
            for(int i=0;i<Samples && segment<2;)
            {
                if(!valid[i]){i++;continue;}
                int from=i;
                while(i<Samples && valid[i] &&
                    (i==from || Vector3.Distance(points[i-1],points[i])<.085f))
                    i++;
                int n=i-from;
                if(n<3){if(i==from)i++;continue;}
                LineRenderer line=lines[segment];
                LineRenderer border=outlines[segment];
                segment++;
                line.positionCount=n;
                border.positionCount=n;
                for(int k=0;k<n;k++)
                {
                    line.SetPosition(k,points[from+k]);
                    border.SetPosition(k,points[from+k]);
                }
            }
            for(int i=segment;i<lines.Length;i++)
            {
                if(lines[i])lines[i].positionCount=0;
                if(outlines[i])outlines[i].positionCount=0;
            }
"""
    return s[:start]+replacement+s[end:]
alter(spell,restore_preview)
# Restore forgiving but hand-relative Strong acquisition without allowing
# head locomotion or wrist rotation to count as an actual swing.
change(spell,
    "int n=Physics.SphereCastNonAlloc(palm+facing*0.06f,0.16f,",
    "int n=Physics.SphereCastNonAlloc(palm+facing*0.06f,0.23f,")
# Keep the Slashing line dark on the TARGET only (not in flying Weak).
# The previous Cleave visual multiplier for strong remains 3x.

# New real tattoo assets. Preserve approved torso, arm and head materials.
markings="Shared/ShrineFallenMarkings.cs"
change(markings,
    "private enum Part { Front, Back, Arms, Side, Top, Head }",
    "private enum Part { Front, Back, Arms, Side, Top, Head, Thigh, Ankle }")
change(markings,
    "partMaterial = new Material[6];",
    "partMaterial = new Material[8];")
change(markings,
    '"SHRINE_Sukuna_Face_UV_1024_v0816.png"',
    '"SHRINE_Sukuna_Face_UV_1024_v0832.png",\n                "thigh_double_bands_v0832.png",\n                "ankle_wrists_v0832.png"')
change(markings,
    """                if (head)
                    AddOverlay(source, Part.Head, zUp);
                else
                    for (int part = 0; part < (int)Part.Head; ++part)
                        AddOverlay(source, (Part)part, zUp);""",
    """                if (head)
                    AddOverlay(source, Part.Head, zUp);
                else if (IsSkinLegs(source))
                {
                    AddOverlay(source, Part.Thigh, zUp);
                    AddOverlay(source, Part.Ankle, zUp);
                }
                else
                    for (int part = 0; part < (int)Part.Head; ++part)
                        AddOverlay(source, (Part)part, zUp);""")
change(markings,
    "        private static bool IsHead(SkinnedMeshRenderer renderer)\n",
    """        private static bool IsSkinLegs(SkinnedMeshRenderer renderer)
        {
            string name=(renderer.name+" "+renderer.sharedMesh.name).ToLowerInvariant();
            // Only the real player Legs_LOD, never clothing or civilian mesh.
            return (name.Contains("legs_lod") || name.Contains("leg_lod")) &&
                !name.Contains("civilian") && !name.Contains("trouser") &&
                !name.Contains("pants") && !name.Contains("outfit");
        }

        private static bool IsHead(SkinnedMeshRenderer renderer)
""")
change(markings,
    "case Part.Head: return c.z >= 1.795f; // remove legacy lower-neck UV artifacts",
    "case Part.Head: return true; // fine lower jaw clipping is performed per actual head-mesh bounds")
change(markings,
    """                    if (!Include(part, centre, normal)) continue;""",
    """                    if (part == Part.Head)
                    {
                        // v0.8.31's fixed global 1.795m cutoff could erase the
                        // chin on a Quest local-coordinate Head_LOD1. Clip just
                        // the low neck band relative to that actual head mesh.
                        float bottom=ModelPosition(mesh.bounds.min,zUp).z;
                        float height=zUp ? mesh.bounds.size.z : mesh.bounds.size.y;
                        float ratio=(centre.z-bottom)/Mathf.Max(height,.01f);
                        if(ratio<.14f)continue;
                    }
                    else if (part == Part.Thigh || part == Part.Ankle)
                    {
                        float bottom=ModelPosition(mesh.bounds.min,zUp).z;
                        float height=zUp ? mesh.bounds.size.z : mesh.bounds.size.y;
                        float ratio=(centre.z-bottom)/Mathf.Max(height,.01f);
                        if(part==Part.Thigh && (ratio<.52f || ratio>.82f))continue;
                        if(part==Part.Ankle && (ratio<.06f || ratio>.25f))continue;
                    }
                    else if (!Include(part, centre, normal)) continue;""")
change(markings,
    """                        outUv.Add(Project(part, CanonicalPosition(vertices[vi], zUp, mesh.bounds),
                            part == Part.Head ? originalUv[vi] : Vector2.zero));""",
    """                        if(part==Part.Thigh || part==Part.Ankle)
                        {
                            Vector3 pos=CanonicalPosition(vertices[vi],zUp,mesh.bounds);
                            Vector3 start=ModelPosition(mesh.bounds.min,zUp);
                            float height=zUp ? mesh.bounds.size.z : mesh.bounds.size.y;
                            // Map each actual Leg_LOD1 vertex into custom ink
                            // with the source mesh's own stable local bounds.
                            outUv.Add(new Vector2(
                                Mathf.Clamp01((pos.x-start.x)/Mathf.Max(.01f,mesh.bounds.size.x)),
                                Mathf.Clamp01((pos.z-start.z)/Mathf.Max(.01f,height))));
                        }
                        else
                            outUv.Add(Project(part, CanonicalPosition(vertices[vi], zUp, mesh.bounds),
                                part == Part.Head ? originalUv[vi] : Vector2.zero));""")
# Do not disturb the approved collar that lies ABOVE the neck.
# Only the head mesh's lower neck band is discarded.
a=Path("Shrine/additions_v0832/ShrineStrongHealthHit.cs")
assert a.is_file()
(root/"Shared/ShrineStrongHealthHit.cs").write_text(a.read_text())
print("v0.8.32 applied: safe strong, clean projected preview, no black Weak lines, legs/ankles and chin")
