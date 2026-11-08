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
        private static float Health(Creature target)
        {
            if (!target) return float.PositiveInfinity;
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            Type type=target.GetType();
            FieldInfo field=type.GetField("currentHealth",flags);
            if (field!=null) return Convert.ToSingle(field.GetValue(target));
            PropertyInfo prop=type.GetProperty("currentHealth",flags);
            if(prop!=null) return Convert.ToSingle(prop.GetValue(target,null));
            return float.PositiveInfinity;
        }

        internal static bool WouldKill(Creature target,float damage)
        {
            try { return target && !target.isKilled && Health(target)<=damage; }
            catch(Exception ex)
            { Debug.LogWarning("[SHRINE] Strong lethal check: "+ex.Message);return false; }
        }

        // Allow the original mesh-cut to run BEFORE ordinary death.
        // Completing the kill through Creature.Kill avoids the 0.1 HP
        // invincibility bug and does not invent a fatal CollisionInstance.
        internal static void Finish(Creature target)
        {
            if(!target || target.isKilled)return;
            try
            {
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
                MethodInfo kill=target.GetType().GetMethod("Kill",flags,null,Type.EmptyTypes,null);
                if(kill==null)
                {
                    Debug.LogWarning("[SHRINE] No zero-argument Creature.Kill API; "+
                        "leaving health at 0.1 to avoid another invalid kill event");
                    return;
                }
                kill.Invoke(target,null);
                Debug.Log("[SHRINE] Strong 50 damage lethal hit finished via native Creature.Kill");
            }
            catch(Exception e)
            { Debug.LogWarning("[SHRINE] Native Strong death failed: "+e.Message); }
        }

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
