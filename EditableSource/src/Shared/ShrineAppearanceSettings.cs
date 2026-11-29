using ThunderRoad;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; Shrine's Appearance: how the techniques are presented and selected.
    /// </summary>
    public static class ShrineAppearanceSettings
    {
        internal const string Category="Shrine Appearance";
        internal const int CategoryOrder=2;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Combined Shrine","Off (default): Cleave and Dismantle are separate spells. On: they become ONE spell on the wheel (\"Shrine\"); double-tap GRIP quickly on that hand to switch between Dismantle and Cleave. Furnace stays separate.")]
        [ModOptionOrder(2)]
        public static bool CombinedTechnique=false;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Yuji's Shrine","Off (default). On: Yuji's look - Cleave is drawn with scissor symbols (the dashed cut line and scissors while touching, and scissors snipping the cut when it lands), and Spiderweb keeps its web shape but is laid out in scissors on the floor.")]
        [ModOptionOrder(1)]
        public static bool YujiVisuals=false;

        public static bool ScissorSpiderweb=false;

        public static bool KarateHandSign=true;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Aim Charged Karate Dismantle","On (default): the charged Karate Dismantle (hold the grip with the hand still) cuts along the line of your hand: a flat hand cuts level, a hand turned on its side cuts vertically. Off: it always cuts level.")]
        [ModOptionOrder(3)]
        public static bool AimHandSign=true;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("World Cutting Slash","On (default): keep charging the Karate Dismantle past its 2.5s maximum and a second charge begins (the three-part chant, violent shaking); after 5s letting go releases the World Cutting Slash, which cuts the space itself along your hand's line and kills anything it crosses. Off: the charge stops at 2.5s.")]
        [ModOptionOrder(4)]
        public static bool WorldCuttingSlash=true;

        /// <summary>Spiderweb is drawn in scissors (its own option, or Yuji Visuals).</summary>
        internal static bool ScissorWeb { get { return ScissorSpiderweb || YujiVisuals; } }
    }
}
