using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>Mod menu &gt; Infinity. Every option is read live.</summary>
    public static class InfinitySettings
    {
        internal const string Category = "Infinity";
        internal const int CategoryOrder = 0;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Infinity Range (cm)",
            "How far from your body Infinity's edge is, 1 to 50cm (5cm by default). Anything coming at you slows as it nears the edge, and past it halves its remaining distance to you over and over. Only its approach slows: flames, sparks and trails carry on.")]
        [ModOptionIntValues(1, 50, 1)] [ModOptionSlider] [ModOptionOrder(1)]
        public static int InfinityRange = 5;

        public static ModOptionInt[] HardStopValues()
        {
            int[] mm = { 5, 10, 15, 20, 25, 30, 40, 50, 60, 70, 80, 90, 100 };
            var v = new ModOptionInt[mm.Length];
            for (int i = 0; i < mm.Length; i++)
                v[i] = new ModOptionInt((mm[i] / 10f).ToString("0.#") + " cm" + (mm[i] == 10 ? " (default)" : ""), mm[i]);
            return v;
        }

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Hard Stop",
            "The closest anything can ever get: once it has halved its way down to this distance from your body it freezes completely. 0.5 to 10cm (1cm by default). If it's at or beyond Infinity Range, things freeze the moment they reach Infinity.",
            nameof(HardStopValues))]
        [ModOptionOrder(2)]
        public static int HardStopMm = 10;

        public static ModOptionInt[] HalvingValues()
        {
            int[] ms = { 100, 200, 300, 400, 500, 600, 700, 800, 900, 1000, 1250, 1500, 1750, 2000, 2500, 3000, 3500, 4000, 4500, 5000 };
            var v = new ModOptionInt[ms.Length];
            for (int i = 0; i < ms.Length; i++)
                v[i] = new ModOptionInt((ms[i] / 1000f).ToString("0.0#") + " s" + (ms[i] == 1000 ? " (default)" : ""), ms[i]);
            return v;
        }

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Rate of Division",
            "How long each halving takes, 0.1 to 5 seconds (1 second by default). It moves steadily, not in jumps: with 1 second, something 10cm away is 7.5cm away after half a second and 5cm away after one.",
            nameof(HalvingValues))]
        [ModOptionOrder(3)]
        public static int HalvingMs = 1000;

        public static ModOptionInt[] StruggleValues()
        {
            var v = new ModOptionInt[21];
            for (int i = 0; i <= 20; i++)
            {
                float s = i * 0.5f;
                v[i] = new ModOptionInt(s.ToString("0.0") + " s" + (i == 3 ? " (default)" : ""), i);
            }
            return v;
        }

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("NPC Struggle Time",
            "How long an enemy keeps trying to force a blocked attack through Infinity, 0 to 10 seconds (1.5 by default). Their attack slows as it nears you and stops at Infinity; they strain there, then give up: they pull back and try another attack. 0: they give up the moment it's stopped.",
            nameof(StruggleValues))]
        [ModOptionOrder(4)]
        public static int StruggleHalfSeconds = 3;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Show On Spell Wheel",
            "On (default): Infinity is on your spell wheel in every mode. Off: it is taken off the wheel. If Infinity was double-tapped on, it stays on - put it back on the wheel to turn it off.")]
        [ModOptionOrder(5)]
        public static bool ShowOnWheel = true;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Testing Mode",
            "On (default for now): anything that gets through Infinity still hurts you and is logged, so leaks show. Off: while Infinity is up you take no damage at all.")]
        [ModOptionOrder(6)]
        public static bool TestingMode = true;

        /// <summary>Where the shell starts, in metres from the body.</summary>
        internal static float Range { get { return Mathf.Clamp(InfinityRange, 1, 50) * 0.01f; } }

        /// <summary>The closest anything may get, in metres (never beyond the shell itself).</summary>
        internal static float HardStop { get { return Mathf.Min(Mathf.Clamp(HardStopMm, 5, 100) * 0.001f, Range); } }

        /// <summary>Seconds per halving.</summary>
        internal static float HalvingTime { get { return Mathf.Clamp(HalvingMs, 100, 5000) * 0.001f; } }

        internal static float Struggle { get { return Mathf.Clamp(StruggleHalfSeconds, 0, 20) * 0.5f; } }
    }

    /// <summary>
    /// One thing's journey through Infinity. Each halving takes Rate of Division seconds and moves it steadily (not in a
    /// jump) through half of the distance it had when that halving began, until it reaches the Hard Stop and freezes.
    /// If you move away from it, it carries on halving from wherever it now is; if you move into it, it is pushed back.
    /// </summary>
    internal sealed class Halving
    {
        private const float Slack = 0.002f;
        private float seg;   // distance from your body when the current halving began
        private float t;     // seconds into the current halving
        private float last;  // where it was allowed to be after the last step

        internal Halving(float startDistance) { seg = Mathf.Max(startDistance, 0f); t = 0f; last = seg; }

        /// <summary>Advance by dt. d is its distance from your body right now. Returns where it may be now.</summary>
        internal float Step(float dt, float d)
        {
            float T = InfinitySettings.HalvingTime;
            float hard = InfinitySettings.HardStop;
            if (d > Allowed(T, hard) + Slack) { seg = d; t = 0f; }   // you moved away: it carries on from here
            if (seg <= hard) { seg = hard; t = 0f; last = hard; return hard; }
            t += dt;
            while (t >= T)
            {
                seg *= 0.5f;
                t -= T;
                if (seg <= hard) { seg = hard; t = 0f; break; }
            }
            last = Allowed(T, hard);
            return last;
        }

        private float Allowed(float T, float hard)
        {
            return Mathf.Max(hard, seg * (1f - 0.5f * t / T));
        }

        /// <summary>Its approach speed right now (0 once frozen at the Hard Stop).</summary>
        internal float Speed
        {
            get { return Frozen ? 0f : seg * 0.5f / InfinitySettings.HalvingTime; }
        }

        internal bool Frozen { get { return last <= InfinitySettings.HardStop + 1e-5f; } }
    }
}
