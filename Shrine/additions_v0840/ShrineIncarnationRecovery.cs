using System;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Native creature healing, not direct health-field mutation.
    /// Last-damage delay 5 -> 0.5s and 5 -> 20% max health per second.
    /// Calls the game's Creature.Heal entry point, preserving heal events
    /// used by the engine's wound/decal implementation.
    /// </summary>
    internal sealed class ShrineIncarnationRecovery : MonoBehaviour
    {
        private Creature owner;
        private float previous, lastDamage, lastVisual;
        private bool initialized, warnedHeal, warnedFx;
        private bool woundsOutstanding;
        private float nextDecalTick;
        private FieldInfo revealsField;
        private MethodInfo nativeHeal;
        private object[] args;
        private const BindingFlags Flags=BindingFlags.Public|
            BindingFlags.NonPublic|BindingFlags.Instance;
        private static readonly string[] HealEffects={
            "PotionHealth","PotionHealing","PotionHeal","HealthPotion"
        };

        internal void Bind(Creature creature)
        {
            owner=creature;
            initialized=false;
            woundsOutstanding=false;
            revealsField=null;nextDecalTick=0f;
            warnedHeal=false;
            warnedFx=false;
            nativeHeal=null;args=null;
            lastVisual=-100f;
            lastDamage=Time.time;
            enabled=true;
        }

        private void Update()
        {
            if(!ShrineRuntime.IsActive || !owner || owner.isKilled)
            {enabled=false;return;}
            float max=owner.maxHealth;
            float health=owner.currentHealth;
            if(max<=0f)return;
            if(!initialized)
            {
                initialized=true;
                previous=health;
                lastDamage=Time.time;
                woundsOutstanding=health<max-.02f;
                return;
            }
            if(health<previous-.025f)
            {
                lastDamage=Time.time;
                woundsOutstanding=true;
            }
            previous=health;
            AdvanceWoundReveals();
            if(health>=max-.025f ||
                Time.time-lastDamage<ShrineIncarnationProgress.RegenDelay)
                return;
            float amount=max*ShrineIncarnationProgress.HealthPerSecond*
                Mathf.Min(Time.deltaTime,.08f);
            amount=Mathf.Min(amount,max-health);
            if(amount<=0f)return;
            if(HealNative(amount))
            {
                previous=owner.currentHealth;
                // Let the engine's native Heal event update wound reveals.
                // Rate-limit cosmetic activation to prevent Quest VFX spam.
                if(Time.time-lastVisual>.9f)
                {
                    lastVisual=Time.time;
                    TryPotionVisual();
                }
            }
        }

        private void AdvanceWoundReveals()
        {
            if(!woundsOutstanding)return;
            float since=Time.time-lastDamage-
                ShrineIncarnationProgress.RegenDelay;
            if(since<0f)return;
            float duration=ShrineIncarnationProgress.WoundFadeSeconds;
            bool done=since>=duration;
            if(!done && Time.time<nextDecalTick)return;
            nextDecalTick=Time.time+.10f;
            try
            {
                if(revealsField==null)
                    revealsField=owner.GetType().GetField("revealDecals",
                        BindingFlags.Public|BindingFlags.NonPublic|
                        BindingFlags.Instance);
                if(revealsField==null)return;
                System.Collections.IEnumerable list=
                    revealsField.GetValue(owner) as System.Collections.IEnumerable;
                if(list==null)return;
                foreach(object item in list)
                {
                    if(item==null)continue;
                    Type t=item.GetType();
                    // Verified 1.3.2: RevealDecal.UpdateOvertime()
                    // and Reset() take no arguments.
                    MethodInfo method=t.GetMethod(done?"Reset":"UpdateOvertime",
                        BindingFlags.Public|BindingFlags.NonPublic|
                        BindingFlags.Instance,null,Type.EmptyTypes,null);
                    if(method==null)continue;
                    int repeats=done?1:
                        Mathf.Clamp(Mathf.RoundToInt(7.5f/duration),1,5);
                    for(int i=0;i<repeats;i++)
                        method.Invoke(item,null);
                }
                if(done)
                {
                    woundsOutstanding=false;
                    Debug.Log("[SHRINE] Native wound decals cleared after "+
                        duration.ToString("F1")+"s of Incarnation healing");
                }
            }
            catch(Exception e)
            {
                if(!warnedFx)
                {
                    warnedFx=true;
                    Debug.LogWarning("[SHRINE] Native wound reveal update: "+
                        e.GetBaseException().Message);
                }
            }
        }

        private bool HealNative(float amount)
        {
            try
            {
                if(nativeHeal==null)
                {
                    foreach(MethodInfo method in owner.GetType().GetMethods(Flags))
                    {
                        if(method.Name!="Heal")continue;
                        ParameterInfo[] p=method.GetParameters();
                        if(p.Length==0 || p[0].ParameterType!=typeof(float))
                            continue;
                        bool valid=true;
                        object[] selected=new object[p.Length];
                        selected[0]=amount;
                        for(int i=1;i<p.Length;i++)
                        {
                            if(p[i].HasDefaultValue)
                                selected[i]=p[i].DefaultValue;
                            else if(p[i].ParameterType==typeof(bool))
                                selected[i]=false;
                            else if(!p[i].ParameterType.IsValueType)
                                selected[i]=null;
                            else {valid=false;break;}
                        }
                        if(!valid)continue;
                        nativeHeal=method;args=selected;break;
                    }
                    if(nativeHeal==null)
                        throw new MissingMethodException("Creature.Heal(float,...)");
                    Debug.Log("[SHRINE] Incarnation regeneration using native "+
                        nativeHeal.Name+" with "+args.Length+" parameters");
                }
                args[0]=amount;
                nativeHeal.Invoke(owner,args);
                return true;
            }
            catch(Exception e)
            {
                if(!warnedHeal)
                {
                    warnedHeal=true;
                    Debug.LogWarning("[SHRINE] Native regeneration unavailable: "+
                        e.GetBaseException().Message);
                }
                return false;
            }
        }

        private void TryPotionVisual()
        {
            // The exact potion VFX identifier varies between game versions.
            // If no compatible effect exists, healing itself still works;
            // never spawn arbitrary white particles across tattoos.
            try
            {
                EffectData effect=null;
                foreach(string id in HealEffects)
                {
                    try {effect=Catalog.GetData<EffectData>(id);}
                    catch {effect=null;}
                    if(effect!=null)break;
                }
                if(effect==null)
                {
                    if(!warnedFx)
                    {
                        warnedFx=true;
                        Debug.Log("[SHRINE] No stock potion-heal effect ID resolved; "+
                            "Creature.Heal still supplies native healing events");
                    }
                    return;
                }
                MethodInfo candidate=null;
                foreach(MethodInfo method in effect.GetType().GetMethods(
                    BindingFlags.Public|BindingFlags.Instance))
                {
                    if(method.Name!="Spawn")continue;
                    ParameterInfo[] p=method.GetParameters();
                    if(p.Length>=2 &&
                       p[0].ParameterType==typeof(Vector3) &&
                       p[1].ParameterType==typeof(Quaternion))
                    {candidate=method;break;}
                }
                if(candidate==null)return;
                ParameterInfo[] required=candidate.GetParameters();
                object[] parameters=new object[required.Length];
                parameters[0]=owner.transform.position+Vector3.up*.9f;
                parameters[1]=Quaternion.identity;
                for(int i=2;i<parameters.Length;i++)
                {
                    if(required[i].HasDefaultValue)
                        parameters[i]=required[i].DefaultValue;
                    else if(required[i].ParameterType.IsValueType)
                        parameters[i]=Activator.CreateInstance(required[i].ParameterType);
                    else parameters[i]=null;
                }
                object spawned=candidate.Invoke(effect,parameters);
                if(spawned!=null)
                {
                    MethodInfo play=spawned.GetType().GetMethod("Play",
                        BindingFlags.Public|BindingFlags.Instance,null,
                        Type.EmptyTypes,null);
                    if(play!=null)play.Invoke(spawned,null);
                }
            }
            catch(Exception e)
            {
                if(!warnedFx)
                {
                    warnedFx=true;
                    Debug.LogWarning("[SHRINE] Optional healing VFX unavailable: "+
                        e.GetBaseException().Message);
                }
            }
        }

        internal void Disable()
        {
            owner=null;
            enabled=false;
            nativeHeal=null;args=null;initialized=false;
        }
        private void OnDestroy(){Disable();}
    }
}
