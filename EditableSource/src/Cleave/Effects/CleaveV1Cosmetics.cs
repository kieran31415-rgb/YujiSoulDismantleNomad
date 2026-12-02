using System;
using System.Collections;
using System.IO;
using System.Reflection;
using ThunderRoad;
using UnityEngine;
using ShrineNomad;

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
        private object weakLoopAudio;
        private object contactAudio;
        private GameObject weakLoopObject;
        private Component weakLoopSource;
        private MethodInfo weakSourcePlay;
        private MethodInfo weakSourceStop;
        private bool weakLoopPlaying;
        private MethodInfo playClipAtPoint;
        private Texture2D knifeTexture;
        private Material iconMaterial;
        private Mesh iconMesh;
        private GameObject iconObject;
        private GameObject secondIconObject;
        private Material secondIconMaterial;
        private Transform targetOrb;
        private Transform secondTargetOrb;
        private Vector3 secondLastVisibleOrbPoint;
        private float secondLastVisibleOrbTime = -100f;
        private float nextWheelScan;
        private Vector3 lastVisibleOrbPoint;
        private float lastVisibleOrbTime = -100f;
        // Native SpellOrb effects have a ~0.25s size fade. Continue the
        // knife's fade even after isShown flips false.
        private Quaternion fixedFirstFacing, fixedSecondFacing;
        private Quaternion firstOrbLocalFacing, secondOrbLocalFacing;
        private Transform capturedFirstOrb, capturedSecondOrb;
        private bool capturedFirst, capturedSecond;
        private const float WheelReleaseFade = 0.27f;
        // Original quad was 0.14m; new circle is exactly 25% smaller.
        private const float CleaveWheelDiameter = 0.105f;
        private bool warned;
        private bool soundWarned;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            ShrineNomad.ShrineLoopGuard.Register(this);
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
                try
                {
                    contactAudio = LoadAudio(Path.Combine(root, "Sounds",
                        "weak-cleave-contact.wav"), "SHRINE_WeakContact");
                    weakLoopAudio = LoadAudio(Path.Combine(root, "Sounds",
                        "weak-cleave-loop.wav"), "SHRINE_WeakLoop_1p045s");
                    if (weakLoopAudio != null) PrepareWeakLoopSource();
                }
                catch (Exception audioError)
                {
                    Debug.LogWarning("[SHRINE v0.7.7] Weak loop audio unavailable: " +
                        audioError.Message);
                }
                try { LoadIcon(Path.Combine(root, "Icons", "SHRINE_Cleave_512.png")); }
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
        public static void PlayMinorCut(Vector3 position,float volume=1f)
        {
            if (instance == null || instance.lightAudio == null ||
                instance.playClipAtPoint == null) return;
            try
            {
                instance.playClipAtPoint.Invoke(null, new object[]
                {
                    instance.lightAudio, position, volume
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

        private void PrepareWeakLoopSource()
        {
            Type type = FindAudioType("AudioSource");
            if (type == null) return;
            weakLoopObject = new GameObject("SHRINE_WeakCleave_ContactLoop");
            UnityEngine.Object.DontDestroyOnLoad(weakLoopObject);
            weakLoopSource = weakLoopObject.AddComponent(type);
            if (!weakLoopSource) return;
            PropertyInfo clip = type.GetProperty("clip");
            PropertyInfo loop = type.GetProperty("loop");
            PropertyInfo volume = type.GetProperty("volume");
            PropertyInfo spatialBlend = type.GetProperty("spatialBlend");
            PropertyInfo playOnAwake = type.GetProperty("playOnAwake");
            weakSourcePlay = type.GetMethod("Play", Type.EmptyTypes);
            weakSourceStop = type.GetMethod("Stop", Type.EmptyTypes);
            if (clip == null || loop == null || weakSourcePlay == null ||
                weakSourceStop == null)
                throw new MissingMemberException("Unity AudioSource reflection failed");
            clip.SetValue(weakLoopSource, weakLoopAudio, null);
            loop.SetValue(weakLoopSource, true, null);
            if (volume != null) volume.SetValue(weakLoopSource, 1f, null);
            if (spatialBlend != null) spatialBlend.SetValue(weakLoopSource, 0f, null);
            if (playOnAwake != null) playOnAwake.SetValue(weakLoopSource, false, null);
        }




        public static void StopWeakLoop()
        {
            if (instance == null || !instance.weakLoopPlaying) return;
            try
            {
                if (instance.weakLoopSource && instance.weakSourceStop != null)
                    instance.weakSourceStop.Invoke(instance.weakLoopSource, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SHRINE v0.7.7] Loop stop: " + e.Message);
            }
            instance.weakLoopPlaying = false;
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
            UnityEngine.Object.DontDestroyOnLoad(iconObject);
            iconObject.AddComponent<MeshFilter>().sharedMesh = iconMesh;
            iconObject.AddComponent<MeshRenderer>().sharedMaterial = iconMaterial;
            iconObject.SetActive(false);
            secondIconMaterial = new Material(iconMaterial);
            secondIconObject = new GameObject("CleaveV1KnifeWheelIcon_OtherHand");
            UnityEngine.Object.DontDestroyOnLoad(secondIconObject);
            secondIconObject.AddComponent<MeshFilter>().sharedMesh = iconMesh;
            secondIconObject.AddComponent<MeshRenderer>().sharedMaterial = secondIconMaterial;
            secondIconObject.SetActive(false);
        }

        // Game's wheel orb is an EffectInstance, not a PNG address.
        // Locate ONLY Cleave's own wheel orb and cover Gravity's rune with
        // the supplied artwork; don't change the vanilla Gravity spell.
        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            if (!ShrineNomad.ShrineLoopGuard.Enter(this)) return;
            if (!ShrineRuntime.CleaveOn)
            {
                if (iconObject) iconObject.SetActive(false);
                if (secondIconObject) secondIconObject.SetActive(false);
                targetOrb=null;
                secondTargetOrb=null;
                return;
            }
            if (!iconObject || !knifeTexture) return;

            if (ShrineNomad.ShrineFocusTime.Now >= nextWheelScan)
            {
                nextWheelScan = ShrineNomad.ShrineFocusTime.Now + 0.085f;
                try { ScanWheel(); }
                catch (Exception error)
                {
                    targetOrb = null;
                    secondTargetOrb = null;
                    if (!warned)
                    {
                        warned = true;
                        Debug.LogWarning("[Cleave V.1] Wheel decoration failed: " +
                            error.Message);
                    }
                }
            }
            UpdateIconPosition();
            UpdateSecondIconPosition();
        }

        private void ScanWheel()
        {
            targetOrb = null;
            secondTargetOrb = null;
            WheelMenuSpell[] wheels = ShrineWheelScan.Get();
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
                    if (!targetOrb) targetOrb = found;
                    else if (found != targetOrb)
                    {
                        secondTargetOrb = found;
                        break;
                    }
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
                displayed == "Cleave 1.10" ||
                displayed == "Cleave (Hold / Double Tap)" ||
                displayed == "Cleave (Minor / Strong)")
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
            if (!targetOrb && Time.unscaledTime - lastVisibleOrbTime >= WheelReleaseFade)
            {
                if (iconObject.activeSelf) iconObject.SetActive(false);
                capturedFirst=false;capturedFirstOrb=null;
                return;
            }
            Camera camera = Camera.main;
            if (!camera)
            {
                if (iconObject.activeSelf) iconObject.SetActive(false);
                capturedFirst=false;capturedFirstOrb=null;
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

            if (visibleInWheel && targetOrb && (!capturedFirst || capturedFirstOrb!=targetOrb))
            {
                fixedFirstFacing=Quaternion.LookRotation(facing,Vector3.up);
                
                firstOrbLocalFacing=Quaternion.Inverse(targetOrb.rotation)*fixedFirstFacing;
                capturedFirstOrb=targetOrb;
                capturedFirst=true;
            }
            iconObject.transform.position=visibleInWheel && targetOrb
                ? targetOrb.position + (fixedFirstFacing * Vector3.forward) * .04f
                : center + (fixedFirstFacing*Vector3.forward)*.04f;
            iconObject.transform.rotation=visibleInWheel && targetOrb
                ? targetOrb.rotation*firstOrbLocalFacing
                : fixedFirstFacing;
            iconObject.transform.localScale = new Vector3(
                CleaveWheelDiameter, CleaveWheelDiameter, 1f);
        }

        // Independent rendering state, shared wheel discovery and PNG mesh.
        private void UpdateSecondIconPosition()
        {
            if (!secondIconObject) return;
            if (!secondTargetOrb &&
                Time.unscaledTime - secondLastVisibleOrbTime >= WheelReleaseFade)
            {
                if (secondIconObject.activeSelf) secondIconObject.SetActive(false);
                capturedSecond=false;capturedSecondOrb=null;
                return;
            }
            Camera camera = Camera.main;
            if (!camera)
            {
                if (secondIconObject.activeSelf) secondIconObject.SetActive(false);
                capturedSecond=false;capturedSecondOrb=null;
                return;
            }
            bool visibleInWheel = secondTargetOrb;
            if (visibleInWheel)
            {
                secondLastVisibleOrbPoint = secondTargetOrb.position;
                secondLastVisibleOrbTime = Time.unscaledTime;
            }
            float since = Time.unscaledTime - secondLastVisibleOrbTime;
            bool visible = visibleInWheel || since < WheelReleaseFade;
            if (secondIconObject.activeSelf != visible)
                secondIconObject.SetActive(visible);
            if (!visible) return;
            float alpha = visibleInWheel ? 1f :
                Mathf.Clamp01(1f - since / WheelReleaseFade);
            if (secondIconMaterial)
                secondIconMaterial.color = new Color(1f, 1f, 1f, alpha);
            Vector3 center = visibleInWheel
                ? secondTargetOrb.position : secondLastVisibleOrbPoint;
            Vector3 facing = camera.transform.position - center;
            if (facing.sqrMagnitude < 0.001f) return;
            facing.Normalize();

            if (visibleInWheel && secondTargetOrb && (!capturedSecond || capturedSecondOrb!=secondTargetOrb))
            {
                fixedSecondFacing=Quaternion.LookRotation(facing,Vector3.up);
                
                secondOrbLocalFacing=Quaternion.Inverse(secondTargetOrb.rotation)*fixedSecondFacing;
                capturedSecondOrb=secondTargetOrb;
                capturedSecond=true;
            }
            secondIconObject.transform.position=visibleInWheel && secondTargetOrb
                ? secondTargetOrb.position + (fixedSecondFacing * Vector3.forward) * .04f
                : center + (fixedSecondFacing*Vector3.forward)*.04f;
            secondIconObject.transform.rotation=visibleInWheel && secondTargetOrb
                ? secondTargetOrb.rotation*secondOrbLocalFacing
                : fixedSecondFacing;
            secondIconObject.transform.localScale = new Vector3(
                CleaveWheelDiameter, CleaveWheelDiameter, 1f);
        }

        public override void ScriptUnload()
        {
            if (instance == this) StopWeakLoop();
            if (weakLoopObject) UnityEngine.Object.Destroy(weakLoopObject);
            if (instance == this) instance = null;
            if (iconObject) UnityEngine.Object.Destroy(iconObject);
            if (secondIconObject) UnityEngine.Object.Destroy(secondIconObject);
            if (secondIconMaterial) UnityEngine.Object.Destroy(secondIconMaterial);
            if (iconMesh) UnityEngine.Object.Destroy(iconMesh);
            if (iconMaterial) UnityEngine.Object.Destroy(iconMaterial);
            if (knifeTexture) UnityEngine.Object.Destroy(knifeTexture);
            UnityEngine.Object sound = cutAudio as UnityEngine.Object;
            if (sound) UnityEngine.Object.Destroy(sound);
            sound = lightAudio as UnityEngine.Object;
            if (sound) UnityEngine.Object.Destroy(sound);
            sound = contactAudio as UnityEngine.Object;
            if (sound) UnityEngine.Object.Destroy(sound);
            sound = weakLoopAudio as UnityEngine.Object;
            if (sound) UnityEngine.Object.Destroy(sound);
            base.ScriptUnload();
        }
    }
}
