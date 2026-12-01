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
        internal static string Root;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            Root = modData != null ? modData.fullPath : null;
            InfinityRunner.Ensure();
            Debug.Log("[Infinity] Infinity 1.3.0 loaded" + (InfinityState.Toggled ? " (latched on)" : ""));
        }
    }

    internal sealed class InfinityRunner : MonoBehaviour
    {
        private static InfinityRunner instance;
        private readonly InfinityWheelIcon icon = new InfinityWheelIcon();
        private float nextGrant;
        private static readonly WaitForFixedUpdate afterPhysics = new WaitForFixedUpdate();
        private int errors;

        internal static void Ensure()
        {
            if (instance) return;
            GameObject go = new GameObject("Infinity_Runner");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<InfinityRunner>();
        }

        private Action aSpell, aState, aHaptics, aShell, aGuard, aLightning, aStruggle, aWheel, aIcon, aBodies, aAfter, aParticles, aPose, aTime;

        private void Awake()
        {
            aSpell = InfinitySpell.TickAll; aState = InfinityState.Tick; aHaptics = InfinityHaptics.Tick;
            aShell = () => InfinityShell.Tick(this); aGuard = InfinityDamageGuard.Tick; aLightning = InfinityLightning.Tick;
            aStruggle = InfinityStruggle.Tick; aWheel = Wheel; aIcon = icon.Tick; aBodies = InfinityBodies.FixedTick;
            aAfter = InfinityBodies.AfterPhysics; aParticles = InfinityParticles.Tick; aPose = InfinityShell.LatePose;
            aTime = InfinityTime.Tick;
            icon.Load(InfinityLoader.Root);
            InfinityLightning.Init();
            InfinityState.Deactivated += OnDown;
            StartCoroutine(AfterPhysicsLoop());
        }

        private static void OnDown()
        {
            InfinityBodies.ReleaseAll(true);
            InfinityStruggle.ReleaseAll();
            InfinityLightning.ReleaseAll();
        }

        private void Update()
        {
            Step("spell", aSpell);
            Step("state", aState);
            Step("haptics", aHaptics);
            Step("shell", aShell);
            Step("guard", aGuard);
            Step("lightning", aLightning);
            Step("struggle", aStruggle);
            Step("time", aTime);
            Step("wheel", aWheel);
            Step("icon", aIcon);
        }

        private void FixedUpdate()
        {
            Step("bodies", aBodies);
        }

        private IEnumerator AfterPhysicsLoop()
        {
            while (true)
            {
                yield return afterPhysics;
                Step("bodies after physics", aAfter);
            }
        }

        private void LateUpdate()
        {
            Step("pose", aPose);
            Step("particles", aParticles);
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
