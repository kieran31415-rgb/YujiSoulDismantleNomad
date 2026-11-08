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
        private static bool warnedMaxHealth;

        /// <summary>
        /// Strong Dismantle always calculates HALF of the enemy's actual
        /// maximum health, not a flat 50 hit-point subtraction and not half
        /// of the already-depleted health. No default 100 HP assumption.
        /// </summary>
        internal static bool TryHalfMaxDamage(Creature victim,
            out float damage, out float remaining)
        {
            damage = 0f;
            remaining = 0f;
            if (!victim || victim.isKilled) return false;
            try
            {
                const BindingFlags flags=BindingFlags.Public|
                    BindingFlags.NonPublic|BindingFlags.Instance;
                Type type=victim.GetType();
                object current=GetMember(type,victim,"currentHealth",flags);
                object maximum=GetMember(type,victim,"maxHealth",flags);
                if (maximum==null)
                {
                    // Different 1.3.2 game builds expose the original creature
                    // health on CreatureData rather than the live creature.
                    object data=GetMember(type,victim,"data",flags);
                    if(data!=null)
                    {
                        Type dataType=data.GetType();
                        maximum=GetMember(dataType,data,"health",flags);
                        if(maximum==null)
                            maximum=GetMember(dataType,data,"maxHealth",flags);
                    }
                }
                if (current==null || maximum==null)
                    throw new MissingMemberException("Creature currentHealth/maxHealth");
                remaining=Convert.ToSingle(current);
                float max=Convert.ToSingle(maximum);
                if(float.IsNaN(remaining) || float.IsInfinity(remaining) ||
                   float.IsNaN(max) || float.IsInfinity(max) ||
                   remaining<=0f || max<=0f)
                    return false;
                damage=max*0.5f;
                Debug.Log("[SHRINE] Strong Dismantle damage plan: 50% of " +
                    max.ToString("F1") + " maximum HP = " +
                    damage.ToString("F1") + " HP; current " +
                    remaining.ToString("F1") + " HP");
                return true;
            }
            catch(Exception e)
            {
                if(!warnedMaxHealth)
                {
                    warnedMaxHealth=true;
                    Debug.LogWarning("[SHRINE] Strong cannot read health; " +
                        "refusing to guess maximum HP: " + e.Message);
                }
                return false;
            }
        }

        private static object GetMember(Type type,object instance,string name,
            BindingFlags flags)
        {
            for(Type t=type;t!=null;t=t.BaseType)
            {
                FieldInfo field=t.GetField(name,flags);
                if(field!=null) return field.GetValue(instance);
                PropertyInfo property=t.GetProperty(name,flags);
                if(property!=null && property.GetIndexParameters().Length==0)
                    return property.GetValue(instance,null);
            }
            return null;
        }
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

        // The Quest log explicitly identifies Creature.Kill(CollisionInstance),
        // NOT a no-argument Kill().  Build a genuine attributed collision
        // from the player's PALM collider, rather than the v0.8.31
        // unattributed synthetic sword hit which broke onCreatureKill.
        private static bool Assign(object instance,string member,object value)
        {
            if(instance==null||value==null)return false;
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            Type t=instance.GetType();
            while(t!=null)
            {
                FieldInfo f=t.GetField(member,flags);
                if(f!=null && f.FieldType.IsAssignableFrom(value.GetType()))
                {
                    f.SetValue(instance,value);
                    return true;
                }
                PropertyInfo p=t.GetProperty(member,flags);
                if(p!=null && p.CanWrite && p.PropertyType.IsAssignableFrom(value.GetType()))
                {
                    p.SetValue(instance,value,null);
                    return true;
                }
                t=t.BaseType;
            }
            return false;
        }

        internal static void Finish(Creature target, Collider targetCollider,
            RagdollPart targetPart)
        {
            if(!target||target.isKilled)return;
            try
            {
                Creature player=Player.local==null?null:Player.local.creature;
                if(!player) return;
                Collider source=null;
                if(player.handRight && player.handRight.palmCollider)
                    source=player.handRight.palmCollider;
                else if(player.handLeft && player.handLeft.palmCollider)
                    source=player.handLeft.palmCollider;
                ColliderGroup group=source
                    ? source.GetComponentInParent<ColliderGroup>() : null;
                if(!source || !group)
                {
                    Debug.LogWarning("[SHRINE] Strong kill: player palm collision "+
                        "context unavailable; avoiding unattributed death");
                    return;
                }
                DamageStruct damage=new DamageStruct(DamageType.Slash,.01f)
                {
                    hitRagdollPart=targetPart,
                    pushLevel=0
                };
                CollisionInstance context=new CollisionInstance(damage);
                bool attribution=Assign(context,"sourceCollider",source);
                attribution=Assign(context,"sourceColliderGroup",group) || attribution;
                Assign(context,"sourceCreature",player);
                Assign(context,"sourcePlayer",Player.local);
                Assign(context,"targetCollider",targetCollider);
                if(targetCollider)
                    Assign(context,"targetColliderGroup",
                        targetCollider.GetComponentInParent<ColliderGroup>());
                if(!attribution)
                {
                    Debug.LogWarning("[SHRINE] Strong kill: no source attribution fields; "+
                        "keeping safeguard until Quest confirms API");
                    return;
                }
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
                MethodInfo kill=target.GetType().GetMethod("Kill",flags,null,
                    new Type[]{typeof(CollisionInstance)},null);
                if(kill==null)
                {
                    Debug.LogWarning("[SHRINE] Strong kill: Creature.Kill(CollisionInstance) unavailable");
                    return;
                }
                kill.Invoke(target,new object[]{context});
                Debug.Log("[SHRINE] Strong Dismantle lethal 50 HP hit finished "+
                    "using player-attributed Creature.Kill(CollisionInstance)");
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] Native Strong death failed: "+e);
            }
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
