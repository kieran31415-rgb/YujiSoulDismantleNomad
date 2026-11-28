using ThunderRoad;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; Voice Lines: Sukuna's spoken lines can be switched off one by one.
    /// Only the voice is affected; every effect, timing and sound keeps working as before.
    /// </summary>
    public static class ShrineVoiceSettings
    {
        [ModOptionCategory("Voice Lines", 7)]
        [ModOption("Fuga", "On (default): Sukuna says \"Fuga\" when the Furnace is lit. Off: no line, the fire is unchanged.")]
        [ModOptionOrder(1)] public static bool Fuga = true;

        [ModOptionCategory("Voice Lines", 7)]
        [ModOption("Domain Expansion", "On (default): Sukuna says \"Ryouiki Tenkai, Fukuma Mizushi\" as the domain opens. Off: no line, the opening is unchanged.")]
        [ModOptionOrder(2)] public static bool DomainExpansion = true;
    }
}
