using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; CE Reinforcement &amp; Output. One page for every body boost (CE Reinforcement), the
    /// regeneration (RCT Output), Hyperfocus (Perception) and technique damage (CT Output).
    /// Every value is a percentage of what the fingers you have consumed allow (100% = the full finger value).
    /// You can turn an output down, never past what your fingers grant.
    ///
    /// CE Reinforcement is the master: it scales EVERY reinforcement stat below it (movement, strength, punch,
    /// knockback, kick, jump and double-jump height) and can go all the way to 0% (no boost at all).
    /// The six stat sliders also reach 0%. A stat's boost is finger value x stat % x CE Reinforcement %.
    /// </summary>
    public static class ShrineOutputSettings
    {
        internal const string Category="CE Reinforcement & Output";
        internal const int CategoryOrder=5;

        public static ModOptionInt[] Percent()
        {
            var o=new ModOptionInt[19];
            for(int i=0;i<19;i++){int v=10+5*i;o[i]=new ModOptionInt(v+"%",v);}
            return o;
        }

        // ---- CE Reinforcement (body boosts) ------------------------------------------------------
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("CE Reinforcement","Master for every body boost The Fallen gives: movement, strength, punch, knockback, kick, jump and double jumps all scale with it. 100% (default) = full finger value, 0% = no boost at all (your normal body).")]
        [ModOptionIntValues(0,100,5)] [ModOptionSlider] [ModOptionOrder(1)]
        public static int CeReinforcement=100;
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Movement Speed","% of the finger movement boost (times CE Reinforcement). 0% = normal speed.")] [ModOptionIntValues(0,100,5)] [ModOptionSlider] [ModOptionOrder(2)] public static int Movement=100;
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Strength","% of the finger lifting/holding strength boost (times CE Reinforcement). 0% = normal strength.")] [ModOptionIntValues(0,100,5)] [ModOptionSlider] [ModOptionOrder(3)] public static int Strength=100;
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Punch","% of the finger punch damage boost (times CE Reinforcement). 0% = normal punches.")] [ModOptionIntValues(0,100,5)] [ModOptionSlider] [ModOptionOrder(4)] public static int Punch=100;
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Punch Knockback","% of the finger punch knockback boost (times CE Reinforcement). 0% = normal knockback.")] [ModOptionIntValues(0,100,5)] [ModOptionSlider] [ModOptionOrder(5)] public static int Knockback=100;
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Kick","% of the finger kick boost (times CE Reinforcement). 0% = normal kicks.")] [ModOptionIntValues(0,100,5)] [ModOptionSlider] [ModOptionOrder(6)] public static int Kick=100;
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Jump","% of the finger jump and double-jump height boost (times CE Reinforcement). 0% = normal jump height.")] [ModOptionIntValues(0,100,5)] [ModOptionSlider] [ModOptionOrder(7)] public static int Jump=100;
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Double Jumps","On (default): with The Fallen on you can jump again in mid-air. Off: no mid-air jumps (your ground jump keeps its boost).")]
        [ModOptionOrder(8)] public static bool DoubleJumps=true;

        // ---- Outputs -----------------------------------------------------------------------------
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("RCT Output","Regeneration speed (Reverse Cursed Technique), as a % of what your fingers allow.")] [ModOptionIntValues(10,100,5)] [ModOptionSlider]
        [ModOptionOrder(9)] public static int RctOutput=100;
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Perception","Hyperfocus strength (how far the world slows), as a % of what your fingers allow.")] [ModOptionIntValues(10,100,5)] [ModOptionSlider]
        [ModOptionOrder(10)] public static int Perception=100;
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("CT Output","All Shrine technique damage (Dismantle, Cleave fixed and % damage, Furnace, the domain), as a % of what your fingers allow.")] [ModOptionIntValues(10,100,5)] [ModOptionSlider]
        [ModOptionOrder(11)] public static int CtOutput=100;
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Amplified Spell Output","Off (default): the game's own spells are unchanged. On: the Fallen amplifies them by your finger count.")]
        [ModOptionOrder(12)] public static bool AmplifiedSpellOutput=false;

        /// <summary>An output share (RCT, Perception, CT): never below 10%.</summary>
        internal static float P(int pct){return Mathf.Clamp(pct,10,100)/100f;}
        /// <summary>A reinforcement stat's share: its own % times the CE Reinforcement master, 0..1.</summary>
        internal static float Reinforcement(int pct)
        {return Mathf.Clamp(pct,0,100)/100f*(Mathf.Clamp(CeReinforcement,0,100)/100f);}
        /// <summary>A boost multiplier scaled toward x1 (unboosted) by a reinforcement percentage and the master.</summary>
        internal static float Boost(float value,int pct){return 1f+(value-1f)*Reinforcement(pct);}
        /// <summary>Changes whenever any reinforcement slider changes, so The Fallen's stats are re-applied live.</summary>
        internal static int ReinforcementKey
        {
            get
            {
                unchecked
                {
                    int h=Mathf.Clamp(CeReinforcement,0,100);
                    h=h*131+Mathf.Clamp(Movement,0,100);
                    h=h*131+Mathf.Clamp(Strength,0,100);
                    h=h*131+Mathf.Clamp(Punch,0,100);
                    h=h*131+Mathf.Clamp(Knockback,0,100);
                    h=h*131+Mathf.Clamp(Kick,0,100);
                    h=h*131+Mathf.Clamp(Jump,0,100);
                    return h;
                }
            }
        }
    }
}
