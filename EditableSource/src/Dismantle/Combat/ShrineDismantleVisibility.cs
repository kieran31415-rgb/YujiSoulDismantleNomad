using ThunderRoad;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; Visuals. Cosmetic choices only: none of them changes controls, speed, damage, travel
    /// direction, hit checks or Zandatsu integration.
    /// </summary>
    public static class ShrineDismantleVisibility
    {
        internal const string Category="Visuals";
        internal const int CategoryOrder=3;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Visual Intensity",
            "How hard every technique hits on screen. Regular (default): the original look. Impact: heavier hits you can feel - impact frames, shockwaves, dust, a low thump and stronger controller rumble. High VFX: everything in Impact plus sparks, blood mist, extra cut lines, after-images on flying slashes, glowing scissors, a brighter web, fiercer Furnace fire and a denser domain. Costs more performance.",
            nameof(IntensityValues))]
        [ModOptionOrder(1)]
        public static int VisualIntensity = 0;
        public static ModOptionInt[] IntensityValues()
        { return new[]{ new ModOptionInt("Regular",0), new ModOptionInt("Impact",1), new ModOptionInt("High VFX",2) }; }

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Show Dismantle Slashes",
            "On: show moving slashes in the air. Off: slashes move invisibly and appear on enemies only when they hit.")]
        [ModOptionOrder(2)]
        public static bool VisibleInFlight = true;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Dismantle Surface Cuts",
            "On (default): a Dismantle that hits a wall or the floor leaves its cut mark there. Off: no marks. (It never runs along the floor.)")]
        [ModOptionOrder(3)]
        public static bool WallCuts = true;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Cleave Scissor Preview",
            "Off (default). On: while Cleave's hand is on a target, a dashed cut line wraps round what it would cut and little scissors run round it. Purely visual. (Always on with Yuji Visuals.)")]
        [ModOptionOrder(4)]
        public static bool CleaveScissorPreview = false;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Slash Colour",
            "Every slash (domain, Cleave, Dismantle, surface cuts). Default: black core with a thin white edge. Pure Black. Pure White.",
            nameof(SlashColourValues))]
        [ModOptionOrder(5)]
        public static int SlashColour = 0;
        public static ModOptionInt[] SlashColourValues()
        { return new[]{ new ModOptionInt("Default",0), new ModOptionInt("Pure Black",1), new ModOptionInt("Pure White",2) }; }
        /// <summary>A slash's dark core colour under the "Slash Colour" setting (alpha kept).</summary>
        internal static UnityEngine.Color Core(UnityEngine.Color def)
        { return SlashColour==1 ? new UnityEngine.Color(0f,0f,0f,def.a) : SlashColour==2 ? new UnityEngine.Color(1f,1f,1f,def.a) : def; }
        /// <summary>A slash's edge colour under the "Slash Colour" setting (alpha kept).</summary>
        internal static UnityEngine.Color Rim(UnityEngine.Color def)
        { return SlashColour==1 ? new UnityEngine.Color(0f,0f,0f,def.a) : SlashColour==2 ? new UnityEngine.Color(1f,1f,1f,def.a) : def; }

        /// <summary>The Cleave scissor preview shows when its own option is on, or with Yuji Visuals.</summary>
        internal static bool ScissorPreviewOn
        { get { return CleaveScissorPreview || ShrineAppearanceSettings.YujiVisuals; } }
    }
}
