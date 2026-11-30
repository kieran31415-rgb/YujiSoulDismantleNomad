using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>Which named attack a hit came from, so its BOOK damage mode can be applied.</summary>
    internal enum ShrineAttack
    {
        None,
        WeakDismantle,
        StrongDismantle,
        GripCut,
        KarateDismantle,
        HandSignDismantle,
        Cleave
    }

    /// <summary>
    /// BOOK &gt; Mods &gt; Shrine: every Dismantle and Cleave attack has its own damage mode.
    ///  Regular   - the attack as it always was: its finger-scaled damage, and a killing blow slices the body.
    ///  Skin Deep - the cut stays on the skin: it wounds and hurts but never kills and never cuts anything off
    ///              (the enemy is left on at least 1 HP; corpses and loose pieces are marked, not recut).
    ///  One Shot  - every hit is lethal and slices through.
    /// </summary>
    public static class ShrineAttackSettings
    {
        internal const string Category="Sandbox";
        internal const int CategoryOrder=7;
        internal const int Regular=0,SkinDeep=1,OneShot=2;
        public static ModOptionInt[] ModeValues()
        { return new[]{ new ModOptionInt("Regular",Regular), new ModOptionInt("Skin Deep Only",SkinDeep), new ModOptionInt("One Shot",OneShot) }; }

        // R58: how long the Karate hand sign must be held for the World Cutting Slash (tenths of a second).
        internal const int WcsTimeDefault=60;
        public static ModOptionInt[] WcsTimeValues()
        {
            // R59: 0.5s to 7.5s in half seconds, 6s by default.
            var v=new ModOptionInt[15];
            for(int i=0;i<15;i++){int t=(i+1)*5;v[i]=new ModOptionInt((t/10f).ToString("0.0")+"s"+(t==WcsTimeDefault?" (default)":""),t);}
            return v;
        }
        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Time Needed For WCS","How long the Karate hand sign (grip held, hand still) must be held before letting go releases the World Cutting Slash: 0.5s to 7.5s, 6s by default. The chant and the white line keep their places in the charge, sped up or slowed to fit.",nameof(WcsTimeValues))]
        [ModOptionOrder(4)] public static int WcsTime=WcsTimeDefault;
        /// <summary>Seconds of hand-sign hold for the World Cutting Slash.</summary>
        internal static float WcsSeconds{get{return Mathf.Clamp(WcsTime,5,75)/10f;}}

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Weak Dismantle (Barrage)","Palm-forward trigger stream. Regular: normal. Skin Deep Only: cuts the skin, never kills or dismembers. One Shot: every slash kills and slices.",nameof(ModeValues))]
        [ModOptionOrder(6)] public static int WeakDismantle=Regular;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Strong Dismantle (Flick)","Back-of-hand preview, then a flick. Regular: normal. Skin Deep Only: cuts the skin, never kills or dismembers. One Shot: kills and slices.",nameof(ModeValues))]
        [ModOptionOrder(8)] public static int StrongDismantle=Regular;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Grip Cut Dismantle","Preview held + grip squeeze. Regular: normal. Skin Deep Only: cuts the skin, never kills or dismembers. One Shot: kills and slices.",nameof(ModeValues))]
        [ModOptionOrder(9)] public static int GripCut=Regular;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Karate Dismantle","Grip + chop. Regular: normal. Skin Deep Only: cuts the skin, never kills or dismembers. One Shot: kills and slices.",nameof(ModeValues))]
        [ModOptionOrder(10)] public static int KarateDismantle=Regular;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Hand Sign Dismantle","The charged Karate hand-sign slash (up to 50m wide, cut along your hand). Regular: 2000 damage. Skin Deep Only: cuts the skin, never kills or dismembers. One Shot: kills and slices everything it crosses.",nameof(ModeValues))]
        [ModOptionOrder(11)] public static int HandSignDismantle=Regular;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Cleave","Palm contact or swipe. Regular: normal. Skin Deep Only: cuts the skin, never kills or dismembers. One Shot: kills and slices.",nameof(ModeValues))]
        [ModOptionOrder(12)] public static int Cleave=Regular;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("WCS Without Partial Reincarnation","On (default): the World Cutting Slash (hand sign held to 5s) works in any form. Off: it needs Partial Reincarnation (The Fallen on, 20 fingers, Partial Reincarnation on); outside it the charge stops at the 50m slash.")]
        [ModOptionOrder(7)] public static bool WcsWithoutTrueForm=true;

        /// <summary>The World Cutting Slash is available now (its own switch, and True Form unless the sandbox lifts it).</summary>
        internal static bool WorldSlashAllowed
        {get{return ShrineAppearanceSettings.WorldCuttingSlash && (WcsWithoutTrueForm || ShrineTrueForm.Wanted(ShrineRuntime.IsActive));}}

        /// <summary>The chosen mode for an attack (Regular for anything unnamed).</summary>
        internal static int Mode(ShrineAttack attack)
        {
            int m;
            switch(attack)
            {
                case ShrineAttack.WeakDismantle: m=WeakDismantle;break;
                case ShrineAttack.StrongDismantle: m=StrongDismantle;break;
                case ShrineAttack.GripCut: m=GripCut;break;
                case ShrineAttack.KarateDismantle: m=KarateDismantle;break;
                case ShrineAttack.HandSignDismantle: m=HandSignDismantle;break;
                case ShrineAttack.Cleave: m=Cleave;break;
                default: m=Regular;break;
            }
            if(m<Regular)return Regular;
            if(m>OneShot)return Regular;
            return m;
        }
        internal static bool IsSkinDeep(ShrineAttack attack){return Mode(attack)==SkinDeep;}
        internal static bool IsOneShot(ShrineAttack attack){return Mode(attack)==OneShot;}
    }
}
