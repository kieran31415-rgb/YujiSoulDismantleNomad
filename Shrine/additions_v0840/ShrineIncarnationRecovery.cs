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
                return;
            }
            if(health<previous-.025f)
                lastDamage=Time.time;
            previous=health;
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
