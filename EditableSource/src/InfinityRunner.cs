using System;
using System.Collections;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Loads Infinity and drives it from its own MonoBehaviour (Update, FixedUpdate, after-physics and LateUpdate), so
    /// another mod breaking the game's shared script loop can't switch Infinity off.
    /// </summary>
    public sealed class InfinityLoader : ThunderScript
    {
        internal const string Version = "1.4.13";
        internal static string Root;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            Root = modData != null ? modData.fullPath : null;
            InfinityRunner.Ensure();
            Debug.Log("[Infinity] Infinity " + Version + " loaded" + (InfinityState.Toggled ? " (latched on)" : ""));
        }
    }

    internal sealed class InfinityRunner : MonoBehaviour
    {
        private const string RunnerName = "Infinity_Runner";
        private static InfinityRunner instance;
        private readonly InfinityWheelIcon icon = new InfinityWheelIcon();
        private float nextGrant;
        private static readonly WaitForFixedUpdate afterPhysics = new WaitForFixedUpdate();
        private int errors;

        /// <summary>Somewhere to run Infinity's own coroutines that outlives levels.</summary>
        internal static MonoBehaviour Host { get { return instance; } }

        internal static void Ensure()
        {
            if (instance) return;
            RemoveOldRunners();
            GameObject go = new GameObject(RunnerName);
            DontDestroyOnLoad(go);
            instance = go.AddComponent<InfinityRunner>();
        }

        /// <summary>
        /// A runner left by an older copy of Infinity loaded earlier in this session (the mod manager's hot reload) would
        /// keep running its own, older Infinity alongside this one: it is stopped.
        /// </summary>
        private static void RemoveOldRunners()
        {
            try
            {
                foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
                {
                    if (!go || !go.scene.IsValid() || go.name != RunnerName) continue;
                    if (go.GetComponent<InfinityRunner>()) continue;
                    Debug.LogWarning("[Infinity] Stopping an older copy of Infinity loaded earlier in this session (restart the game to be sure nothing of it is left)");
                    Destroy(go);
                }
            }
            catch (Exception) { }
        }

        private Action aSpell, aState, aHaptics, aShell, aGuard, aLightning, aGravity, aStruggle, aWheel, aIcon, aBodies,
            aAfter, aLightningAfter, aParticles, aPose, aGuardLate;

        private void Awake()
        {
            aSpell = InfinitySpell.TickAll; aState = InfinityState.Tick; aHaptics = InfinityHaptics.Tick;
            aShell = () => InfinityShell.Tick(this); aGuard = InfinityDamageGuard.Tick; aLightning = InfinityLightning.Tick;
            aGravity = InfinityGravity.Tick; aStruggle = InfinityStruggle.FixedTick; aWheel = Wheel; aIcon = icon.Tick;
            aBodies = InfinityBodies.FixedTick; aAfter = InfinityBodies.AfterPhysics; aLightningAfter = InfinityLightning.AfterPhysics;
            aParticles = InfinityParticles.Tick; aPose = InfinityShell.LatePose; aGuardLate = InfinityDamageGuard.LateTick;
            icon.Load(InfinityLoader.Root);
            InfinityLightning.Init();
            InfinityState.Deactivated += OnDown;
            EventManager.onLevelUnload += OnLevelUnload;
            EventManager.onUnpossess += OnUnpossess;
            StartCoroutine(AfterPhysicsLoop());
        }

        private void OnDestroy()
        {
            InfinityState.Deactivated -= OnDown;
            EventManager.onLevelUnload -= OnLevelUnload;
            EventManager.onUnpossess -= OnUnpossess;
            if (instance == this)
            {
                LetGoOfEverything();
                instance = null;
            }
        }

        private static void OnDown()
        {
            InfinityBodies.ReleaseAll(true);
            InfinityStruggle.ReleaseAll();
            InfinityLightning.ReleaseAll();
        }

        /// <summary>
        /// The level is going away, or you're leaving this body (a new save, death, back to the menu): everything Infinity
        /// changed is given back exactly as it was, so nothing carries over to the next level or the next body.
        /// </summary>
        private static void LetGoOfEverything()
        {
            try { InfinityBodies.Reset(); } catch (Exception e) { Debug.LogWarning("[Infinity] Reset (bodies): " + e.Message); }
            try { InfinityStruggle.ReleaseAll(); } catch (Exception e) { Debug.LogWarning("[Infinity] Reset (enemies): " + e.Message); }
            try { InfinityLightning.ReleaseAll(); } catch (Exception e) { Debug.LogWarning("[Infinity] Reset (lightning): " + e.Message); }
            try { InfinityGravity.Reset(); } catch (Exception e) { Debug.LogWarning("[Infinity] Reset (gravity): " + e.Message); }
            try { InfinityParticles.Reset(); } catch (Exception e) { Debug.LogWarning("[Infinity] Reset (particles): " + e.Message); }
        }

        private static void OnLevelUnload(LevelData level, LevelData.Mode mode, EventTime time)
        {
            if (time == EventTime.OnStart) LetGoOfEverything();
        }

        private static void OnUnpossess(Creature creature, EventTime time)
        {
            if (time == EventTime.OnStart) LetGoOfEverything();
        }

        private void Update()
        {
            Step("spell", aSpell);
            Step("state", aState);
            Step("haptics", aHaptics);
            Step("shell", aShell);
            Step("guard", aGuard);
            Step("lightning", aLightning);
            Step("gravity", aGravity);
            Step("wheel", aWheel);
            Step("icon", aIcon);
        }

        private void FixedUpdate()
        {
            Step("enemies", aStruggle);
            Step("bodies", aBodies);
        }

        private IEnumerator AfterPhysicsLoop()
        {
            while (true)
            {
                yield return afterPhysics;
                Step("bodies after physics", aAfter);
                Step("lightning after physics", aLightningAfter);
            }
        }

        private void LateUpdate()
        {
            Step("pose", aPose);
            Step("particles", aParticles);
            Step("statuses", aGuardLate);
        }

        private void Wheel()
        {
            if (Time.unscaledTime < nextGrant) return;
            nextGrant = Time.unscaledTime + 1f;
            Creature player = InfinityPlayer.Creature;
            if (!player) return;
            if (InfinitySettings.ShowOnWheel) InfinityGrant.Ensure(player);
            else InfinityGrant.Clear(player);
        }

        private void Step(string what, Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                errors++;
                if (errors <= 20 || errors % 500 == 0)
                    Debug.LogWarning("[Infinity] " + what + " error: " + e);
            }
        }
    }
}
