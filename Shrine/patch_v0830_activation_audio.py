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
using UnityEngine;
using ThunderRoad;

namespace ShrineNomad
{
    /// <summary>
    /// One-shot local audio on Fallen activation. Silence on deactivation.
    /// Loads a PCM16 WAV exported from the user's first activation video.
    /// Does not play looping music or alter spell sound effects.
    /// </summary>
    internal sealed class ShrineFallenActivationAudio
    {
        private const string Filename = "fallen_activation.wav";
        private AudioClip clip;
        private AudioSource source;
        private Creature owner;
        private bool attemptedLoad;

        private static string FindAudioFile()
        {
            string persistent = Application.persistentDataPath;
            string[] paths =
            {
                Path.Combine(persistent, "Mods", "ShrineCombatTest", "Assets", "FallenAudio", Filename),
                Path.Combine(persistent, "Mods", "ShrineCombatTest", Filename),
                Path.Combine(persistent, "Mods", "SHRINE", "Assets", "FallenAudio", Filename)
            };
            foreach (string path in paths)
                if (File.Exists(path)) return path;
            // Some Nomad releases place mod folders under a different
            // persistent subdirectory. One scan, never per-frame.
            try
            {
                foreach (string folder in Directory.GetDirectories(persistent, "ShrineCombatTest",
                    SearchOption.AllDirectories))
                {
                    string path = Path.Combine(folder, "Assets", "FallenAudio", Filename);
                    if (File.Exists(path)) return path;
                }
            }
            catch (Exception) { }
            return null;
        }

        internal void Play(Creature creature)
        {
            if (!creature) return;
            if (clip == null && !attemptedLoad)
            {
                attemptedLoad = true;
                string path = FindAudioFile();
                if (path != null) clip = LoadPcm16Wav(path);
                else Debug.LogWarning("[SHRINE] Fallen activation WAV missing; no sound played.");
            }
            if (clip == null) return;
            if (!source || owner != creature)
            {
                if (source) UnityEngine.Object.Destroy(source);
                owner = creature;
                source = creature.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;  // personal UI-like activation impact
                source.volume = 1f;
            }
            source.Stop();
            source.clip = clip;
            source.Play();
        }

        internal void Reset()
        {
            if (source)
            {
                source.Stop();
                UnityEngine.Object.Destroy(source);
            }
            source = null;
            owner = null;
            // Retain the decoded clip on character changes; it is immutable.
        }

        private static AudioClip LoadPcm16Wav(string filename)
        {
            byte[] data = File.ReadAllBytes(filename);
            if (data.Length < 44 || ReadFourCC(data, 0) != "RIFF" ||
                ReadFourCC(data, 8) != "WAVE")
                throw new InvalidDataException("Not a valid RIFF WAV: " + filename);
            int channelCount = 0, frequency = 0, bitsPerSample = 0, pcmFormat = 0;
            int dataOffset = -1, dataSize = 0;
            int pos = 12;
            while (pos + 8 <= data.Length)
            {
                string chunk = ReadFourCC(data, pos);
                int length = BitConverter.ToInt32(data, pos + 4);
                if (length < 0 || pos + 8L + length > data.Length)
                    throw new InvalidDataException("Invalid WAV chunk");
                if (chunk == "fmt " && length >= 16)
                {
                    pcmFormat = BitConverter.ToUInt16(data, pos + 8);
                    channelCount = BitConverter.ToUInt16(data, pos + 10);
                    frequency = BitConverter.ToInt32(data, pos + 12);
                    bitsPerSample = BitConverter.ToUInt16(data, pos + 22);
                }
                else if (chunk == "data")
                {
                    dataOffset = pos + 8;
                    dataSize = length;
                }
                pos += 8 + length + (length & 1);
            }
            if (pcmFormat != 1 || bitsPerSample != 16 ||
                channelCount < 1 || channelCount > 2 ||
                frequency < 8000 || frequency > 96000 ||
                dataOffset < 0 || dataSize < channelCount * 2)
                throw new InvalidDataException("Expected mono/stereo signed PCM16 WAV");
            int frames = dataSize / (channelCount * 2);
            float[] samples = new float[frames * channelCount];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(data, dataOffset + i * 2) / 32768f;
            AudioClip audio = AudioClip.Create("SHRINE_Fallen_Activation", frames,
                channelCount, frequency, false);
            audio.SetData(samples, 0);
            return audio;
        }

        private static string ReadFourCC(byte[] data, int offset)
        {
            return System.Text.Encoding.ASCII.GetString(data, offset, 4);
        }
    }
}
''')
print("Fallen activation rising-edge hook, one-shot PCM16 WAV player.")

# The game reference package includes UnityEngine.AudioModule.dll, but
# the legacy combat project did not need it, so add the compile reference.
project=Path("Shrine/src/Shrine.csproj")
xml=project.read_text()
assert xml.count("</Project>")==1, "Unexpected project XML layout"
reference='''  <ItemGroup>
    <Reference Include="UnityEngine.AudioModule">
      <HintPath>../../Zandatsu/references/UnityEngine.AudioModule.dll</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>
'''
if '<Reference Include="UnityEngine.AudioModule">' not in xml:
    project.write_text(xml.replace("</Project>",reference+"</Project>"))
