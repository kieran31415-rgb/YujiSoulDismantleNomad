using System;
using System.Collections.Generic;
using ThunderRoad;
using ThunderRoad.Skill.SpellPower;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// The game's Mana.AddSpell never de-duplicates powers. After a body swap the vessel's mana can hold two
    /// copies of the same power (e.g. two Slow Time powers): Hyperfocus starts and ends on one while the other
    /// keeps its own slow motion running and drains focus forever. Keeps exactly one instance of each power
    /// on the player; the extra copies have their slow motion stopped and are unloaded. Logs what it removed.
    /// </summary>
    internal static class ShrineSlowTimeWatch
    {
        private static float next;
        private static readonly HashSet<string> seen=new HashSet<string>();

        internal static void Tick(Creature player)
        {
            if(!player || player.mana==null || Time.unscaledTime<next)return;
            next=Time.unscaledTime+.5f;
            Dedupe(player.mana,"tick");
        }

        internal static void Dedupe(Mana mana,string when)
        {
            if(mana==null)return;
            try
            {
                seen.Clear();
                List<SpellPowerData> list=mana.spellPowerInstances;
                for(int i=0;i<list.Count;i++)
                {
                    SpellPowerData p=list[i];
                    if(p==null)continue;
                    string key=p.id??p.GetType().Name;
                    if(seen.Add(key))continue;
                    // A duplicate: stop anything it is running, unload it and drop it.
                    if(p is SpellPowerSlowTime slow)
                    {
                        try{slow.ClearHandlers();slow.StopSlowTime(false);}catch(Exception){}
                    }
                    try{p.Unload();}catch(Exception){}
                    list.RemoveAt(i);i--;
                    Debug.Log("[SHRINE] Duplicate power removed ("+when+"): "+key+" - this kept a draining slow motion running");
                }
            }
            catch(Exception e){Debug.LogWarning("[SHRINE] Power watch: "+e.GetBaseException().Message);}
        }

        /// <summary>Stops and clears every slow-motion handler a body's Slow Time power holds.</summary>
        internal static void ClearSlowTime(Creature c)
        {
            try
            {
                SpellPowerSlowTime p=c && c.mana!=null?c.mana.GetPowerSlowTime():null;
                if(p==null)return;
                p.ClearHandlers();p.StopSlowTime(false);
            }
            catch(Exception){}
        }
    }
}
