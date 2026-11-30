using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R68: the closed domain's chamber is built far above the map. The level's own OutOfBoundsFader saw the player
    /// outside its bounds, faded the screen and teleported them back to the map a few seconds in (log MHM97V,
    /// 00:16:20). While the chamber is up every fader stops constraining the player; when it ends each is put back
    /// exactly as it was.
    /// </summary>
    internal static class ShrineBoundsGuard
    {
        private static readonly Dictionary<OutOfBoundsFader,bool> saved=new Dictionary<OutOfBoundsFader,bool>();
        private static FieldInfo constrain,timeLeft,fade;

        internal static void Suspend()
        {
            try
            {
                Type t=typeof(OutOfBoundsFader);
                const BindingFlags All=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
                if(constrain==null)constrain=t.GetField("constrainPlayer",All);
                if(timeLeft==null)timeLeft=t.GetField("playerTimeLeftNormalized",All);
                if(fade==null)fade=t.GetField("fadeStrength",All);
                int n=0;
                foreach(OutOfBoundsFader f in UnityEngine.Object.FindObjectsOfType<OutOfBoundsFader>())
                {
                    if(!f || saved.ContainsKey(f))continue;
                    bool was=constrain!=null && (bool)constrain.GetValue(f);
                    saved[f]=was;
                    if(constrain!=null)constrain.SetValue(f,false);
                    n++;
                }
                if(n>0)Debug.Log("[SHRINE Domain] Out-of-bounds return paused on "+n+" fader(s) while the chamber is up");
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Domain] Out-of-bounds pause: "+e.Message);}
        }

        internal static void Restore()
        {
            if(saved.Count==0)return;
            foreach(var pair in saved)
            {
                if(!pair.Key)continue;
                try
                {
                    // Start it fresh, as if you had just arrived back in bounds (no half-run fade or teleport timer).
                    if(timeLeft!=null && timeLeft.FieldType==typeof(float))timeLeft.SetValue(pair.Key,1f);
                    if(fade!=null && fade.FieldType==typeof(float))fade.SetValue(pair.Key,0f);
                    if(constrain!=null)constrain.SetValue(pair.Key,pair.Value);
                }
                catch(Exception){}
            }
            saved.Clear();
        }
    }
}
