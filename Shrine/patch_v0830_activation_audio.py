from pathlib import Path
root=Path("Shrine/src/src")
p=root/"Shared/ShrineAbilityGate.cs"
s=p.read_text()
def change(old,new):
    global s
    assert s.count(old)==1,(old,s.count(old))
    s=s.replace(old,new,1)

change("private ShrineFallenStats fallenStats;",
       "private ShrineFallenStats fallenStats;\n        private ShrineFallenActivationAudio fallenActivationAudio;\n        private bool previousFallenState;")
change("fallenStats = new ShrineFallenStats();",
       "fallenStats = new ShrineFallenStats();\n            fallenActivationAudio = new ShrineFallenActivationAudio();\n            previousFallenState = false;")
change("                player = current;\n                ShrineRuntime.Reset();",
       "                previousFallenState = false;\n                if (fallenActivationAudio != null) fallenActivationAudio.Reset();\n                player = current;\n                ShrineRuntime.Reset();")
change("            bool active = ShrineRuntime.IsActive;\n",
       """            bool active = ShrineRuntime.IsActive;
            if (active && !previousFallenState)
            {
                // Once per OFF->ON transition, never every Update frame.
                try { if (fallenActivationAudio != null) fallenActivationAudio.Play(player); }
                catch (Exception exception)
                {
                    Debug.LogWarning("[SHRINE] Activation sound unavailable: " + exception.Message);
                }
            }
            previousFallenState = active;
""")
change("            fallenStats = null;\n            if (markings != null) markings.Reset();",
       "            fallenStats = null;\n            if (fallenActivationAudio != null) fallenActivationAudio.Reset();\n            fallenActivationAudio = null;\n            previousFallenState = false;\n            if (markings != null) markings.Reset();")
p.write_text(s)

(root/"Shared/ShrineFallenActivationAudio.cs").write_text(r'''using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using ThunderRoad;

namespace ShrineNomad
{
    // AudioEngine types are deliberately resolved at runtime: the supplied
    // PC 1.3.2 compile reference pack lacks UnityEngine.AudioModule.dll.
    internal sealed class ShrineFallenActivationAudio
    {
        private const string Filename = "fallen_activation.wav";
        private UnityEngine.Object clip;
        private Component source;
        private Creature owner;
        private bool attemptedLoad;

        internal void Play(Creature player)
        {
            if (!player) return;
            if (!attemptedLoad)
            {
                attemptedLoad = true;
                try
                {
                    string path = FindAudioFile();
                    if (path != null) clip = LoadPcm16Wav(path);
                    else Debug.LogWarning("[SHRINE] No Fallen activation WAV installed");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[SHRINE] Could not decode Fallen activation WAV: " + ex.Message);
                }
            }
            if (!clip) return;
            try
            {
                if (!source || owner != player)
                {
                    if (source) UnityEngine.Object.Destroy(source);
                    owner = player;
                    Type sourceType = Type.GetType("UnityEngine.AudioSource, UnityEngine.AudioModule");
                    if (sourceType == null) throw new InvalidOperationException("AudioSource unavailable");
                    source = player.gameObject.AddComponent(sourceType);
                    SetProperty(source, "playOnAwake", false);
                    SetProperty(source, "loop", false);
                    SetProperty(source, "spatialBlend", 0f);
                    SetProperty(source, "volume", 1f);
                }
                source.GetType().GetMethod("Stop", Type.EmptyTypes).Invoke(source, null);
                SetProperty(source, "clip", clip);
                source.GetType().GetMethod("Play", Type.EmptyTypes).Invoke(source, null);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SHRINE] Fallen audio playback failed: " + ex.Message);
            }
        }

        internal void Reset()
        {
            if (source)
            {
                try { source.GetType().GetMethod("Stop", Type.EmptyTypes).Invoke(source, null); }
                catch (Exception) { }
                UnityEngine.Object.Destroy(source);
            }
            source = null;
            owner = null;
        }

        private static void SetProperty(object instance, string property, object value)
        {
            var prop = instance.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance);
            if (prop == null) throw new MissingMemberException(property);
            prop.SetValue(instance, value, null);
        }

        private static string FindAudioFile()
        {
            string persistent = Application.persistentDataPath;
            string[] paths = {
                Path.Combine(persistent, "Mods", "ShrineCombatTest", "Assets", "FallenAudio", Filename),
                Path.Combine(persistent, "Mods", "SHRINE", "Assets", "FallenAudio", Filename)
            };
            foreach (string p in paths) if (File.Exists(p)) return p;
            try
            {
                foreach (string folder in Directory.GetDirectories(persistent, "ShrineCombatTest", SearchOption.AllDirectories))
                {
                    string path = Path.Combine(folder, "Assets", "FallenAudio", Filename);
                    if (File.Exists(path)) return path;
                }
            }
            catch (Exception) { }
            return null;
        }

        private static UnityEngine.Object LoadPcm16Wav(string filename)
        {
            byte[] data = File.ReadAllBytes(filename);
            if (data.Length < 44 || FourCC(data, 0) != "RIFF" || FourCC(data, 8) != "WAVE")
                throw new InvalidDataException("Not RIFF PCM WAV");
            int channels = 0, rate = 0, fmt = 0, bits = 0, offset = -1, size = 0;
            int cursor = 12;
            while (cursor + 8 <= data.Length)
            {
                int n = BitConverter.ToInt32(data, cursor + 4);
                if (n < 0 || cursor + 8L + n > data.Length)
                    throw new InvalidDataException("Bad WAV chunk");
                string chunk = FourCC(data, cursor);
                if (chunk == "fmt " && n >= 16)
                {
                    fmt = BitConverter.ToUInt16(data, cursor + 8);
                    channels = BitConverter.ToUInt16(data, cursor + 10);
                    rate = BitConverter.ToInt32(data, cursor + 12);
                    bits = BitConverter.ToUInt16(data, cursor + 22);
                }
                else if (chunk == "data")
                {
                    offset = cursor + 8;
                    size = n;
                }
                cursor += 8 + n + (n & 1);
            }
            if (fmt != 1 || bits != 16 || channels < 1 || channels > 2 ||
                rate < 8000 || rate > 96000 || offset < 0 || size < channels * 2)
                throw new InvalidDataException("Expected mono/stereo signed PCM16 WAV");
            int frames = size / (channels * 2);
            float[] samples = new float[frames * channels];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(data, offset + 2 * i) / 32768f;

            Type audioClipType = Type.GetType("UnityEngine.AudioClip, UnityEngine.AudioModule");
            if (audioClipType == null) throw new InvalidOperationException("AudioClip unavailable");
            MethodInfo create = audioClipType.GetMethod("Create",
                new [] { typeof(string), typeof(int), typeof(int), typeof(int), typeof(bool) });
            if (create == null) throw new MissingMethodException("AudioClip.Create");
            object clip = create.Invoke(null,
                new object[] {"SHRINE_Fallen_Activation", frames, channels, rate, false});
            MethodInfo setData = audioClipType.GetMethod("SetData",
                new [] { typeof(float[]), typeof(int) });
            if (setData == null || !(bool)setData.Invoke(clip,new object[] {samples, 0}))
                throw new InvalidOperationException("AudioClip.SetData failed");
            return (UnityEngine.Object)clip;
        }

        private static string FourCC(byte[] data, int index)
        {
            return System.Text.Encoding.ASCII.GetString(data, index, 4);
        }
    }
}''')

print("Fallen activation rising-edge hook, one-shot PCM16 WAV player.")

