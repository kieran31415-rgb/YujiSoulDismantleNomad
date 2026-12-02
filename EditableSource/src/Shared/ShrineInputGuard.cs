using System;
using ThunderRoad;
using ThunderRoad.Skill.SpellPower;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Keeps other input and spell input apart, the way the game's own spells behave:
    ///  - Selecting on the spell wheel blocks that hand; after it closes the hand stays locked until its
    ///    trigger and grip are let go, so the press that picked a spell never casts it.
    ///  - A hand holding an item (weapon, prop) or a telekinesis-caught object does not cast.
    ///  - The book / player menu does NOT block casting.
    ///  - Telekinesis is always off on a hand holding Dismantle or Furnace; Cleave and the rest keep it.
    /// </summary>
    internal static class ShrineInputGuard
    {
        private static readonly object TkKey=new object();
        private static readonly bool[] latched=new bool[2];
        private static readonly bool[] claw=new bool[2];
        private static readonly bool[] tkOff=new bool[2];
        private static readonly SpellTelekinesis[] tkSeen=new SpellTelekinesis[2];
        private static int frame=-1;

        /// <summary>True when this hand must not drive any Shrine technique this frame.</summary>
        internal static bool Blocked(RagdollHand hand)
        {
            if(!hand)return false;
            Update();
            if(latched[Index(hand.side)])return true;
            // Doing something else with that hand: holding an item, or holding something with telekinesis.
            try
            {
                if(hand.grabbedHandle && hand.grabbedHandle.item)return true;
                if(hand.caster!=null && hand.caster.telekinesis!=null && hand.caster.telekinesis.catchedHandle)return true;
            }
            catch(Exception){}
            return false;
        }
        internal static bool BlockedAny
        {get{Update();return latched[0]||latched[1];}}

        private static int Index(Side side){return side==Side.Left?0:1;}

        private static bool MenuOpen(Side side)
        {
            try
            {
                WheelMenuSpell w=WheelMenuSpell.GetSide(side);
                if(w && w.isShown)return true;
                // The spell wheel of the OTHER hand is navigated with this hand too.
                WheelMenuSpell o=WheelMenuSpell.GetSide(side==Side.Left?Side.Right:Side.Left);
                if(o && o.isShown)return true;
            }
            catch(Exception){}
            return false;
        }

        /// <summary>Once per frame (ticked from the ability gate and on demand).</summary>
        internal static void Update()
        {
            if(frame==Time.frameCount)return;
            frame=Time.frameCount;
            Creature me=Player.local?Player.local.creature:null;
            if(!me)return;
            // Claw sign held (Dismantle, palm up): that hand's wheel button fires a volley instead of opening
            // the wheel. Both hands first, so a wheel it closes never locks the other hand either.
            for(int i=0;i<2;i++)claw[i]=ShrineClawVolley.Intercept(i==0?me.handLeft:me.handRight,i);
            for(int i=0;i<2;i++)
            {
                RagdollHand hand=i==0?me.handLeft:me.handRight;
                if(!hand)continue;
                Side side=i==0?Side.Left:Side.Right;
                float use=0f,grip=0f;
                try
                {
                    if(hand.playerHand!=null && hand.playerHand.controlHand!=null)
                    {use=hand.playerHand.controlHand.useAxis;grip=hand.playerHand.controlHand.gripAxis;}
                }
                catch(Exception){}
                if(claw[0]||claw[1]){}
                else if(MenuOpen(side)){latched[i]=true;}
                else if(latched[i] && use<.15f && grip<.25f)latched[i]=false;
                Telekinesis(hand,i);
            }
        }

        private static bool NoTelekinesis(SpellCaster caster)
        {
            object s=caster!=null?caster.spellInstance:null;
            // Only while that technique is actually usable (The Fallen on, or its "Needs The Fallen" option off).
            return (s is ShrineDismantleSpell && ShrineRuntime.DismantleOn) ||
                   (s is ShrineFurnaceSpell && ShrineRuntime.FurnaceOn);
        }

        private static void Telekinesis(RagdollHand hand,int i)
        {
            SpellTelekinesis tk=null;
            try{tk=hand.caster!=null?hand.caster.telekinesis:null;}catch(Exception){}
            if(tk==null)return;
            if(!ReferenceEquals(tk,tkSeen[i])){tkSeen[i]=tk;tkOff[i]=false;}   // new body / caster
            bool want=NoTelekinesis(hand.caster) || (ShrineRuntime.FurnaceOn && ShrineFurnaceSpell.RitualActive);
            if(want==tkOff[i])return;
            try
            {
                if(want)
                {
                    if(tk.catchedHandle)tk.TryRelease(false);
                    tk.Disable(TkKey);
                }
                else tk.Enable(TkKey);
                tkOff[i]=want;
            }
            catch(Exception e){Debug.LogWarning("[SHRINE] Telekinesis guard: "+e.GetBaseException().Message);tkOff[i]=want;}
        }
    }
}
