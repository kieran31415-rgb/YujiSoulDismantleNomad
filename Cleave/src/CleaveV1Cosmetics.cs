using System;
using System.Collections;
using System.IO;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Cleave V.1 cosmetic-only layer. ThunderScript loads independently of
    /// equipping Cleave so the knife appears when the wheel first opens.
    /// Keeps the proven v0.6 magnetic adhesion and cutting behaviour intact.
    /// The binary art and sound are supplied alongside the compiled mod.
    /// </summary>
    public sealed class CleaveV1Cosmetics : ThunderScript
    {
        private static CleaveV1Cosmetics instance;
        // Access AudioClip through reflection: the supplied PC compile refs lack
        // UnityEngine.AudioModule.dll, while the actual Quest game provides it.
        private object cutAudio;
        private object lightAudio;
        private MethodInfo playClipAtPoint;
        private Texture2D knifeTexture;
        private Material iconMaterial;
        private Mesh iconMesh;
        private GameObject iconObject;
        private Transform targetOrb;
        private float nextWheelScan;
        private Vector3 lastVisibleOrbPoint;
        private float lastVisibleOrbTime = -100f;
        // Native SpellOrb effects have a ~0.25s size fade. Continue the
        // knife's fade even after isShown flips false.
        private const float WheelReleaseFade = 0.27f;
        // Original quad was 0.14m; new circle is exactly 25% smaller.
        private const float CleaveWheelDiameter = 0.105f;
        private bool warned;
        private bool soundWarned;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            instance = this;
            try
            {
                string root = modData != null ? modData.fullPath : null;
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    root = Path.Combine(Application.persistentDataPath, "Mods", "Cleave");
                }
                try { cutAudio = LoadAudio(Path.Combine(root, "Sounds", "heavy-slash.wav"),
                    "Cleave1_9_Strong"); }
                catch (Exception audioError)
                {
                    Debug.LogWarning("[Cleave V.1] Cut audio unavailable: " +
                        audioError.Message);
                }
                try { lightAudio = LoadAudio(Path.Combine(root, "Sounds", "light-slash.wav"),
                    "Cleave1_9_Light"); }
                catch (Exception audioError)
                {
                    Debug.LogWarning("[Cleave 1.9] Light slash audio unavailable: " +
                        audioError.Message);
                }
                try { LoadIcon(Path.Combine(root, "Icons", "cleave-knife.png")); }
                catch (Exception iconError)
                {
                    Debug.LogWarning("[Cleave V.1] Knife icon unavailable: " +
                        iconError.Message);
                }
                Debug.Log("[Cleave V.1] Cosmetic assets checked at " + root);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave V.1] Cosmetics setup unavailable: " + error);
            }
        }

        public static void PlayCut(Vector3 position)
        {
            if (instance == null) return;
            try
            {
                if (instance.cutAudio != null && instance.playClipAtPoint != null)
                {
                    instance.playClipAtPoint.Invoke(null, new object[]
                    {
                        instance.cutAudio, position, 0.95f
                    });
                }
                else if (!instance.soundWarned)
                {
                    Debug.LogWarning("[Cleave V.1] Heavy Slash clip missing; cuts remain functional");
                    instance.soundWarned = true;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave V.1] Sound playback failed: " + error.Message);
            }
        }

        /// <summary>A softer, shorter companion derived from the same
        /// source as the strong slash; plays only after a real native hit.</summary>
        public static void PlayMinorCut(Vector3 position)
        {
            if (instance == null || instance.lightAudio == null ||
                instance.playClipAtPoint == null) return;
            try
            {
                instance.playClipAtPoint.Invoke(null, new object[]
                {
                    instance.lightAudio, position, 0.65f
                });
            }
            catch (Exception error)
            {
                if (!instance.soundWarned)
                {
                    instance.soundWarned = true;
                    Debug.LogWarning("[Cleave 1.9] Light audio failed: " +
                        error.Message);
                }
            }
        }

        private object LoadAudio(string path, string clipName)
        {
            if (!File.Exists(path))
            {
                Debug.LogWarning("[Cleave 1.9] Missing cut audio: " + path);
                return null;
            }

            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 44 || Ascii(bytes, 0, 4) != "RIFF" ||
                Ascii(bytes, 8, 4) != "WAVE")
                throw new InvalidDataException("Expected little-endian RIFF/WAVE");

            int channels = 0;
            int rate = 0;
            int bits = 0;
            int format = -1;
            int dataAt = -1;
            int dataLength = 0;
            for (int cursor = 12; cursor + 8 <= bytes.Length;)
            {
                string type = Ascii(bytes, cursor, 4);
                int length = BitConverter.ToInt32(bytes, cursor + 4);
                int start = cursor + 8;
                if (length < 0 || start > bytes.Length - length) break;
                if (type == "fmt " && length >= 16)
                {
                    format = BitConverter.ToUInt16(bytes, start);
                    channels = BitConverter.ToUInt16(bytes, start + 2);
                    rate = BitConverter.ToInt32(bytes, start + 4);
                    bits = BitConverter.ToUInt16(bytes, start + 14);
                }
                else if (type == "data")
                {
                    dataAt = start;
                    dataLength = length;
                    break;
                }
                cursor = start + length + (length & 1);
            }
            if (format != 1 || bits != 16 || channels < 1 || channels > 2 ||
                rate <= 0 || dataAt < 0 || dataLength < 2 * channels)
                throw new InvalidDataException("Expected 16-bit PCM WAV");

            int frames = dataLength / (2 * channels);
            float[] samples = new float[frames * channels];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(bytes, dataAt + i * 2) / 32768f;

            Type audioClipType = FindAudioType("AudioClip");
            Type audioSourceType = FindAudioType("AudioSource");
            if (audioClipType == null || audioSourceType == null)
                throw new MissingMemberException("Unity audio types unavailable");

            MethodInfo create = audioClipType.GetMethod("Create",
                BindingFlags.Public | BindingFlags.Static, null,
                new Type[] { typeof(string), typeof(int), typeof(int),
                    typeof(int), typeof(bool) }, null);
            MethodInfo setData = audioClipType.GetMethod("SetData",
                BindingFlags.Public | BindingFlags.Instance, null,
                new Type[] { typeof(float[]), typeof(int) }, null);
            playClipAtPoint = audioSourceType.GetMethod("PlayClipAtPoint",
                BindingFlags.Public | BindingFlags.Static, null,
                new Type[] { audioClipType, typeof(Vector3), typeof(float) }, null);
            if (create == null || setData == null || playClipAtPoint == null)
                throw new MissingMemberException("Unity audio methods unavailable");

            object loaded = create.Invoke(null, new object[]
            {
                clipName, frames, channels, rate, false
            });
            if (!((bool)setData.Invoke(loaded, new object[] { samples, 0 })))
                throw new InvalidDataException("AudioClip rejected the cut sound");
            return loaded;
        }

        private static Type FindAudioType(string shortName)
        {
            string full = "UnityEngine." + shortName;
            Type value = Type.GetType(full + ", UnityEngine.AudioModule", false);
            if (value != null) return value;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                value = assembly.GetType(full, false);
                if (value != null) return value;
            }
            return null;
        }

        private static string Ascii(byte[] data, int offset, int length)
        {
            return System.Text.Encoding.ASCII.GetString(data, offset, length);
        }

        private void LoadIcon(string path)
        {
            if (!File.Exists(path))
            {
                Debug.LogWarning("[Cleave V.1] Missing wheel icon: " + path);
                return;
            }

            knifeTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!knifeTexture.LoadImage(File.ReadAllBytes(path)))
                throw new InvalidDataException("Knife PNG failed to decode");
            knifeTexture.filterMode = FilterMode.Bilinear;
            knifeTexture.wrapMode = TextureWrapMode.Clamp;

            Shader shader = Shader.Find("Unlit/Transparent");
            if (!shader) shader = Shader.Find("Sprites/Default");
            if (!shader)
            {
                Debug.LogWarning("[Cleave V.1] No transparent shader; wheel icon unavailable");
                return;
            }

            iconMaterial = new Material(shader);
            iconMaterial.mainTexture = knifeTexture;
            iconMaterial.color = Color.white;
            iconMaterial.renderQueue = 4000;

            iconMesh = new Mesh();
            iconMesh.name = "CleaveV1KnifeQuad";
            iconMesh.vertices = new Vector3[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f)
            };
            iconMesh.uv = new Vector2[]
            {
                new Vector2(0,0), new Vector2(1,0),
                new Vector2(1,1), new Vector2(0,1)
            };
            iconMesh.triangles = new int[] { 0,1,2, 0,2,3 };
            iconMesh.RecalculateNormals();

            iconObject = new GameObject("CleaveV1KnifeWheelIcon");
            iconObject.AddComponent<MeshFilter>().sharedMesh = iconMesh;
            iconObject.AddComponent<MeshRenderer>().sharedMaterial = iconMaterial;
            iconObject.SetActive(false);
        }

        // Game's wheel orb is an EffectInstance, not a PNG address.
        // Locate ONLY Cleave's own wheel orb and cover Gravity's rune with
        // the supplied artwork; don't change the vanilla Gravity spell.
        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            if (!iconObject || !knifeTexture) return;

            if (Time.time >= nextWheelScan)
            {
                nextWheelScan = Time.time + 0.085f;
                try { ScanWheel(); }
                catch (Exception error)
                {
                    targetOrb = null;
                    if (!warned)
                    {
                        warned = true;
                        Debug.LogWarning("[Cleave V.1] Wheel decoration failed: " +
                            error.Message);
                    }
                }
            }
            UpdateIconPosition();
        }

        private void ScanWheel()
        {
            targetOrb = null;
            WheelMenuSpell[] wheels = UnityEngine.Object.FindObjectsOfType<WheelMenuSpell>();
            for (int i = 0; i < wheels.Length; i++)
            {
                WheelMenuSpell wheel = wheels[i];
                if (!wheel || !wheel.isActiveAndEnabled) continue;
                object shown = Member(wheel, "isShown");
                if (shown is bool && !(bool)shown) continue;
                object orbs = Member(wheel, "orbs");
                Transform found = FindCleaveOrb(orbs, 0);
                if (found)
                {
                    targetOrb = found;
                    break;
                }
            }
        }

        private static Transform FindCleaveOrb(object candidate, int depth)
        {
            if (candidate == null || depth > 5 || candidate is string) return null;

            string id = Member(candidate, "id") as string;
            object linked = Member(candidate, "linkedObject");
            string linkedId = Member(linked, "id") as string;
            string displayed = Member(candidate, "displayName") as string;
            if (id == "SpellCleaveNomad" || id == "CleaveNomad" ||
                linkedId == "SpellCleaveNomad" || linkedId == "CleaveNomad" ||
                displayed == "Cleave V.1" || displayed == "Cleave 1.1" ||
                displayed == "Cleave 1.2" || displayed == "Cleave 1.3" ||
                displayed == "Cleave 1.3.1" || displayed == "Cleave 1.4" ||
                displayed == "Cleave 1.5" ||
                displayed == "Cleave 1.5.1" ||
                displayed == "Cleave 1.5.2" ||
                displayed == "Cleave 1.6" || displayed == "Cleave 1.7" ||
                displayed == "Cleave 1.8" || displayed == "Cleave 1.9" ||
                displayed == "Cleave 1.10")
            {
                return Member(candidate, "transform") as Transform;
            }

            // orbs may be stored as lists of shells or as dictionaries;
            // recursively inspect values, never change other spell orbs.
            IEnumerable entries = candidate as IEnumerable;
            if (entries != null)
            {
                foreach (object entry in entries)
                {
                    Transform found = FindCleaveOrb(entry, depth + 1);
                    if (found) return found;
                    object value = Member(entry, "Value");
                    found = FindCleaveOrb(value, depth + 1);
                    if (found) return found;
                }
            }
            return null;
        }

        private static object Member(object value, string name)
        {
            if (value == null) return null;
            Type type = value.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Instance;
            while (type != null)
            {
                FieldInfo field = type.GetField(name, flags);
                if (field != null) return field.GetValue(value);
                PropertyInfo prop = type.GetProperty(name, flags);
                if (prop != null && prop.GetIndexParameters().Length == 0)
                    return prop.GetValue(value, null);
                type = type.BaseType;
            }
            return null;
        }

        private void UpdateIconPosition()
        {
            Camera camera = Camera.main;
            if (!camera)
            {
                if (iconObject.activeSelf) iconObject.SetActive(false);
                return;
            }

            bool visibleInWheel = targetOrb;
            if (visibleInWheel)
            {
                lastVisibleOrbPoint = targetOrb.position;
                lastVisibleOrbTime = Time.unscaledTime;
            }

            float timeSinceWheel = Time.unscaledTime - lastVisibleOrbTime;
            bool fading = !visibleInWheel && timeSinceWheel < WheelReleaseFade;
            bool visible = visibleInWheel || fading;
            if (iconObject.activeSelf != visible)
                iconObject.SetActive(visible);
            if (!visible) return;

            // Keep the last known orb position while the wheel releases:
            // isShown can become false before the native VFX finishes fading.
            // Cleave now has its own visually empty orb effect, so there is
            // also no Gravity rune hiding behind the smaller knife icon.
            float alpha = visibleInWheel ? 1f :
                Mathf.Clamp01(1f - timeSinceWheel / WheelReleaseFade);
            if (iconMaterial) iconMaterial.color = new Color(1f, 1f, 1f, alpha);

            Vector3 center = visibleInWheel
                ? targetOrb.position : lastVisibleOrbPoint;
            Vector3 facing = camera.transform.position - center;
            if (facing.sqrMagnitude < 0.001f) return;
            facing.Normalize();
            iconObject.transform.position = center + facing * 0.04f;
            iconObject.transform.rotation =
                Quaternion.LookRotation(facing, camera.transform.up);
            iconObject.transform.localScale = new Vector3(
                CleaveWheelDiameter, CleaveWheelDiameter, 1f);
        }

        public override void ScriptUnload()
        {
            if (instance == this) instance = null;
            if (iconObject) UnityEngine.Object.Destroy(iconObject);
            if (iconMesh) UnityEngine.Object.Destroy(iconMesh);
            if (iconMaterial) UnityEngine.Object.Destroy(iconMaterial);
            if (knifeTexture) UnityEngine.Object.Destroy(knifeTexture);
            UnityEngine.Object sound = cutAudio as UnityEngine.Object;
            if (sound) UnityEngine.Object.Destroy(sound);
            sound = lightAudio as UnityEngine.Object;
            if (sound) UnityEngine.Object.Destroy(sound);
            base.ScriptUnload();
        }
    }
}
