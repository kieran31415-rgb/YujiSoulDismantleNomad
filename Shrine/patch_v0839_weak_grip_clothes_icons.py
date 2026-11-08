#!/usr/bin/env python3
"""v0.8.39 stability: shorter aimed cone, longer travelling invisible Weak,
separate Fallen force caps from grip stiffness, recover skin bands following
clothing/Manikin mesh replacement, and stop all wheel-icon NRE loops."""
from pathlib import Path
import re
root=Path("Shrine/src/src")
def rep(name,a,b):
    p=root/name
    s=p.read_text()
    n=s.count(a)
    assert n==1,(name,a[:100],n)
    p.write_text(s.replace(a,b,1))
def rx(name,pattern,sub,minimum=1):
    p=root/name
    s=p.read_text()
    s,n=re.subn(pattern,sub,s)
    assert n>=minimum,(name,pattern,n)
    p.write_text(s)

spell="Dismantle/Combat/ShrineDismantleSpell.cs"
rep(spell,"forward,WeakFocusHits,25f,~0","forward,WeakFocusHits,62f,~0")
rep(spell,"Physics.SphereCastNonAlloc(palm+forward*.19f,1.5f,",
          "Physics.SphereCastNonAlloc(palm+forward*.19f,2.6f,")
rep(spell,"if(alignment<.78f)continue;","if(alignment<.88f)continue;")
rep(spell,"private const float LightInterval = 0.125f;",
          "private const float LightInterval = 0.17f;")
rep(spell,
    """                        int cuts=Time.smoothDeltaTime>.033f
                            ? UnityEngine.Random.Range(24,35)
                            : UnityEngine.Random.Range(38,54);""",
    """                        // Around 8x FEWER cuts than 0.8.37 up close:
                        // smaller but still aimable 27-degree half-cone.
                        int cuts=Time.smoothDeltaTime>.033f
                            ? UnityEngine.Random.Range(5,8)
                            : UnityEngine.Random.Range(8,13);""")
rep(spell,"? UnityEngine.Random.Range(4,8) : 0;",
          "? UnityEngine.Random.Range(2,4) : 0;")
rep(spell,"float maxAngle=(j&1)==0?48f:19f;",
          "float maxAngle=(j&1)==0?27f:12f;")
rep(spell,"if(Vector3.Dot(travel,forward)<.669f)",
          "if(Vector3.Dot(travel,forward)<.891f)")
proj="Dismantle/Combat/ShrineDismantleProjectile.cs"
rep(proj,"private const float LifeSeconds = 1.1f;",
         "private const float LifeSeconds = 3.2f; // 110m at Weak travel speed")
rep(proj,"speed=heavy ? 30f : 23f;",
         "speed=heavy ? 30f : 34f;")

stats="Shared/ShrineFallenStats.cs"
rep(stats,
    """            data.gripForceMaxPosition = gripPos * LiftForceScale;
            data.gripForceMaxRotation = gripRot * LiftForceScale;""",
    """            // Never multiply controller GRIP/adhesion forces by 200:
            // doing so outruns Cleave's magnetic follower and breaks grabs.
            // Large lift force caps remain on forceMaxPosition/Rotation.
            data.gripForceMaxPosition = gripPos;
            data.gripForceMaxRotation = gripRot;""")
rep(stats,
    """            data.forcePositionSpringDamper = new Vector2(posSpring.x * LiftForceScale, posSpring.y * 4f);
            data.forceRotationSpringDamper = new Vector2(rotSpring.x * LiftForceScale, rotSpring.y * 4f);""",
    """            // Preserve vanilla spring/damping for stable hand attachment.
            data.forcePositionSpringDamper = posSpring;
            data.forceRotationSpringDamper = rotSpring;""")

mark="Shared/ShrineFallenMarkings.cs"
rep(mark,
    """            internal GameObject gameObject;
            internal Mesh mesh;""",
    """            internal GameObject gameObject;
            internal Mesh mesh;
            internal SkinnedMeshRenderer source;""")
rep(mark,
    "        private float retryAfter;\n",
    "        private float retryAfter;\n        private float nextSkinCheck;\n")
rep(mark,
    "            if (!player || String.IsNullOrEmpty(root)) return;\n",
    """            if (!player || String.IsNullOrEmpty(root)) return;
            // Changing trousers or boots can destroy/rebind Manikin skin LODs.
            // Regenerate from the NEW live skinned skin, never keep the stale
            // decal parent or freeze old band meshes in place.
            if (built && Time.unscaledTime>=nextSkinCheck)
            {
                nextSkinCheck=Time.unscaledTime+0.75f;
                bool stale=false;
                foreach(Overlay o in overlays)
                {
                    if(!o.gameObject || !o.source ||
                       !o.source.gameObject || !o.source.sharedMesh ||
                       !o.source.enabled || !o.source.gameObject.activeInHierarchy)
                    { stale=true;break; }
                }
                if(!stale)
                {
                    SkinnedMeshRenderer[] skin=player.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    foreach(SkinnedMeshRenderer candidate in skin)
                    {
                        if(!candidate || !candidate.sharedMesh ||
                           !candidate.enabled || !candidate.gameObject.activeInHierarchy ||
                           !IsSkinLegs(candidate) || !IsBareSkin(candidate))continue;
                        bool found=false;
                        foreach(Overlay o in overlays)
                            if(o.source==candidate){found=true;break;}
                        if(!found){stale=true;break;}
                    }
                }
                if(stale)
                {
                    Debug.Log("[SHRINE] Clothing changed player skin, rebuilding real skinned tattoos");
                    float previousFade=fadeAlpha;
                    DestroyOwned();
                    fadeAlpha=previousFade;
                    attempts=0;
                    retryAfter=Time.unscaledTime+.20f;
                }
            }
""")
rep(mark,
    "                try { Build(player); }\n",
    """                try
                {
                    Build(player);
                    if(built)
                    {
                        foreach(Overlay o in overlays)
                            if(o.gameObject)o.gameObject.SetActive(true);
                        showing=true;
                        ApplyFade();
                        nextSkinCheck=Time.unscaledTime+.75f;
                    }
                }
""")
rep(mark,
    "            retryAfter = 0f;\n            showing = false;",
    "            retryAfter = 0f;\n            nextSkinCheck=0f;\n            showing = false;")
rep(mark,"overlays.Add(new Overlay { gameObject=go, mesh=shell });",
         "overlays.Add(new Overlay { gameObject=go, mesh=shell, source=source });")
rep(mark,"overlays.Add(new Overlay { gameObject = go, mesh = shell });",
         "overlays.Add(new Overlay { gameObject = go, mesh = shell, source = source });")

# The 0.8.38 NRE: a wheel orb is null during fade, but the first capture
# tries targetOrb.InverseTransformVector(...) unconditionally. Guard it,
# and establish the local offset BEFORE positioning the overlay.
for file,goA,goB in [
 ("Cleave/Effects/CleaveV1Cosmetics.cs","iconObject","secondIconObject"),
 ("Dismantle/Effects/ShrineDismantleWheelIcon.cs","overlay","secondOverlay"),
 ("Dismantle/Effects/ShrineFallenWheelIcon.cs","overlay","secondOverlay")
]:
    p=root/file;s=p.read_text()
    for label,orb,go in [("First","targetOrb",goA),("Second","secondTargetOrb",goB)]:
        old="if (!captured"+label+" || captured"+label+"Orb!="+orb+")"
        new="if (visibleInWheel && "+orb+" && (!captured"+label+" || captured"+label+"Orb!="+orb+"))"
        n=s.count(old)
        assert n==1,(file,label,"capture guard",n)
        s=s.replace(old,new,1)
        # The previous implementation positioned using UNINITIALISED
        # zero local offset before its first capture. Moving capture first
        # avoids a one-frame jump when opening or changing selection.
        start=s.index("            if ("+"visibleInWheel && "+orb+" && (!captured"+label)
        b=s.index("\n            "+go+".transform.rotation",start)
        captured=s[start:b]
        posmatch=re.search(r"            "+re.escape(go)+r"\.transform\.position\s*=.*?;",s[:start],re.S)
        assert posmatch,(file,label,"position")
        oldPosition=posmatch.group(0)
        # Only relocate if position occurs right before capture in this method;
        # leaves the other hand's method unchanged.
        if start-posmatch.end()<100:
            s=s[:posmatch.start()]+s[posmatch.end():]
            start=s.index("            if ("+"visibleInWheel && "+orb+" && (!captured"+label)
            b=s.index("\n            "+go+".transform.rotation",start)
            s=s[:b]+"\n"+oldPosition+s[b:]
    p.write_text(s)
print("v0.8.39: long-range low-density Weak, stable Fallen grip, skin tattoo rebuild on clothing change, wheel null guards")
