using ThunderRoad;

namespace ShrineNomad
{
    /// <summary>
    /// R49: BOOK &gt; Mods &gt; SHRINE Beta &gt; Controls (third from the bottom): one button per technique (clicking
    /// it shows the explanation, as every option's description does). Under each, ShrineMenuStyle draws the short
    /// explanation and the clip (Assets/UI/Controls/*.png).
    /// </summary>
    public static class ShrineControlsSettings
    {
        internal const string Category="Controls";
        internal const int CategoryOrder=6;

        /// <summary>Entry name -> clip file, and the explanation drawn above the clip.</summary>
        internal static readonly string[][] Clips={
            new[]{"Preview Dismantle","Dismantle selected. Turn the BACK of your hand to an enemy and hold the Trigger: the cut line shows on their body and follows your hand. Flick the hand to fire it along that line.","preview_dismantle"},
            new[]{"Grip Dismantle","With the preview showing (back of the hand to an enemy, Trigger held), squeeze the Grip: a lighter cut lands on the line. Repeat as often as you like while the preview stays up.","grip_dismantle"},
            new[]{"Cleave","Cleave selected. Grab an enemy, or hover your palm on them (it sticks to the body), then pull the Trigger to cut. You can also hold the Trigger and swipe the palm across them. Hold them for 3s first for a Strong Cleave.","cleave"},
            new[]{"Spiderweb","Cleave selected. Put your palm flat on the floor and hold the Trigger for 1 second: the web spreads across the ground and cuts everything standing on it.","spiderweb"},
            new[]{"Furnace","First land a Cleave AND a Dismantle on an enemy within 30 seconds. Binding Vow ON: no more than one enemy may be fighting you within 30m. Binding Vow OFF: any number of enemies. Then select Furnace, tap the Trigger, grip the fire with your other hand, pull back like a bow and let go.","furnace"},
            new[]{"Granite Bla-","","granite_bla"},
            new[]{"Domain Amped Furnace","Needs the Binding Vow ON and your open domain (100m or more) with burning debris out. An enemy has to be there: you must have landed a Cleave and a Dismantle on one in the last 30s, and only one may be fighting you within 30m. Furnace on both hands, both Triggers until the palms burn, T-pose until heated, hands together, draw and release.","domain_amped_furnace"},
            new[]{"Combined Shrine","Turn on Shrine Appearance > Combined Shrine: Cleave and Dismantle become one wheel entry. Double-tap the Grip quickly (Trigger released, nothing held) to switch that hand between them: a black ring means Dismantle, white means Cleave.","combined_shrine"},
        };

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Preview Dismantle","Dismantle selected. Turn the BACK of your hand to an enemy and hold the Trigger: the cut line shows on their body and follows your hand. Flick the hand to fire it along that line.")]
        [ModOptionButton]
        [ModOptionOrder(1)] public static void PreviewDismantle(){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Grip Dismantle","With the preview showing (back of the hand to an enemy, Trigger held), squeeze the Grip: a lighter cut lands on the line. Repeat as often as you like while the preview stays up.")]
        [ModOptionButton]
        [ModOptionOrder(2)] public static void GripDismantle(){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Cleave","Cleave selected. Grab an enemy, or hover your palm on them (it sticks to the body), then pull the Trigger to cut. You can also hold the Trigger and swipe the palm across them. Hold them for 3s first for a Strong Cleave.")]
        [ModOptionButton]
        [ModOptionOrder(3)] public static void Cleave(){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Spiderweb","Cleave selected. Put your palm flat on the floor and hold the Trigger for 1 second: the web spreads across the ground and cuts everything standing on it.")]
        [ModOptionButton]
        [ModOptionOrder(4)] public static void Spiderweb(){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Furnace","First land a Cleave AND a Dismantle on an enemy within 30 seconds. Binding Vow ON: no more than one enemy may be fighting you within 30m. Binding Vow OFF: any number of enemies. Then select Furnace, tap the Trigger, grip the fire with your other hand, pull back like a bow and let go.")]
        [ModOptionButton]
        [ModOptionOrder(5)] public static void Furnace(){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Granite Bla-","Speedblitzed.")]
        [ModOptionButton]
        [ModOptionOrder(6)] public static void GraniteBla(){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Domain Amped Furnace","Needs the Binding Vow ON and your open domain (100m or more) with burning debris out. An enemy has to be there: you must have landed a Cleave and a Dismantle on one in the last 30s, and only one may be fighting you within 30m. Furnace on both hands, both Triggers until the palms burn, T-pose until heated, hands together, draw and release.")]
        [ModOptionButton]
        [ModOptionOrder(7)] public static void DomainAmpedFurnace(){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Combined Shrine","Turn on Shrine Appearance > Combined Shrine: Cleave and Dismantle become one wheel entry. Double-tap the Grip quickly (Trigger released, nothing held) to switch that hand between them: a black ring means Dismantle, white means Cleave.")]
        [ModOptionButton]
        [ModOptionOrder(8)] public static void CombinedShrine(){}

    }
}
