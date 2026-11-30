using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    // The game runs every mod's ScriptUpdate in one shared loop. If another
    // mod throws there every frame, the scripts after it are skipped and
    // SHRINE never gets its spells. This guard runs any SHRINE script the
    // shared loop skipped this frame from its own LateUpdate, once per frame.
    internal sealed class ShrineLoopGuard : MonoBehaviour
    {
        static readonly List<ThunderScript> scripts = new List<ThunderScript>();
        static readonly Dictionary<ThunderScript, int> ranFrame = new Dictionary<ThunderScript, int>();
        static ShrineLoopGuard instance;
        static bool warned;

        internal static void Register(ThunderScript script)
        {
            if (script == null) return;
            if (!scripts.Contains(script)) scripts.Add(script);
            if (instance) return;
            GameObject go = new GameObject("SHRINE_LoopGuard");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            instance = go.AddComponent<ShrineLoopGuard>();
            Debug.Log("[SHRINE] Loop guard active (R71)");
        }

        // Called at the start of each guarded ScriptUpdate. False means it
        // already ran this frame, so the caller returns.
        internal static bool Enter(ThunderScript script)
        {
            int frame = Time.frameCount;
            int last;
            if (ranFrame.TryGetValue(script, out last) && last == frame) return false;
            ranFrame[script] = frame;
            return true;
        }

        void LateUpdate()
        {
            int frame = Time.frameCount;
            for (int i = 0; i < scripts.Count; i++)
            {
                ThunderScript s = scripts[i];
                if (s == null) continue;
                int last;
                if (ranFrame.TryGetValue(s, out last) && last == frame) continue;
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("[SHRINE] Another mod is breaking the shared script loop; SHRINE is running its own updates instead");
                }
                try { s.ScriptUpdate(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        void Start()
        {
            Debug.Log("[SHRINE] Loop guard running");
        }

        void OnDestroy() { if (instance == this) instance = null; }
    }
}
