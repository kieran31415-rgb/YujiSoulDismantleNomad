using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; Furnace Functionality.
    ///  Simplistic Furnace (default ON): no gestures. The ready fire appears on the hand Furnace is selected on;
    ///    grip it with the other hand, pull back and let go.
    ///  Without Conditions (Yes/No, default Yes): no Cleave + Dismantle hits needed first, and any number of
    ///    enemies may be on you (the Binding Vow's one-attacker limit no longer applies).
    ///  R56 Domain Furnace Without Conditions (default On): in any of your domains, Furnace held in both hands and
    ///    brought together forms the arrow; letting go launches it.
    /// </summary>
    public static class ShrineFurnaceSettings
    {
        internal const string Category=ShrineAttackSettings.Category;
        internal const int CategoryOrder=ShrineAttackSettings.CategoryOrder;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Simplistic Furnace","Off by default. On: no gestures. Tap the trigger and the ready fire appears on that hand (tap again to put it out). Grip the fire with your other hand, pull back like a bowstring and let go to fire. Tap again for the next one. Off (default): the full Fuga ritual (tap, stack hands, extend, compress, draw).")]
        [ModOptionOrder(2)]
        public static bool Simplistic=false;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Without Conditions","Yes (default): Furnace has no conditions - no Cleave and Dismantle need to land first, and it works with any number of enemies on you, Binding Vow or not. No: those conditions apply.")]
        [ModOptionOrder(3)]
        public static bool WithoutConditions=true;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Domain Furnace Without Conditions","On (default): anywhere - in a domain or not - select Furnace on both hands and hold both Triggers: the palms are at once fully ignited. Bring the hands together and the arrow forms; press Grip and draw back, then let go to fire. Without a domain the blast reaches 200m. No Binding Vow, technique hits, debris heating or T-pose needed. Off: the Domain Furnace's full conditions apply, inside your domain only.")]
        [ModOptionOrder(5)]
        public static bool DomainWithoutConditions=true;

        /// <summary>True when Furnace's conditions are lifted.</summary>
        internal static bool Unconditional { get { return WithoutConditions; } }
    }
}
