using System;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// After ANY domain ends (natural expiry, blast, early end) Shrine (Dismantle),
    /// Furnace and Cleave are removed from the spell wheel and unusable for 20s.
    /// ShrineAbilityGate reads <see cref="Locked"/> and removes/restores the grants.
    /// </summary>
    internal static class ShrineDomainLockout
    {
        internal const float Seconds=20f;
        private static float until=-1f;
        internal static bool Locked { get { return until>0f && ShrineFocusTime.Now<until; } }
        internal static float Remaining { get { return Locked ? until-ShrineFocusTime.Now : 0f; } }
        internal static void Begin(){Begin(Seconds);}
        internal static void Begin(float seconds)
        {
            until=ShrineFocusTime.Now+seconds;
            Debug.Log("[SHRINE Domain] Shrine/Furnace/Cleave locked for "+seconds.ToString("F0")+"s");
            try{ForceUnload(Player.local?Player.local.creature:null);}catch(Exception){}
        }
        internal static void Reset(){until=-1f;}

        /// <summary>Drops any of our three spells still loaded in a hand so they cannot be
        /// cast while their wheel entries are gone. Reflection keeps this safe across SDK builds.</summary>
        internal static void ForceUnload(Creature creature)
        {
            if(!creature)return;
            foreach(RagdollHand hand in new RagdollHand[]{creature.handLeft,creature.handRight})
            {
                try
                {
                    if(!hand||hand.caster==null||hand.caster.spellInstance==null)continue;
                    string n=hand.caster.spellInstance.GetType().Name;
                    if(n!="ShrineDismantleSpell"&&n!="ShrineFurnaceSpell"&&n!="CleaveSpell")continue;
                    MethodInfo unload=hand.caster.GetType().GetMethod("UnloadSpell",
                        BindingFlags.Public|BindingFlags.Instance,null,Type.EmptyTypes,null);
                    if(unload!=null)unload.Invoke(hand.caster,null);
                }
                catch(Exception e){Debug.LogWarning("[SHRINE Domain] Lockout unload: "+e.GetBaseException().Message);}
            }
        }
    }
}
