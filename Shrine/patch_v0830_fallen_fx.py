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

gate=Path('Shrine/src/src/Shared/ShrineAbilityGate.cs')
g=gate.read_text()
assert g.count('        private ShrineFallenStats fallenStats;')==1
g=g.replace('        private ShrineFallenStats fallenStats;',
'''        private ShrineFallenStats fallenStats;
        private ShrineFallenActivationAudio activationAudio;
        private bool lastFallenActive;''',1)
assert g.count('            fallenStats = new ShrineFallenStats();')==1
g=g.replace('            fallenStats = new ShrineFallenStats();',
'''            fallenStats = new ShrineFallenStats();
            if (activationAudio != null) activationAudio.Reset();
            activationAudio = new ShrineFallenActivationAudio();
            lastFallenActive = false;''',1)
assert g.count('                player = current;\n                ShrineRuntime.Reset();')==1
g=g.replace('                player = current;\n                ShrineRuntime.Reset();',
'''                if (activationAudio != null) activationAudio.Reset();
                lastFallenActive = false;
                player = current;
                ShrineRuntime.Reset();''',1)
assert g.count('            bool active = ShrineRuntime.IsActive;')==1
g=g.replace('            bool active = ShrineRuntime.IsActive;',
'''            bool active = ShrineRuntime.IsActive;
            if (active && !lastFallenActive)
            {
                try { if (activationAudio != null) activationAudio.Play(player, modRoot); }
                catch (Exception exception)
                {
                    Debug.LogWarning("[SHRINE] Fallen activation audio skipped: " + exception.Message);
                }
            }
            lastFallenActive = active;''',1)
assert g.count('            if (fallenStats != null) fallenStats.Reset();\n            fallenStats = null;')==1
g=g.replace('            if (fallenStats != null) fallenStats.Reset();\n            fallenStats = null;',
'''            if (activationAudio != null) activationAudio.Reset();
            activationAudio = null;
            if (fallenStats != null) fallenStats.Reset();
            fallenStats = null;''',1)
gate.write_text(g)
Path('Shrine/src/src/Shared/ShrineFallenActivationAudio.cs').write_text(r'''using System;
using System.IO;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    // One-shot local activation audio. Optional PCM16 .wav asset, no gameplay dependency.
    internal sealed class ShrineFallenActivationAudio
    {
        private AudioSource source;
        private AudioClip clip;
        private string loadedPath;
        private Creature bound;
        internal void Play(Creature player, string modRoot)
        {
            if (!player || String.IsNullOrEmpty(modRoot)) return;
            string path = Path.Combine(modRoot, "Assets", "FallenActivation.wav");
            if (!File.Exists(path))
            {
                Debug.LogWarning("[SHRINE] No Fallen activation clip at " + path);
                return;
            }
            if (player != bound || !source)
            {
                Reset();
                bound = player;
                source = player.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.volume = 1f;
            }
            if (!clip || loadedPath != path)
            {
                if (clip) UnityEngine.Object.Destroy(clip);
                clip = LoadPcmWave(path);
                loadedPath = path;
            }
            if (clip) source.PlayOneShot(clip, 1f);
        }
        internal void Reset()
        {
            if (source) UnityEngine.Object.Destroy(source);
            if (clip) UnityEngine.Object.Destroy(clip);
            source = null;
            clip = null;
            loadedPath = null;
            bound = null;
        }
        private static AudioClip LoadPcmWave(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read))
            using (var reader = new BinaryReader(stream))
            {
                if (stream.Length < 44 || stream.Length > 16000000 ||
                    reader.ReadUInt32() != 0x46464952U) throw new InvalidDataException("Expected RIFF WAV");
                reader.ReadUInt32(); // file length
                if (reader.ReadUInt32() != 0x45564157U) throw new InvalidDataException("Expected WAVE");
                ushort format=0, channels=0, bits=0;
                int rate=0, dataAt=-1, dataLength=0;
                while (stream.Position+8 <= stream.Length)
                {
                    uint id=reader.ReadUInt32();
                    uint chunkLength=reader.ReadUInt32();
                    long at=stream.Position;
                    long end=at+chunkLength;
                    if (end>stream.Length) throw new InvalidDataException("Corrupt WAV chunk");
                    if (id==0x20746d66U && chunkLength >= 16)
                    {
                        format=reader.ReadUInt16();
                        channels=reader.ReadUInt16();
                        rate=reader.ReadInt32();
                        reader.ReadUInt32();
                        reader.ReadUInt16();
                        bits=reader.ReadUInt16();
                    }
                    else if (id==0x61746164U)
                    {
                        dataAt=(int)at;
                        dataLength=(int)chunkLength;
                    }
                    stream.Position=end+(chunkLength&1);
                }
                if (format!=1 || (channels!=1 && channels!=2) || bits!=16 ||
                    rate<8000 || rate>48000 || dataAt<0 || dataLength<=0)
                    throw new InvalidDataException("Fallen clip requires 16-bit PCM mono/stereo WAV");
                stream.Position=dataAt;
                int samples=dataLength/2;
                float[] decoded=new float[samples];
                for (int i=0;i<samples;i++) decoded[i]=reader.ReadInt16()/32768f;
                AudioClip audio=AudioClip.Create("SHRINE Fallen activation",samples/channels,channels,rate,false);
                audio.SetData(decoded,0);
                return audio;
            }
        }
    }
}
''')
print("Added single rising-edge Fallen clip player, reversible on creature swap/unload")
