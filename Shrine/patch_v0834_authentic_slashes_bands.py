#!/usr/bin/env python3
"""v0.8.34: original Cleave slash-shaped domain VFX and true leg tattoo rings."""
from pathlib import Path
root=Path("Shrine/src/src")
p=root/"Shared/ShrineFallenMarkings.cs"
s=p.read_text()
def rep(a,b):
    global s
    n=s.count(a)
    assert n==1,(a[:125],n)
    s=s.replace(a,b,1)

# Old v0.8.33 PNGs have horizontal gaps because they were stretched across
# BOTH legs. Use one black opaque pigment texture, but generate the ring's
# actual geometry by clipping the player's LEG SKIN surface. No double lines.
rep('                "thigh_single_band_v0833.png",\n                "ankle_single_band_v0833.png"',
    '                "single_ring_ink_v0834.png",\n                "single_ring_ink_v0834.png"')

# Intercept only leg marking generation. All approved face/torso/arm/neck
# overlays, trigger/lifecycle, and fading paths remain completely unchanged.
rep('''        private void AddOverlay(SkinnedMeshRenderer source, Part part, bool zUp)
        {
            Mesh mesh = source.sharedMesh;''',
    '''        private void AddOverlay(SkinnedMeshRenderer source, Part part, bool zUp)
        {
            if (part == Part.Thigh || part == Part.Ankle)
            {
                AddLegBand(source, part, zUp);
                return;
            }
            Mesh mesh = source.sharedMesh;''')
hook="        private void AddOverlay(SkinnedMeshRenderer source, Part part, bool zUp)"
assert s.count(hook)==1
helper=r'''        /// <summary>
        /// One physically complete circumferential strip on each skinned leg,
        /// clipped against the real original surface; no 2D front projection.
        /// All other markings keep their existing approved assets unchanged.
        /// </summary>
        private void AddLegBand(SkinnedMeshRenderer source, Part part, bool zUp)
        {
            Mesh shell=ShrineLegBandProjector.Make(source,zUp,part==Part.Thigh);
            if (!shell) return;
            GameObject go=new GameObject("SHRINE_Fallen_Complete_" + part + "_Band");
            go.transform.SetParent(source.transform,false);
            SkinnedMeshRenderer renderer=go.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh=shell;
            renderer.sharedMaterial=partMaterial[(int)part];
            renderer.bones=source.bones;
            renderer.rootBone=source.rootBone;
            renderer.localBounds=source.localBounds;
            renderer.updateWhenOffscreen=source.updateWhenOffscreen;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            go.SetActive(false);
            overlays.Add(new Overlay { gameObject=go, mesh=shell });
        }

'''
s=s.replace(hook,helper+hook,1)
p.write_text(s)
extra=Path("Shrine/additions_v0834/ShrineLegBandProjector.cs")
assert extra.is_file(), "Source of leg skin clipping not found"
(root/"Shared/ShrineLegBandProjector.cs").write_text(extra.read_text())
assert s.count("AddLegBand(source, part, zUp)")==1
assert "thigh_single_band_v0833.png" not in s
print("v0.8.34: true original skinned-surface circumferential bands integrated")
