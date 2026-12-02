namespace ShrineNomad
{
    // Appearance editor removed from the mod menu: fixed defaults, raised by Visuals > Visual Intensity
    // (Impact: brighter and denser fire; High VFX: brightest, densest embers).
    public static class ShrineFurnaceVisualSettings
    {
        public static int ArrowScale=100;
        public static int HeadLength=45;
        public static int VerticalSpread=40;
        public static int RibbonWidth=7;
        public static int Branches=7;
        public static int Highlight { get { int t=ShrineVfx.Tier; return t>=2?100:t>=1?90:80; } }
        public static int Emission { get { int t=ShrineVfx.Tier; return t>=2?125:t>=1?112:100; } }
        public static int EmberDensity { get { int t=ShrineVfx.Tier; return t>=2?100:t>=1?80:60; } }
        public static int NearEyeVisibility=55;
    }
}
