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
        [ModOption("Visual Style",
            "How hard every technique hits on screen. Simple: the original look. High VFX (default): soft-edged, glowing cuts that flash white-hot across what they hit and cool to ink, impact frames, sparks thrown along the cut, blood spray, extra cut lines, after-images on flying slashes, glowing scissors, a brighter web, fiercer Furnace fire, a denser domain and stronger controller rumble. Costs more performance.",
            nameof(IntensityValues))]
        [ModOptionOrder(1)]
        public static int VisualIntensity = 2;
        public static ModOptionInt[] IntensityValues()
        { return new[]{ new ModOptionInt("Simple",0), new ModOptionInt("High VFX",2) }; }

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Big Cleave Effect",
            "Off (default). On: every Cleave's slash lasts 2x longer and is drawn 2x longer and 2x thicker (stacks with Impact / High VFX).")]
        [ModOptionOrder(4)]
        public static bool BigCleave = false;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Hand Shockwave",
            "Off (default): no shockwave on your hand. On: with High VFX, a shockwave ring and flash burst from your hand when a Dismantle, the hand sign or Furnace leaves it.")]
        [ModOptionOrder(6)]
        public static bool HandShockwave = false;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Connected Dismantle Visual",
            "On (default): a Dismantle that lands draws its slash on the enemy, with its hit burst. Off: no slash or burst where a Dismantle lands (the wound and the damage are unchanged).")]
        [ModOptionOrder(8)]
        public static bool ConnectedVisual = true;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Slash After-images",
            "On (default): with High VFX, flying Dismantles leave dark after-images behind them (strongest on Karate). Off: no after-images.")]
        [ModOptionOrder(7)]
        public static bool AfterImages = true;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Slash Glow",
            "Off (default): flying Dismantles and the Karate hand-sign slash have no glow. On: with High VFX, a faint cool glow round them.")]
        [ModOptionOrder(9)]
        public static bool SlashGlow = false;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Fallen Menu",
            "On (default): with The Fallen active, the mod menu turns into the Malevolent Shrine (black page, red Jujutsu Kaisen lettering, the shrine forming). Off: the mod menu always looks normal.")]
        [ModOptionOrder(10)]
        public static bool FallenMenu = true;

        public static ModOptionInt[] FurnaceSizeValues()
        {
            var v = new ModOptionInt[17];
            for (int i = 0; i < 17; i++) { int pc = 40 + i * 10; v[i] = new ModOptionInt(pc + "%" + (pc == 100 ? " (default)" : ""), pc); }
            return v;
        }
        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Domain Furnace Size",
            "How big the Domain Furnace's blast looks: 40% to 200% of its normal size (100% by default). Only the look - its reach and what it kills are unchanged.",
            nameof(FurnaceSizeValues))]
        [ModOptionOrder(11)]
        public static int FurnaceSize = 100;
        internal static float FurnaceSizeScale { get { return UnityEngine.Mathf.Clamp(FurnaceSize, 40, 200) / 100f; } }

        // R65: a BOOK option again - 250% by default (was fixed at 150% since R38), up to 400%.
        public static ModOptionInt[] SpeedValues()
        {
            var v = new ModOptionInt[15];
            for (int i = 0; i < 15; i++) { int pc = 50 + i * 25; v[i] = new ModOptionInt(pc + "%" + (pc == 250 ? " (default)" : ""), pc); }
            return v;
        }
        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Dismantle Speed",
            "How fast flying Dismantles travel: 50% to 400% of their base speed (250% by default).",
            nameof(SpeedValues))]
        [ModOptionOrder(12)]
        public static int DismantleSpeed = 250;
        /// <summary>Multiplier for every flying Dismantle's speed.</summary>
        internal static float SpeedScale { get { return UnityEngine.Mathf.Clamp(DismantleSpeed, 50, 400) / 100f; } }

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Visible Dismantles",
            "On: show moving slashes in the air. Off: slashes move invisibly and appear on enemies only when they hit.")]
        [ModOptionOrder(2)]
        public static bool VisibleInFlight = true;

        [ModOptionCategory(Category, CategoryOrder)]
        [ModOption("Dismantle Surface Cuts",
            "On (default): a Dismantle that hits a wall or the floor leaves its cut mark there. Off: no marks. (It never runs along the floor.)")]
        [ModOptionOrder(3)]
        public static bool WallCuts = true;

        // R34: no longer its own BOOK option - the scissor preview comes with Shrine's Appearance > Yuji Visuals.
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
