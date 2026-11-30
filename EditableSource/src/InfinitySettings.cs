using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>Mod menu &gt; Infinity. Every option is read live.</summary>
    public static class InfinitySettings
    {
        internal const string Category = "Infinity";
        internal const int CategoryOrder = 0;

        public static ModOptionInt[] RangeValues()
        {
            var v = new ModOptionInt[20];
            for (int i = 0; i < 20; i++)
            {
                int cm = i + 1;
                v[i] = new ModOptionInt(cm + " cm" + (cm == 5 ? " (default)" : ""), cm);
            }
            return v;
        }

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Infinity Range",
            "How far from your body Infinity starts, 1 to 20cm (5cm by default). Anything that crosses it takes 1 second to cover half the remaining distance, then another second for half again, forever, so nothing ever reaches you.",
            nameof(RangeValues))]
        [ModOptionOrder(1)]
        public static int InfinityRange = 5;

        public static ModOptionFloat[] StruggleValues()
        {
            var v = new ModOptionFloat[21];
            for (int i = 0; i <= 20; i++)
            {
                float s = i * 0.5f;
                v[i] = new ModOptionFloat(s.ToString("0.0") + " s" + (Mathf.Approximately(s, 3f) ? " (default)" : ""), s);
            }
            return v;
        }

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("NPC Struggle Time",
            "How long an enemy keeps trying to force a blocked attack through Infinity, 0 to 10 seconds (3 by default). They stay frozen in that attack, straining against it, then give up.",
            nameof(StruggleValues))]
        [ModOptionOrder(2)]
        public static float StruggleTime = 3f;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Show On Spell Wheel",
            "On (default): Infinity is on your spell wheel in every mode. Off: it is taken off the wheel. If Infinity was double-tapped on, it stays on - put it back on the wheel to turn it off.")]
        [ModOptionOrder(3)]
        public static bool ShowOnWheel = true;

        /// <summary>The shell's start, in metres from the body.</summary>
        internal static float Range { get { return Mathf.Clamp(InfinityRange, 1, 20) * 0.01f; } }
        internal static float Struggle { get { return Mathf.Clamp(StruggleTime, 0f, 10f); } }
    }
}
