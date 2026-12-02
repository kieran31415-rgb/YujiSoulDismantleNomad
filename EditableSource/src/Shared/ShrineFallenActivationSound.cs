using System;
using System.IO;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Player-local one-shot awakening clip. Reflection is required because
    /// the available PC 1.3.2 reference assemblies omit UnityEngine.AudioModule.
    /// An absent optional audio asset must never interrupt Fallen gameplay.
    /// </summary>
    internal static class ShrineFallenActivationSound
    {
        private static object clip;
        private static MethodInfo play;
        private static string cachedPath;

        /// <summary>Decodes the WAV once at load, so activating the Fallen never pauses to read it.</summary>
        internal static void Preload(string modRoot)
        {
            try
            {
                if (String.IsNullOrEmpty(modRoot)) return;
                string path = Path.Combine(modRoot, "Sounds", "fallen-awakening.wav");
                if (clip != null && cachedPath == path) return;
                if (File.Exists(path)) { Load(path); cachedPath = path; }
            }
            catch (Exception ex) { Debug.LogWarning("[SHRINE] Fallen sound preload: " + ex.Message); }
        }

        internal static void Play(Creature player, string modRoot)
        {
            if (!player || String.IsNullOrEmpty(modRoot)) return;
            try
            {
                string path = Path.Combine(modRoot, "Sounds", "fallen-awakening.wav");
                if (!File.Exists(path))
                {
                    Debug.LogWarning("[SHRINE] Fallen awakening WAV missing: " + path);
                    return;
                }
                if (clip == null || cachedPath != path)
                {
                    Load(path);
                    cachedPath = path;
                }
                Vector3 position = Camera.main ? Camera.main.transform.position : player.transform.position;
                play.Invoke(null, new object[] {clip, position, 0.95f});
                Debug.Log("[SHRINE] Fallen awakening sound played once");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SHRINE] Optional Fallen sound unavailable: " + ex.Message);
            }
        }

        private static void Load(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 44 || Ascii(bytes, 0, 4) != "RIFF" ||
                Ascii(bytes, 8, 4) != "WAVE")
                throw new InvalidDataException("Expected RIFF WAVE audio");
            int channels = 0, rate = 0, bits = 0, format = -1, dataAt = -1, dataLength = 0;
            for (int cursor = 12; cursor + 8 <= bytes.Length;)
            {
                string chunk = Ascii(bytes, cursor, 4);
                int len = BitConverter.ToInt32(bytes, cursor + 4);
                int start = cursor + 8;
                if (len < 0 || start > bytes.Length - len) break;
                if (chunk == "fmt " && len >= 16)
                {
                    format = BitConverter.ToUInt16(bytes, start);
                    channels = BitConverter.ToUInt16(bytes, start + 2);
                    rate = BitConverter.ToInt32(bytes, start + 4);
                    bits = BitConverter.ToUInt16(bytes, start + 14);
                }
                else if (chunk == "data")
                {
                    dataAt = start; dataLength = len; break;
                }
                cursor = start + len + (len & 1);
            }
            if (format != 1 || channels != 1 || rate != 44100 || bits != 16 ||
                dataAt < 0 || dataLength < 2 || (dataLength & 1) != 0)
                throw new InvalidDataException("Expected 44.1kHz 16-bit mono PCM WAV");
            float[] samples = new float[dataLength / 2];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(bytes, dataAt + i * 2) / 32768f;
            Type audioClip = FindAudioType("AudioClip");
            Type audioSource = FindAudioType("AudioSource");
            if (audioClip == null || audioSource == null)
                throw new MissingMemberException("Unity audio runtime not available");
            MethodInfo create = audioClip.GetMethod("Create", BindingFlags.Public | BindingFlags.Static,
                null, new Type[] {typeof(string),typeof(int),typeof(int),typeof(int),typeof(bool)}, null);
            MethodInfo setData = audioClip.GetMethod("SetData", BindingFlags.Public | BindingFlags.Instance,
                null, new Type[] {typeof(float[]),typeof(int)}, null);
            play = audioSource.GetMethod("PlayClipAtPoint", BindingFlags.Public | BindingFlags.Static,
                null, new Type[] {audioClip,typeof(Vector3),typeof(float)}, null);
            if (create == null || setData == null || play == null)
                throw new MissingMemberException("Unity audio API signature mismatch");
            object loaded = create.Invoke(null, new object[] {"SHRINE Fallen awakening", samples.Length,1,rate,false});
            if (!((bool)setData.Invoke(loaded, new object[] {samples,0})))
                throw new InvalidDataException("SetData rejected WAV");
            clip = loaded;
        }

        private static Type FindAudioType(string shortName)
        {
            string full = "UnityEngine." + shortName;
            Type found = Type.GetType(full + ", UnityEngine.AudioModule", false);
            if (found != null) return found;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                found = asm.GetType(full, false);
                if (found != null) return found;
            }
            return null;
        }
        private static string Ascii(byte[] bytes, int at, int len)
        {
            return System.Text.Encoding.ASCII.GetString(bytes, at, len);
        }
    }
}
