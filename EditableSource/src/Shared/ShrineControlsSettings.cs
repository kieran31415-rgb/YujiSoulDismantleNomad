using ThunderRoad;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; SHRINE Beta &gt; Controls (third from the bottom): one button per move, in order - every
    /// Dismantle move (World Cutting Slash included), every Cleave move, the Furnace moves, the domain, Incarnation and
    /// Cursed Technique Burnout. Clicking an entry shows its explanation (its description); ShrineMenuStyle also writes
    /// the explanation out under each entry. Sandbox variations are not described.
    /// </summary>
    public static class ShrineControlsSettings
    {
        internal const string Category="Controls";
        internal const int CategoryOrder=6;

        /// <summary>Entry name and its explanation (drawn under the entry by ShrineMenuStyle). Entries whose name another
        /// SHRINE option already uses carry a trailing space in their ModOption name, so no two options share one.</summary>
        internal static readonly string[][] Entries={
            new[]{"Weak Barrage","Dismantle selected. Point your palm forward, away from you, and hold the Trigger: a stream of thin slashes pours out of the palm for as long as you hold it, following where the palm points."},
            new[]{"Preview Dismantle","Dismantle selected. Turn the BACK of your hand to an enemy (within about 25m) and hold the Trigger: the cut line shows on their body and follows your hand. Flick the hand quickly to fire the cut along that line. Turn the hand back toward yourself to cancel."},
            new[]{"Grip Dismantle","With the preview showing (back of the hand to an enemy, Trigger held), squeeze the Grip: a lighter cut lands on the line. Repeat it as often as you like while the preview stays up."},
            new[]{"Karate Dismantle","Dismantle selected. Release the Trigger, hold the Grip and chop the empty hand through the air: the slash flies where you look, angled along your chop."},
            new[]{"Charged Karate Dismantle","Hold the Grip (no Trigger) and keep the hand still: after half a second it forms the sign. Keep holding to grow it, up to 2.5s and 50m wide, then let go of the Grip: it flies where you look, cut along the angle of your hand - a flat hand cuts level, a hand on its side cuts vertically."},
            new[]{"World Cutting Slash","Needs Sukuna's True Form. Keep holding the charged Karate sign past 2s: the chant begins and the controller shakes harder. At 4.8s a white line shows the cut across your view at your hand's angle; at 6s it turns bright and the shaking stops: let go, and the space along it is cut - everything on that line in front of you is killed and cut in two, through walls. Conditions for activation can be turned off in Sandbox."},
            new[]{"Barrage Sign","Dismantle selected. Turn your palm UP and press the Trigger: the hand opens into the sign; let go of the Trigger and it stays. Each press of the spell-wheel button fires 3 slashes where you look. Twist the hand palm-down or press the Trigger again to end it."},
            new[]{"Palm Guard","With Dismantle on an empty hand, put your palm in an enemy weapon's path: the weapon stops dead against it."},
            new[]{"Cleave","Cleave selected. Grab an enemy, or hover your palm on them (it sticks to the body), then pull the Trigger to cut. 0.8s between cuts."},
            new[]{"Cleave Swipe","Cleave selected. Hold the Trigger and swipe your palm across an enemy's body: each swipe cuts."},
            new[]{"Strong Cleave","Hold an enemy - grabbed, or with Cleave's palm stuck to them - for 3 seconds: the shaking builds from 0.5s and a pulse marks it ready. Your next Cleave on them does 10,000 damage plus 40% of their health and sends a 50m slash on through them along your cut."},
            new[]{"Spiderweb","Cleave selected. Crouch, press your palm flat on the floor and hold the Trigger: the web is marked out under your hand, then cut. It cuts the floor around you (7m to 16m by finger count), trips everything on it and slows the world for 5 seconds; landing a punch ends the slow early. 8s cooldown."},
            new[]{"Combined Shrine","With Shrine Appearance > Combined Shrine on, Cleave and Dismantle share one wheel entry. Double-tap the Grip quickly (Trigger released, nothing held) to switch that hand between them: a black ring means Dismantle, white means Cleave."},
            new[]{"Furnace","Conditions: The Fallen on, and a Cleave and a Dismantle must both have landed on an enemy in the last 30 seconds. With the Binding Vow ON, no more than one enemy may be fighting you within 30m. Then: select Furnace and tap the Trigger to light the palm. Press your other palm onto it and pull the hands apart (64cm, one above the other) to charge the pillar; bring them back together to arm it. Grip with the free hand, pull back 30cm like a bowstring and let go to fire. Conditions for activation can be turned off in Sandbox."},
            new[]{"Domain Amped Furnace","Needs the Binding Vow ON and your open domain (100m or more) with burning debris out. An enemy has to be there: you must have landed a Cleave and a Dismantle on one in the last 30 seconds, and only one may be fighting you within 30m. Select Furnace on both hands and hold both Triggers until the palms burn; spread your arms into a T and hold until the debris is heated; bring the hands together and the arrow forms. Then, like the regular Furnace arrow, press Grip with one hand, pull it back 30cm like a bowstring and let go of the Grip: the arrow flies and the blast starts where it hits. The blast ends the domain. Conditions for activation can be turned off in Sandbox."},
            new[]{"Domain Expansion","Select Dismantle on both hands, hold both Triggers and bring your palms together (within 22cm) for half a second: Malevolent Shrine opens. 20 seconds of domain, then a 45s cooldown; when it ends, Shrine, Furnace and Cleave are locked off the wheel for 20 seconds."},
            new[]{"The Fallen","The Fallen selected + Trigger turns Incarnation on or off. Your markings bloom, Cleave, Dismantle and Furnace become usable, and your body is boosted by your finger count: speed, strength, jumps, double jumps and regeneration."},
            new[]{"Incarnation","With 20 fingers and The Fallen on, select Incarnation and hold the Trigger for 5 seconds: your index finger turns black. Grip it with the other hand and pull it off, then hold it in a living enemy's mouth for 0.75s: you wake up in their body. One-way."},
            new[]{"Cursed Technique Burnout","Technique Restoration selected + Trigger: resets domain burnout and the lockout and brings Shrine, Furnace and Cleave back. Used back to back it costs you: uses 2 to 4 make your nose bleed, and the 5th burns you out for 5 minutes (healing 8x slower, every stat down to a third). Three minutes without using it resets the count."},
        };

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Weak Barrage","Dismantle selected. Point your palm forward, away from you, and hold the Trigger: a stream of thin slashes pours out of the palm for as long as you hold it, following where the palm points.")]
        [ModOptionButton]
        [ModOptionOrder(1)] public static void WeakBarrage(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Preview Dismantle","Dismantle selected. Turn the BACK of your hand to an enemy (within about 25m) and hold the Trigger: the cut line shows on their body and follows your hand. Flick the hand quickly to fire the cut along that line. Turn the hand back toward yourself to cancel.")]
        [ModOptionButton]
        [ModOptionOrder(2)] public static void PreviewDismantle(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Grip Dismantle","With the preview showing (back of the hand to an enemy, Trigger held), squeeze the Grip: a lighter cut lands on the line. Repeat it as often as you like while the preview stays up.")]
        [ModOptionButton]
        [ModOptionOrder(3)] public static void GripDismantle(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Karate Dismantle ","Dismantle selected. Release the Trigger, hold the Grip and chop the empty hand through the air: the slash flies where you look, angled along your chop.")]
        [ModOptionButton]
        [ModOptionOrder(4)] public static void KarateDismantle(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Charged Karate Dismantle","Hold the Grip (no Trigger) and keep the hand still: after half a second it forms the sign. Keep holding to grow it, up to 2.5s and 50m wide, then let go of the Grip: it flies where you look, cut along the angle of your hand - a flat hand cuts level, a hand on its side cuts vertically.")]
        [ModOptionButton]
        [ModOptionOrder(5)] public static void ChargedKarateDismantle(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("World Cutting Slash ","Needs Sukuna's True Form. Keep holding the charged Karate sign past 2s: the chant begins and the controller shakes harder. At 4.8s a white line shows the cut across your view at your hand's angle; at 6s it turns bright and the shaking stops: let go, and the space along it is cut - everything on that line in front of you is killed and cut in two, through walls. Conditions for activation can be turned off in Sandbox.")]
        [ModOptionButton]
        [ModOptionOrder(6)] public static void WorldCuttingSlash(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Barrage Sign","Dismantle selected. Turn your palm UP and press the Trigger: the hand opens into the sign; let go of the Trigger and it stays. Each press of the spell-wheel button fires 3 slashes where you look. Twist the hand palm-down or press the Trigger again to end it.")]
        [ModOptionButton]
        [ModOptionOrder(7)] public static void BarrageSign(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Palm Guard","With Dismantle on an empty hand, put your palm in an enemy weapon's path: the weapon stops dead against it.")]
        [ModOptionButton]
        [ModOptionOrder(8)] public static void PalmGuard(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Cleave ","Cleave selected. Grab an enemy, or hover your palm on them (it sticks to the body), then pull the Trigger to cut. 0.8s between cuts.")]
        [ModOptionButton]
        [ModOptionOrder(9)] public static void Cleave(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Cleave Swipe","Cleave selected. Hold the Trigger and swipe your palm across an enemy's body: each swipe cuts.")]
        [ModOptionButton]
        [ModOptionOrder(10)] public static void CleaveSwipe(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Strong Cleave","Hold an enemy - grabbed, or with Cleave's palm stuck to them - for 3 seconds: the shaking builds from 0.5s and a pulse marks it ready. Your next Cleave on them does 10,000 damage plus 40% of their health and sends a 50m slash on through them along your cut.")]
        [ModOptionButton]
        [ModOptionOrder(11)] public static void StrongCleave(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Spiderweb","Cleave selected. Crouch, press your palm flat on the floor and hold the Trigger: the web is marked out under your hand, then cut. It cuts the floor around you (7m to 16m by finger count), trips everything on it and slows the world for 5 seconds; landing a punch ends the slow early. 8s cooldown.")]
        [ModOptionButton]
        [ModOptionOrder(12)] public static void Spiderweb(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Combined Shrine ","With Shrine Appearance > Combined Shrine on, Cleave and Dismantle share one wheel entry. Double-tap the Grip quickly (Trigger released, nothing held) to switch that hand between them: a black ring means Dismantle, white means Cleave.")]
        [ModOptionButton]
        [ModOptionOrder(13)] public static void CombinedShrine(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Furnace","Conditions: The Fallen on, and a Cleave and a Dismantle must both have landed on an enemy in the last 30 seconds. With the Binding Vow ON, no more than one enemy may be fighting you within 30m. Then: select Furnace and tap the Trigger to light the palm. Press your other palm onto it and pull the hands apart (64cm, one above the other) to charge the pillar; bring them back together to arm it. Grip with the free hand, pull back 30cm like a bowstring and let go to fire. Conditions for activation can be turned off in Sandbox.")]
        [ModOptionButton]
        [ModOptionOrder(14)] public static void Furnace(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Domain Amped Furnace","Needs the Binding Vow ON and your open domain (100m or more) with burning debris out. An enemy has to be there: you must have landed a Cleave and a Dismantle on one in the last 30 seconds, and only one may be fighting you within 30m. Select Furnace on both hands and hold both Triggers until the palms burn; spread your arms into a T and hold until the debris is heated; bring the hands together and the arrow forms. Then, like the regular Furnace arrow, press Grip with one hand, pull it back 30cm like a bowstring and let go of the Grip: the arrow flies and the blast starts where it hits. The blast ends the domain. Conditions for activation can be turned off in Sandbox.")]
        [ModOptionButton]
        [ModOptionOrder(15)] public static void DomainAmpedFurnace(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Domain Expansion ","Select Dismantle on both hands, hold both Triggers and bring your palms together (within 22cm) for half a second: Malevolent Shrine opens. 20 seconds of domain, then a 45s cooldown; when it ends, Shrine, Furnace and Cleave are locked off the wheel for 20 seconds.")]
        [ModOptionButton]
        [ModOptionOrder(16)] public static void DomainExpansion(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("The Fallen","The Fallen selected + Trigger turns Incarnation on or off. Your markings bloom, Cleave, Dismantle and Furnace become usable, and your body is boosted by your finger count: speed, strength, jumps, double jumps and regeneration.")]
        [ModOptionButton]
        [ModOptionOrder(17)] public static void TheFallen(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Incarnation ","With 20 fingers and The Fallen on, select Incarnation and hold the Trigger for 5 seconds: your index finger turns black. Grip it with the other hand and pull it off, then hold it in a living enemy's mouth for 0.75s: you wake up in their body. One-way.")]
        [ModOptionButton]
        [ModOptionOrder(18)] public static void Incarnation(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Cursed Technique Burnout","Technique Restoration selected + Trigger: resets domain burnout and the lockout and brings Shrine, Furnace and Cleave back. Used back to back it costs you: uses 2 to 4 make your nose bleed, and the 5th burns you out for 5 minutes (healing 8x slower, every stat down to a third). Three minutes without using it resets the count.")]
        [ModOptionButton]
        [ModOptionOrder(19)] public static void CursedTechniqueBurnout(bool _){}

    }
}
