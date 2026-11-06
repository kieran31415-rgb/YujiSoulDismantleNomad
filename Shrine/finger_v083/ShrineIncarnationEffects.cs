using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    // Finger-based buffs are intentionally isolated from Cleave, Dismantle
    // and Zandatsu. All modified values are restored on deactivation.
    public sealed class ShrineIncarnationEffects : ThunderScript
    {
        private Creature attached;
        private readonly ShrineMarkings markings = new ShrineMarkings();
        private readonly Dictionary<Rigidbody,float> grabbedMass = new Dictionary<Rigidbody,float>();
        private readonly Dictionary<string,ScaledValue> scalarBuffs = new Dictionary<string,ScaledValue>();
        private float nextScan, nextHeal;
        private bool warnedHealth, warnedSpeed, warnedStrike;
        private sealed class ScaledValue {
            internal object owner;
            internal MemberInfo member;
            internal float original;
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            Creature current = Player.local == null ? null : Player.local.creature;
            if (current != attached) {
                Undo();
                attached=current;
                nextScan=nextHeal=0f;
            }
            bool active = attached && ShrineRuntime.IsActive && ShrineRuntime.FingerCount > 0;
            if (!active) { Undo(); return; }
            markings.Apply(attached);
            if (Time.unscaledTime >= nextScan) {
                nextScan=Time.unscaledTime+0.25f;
                ApplyMovement();
                ApplyStrike();
                ApplyLifting();
            }
            if (Time.unscaledTime >= nextHeal) {
                nextHeal=Time.unscaledTime+0.06f;
                HealWounds();
            }
        }

        private void ApplyMovement()
        {
            object player=Player.local;
            object locomotion=Read(player,"locomotion") ?? Read(attached,"locomotion");
            // Change only live per-character locomotion state, never shared
            // CreatureData prototypes (which could change NPC/player defaults).
            bool ok=ApplyScalar("speed",locomotion,
                new[]{"locomotionSpeedMultiplier","speedMultiplier","moveSpeedMultiplier",
                      "runSpeedMultiplier","locomotionSpeedMult"},
                ShrineRuntime.MovementMultiplier);
            if (!ok && !warnedSpeed) {
                warnedSpeed=true;
                Debug.LogWarning("[SHRINE FINGERS] Quest locomotion multiplier member not found; speed buff requires binding to runtime API");
            }
        }

        private void ApplyStrike()
        {
            object player=Player.local;
            object left=Read(player,"handLeft");
            object right=Read(player,"handRight");
            bool a=ApplyScalar("strike-left",left,
                new[]{"punchDamageMultiplier","damageMultiplier","strikeDamageMultiplier",
                    "collisionDamageMultiplier"},ShrineRuntime.StrikingMultiplier);
            bool b=ApplyScalar("strike-right",right,
                new[]{"punchDamageMultiplier","damageMultiplier","strikeDamageMultiplier",
                    "collisionDamageMultiplier"},ShrineRuntime.StrikingMultiplier);
            if (!a && !b && !warnedStrike) {
                warnedStrike=true;
                Debug.LogWarning("[SHRINE FINGERS] Quest hand strike multiplier member not found; cannot yet confirm punch buff");
            }
        }

        private void ApplyLifting()
        {
            // The physical weight of *currently held* rigidbodies is reduced.
            // Restoring on release avoids permanently changing world items.
            var held=new HashSet<Rigidbody>();
            object player=Player.local;
            for(int i=0;i<2;i++) {
                object playerHand=Read(player,i==0?"handLeft":"handRight");
                object ragdollHand=Read(playerHand,"ragdollHand") ?? playerHand;
                object handle=Read(ragdollHand,"grabbedHandle");
                Component component=handle as Component;
                if (!component) continue;
                Rigidbody body=component.GetComponentInParent<Rigidbody>();
                if (!body) continue;
                held.Add(body);
                float baseMass;
                if (!grabbedMass.TryGetValue(body,out baseMass)) {
                    baseMass=body.mass;
                    grabbedMass[body]=baseMass;
                }
                body.mass=Mathf.Max(0.004f,baseMass/ShrineRuntime.LiftingMultiplier);
            }
            var expired=new List<Rigidbody>();
            foreach(var pair in grabbedMass) {
                if (!pair.Key || !held.Contains(pair.Key)) {
                    if(pair.Key) pair.Key.mass=pair.Value;
                    expired.Add(pair.Key);
                }
            }
            foreach(var body in expired) grabbedMass.Remove(body);
        }

        private void HealWounds()
        {
            // Regenerate health only while below maximum. Using Creature.Heal
            // where available avoids overriding the game's health bookkeeping.
            object h=Read(attached,"currentHealth");
            object m=Read(attached,"maxHealth");
            if (!(h is float) || !(m is float)) {
                if(!warnedHealth) {
                    warnedHealth=true;
                    Debug.LogWarning("[SHRINE FINGERS] Creature health members unavailable; regen not bound");
                }
                return;
            }
            float health=(float)h,max=(float)m;
            if (health>=max || max<=0f) return;
            float amount=Mathf.Min(max-health,max/Mathf.Max(1.5f,ShrineRuntime.RegenerationSeconds)*0.06f);
            const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
            MethodInfo heal=attached.GetType().GetMethod("Heal",flags,null,new[]{typeof(float)},null);
            if (heal!=null) {
                try { heal.Invoke(attached,new object[]{amount}); }
                catch(Exception e) { if(!warnedHealth) { warnedHealth=true;Debug.LogWarning("[SHRINE FINGERS] Heal invocation: "+e.Message); } }
            } else if(!warnedHealth) {
                warnedHealth=true;
                Debug.LogWarning("[SHRINE FINGERS] Creature.Heal(float) missing; regeneration not bound");
            }
        }

        private bool ApplyScalar(string key,object owner,string[] names,float multiplier)
        {
            if(owner==null)return false;
            ScaledValue stored;
            if(scalarBuffs.TryGetValue(key,out stored) && !ReferenceEquals(stored.owner,owner)) {
                Restore(stored); scalarBuffs.Remove(key); stored=null;
            }
            if (stored==null) {
                foreach(string name in names) {
                    MemberInfo member=FindFloatMember(owner,name);
                    if(member==null)continue;
                    object raw=Get(owner,member);
                    if(!(raw is float))continue;
                    stored=new ScaledValue{owner=owner,member=member,original=(float)raw};
                    scalarBuffs[key]=stored;break;
                }
            }
            if(stored==null)return false;
            return Set(stored.owner,stored.member,stored.original*multiplier);
        }

        private static MemberInfo FindFloatMember(object owner,string name)
        {
            if(owner==null)return null;
            const BindingFlags f=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            for(Type t=owner.GetType();t!=null;t=t.BaseType) {
                var field=t.GetField(name,f);
                if(field!=null&&field.FieldType==typeof(float)&&!field.IsInitOnly)return field;
                var prop=t.GetProperty(name,f);
                if(prop!=null&&prop.PropertyType==typeof(float)&&prop.CanRead&&prop.CanWrite
                    && prop.GetIndexParameters().Length==0)return prop;
            }
            return null;
        }
        private static object Read(object owner,string name)
        {
            if(owner==null)return null;
            const BindingFlags f=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            for(Type t=owner.GetType();t!=null;t=t.BaseType) {
                try {
                    var field=t.GetField(name,f);if(field!=null)return field.GetValue(owner);
                    var prop=t.GetProperty(name,f);
                    if(prop!=null&&prop.GetIndexParameters().Length==0)return prop.GetValue(owner,null);
                } catch {}
            }
            return null;
        }
        private static object Get(object owner,MemberInfo member)
        {
            try {
                if(member is FieldInfo)return ((FieldInfo)member).GetValue(owner);
                return ((PropertyInfo)member).GetValue(owner,null);
            }catch{return null;}
        }
        private static bool Set(object owner,MemberInfo member,float value)
        {
            try {
                if(member is FieldInfo)((FieldInfo)member).SetValue(owner,value);
                else ((PropertyInfo)member).SetValue(owner,value,null);
                return true;
            }catch{return false;}
        }
        private static void Restore(ScaledValue value)
        {
            if(value!=null)Set(value.owner,value.member,value.original);
        }
        private void Undo()
        {
            markings.Reset();
            foreach(var pair in grabbedMass)if(pair.Key)pair.Key.mass=pair.Value;
            grabbedMass.Clear();
            foreach(var pair in scalarBuffs)Restore(pair.Value);
            scalarBuffs.Clear();
        }
        public override void ScriptUnload()
        {
            Undo(); attached=null; base.ScriptUnload();
        }
    }
}
