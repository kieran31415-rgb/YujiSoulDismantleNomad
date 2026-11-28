using ThunderRoad;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; Shrine's Appearance: how the techniques are presented and selected.
    /// </summary>
    public static class ShrineAppearanceSettings
    {
        internal const string Category="Shrine's Appearance";
        internal const int CategoryOrder=2;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Combined Shrine","Off (default): Cleave and Dismantle are separate spells. On: they become ONE spell on the wheel (\"Shrine\"); double-tap GRIP quickly on that hand to switch between Dismantle and Cleave. Furnace stays separate.")]
        [ModOptionOrder(1)]
        public static bool CombinedTechnique=false;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Yuji Visuals","Off (default). On: Yuji's look - Cleave is drawn with scissor symbols (the dashed cut line and scissors while touching, and scissors snipping the cut when it lands), and Spiderweb keeps its web shape but is laid out in scissors on the floor.")]
        [ModOptionOrder(2)]
        public static bool YujiVisuals=false;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Scissor Spiderweb","Off (default). On: Spiderweb keeps its exact web shape, but every thread is laid out in scissors on the floor instead of lines. (Always on with Yuji Visuals.)")]
        [ModOptionOrder(3)]
        public static bool ScissorSpiderweb=false;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Karate Hand Sign","On (default): start a Karate Dismantle (grip held) and keep the hand still - after 0.5s it forms the hand sign and keeps charging up to 2.5s (7.5m wide at 0.5s, 25m at 1s, 100m and 50% thicker at 2.5s). Let go of the grip to release it: a level Dismantle flies where you look, cannot be tilted, widens as it travels and deals 2000 damage (damage mode under Shrine > Hand Sign Dismantle). Off: Karate is only the chop.")]
        [ModOptionOrder(4)]
        public static bool KarateHandSign=true;

        /// <summary>Spiderweb is drawn in scissors (its own option, or Yuji Visuals).</summary>
        internal static bool ScissorWeb { get { return ScissorSpiderweb || YujiVisuals; } }
    }
}
