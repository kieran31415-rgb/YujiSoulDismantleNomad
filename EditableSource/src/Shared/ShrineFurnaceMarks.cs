using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Furnace needs its target prepared: the enemy must already have been hit by BOTH Cleave
    /// and Dismantle (any type of each, at least once). Marks live as long as the creature does.
    /// Open or closed domain with the Binding Vow OFF (no big Furnace): the domain canonically
    /// uses both, so the requirement is automatically fulfilled.
    /// </summary>
    internal static class ShrineFurnaceMarks
    {
        private static readonly Dictionary<int,int> marks=new Dictionary<int,int>();
        private static float nextPrune;
        private const float WindowSeconds=30f;
        private static float lastCleaveAt=-1e9f,lastDismantleAt=-1e9f;
        // Shrine (domain) Furnace: any enemy hit by Cleave, Dismantle or the domain itself,
        // alive or dead, within this many real seconds.
        private const float DomainWindowSeconds=30f;
        private static float lastTechniqueHitAt=-1e9f;
        internal static void MarkDomain(Creature c){if(c && !c.isPlayer)lastTechniqueHitAt=Time.unscaledTime;}
        private static bool Recent(float at){return Time.unscaledTime-at<=WindowSeconds;}
        internal static void MarkCleave(Creature c){Mark(c,1,"Cleave");}
        internal static void MarkDismantle(Creature c){Mark(c,2,"Dismantle");}
        private static void Mark(Creature c,int bit,string name)
        {
            if(!c || c.isPlayer)return;
            lastTechniqueHitAt=Time.unscaledTime;
            if(bit==1)lastCleaveAt=Time.unscaledTime;else lastDismantleAt=Time.unscaledTime;
            Prune();
            int id=c.GetInstanceID(),v;
            marks.TryGetValue(id,out v);
            if((v&bit)!=0)return;
            marks[id]=v|bit;
            Debug.Log("[SHRINE] Furnace mark: "+c.name+" hit by "+name+(marks[id]==3?" (now Furnace-ready)":""));
        }
        internal static bool Both(Creature c)
        {
            int v;
            return c && marks.TryGetValue(c.GetInstanceID(),out v) && v==3;
        }
        private static void Prune()
        {
            if(Time.unscaledTime<nextPrune || marks.Count<64)return;
            nextPrune=Time.unscaledTime+30f;
            HashSet<int> alive=new HashSet<int>();
            foreach(Creature c in Creature.allActive)if(c)alive.Add(c.GetInstanceID());
            List<int> dead=new List<int>();
            foreach(int id in marks.Keys)if(!alive.Contains(id))dead.Add(id);
            foreach(int id in dead)marks.Remove(id);
        }

        private static bool AnyMarked()
        {
            foreach(Creature c in Creature.allActive)
                if(c && !c.isPlayer && !c.isKilled && Both(c))return true;
            return false;
        }

        /// <summary>True when Furnace may be activated right now.
        ///  Both versions: a Cleave AND a Dismantle must have landed on any enemy in the last 30s.
        ///  Binding Vow ON: at most one hostile may be on you. A hostile is a living NPC targeting you
        ///    from within 30m; one further away than that does not count, however many there are.
        ///  Binding Vow OFF: the number of enemies does not matter.
        ///  Inside a domain, the Domain Furnace keeps its own rule (a technique hit in the last 30s with
        ///  the debris out); the domain itself counts as having used both techniques.</summary>
        internal static bool Satisfied()
        {
            bool vowOn=ShrineBindingVows.FurnaceTradeOff;
            if(ShrineDomainController.InDomain)
            {
                if(!vowOn)return true;
                return Time.unscaledTime-lastTechniqueHitAt<=DomainWindowSeconds &&
                       ShrineDomainController.DebrisPresent;
            }
            if(!Recent(lastCleaveAt)||!Recent(lastDismantleAt))return false;
            return !vowOn || ShrineFurnaceEngagementGate.CountAttackers()<2;
        }
    }
}
