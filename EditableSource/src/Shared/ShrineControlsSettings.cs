using ThunderRoad;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; SHRINE Beta &gt; Controls: one button per move, in order - every Dismantle move (Karate Barrage,
    /// World Cutting Slash and Waffle included), every Cleave move, the Furnace moves, the domain, The Fallen, Partial
    /// Reincarnation, Incarnation and its reset, and Cursed Technique Burnout. Clicking an entry shows its explanation
    /// (its description); ShrineMenuStyle also writes the explanation out under each entry.
    /// R68: every entry has a name no other SHRINE option uses, even with spaces trimmed. Before, "Incarnation " (this
    /// page) and "Incarnation" (the setting) were saved under the same name by the game, so the Incarnation setting did
    /// not keep its value between sessions (log MHM97V: "Unable to get value ... ModOption: Incarnation").
    /// </summary>
    public static class ShrineControlsSettings
    {
        internal const string Category="Controls";
        internal const int CategoryOrder=6;

        internal static readonly string[][] Entries={
            new[]{"Weak Barrage","Dismantle selected. Point your palm forward, away from you, and hold the Trigger: a stream of thin slashes pours out of the palm for as long as you hold it, following where the palm points."},
            new[]{"Preview Dismantle","Dismantle selected. Turn the BACK of your hand to an enemy (within about 25m) and hold the Trigger: the cut line shows on their body and follows your hand. Flick the hand quickly to fire the cut along that line. Turn the hand back toward yourself to cancel."},
            new[]{"Grip Dismantle","With the preview showing (back of the hand to an enemy, Trigger held), squeeze the Grip: a lighter cut lands on the line. Repeat it as often as you like while the preview stays up."},
            new[]{"Karate Chop","Dismantle selected. Release the Trigger, hold the Grip and chop the empty hand through the air: the slash flies where you look, angled along your chop."},
            new[]{"Charged Karate Dismantle","Hold the Grip (no Trigger) and keep the hand still: after half a second it forms the sign. Keep holding to grow it, up to 2.5s and 50m wide, then let go of the Grip: it flies where you look, cut along the angle of your hand - a flat hand cuts level, a hand on its side cuts vertically. It does 2000 damage at 20 fingers (less with fewer fingers) and leaves one continuous cut along every wall and floor its plane passes."},
            new[]{"Karate Barrage","With the Karate sign formed (Grip held, hand still for half a second), also hold the Trigger: 8 Karate Dismantles a second fly at where you look, each cut at a random angle. Let go of the Trigger to stop. The barrage uses up the sign's charge: the sign starts charging again from zero, and letting go of the Grip before it has recharged fires nothing."},
            new[]{"The World Cutting Slash","Keep holding the charged Karate sign past 2s: the chant begins and the controller shakes harder. At 4.8s a white line shows the cut across your view at your hand's angle; at 6s (Sandbox > Time Needed For WCS) it turns bright and the shaking stops. Let go of the Grip: everything on that line in front of you is cut, through walls. Both hands can charge one at once, each with its own line. Needs Partial Reincarnation unless Sandbox > WCS Without Partial Reincarnation is on (it is by default)."},
            new[]{"Waffle Slash","With the World Cutting Slash fully charged (Grip held), hold the Trigger too: over 4 seconds its line spreads into a 60x60m grid, lines 1.5m apart. Let go of both the Trigger and the Grip: a World Cutting Slash along every line of the grid. It leaves no marks on walls or floors. Let go of only the Trigger early: back to the charged World Cutting Slash. Both hands can charge their own grid at once."},
            new[]{"Barrage Sign","Dismantle selected. Turn your palm UP and press the Trigger: the hand opens into the sign; let go of the Trigger and it stays. Each press of the spell-wheel button fires 3 slashes where you look. Twist the hand palm-down or press the Trigger again to end it."},
            new[]{"Palm Guard","With Dismantle on an empty hand, put your palm in an enemy weapon's path: the weapon stops dead against it."},
            new[]{"Cleave Cut","Cleave selected. Grab an enemy, or hover your palm on them (it sticks to the body), then pull the Trigger to cut. 0.8s between cuts."},
            new[]{"Cleave Swipe","Cleave selected. Hold the Trigger and swipe your palm across an enemy's body: each swipe cuts."},
            new[]{"Strong Cleave","Hold an enemy - grabbed, or with Cleave's palm stuck to them - for 1.5 seconds: the shaking builds from 0.3s and a pulse marks it ready. Your next Cleave on them does 10,000 damage plus 40% of their health at 20 fingers (less with fewer fingers) and sends a 50m slash on through them along your cut."},
            new[]{"Spiderweb","Cleave selected. Crouch, press your palm flat on the floor and hold the Trigger: the web is marked out under your hand, then cut. It cuts the floor around you (7m to 16m by finger count), trips everything on it and slows the world for 5 seconds; landing a punch ends the slow early. 8s cooldown."},
            new[]{"Combined Shrine Switch","With Shrine Appearance > Combined Shrine on (it is by default), Cleave and Dismantle share one wheel entry. Double-tap the Grip quickly (Trigger released, nothing held) to switch that hand between them: a black ring means Dismantle, white means Cleave."},
            new[]{"Furnace","Simplistic Furnace (Sandbox, off by default): select Furnace and tap the Trigger - the ready fire appears on that hand. Grip it with the other hand, pull back 30cm like a bowstring and let go to fire; tap again for the next one. With Simplistic Furnace off it is the full ritual: tap the Trigger to light the palm, press the other palm onto it and pull the hands apart (64cm, one above the other) to charge the pillar, bring them back together to arm it, then grip, draw and let go. Conditions (unless Sandbox > Without Conditions): The Fallen on, a Cleave and a Dismantle landed on an enemy in the last 30 seconds, and with the Binding Vow on, no more than one enemy fighting you within 30m."},
            new[]{"Domain Amped Furnace","Domain Furnace Without Conditions (Sandbox, on by default): anywhere, select Furnace on both hands and hold both Triggers - the palms are at once fully ignited. Bring the hands together and the arrow forms; keep both Triggers held, pull one hand back at least 30cm like a bow and let go of a Trigger: it flies along the draw line and the blast starts where it hits (200m without a domain; in a domain it reaches the edge and ends the domain). With that setting off it needs the Binding Vow ON, your open domain (100m or more) with burning debris, and an enemy you have landed a Cleave and a Dismantle on in the last 30 seconds: hold both Triggers until the palms burn, spread your arms into a T until the debris is heated, bring the hands together, then grip, draw back 30cm and let go of the Grip."},
            new[]{"Opening the Domain","Select Dismantle on both hands, hold both Triggers and bring your palms together (within 22cm) for half a second: Malevolent Shrine opens. 20 seconds of domain, then a 45s cooldown; when it ends, Shrine, Furnace and Cleave are locked off the wheel for 20 seconds. Barrier Settings choose open or closed and its size."},
            new[]{"The Fallen","The Fallen selected + Trigger turns The Fallen on or off. Your markings bloom, Cleave, Dismantle and Furnace become usable, and your body is boosted by your finger count: speed, strength, jumps, double jumps and regeneration (The Fallen > Stat Increase)."},
            new[]{"Sukuna's Partial Reincarnation","Incarnation > Partial Reincarnation on, all 20 fingers and The Fallen on: a second pair of arms below yours that mirror your arms, the mouth on your stomach, the growth with its eyes over the right of your face, Sukuna's hair, and (Partial Reincarnation Height) seven feet tall. Turning The Fallen or the option off puts you back. True Reincarnation is still being worked on."},
            new[]{"The Incarnation Ritual","Needs Incarnation > Incarnation on, 20 fingers and The Fallen on. Select Incarnation and hold the Trigger for 5 seconds: your index finger turns black. Grip it with the other hand and pull it off, then hold it in a living enemy's mouth for 0.75s: you wake up in their body, locked into The Fallen. Unlimited Incarnation lets you do it again from the new body."},
            new[]{"Undoing the Lock","Incarnation > Reset: switch it on to lift the permanent Fallen lock from this character - you keep the body, and The Fallen can be turned off again (the option switches itself back off). Incarnation > Reset Always On: the ritual never locks you into The Fallen at all."},
            new[]{"Cursed Technique Burnout","Technique Restoration selected + Trigger: resets domain burnout and the lockout and brings Shrine, Furnace and Cleave back. Used back to back it costs you: uses 2 to 4 make your nose bleed, and the 5th burns you out for 5 minutes (healing 8x slower, every stat down to a third). Three minutes without using it resets the count."},
        };

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Weak Barrage","Dismantle selected. Point your palm forward, away from you, and hold the Trigger: a stream of thin slashes pours out of the palm for as long as you hold it, following where the palm points.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(1)] public static void WeakBarrage(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Preview Dismantle","Dismantle selected. Turn the BACK of your hand to an enemy (within about 25m) and hold the Trigger: the cut line shows on their body and follows your hand. Flick the hand quickly to fire the cut along that line. Turn the hand back toward yourself to cancel.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(2)] public static void PreviewDismantle(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Grip Dismantle","With the preview showing (back of the hand to an enemy, Trigger held), squeeze the Grip: a lighter cut lands on the line. Repeat it as often as you like while the preview stays up.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(3)] public static void GripDismantle(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Karate Chop","Dismantle selected. Release the Trigger, hold the Grip and chop the empty hand through the air: the slash flies where you look, angled along your chop.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(4)] public static void KarateChop(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Charged Karate Dismantle","Hold the Grip (no Trigger) and keep the hand still: after half a second it forms the sign. Keep holding to grow it, up to 2.5s and 50m wide, then let go of the Grip: it flies where you look, cut along the angle of your hand - a flat hand cuts level, a hand on its side cuts vertically. It does 2000 damage at 20 fingers (less with fewer fingers) and leaves one continuous cut along every wall and floor its plane passes.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(5)] public static void ChargedKarateDismantle(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Karate Barrage","With the Karate sign formed (Grip held, hand still for half a second), also hold the Trigger: 8 Karate Dismantles a second fly at where you look, each cut at a random angle. Let go of the Trigger to stop. The barrage uses up the sign's charge: the sign starts charging again from zero, and letting go of the Grip before it has recharged fires nothing.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(6)] public static void KarateBarrage(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("The World Cutting Slash","Keep holding the charged Karate sign past 2s: the chant begins and the controller shakes harder. At 4.8s a white line shows the cut across your view at your hand's angle; at 6s (Sandbox > Time Needed For WCS) it turns bright and the shaking stops. Let go of the Grip: everything on that line in front of you is cut, through walls. Both hands can charge one at once, each with its own line. Needs Partial Reincarnation unless Sandbox > WCS Without Partial Reincarnation is on (it is by default).")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(7)] public static void TheWorldCuttingSlash(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Waffle Slash","With the World Cutting Slash fully charged (Grip held), hold the Trigger too: over 4 seconds its line spreads into a 60x60m grid, lines 1.5m apart. Let go of both the Trigger and the Grip: a World Cutting Slash along every line of the grid. It leaves no marks on walls or floors. Let go of only the Trigger early: back to the charged World Cutting Slash. Both hands can charge their own grid at once.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(8)] public static void WaffleSlash(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Barrage Sign","Dismantle selected. Turn your palm UP and press the Trigger: the hand opens into the sign; let go of the Trigger and it stays. Each press of the spell-wheel button fires 3 slashes where you look. Twist the hand palm-down or press the Trigger again to end it.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(9)] public static void BarrageSign(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Palm Guard","With Dismantle on an empty hand, put your palm in an enemy weapon's path: the weapon stops dead against it.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(10)] public static void PalmGuard(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Cleave Cut","Cleave selected. Grab an enemy, or hover your palm on them (it sticks to the body), then pull the Trigger to cut. 0.8s between cuts.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(11)] public static void CleaveCut(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Cleave Swipe","Cleave selected. Hold the Trigger and swipe your palm across an enemy's body: each swipe cuts.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(12)] public static void CleaveSwipe(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Strong Cleave","Hold an enemy - grabbed, or with Cleave's palm stuck to them - for 1.5 seconds: the shaking builds from 0.3s and a pulse marks it ready. Your next Cleave on them does 10,000 damage plus 40% of their health at 20 fingers (less with fewer fingers) and sends a 50m slash on through them along your cut.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(13)] public static void StrongCleave(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Spiderweb","Cleave selected. Crouch, press your palm flat on the floor and hold the Trigger: the web is marked out under your hand, then cut. It cuts the floor around you (7m to 16m by finger count), trips everything on it and slows the world for 5 seconds; landing a punch ends the slow early. 8s cooldown.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(14)] public static void Spiderweb(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Combined Shrine Switch","With Shrine Appearance > Combined Shrine on (it is by default), Cleave and Dismantle share one wheel entry. Double-tap the Grip quickly (Trigger released, nothing held) to switch that hand between them: a black ring means Dismantle, white means Cleave.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(15)] public static void CombinedShrineSwitch(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Furnace","Simplistic Furnace (Sandbox, off by default): select Furnace and tap the Trigger - the ready fire appears on that hand. Grip it with the other hand, pull back 30cm like a bowstring and let go to fire; tap again for the next one. With Simplistic Furnace off it is the full ritual: tap the Trigger to light the palm, press the other palm onto it and pull the hands apart (64cm, one above the other) to charge the pillar, bring them back together to arm it, then grip, draw and let go. Conditions (unless Sandbox > Without Conditions): The Fallen on, a Cleave and a Dismantle landed on an enemy in the last 30 seconds, and with the Binding Vow on, no more than one enemy fighting you within 30m.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(16)] public static void Furnace(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Domain Amped Furnace","Domain Furnace Without Conditions (Sandbox, on by default): anywhere, select Furnace on both hands and hold both Triggers - the palms are at once fully ignited. Bring the hands together and the arrow forms; keep both Triggers held, pull one hand back at least 30cm like a bow and let go of a Trigger: it flies along the draw line and the blast starts where it hits (200m without a domain; in a domain it reaches the edge and ends the domain). With that setting off it needs the Binding Vow ON, your open domain (100m or more) with burning debris, and an enemy you have landed a Cleave and a Dismantle on in the last 30 seconds: hold both Triggers until the palms burn, spread your arms into a T until the debris is heated, bring the hands together, then grip, draw back 30cm and let go of the Grip.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(17)] public static void DomainAmpedFurnace(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Opening the Domain","Select Dismantle on both hands, hold both Triggers and bring your palms together (within 22cm) for half a second: Malevolent Shrine opens. 20 seconds of domain, then a 45s cooldown; when it ends, Shrine, Furnace and Cleave are locked off the wheel for 20 seconds. Barrier Settings choose open or closed and its size.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(18)] public static void OpeningTheDomain(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("The Fallen","The Fallen selected + Trigger turns The Fallen on or off. Your markings bloom, Cleave, Dismantle and Furnace become usable, and your body is boosted by your finger count: speed, strength, jumps, double jumps and regeneration (The Fallen > Stat Increase).")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(19)] public static void TheFallen(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Sukuna's Partial Reincarnation","Incarnation > Partial Reincarnation on, all 20 fingers and The Fallen on: a second pair of arms below yours that mirror your arms, the mouth on your stomach, the growth with its eyes over the right of your face, Sukuna's hair, and (Partial Reincarnation Height) seven feet tall. Turning The Fallen or the option off puts you back. True Reincarnation is still being worked on.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(20)] public static void SukunasPartialReincarnation(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("The Incarnation Ritual","Needs Incarnation > Incarnation on, 20 fingers and The Fallen on. Select Incarnation and hold the Trigger for 5 seconds: your index finger turns black. Grip it with the other hand and pull it off, then hold it in a living enemy's mouth for 0.75s: you wake up in their body, locked into The Fallen. Unlimited Incarnation lets you do it again from the new body.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(21)] public static void TheIncarnationRitual(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Undoing the Lock","Incarnation > Reset: switch it on to lift the permanent Fallen lock from this character - you keep the body, and The Fallen can be turned off again (the option switches itself back off). Incarnation > Reset Always On: the ritual never locks you into The Fallen at all.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(22)] public static void UndoingTheLock(bool _){}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Cursed Technique Burnout","Technique Restoration selected + Trigger: resets domain burnout and the lockout and brings Shrine, Furnace and Cleave back. Used back to back it costs you: uses 2 to 4 make your nose bleed, and the 5th burns you out for 5 minutes (healing 8x slower, every stat down to a third). Three minutes without using it resets the count.")]
        [ModOptionButton]
        [ModOptionDontSave]
        [ModOptionOrder(23)] public static void CursedTechniqueBurnout(bool _){}
    }
}
