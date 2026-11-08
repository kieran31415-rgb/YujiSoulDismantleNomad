#!/usr/bin/env python3
"""v0.8.30: optional one-shot Fallen audio and smooth marking alpha transitions.
Apply after all existing SHRINE v0.8.29 source patches; gameplay is unchanged.
"""
from pathlib import Path
root=Path("Shrine/src/src/Shared")
p=root/"ShrineFallenMarkings.cs"
s=p.read_text()
def rep(a,b):
    global s
    assert s.count(a)==1, (a[:100],s.count(a))
    s=s.replace(a,b,1)
rep("        private bool showing;\n",
    "        private bool showing;\n        private bool previousActive;\n        private float fadeAlpha;\n")
start=s.index("            if (!active)\n            {")
end=s.index("            if (!built && attempts < 4",start)
s=s[:start]+"""            if (active && !previousActive && player && !String.IsNullOrEmpty(root))
                ShrineFallenActivationSound.Play(player, root);
            previousActive = active;
            if (!active)
            {
                if (showing)
                {
                    MoveFade(0f);
                    if (fadeAlpha <= 0.001f)
                    {
                        foreach (Overlay o in overlays)
                            if (o.gameObject) o.gameObject.SetActive(false);
                        showing = false;
                        Debug.Log("[SHRINE] Fallen skin markings faded OUT");
                    }
                }
                return;
            }
            if (!player || String.IsNullOrEmpty(root)) return;
"""+s[end:]
start=s.index("            if (!built || showing) return;")
end=s.index("\n        }\n\n        internal void Reset()",start)
s=s[:start]+"""            if (!built) return;
            if (!showing)
            {
                fadeAlpha = 0f;
                ApplyFade();
                foreach (Overlay o in overlays)
                    if (o.gameObject) o.gameObject.SetActive(true);
                showing = true;
                Debug.Log("[SHRINE] Fallen markings fading IN");
            }
            MoveFade(1f);"""+s[end:]
rep("            retryAfter = 0f;\n            showing = false;\n",
    "            retryAfter = 0f;\n            showing = false;\n            previousActive = false;\n            fadeAlpha = 0f;\n")
rep("        private void DestroyOwned()\n        {",
"""        private void MoveFade(float target)
        {
            fadeAlpha = Mathf.MoveTowards(fadeAlpha, target,
                Time.unscaledDeltaTime / (target > fadeAlpha ? 0.65f : 0.55f));
            ApplyFade();
        }

        private void ApplyFade()
        {
            foreach (Material material in materials)
            {
                if (!material) continue;
                Color tint = new Color(1f, 1f, 1f, fadeAlpha);
                material.color = tint;
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", tint);
            }
        }

        private void DestroyOwned()
        {""")
p.write_text(s)
audio=Path("Shrine/audio/ShrineFallenActivationSound.cs")
assert audio.is_file(), "Missing audio source"
(root/"ShrineFallenActivationSound.cs").write_text(audio.read_text())
assert s.count("MoveFade(1f)")==1 and s.count("MoveFade(0f)")==1
print("Fallen sound one-shot and marking fades integrated; no combat changes")
