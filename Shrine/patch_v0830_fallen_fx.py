from pathlib import Path
p=Path('Shrine/src/src/Shared/ShrineFallenMarkings.cs')
s=p.read_text()
def replace(a,b):
 global s
 assert s.count(a)==1,(a[:90],s.count(a))
 s=s.replace(a,b,1)
replace("        private Material[] partMaterial;\n",
"""        private Material[] partMaterial;
        private float opacity;
        private const float FadeInSeconds = 0.55f;
        private const float FadeOutSeconds = 0.40f;

        private void ApplyOpacity(float alpha)
        {
            foreach (Material m in materials)
            {
                if (!m) continue;
                Color color = Color.white;
                color.a = Mathf.Clamp01(alpha);
                m.color = color;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
                if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            }
        }
""")
replace("""            if (!active)
            {
                if (showing)
                {
                    foreach (Overlay o in overlays)
                        if (o.gameObject) o.gameObject.SetActive(false);
                    showing = false;
                    Debug.Log("[SHRINE] Fallen skin markings OFF");
                }
                return;
            }
            if (!player || String.IsNullOrEmpty(root)) return;""",
"""            if (!active)
            {
                if (!showing) return;
                opacity = Mathf.MoveTowards(opacity, 0f,
                    Mathf.Max(0f, UnityEngine.Time.unscaledDeltaTime) / FadeOutSeconds);
                ApplyOpacity(opacity);
                if (opacity <= 0.001f)
                {
                    foreach (Overlay o in overlays)
                        if (o.gameObject) o.gameObject.SetActive(false);
                    showing = false;
                    Debug.Log("[SHRINE] Fallen skin markings faded OUT");
                }
                return;
            }
            if (!player || String.IsNullOrEmpty(root)) return;""")
replace("""            if (!built || showing) return;
            foreach (Overlay o in overlays)
                if (o.gameObject) o.gameObject.SetActive(true);
            showing = true;
            Debug.Log("[SHRINE] Fallen skin markings ON (" + overlays.Count + " skinned decal layer(s))");""",
"""            if (!built) return;
            if (!showing)
            {
                ApplyOpacity(opacity);
                foreach (Overlay o in overlays)
                    if (o.gameObject) o.gameObject.SetActive(true);
                showing = true;
                Debug.Log("[SHRINE] Fallen skin markings fading IN (" + overlays.Count + " layers)");
            }
            opacity = Mathf.MoveTowards(opacity, 1f,
                Mathf.Max(0f, UnityEngine.Time.unscaledDeltaTime) / FadeInSeconds);
            ApplyOpacity(opacity);""")
replace("""            showing = false;
        }

        private void DestroyOwned()""",
"""            showing = false;
            opacity = 0f;
        }

        private void DestroyOwned()""")
replace("""            built = false;
            showing = false;
        }

        private void Build(Creature player)""",
"""            built = false;
            showing = false;
            opacity = 0f;
        }

        private void Build(Creature player)""")
p.write_text(s)
print("Applied smooth head/body marking alpha fades, preserving shader, textures and geometry.")
