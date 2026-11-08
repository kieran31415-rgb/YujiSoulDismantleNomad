using System;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    // The 1.3.2 Quest log shows a fatal onCreatureKill NullReference in
    // CleaveNativeSwordSlash.TrySlash(... 50f), because that synthetic
    // collision has no player attribution when it kills the target.
    // For Strong Dismantle ONLY, change actual NPC health directly once,
    // while keeping Zandatsu's original validated physical cut and cosmetics.
    // Do not interfere with Cleave or Weak Dismantle's native damage.
    internal static class ShrineStrongHealthHit
    {
        private static bool warned;
        internal static bool Apply(Creature target,float damage)
        {
            if (!target || target.isKilled || damage<=0f) return false;
            try
            {
                Type type=target.GetType();
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
                FieldInfo field=type.GetField("currentHealth",flags);
                PropertyInfo property=field==null?type.GetProperty("currentHealth",flags):null;
                object val=field!=null?field.GetValue(target):
                    property!=null?property.GetValue(target,null):null;
                if (val==null) throw new MissingMemberException("Creature.currentHealth");
                float health=Convert.ToSingle(val);
                if(health<=0f)return false;
                // Avoid crossing exactly zero without a player-attributed
                // collision: that would retrigger the observed kill exception.
                // Zandatsu gets the real part cut and handles death on sever.
                float resulting=Mathf.Max(.1f,health-damage);
                if(field!=null)field.SetValue(target,resulting);
                else if(property!=null && property.CanWrite)
                    property.SetValue(target,resulting,null);
                else throw new MissingMemberException("writable currentHealth");
                Debug.Log("[SHRINE] Strong Dismantle 50 HP hit: "+health+" -> "+resulting);
                return true;
            }
            catch(Exception e)
            {
                if(!warned)
                {
                    warned=true;
                    Debug.LogWarning("[SHRINE] Strong health adapter unavailable: "+e);
                }
                return false;
            }
        }
    }
}
