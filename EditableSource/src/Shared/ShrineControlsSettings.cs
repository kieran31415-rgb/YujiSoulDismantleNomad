using ThunderRoad;

namespace ShrineNomad
{
    /// <summary>
    /// R49: BOOK &gt; Mods &gt; SHRINE Beta &gt; Controls (third from the bottom): each technique's name, a short
    /// explanation, and its clip below (Assets/UI/Controls/*.png, placed by ShrineMenuStyle under each entry).
    /// </summary>
    public static class ShrineControlsSettings
    {
        internal const string Category="Controls";
        internal const int CategoryOrder=6;

        /// <summary>Entry name -> clip file (Assets/UI/Controls).</summary>
        internal static readonly string[][] Clips={
            new[]{"Preview Dismantle","preview_dismantle"},
            new[]{"Grip Dismantle","grip_dismantle"},
            new[]{"Cleave","cleave"},
            new[]{"Spiderweb","spiderweb"},
            new[]{"Furnace","furnace"},
            new[]{"Granite Bla-","granite_bla"},
            new[]{"Domain Amped Furnace","domain_amped_furnace"},
            new[]{"Combined Shrine","combined_shrine"},
        };

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Preview Dismantle","Dismantle selected. Turn the back of your hand to an enemy and hold the Trigger: the cut line shows on their body. Flick your hand to fire it.")]
        [ModOptionTextDisplay("Dismantle selected. Turn the BACK of your hand to an enemy and hold the Trigger: the cut line shows on their body and follows your hand. Flick the hand to fire it along that line.","")]
        [ModOptionOrder(1)] public static string PreviewDismantle="";

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Grip Dismantle","With the preview showing, squeeze the Grip for a lighter cut on the line.")]
        [ModOptionTextDisplay("With the preview showing (back of the hand to an enemy, Trigger held), squeeze the Grip: a lighter cut lands on the line. Repeat as often as you like while the preview stays up.","")]
        [ModOptionOrder(2)] public static string GripDismantle="";

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Cleave","Cleave selected. Grab an enemy, or hover your palm on them (it sticks), and pull the Trigger.")]
        [ModOptionTextDisplay("Cleave selected. Grab an enemy, or hover your palm on them (it sticks to the body), then pull the Trigger to cut. You can also hold the Trigger and swipe the palm across them. Hold them for 3s first for a Strong Cleave.","")]
        [ModOptionOrder(3)] public static string Cleave="";

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Spiderweb","Cleave selected. Press your palm flat on the floor with the Trigger held for 1s.")]
        [ModOptionTextDisplay("Cleave selected. Put your palm flat on the floor and hold the Trigger for 1 second: the web spreads across the ground and cuts everything standing on it.","")]
        [ModOptionOrder(4)] public static string Spiderweb="";

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Furnace","Land a Cleave and a Dismantle within 30s, then tap the Trigger with Furnace selected; grip the fire with your other hand, draw back and let go.")]
        [ModOptionTextDisplay("First land a Cleave AND a Dismantle on an enemy within 30 seconds. Binding Vow ON: no more than one enemy may be fighting you within 30m. Binding Vow OFF: any number of enemies. Then select Furnace, tap the Trigger, grip the fire with your other hand, pull back like a bow and let go.","")]
        [ModOptionOrder(5)] public static string Furnace="";

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Granite Bla-","")]
        [ModOptionTextDisplay("","")]
        [ModOptionOrder(6)] public static string GraniteBla="";

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Domain Amped Furnace","Binding Vow on, inside your open domain, one enemy fighting you: fire the Furnace with both hands.")]
        [ModOptionTextDisplay("Needs the Binding Vow ON and your open domain (100m or more) with burning debris out. An enemy has to be there: you must have landed a Cleave and a Dismantle on one in the last 30s, and only one may be fighting you within 30m. Furnace on both hands, both Triggers until the palms burn, T-pose until heated, hands together, draw and release.","")]
        [ModOptionOrder(7)] public static string DomainAmpedFurnace="";

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Combined Shrine","With Combined Shrine on (Shrine Appearance), double-tap the Grip to switch the hand between Dismantle and Cleave.")]
        [ModOptionTextDisplay("Turn on Shrine Appearance > Combined Shrine: Cleave and Dismantle become one wheel entry. Double-tap the Grip quickly (Trigger released, nothing held) to switch that hand between them: a black ring means Dismantle, white means Cleave.","")]
        [ModOptionOrder(8)] public static string CombinedShrine="";
    }
}
