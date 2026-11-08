using ThunderRoad;

namespace ShrineNomad
{
    /// <summary>
    /// A cosmetic choice in Blade & Sorcery's in-game BOOK > Mods settings.
    /// The option changes NEITHER Weak nor Karate's controls, speed, damage,
    /// travel direction, hit checks or Zandatsu integration.
    /// </summary>
    public static class ShrineDismantleVisibility
    {
        [ModOptionCategory("SHRINE", 0)]
        [ModOption("Visible Dismantle Slashes",
            "On: show moving slashes in the air. Off: slashes move invisibly and appear on enemies only when they hit.")]
        public static bool VisibleInFlight = false;
    }
}
