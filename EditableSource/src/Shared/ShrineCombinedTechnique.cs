using System;
using CleaveNomad;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// BOOK &gt; Mods &gt; Shrine's Appearance &gt; Combined Shrine.
    /// Dismantle and Cleave share ONE wheel entry (Dismantle's, renamed "Shrine"). Double-tapping GRIP quickly on
    /// a hand holding either one swaps that hand to the other technique. Furnace is never involved.
    ///  - Two grip presses (rising edges) within 0.35s, with the trigger released and nothing grabbed.
    ///  - The swap only goes to a technique that is usable right now (The Fallen / "Needs The Fallen").
    ///  - Never during the post-domain lockout.
    /// The swap reloads the hand's spell through the game's own SpellCaster.UnloadSpell/LoadSpell, exactly as
    /// Spiderweb already restores hands, so each technique runs its normal, unmodified code.
    /// </summary>
    internal static class ShrineCombinedTechnique
    {
        private const float DoubleTapWindow=.35f;
        private const float GripOn=.68f, GripOff=.40f, TriggerFree=.30f;
        private const float SwapLockout=.30f;
        private const string DismantleId="ShrineDismantle", CleaveId="CleaveNomad";
        private static readonly bool[] down=new bool[2];
        private static readonly float[] lastTap={-10f,-10f};
        private static readonly float[] lockedUntil=new float[2];
        private static string originalWheelName;
        private static bool? appliedName;

        internal static bool Enabled { get { return ShrineAppearanceSettings.CombinedTechnique; } }

        internal static void Tick(Creature player)
        {
            if(!Enabled || !player || player.mana==null)
            {
                down[0]=down[1]=false;lastTap[0]=lastTap[1]=-10f;
                return;
            }
            Hand(player.handLeft,0);
            Hand(player.handRight,1);
        }

        private static void Hand(RagdollHand hand,int i)
        {
            if(!hand || hand.caster==null || !hand.playerHand || hand.playerHand.controlHand==null)
            {down[i]=false;lastTap[i]=-10f;return;}
            object spell=hand.caster.spellInstance;
            bool dismantle=spell is ShrineDismantleSpell;
            bool cleave=spell is CleaveSpell;
            float grip=0f,use=0f;
            try{grip=hand.playerHand.controlHand.gripAxis;use=hand.playerHand.controlHand.useAxis;}
            catch(Exception){}
            bool pressed=down[i] ? grip>=GripOff : grip>=GripOn;
            bool rising=pressed && !down[i];
            down[i]=pressed;
            if(!dismantle && !cleave){lastTap[i]=-10f;return;}
            if(!rising)return;
            float now=Time.unscaledTime;
            // A grip that is doing something else never counts: holding the trigger (Dismantle's preview grip
            // cut, Cleave's swipe), holding an item or a body, the spell wheel, the lockout after a swap.
            if(now<lockedUntil[i] || use>=TriggerFree || hand.grabbedHandle || ShrineInputGuard.Blocked(hand) ||
               ShrineDomainLockout.Locked)
            {lastTap[i]=-10f;return;}
            if(now-lastTap[i]<=DoubleTapWindow)
            {
                lastTap[i]=-10f;
                lockedUntil[i]=now+SwapLockout;
                Swap(hand,dismantle);
            }
            else lastTap[i]=now;
        }

        private static void Swap(RagdollHand hand,bool toCleave)
        {
            bool usable=toCleave ? ShrineRuntime.CleaveOn : ShrineRuntime.DismantleOn;
            if(!usable)
            {
                // Refused: one short buzz, nothing changes.
                ShrineVfx.Haptic(hand,.15f);
                Debug.Log("[SHRINE] Combined Shrine: "+(toCleave?"Cleave":"Dismantle")+" needs The Fallen right now");
                return;
            }
            string id=toCleave ? CleaveId : DismantleId;
            try
            {
                SpellCastData data=Catalog.GetData<SpellCastData>(id,false);
                if(data==null){Debug.LogWarning("[SHRINE] Combined Shrine: spell "+id+" missing from the catalog");return;}
                // A private copy per hand, so two hands never share one spell instance's state.
                SpellCastData instance=data.Clone();
                hand.caster.UnloadSpell();
                hand.caster.LoadSpell(instance??data);
                ShrineVfx.Swap(hand,toCleave);
                Debug.Log("[SHRINE] Combined Shrine: "+hand.side+" hand now "+(toCleave?"Cleave":"Dismantle"));
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] Combined Shrine swap failed: "+e.GetBaseException().Message);
            }
        }

        /// <summary>Renames Dismantle's wheel entry "Shrine" while Combined Shrine is on (and back when off).</summary>
        internal static void ApplyWheelName(bool combined)
        {
            if(appliedName==combined)return;
            try
            {
                SpellCastData data=Catalog.GetData<SpellCastData>(DismantleId,false);
                if(data==null)return;
                if(originalWheelName==null)originalWheelName=string.IsNullOrEmpty(data.wheelDisplayName)?"Dismantle":data.wheelDisplayName;
                data.wheelDisplayName=combined ? "Shrine" : originalWheelName;
                appliedName=combined;
            }
            catch(Exception e)
            {
                appliedName=combined;
                Debug.LogWarning("[SHRINE] Combined Shrine wheel name: "+e.GetBaseException().Message);
            }
        }
    }
}
