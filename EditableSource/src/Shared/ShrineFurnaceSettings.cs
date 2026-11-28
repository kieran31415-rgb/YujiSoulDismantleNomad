using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; Furnace Functionality.
    ///  Simplistic Furnace (default ON): no gestures. The ready fire appears on the hand Furnace is selected on;
    ///    grip it with the other hand, pull back and let go.
    ///  Without Conditions: no Cleave + Dismantle hits needed first, and any number of enemies may be on you
    ///    (the Binding Vow's one-attacker limit no longer applies). Default: Sandbox only.
    /// </summary>
    public static class ShrineFurnaceSettings
    {
        internal const string Category="Furnace Functionality";
        internal const int CategoryOrder=4;
        internal const int ConditionsOff=0,ConditionsSandboxOnly=1,ConditionsOn=2;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Simplistic Furnace","On (default): no gestures. Select Furnace and its ready fire appears on that hand (trigger tap puts it out or relights it). Grip the fire with your other hand, pull back like a bowstring and let go to fire. It relights by itself after each shot. Off: the full Fuga ritual (tap, stack hands, extend, compress, draw).")]
        [ModOptionOrder(1)]
        public static bool Simplistic=true;

        [ModOptionCategory(Category,CategoryOrder)]
        [ModOption("Without Conditions","Removes Furnace's conditions: no Cleave and Dismantle need to land first, and it works with any number of enemies on you, Binding Vow or not. Sandbox Only (default): on in Sandbox, off in the regular game. On: everywhere. Off: conditions everywhere.",nameof(ConditionValues))]
        [ModOptionOrder(2)]
        public static int WithoutConditions=ConditionsSandboxOnly;
        public static ModOptionInt[] ConditionValues()
        { return new[]{ new ModOptionInt("Sandbox Only",ConditionsSandboxOnly), new ModOptionInt("On",ConditionsOn), new ModOptionInt("Off",ConditionsOff) }; }

        /// <summary>True when Furnace's conditions are lifted right now (by the option and the current game mode).</summary>
        internal static bool Unconditional
        {
            get
            {
                if(WithoutConditions==ConditionsOn)return true;
                if(WithoutConditions==ConditionsOff)return false;
                return IsSandbox;
            }
        }

        private static float nextModeCheck=-1f;
        private static bool sandbox;
        /// <summary>The current game mode is Sandbox (checked at most twice a second).</summary>
        internal static bool IsSandbox
        {
            get
            {
                if(Time.unscaledTime<nextModeCheck)return sandbox;
                nextModeCheck=Time.unscaledTime+.5f;
                sandbox=false;
                try
                {
                    GameModeManager manager=GameModeManager.instance;
                    if(manager==null)return sandbox;
                    GameModeData mode=manager.currentGameMode;
                    if(mode==null)return sandbox;
                    string id=mode.id??"",name=mode.name??"";
                    sandbox=id.IndexOf("sandbox",StringComparison.OrdinalIgnoreCase)>=0 ||
                            name.IndexOf("sandbox",StringComparison.OrdinalIgnoreCase)>=0;
                }
                catch(Exception){sandbox=false;}
                return sandbox;
            }
        }
    }
}
