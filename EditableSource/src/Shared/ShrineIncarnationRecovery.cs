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
        private float woundRemaining = 1f;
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
            woundsOutstanding=false;woundRemaining=1f;
            revealsField=null;nextDecalTick=0f;
            warnedHeal=false;
            warnedFx=false;
            nativeHeal=null;args=null;
            lastVisual=-100f;
            lastDamage=ShrineNomad.ShrineFocusTime.Now;
            enabled=true;
        }

        private void Update()
        {
            // Idle (never permanently off): a frame where the runtime is momentarily inactive used to
            // switch the component off for good, so wounds never faded again.
            if(!owner)return;
            if(!ShrineRuntime.IsActive || owner.isKilled)return;
            float max=owner.maxHealth;
            float health=owner.currentHealth;
            if(max<=0f)return;
            if(!initialized)
            {
                initialized=true;
                previous=health;
                lastDamage=ShrineNomad.ShrineFocusTime.Now;
                woundsOutstanding=health<max-.02f;
                return;
            }
            if(health<previous-.025f)
            {
                lastDamage=ShrineNomad.ShrineFocusTime.Now;
                woundsOutstanding=true;
                woundRemaining=1f;lastBlit=-1f;
            }
            previous=health;
            AdvanceWoundReveals();
            if(health>=max-.025f ||
                ShrineNomad.ShrineFocusTime.Now-lastDamage<ShrineIncarnationProgress.RegenDelay)
                return;
            float amount=max*ShrineIncarnationProgress.HealthPerSecond*
                Mathf.Min(ShrineNomad.ShrineFocusTime.Delta,.08f);
            amount=Mathf.Min(amount,max-health);
            if(amount<=0f)return;
            if(HealNative(amount))
            {
                previous=owner.currentHealth;
                // Let the engine's native Heal event update wound reveals.
                // Rate-limit cosmetic activation to prevent Quest VFX spam.
                if(ShrineNomad.ShrineFocusTime.Now-lastVisual>.9f)
                {
                    lastVisual=ShrineNomad.ShrineFocusTime.Now;
                    TryPotionVisual();
                }
            }
        }

        // The game's own potion-heal fade (LiquidHealth): RevealMaskProjection.BlitColor(controllers,
        // amount, ReverseSubtract) a little every 0.1s, so the wounds fade out gradually exactly as with a
        // health potion, then a final Reset. (R15-R21 raised the body masks to 512px: the native wounds
        // then drew as big smeared blotches and the native fade broke. Masks stay at the game's own size.)
        private float lastBlit=-1f;
        private bool warnedBlit;
        private void FadeStep(System.Collections.Generic.IEnumerable<RevealDecal> decals,float amount)
        {
            if(amount<=0f)return;
            foreach(RevealDecal d in decals)
            {
                if(!d)continue;
                try
                {
                    // Skin AND clothing: blood on an outfit never faded before, so the body healed in
                    // patches. The game's own potion fade clears an outfit through its red channel only
                    // (LiquidHealth does the same), which is what washes the blood out of cloth.
                    if(d.type==RevealDecal.Type.Outfit)
                        d.Blit(new Vector4(amount,0f,0f,0f),UnityEngine.Rendering.BlendOp.ReverseSubtract);
                    else
                        d.Blit(amount);
                }
                catch(Exception e){if(!warnedBlit){warnedBlit=true;Debug.LogWarning("[SHRINE] Wound fade: "+e.GetBaseException().Message);}}
            }
        }

        /// <summary>Lists every reveal surface on this body the first time a set of wounds heals, so a log
        /// shows exactly which parts are being cleared and which are missing.</summary>
        private static bool loggedDecals;
        private void LogDecals(System.Collections.Generic.IEnumerable<RevealDecal> decals)
        {
            if(loggedDecals)return;
            loggedDecals=true;
            var text=new System.Text.StringBuilder("[SHRINE] Healing reveal surfaces:");
            foreach(RevealDecal d in decals)
            {
                if(!d)continue;
                string controller="-";
                try
                {
                    FieldInfo cf=typeof(RevealDecal).GetField("revealMaterialController",Flags);
                    object c=cf!=null?cf.GetValue(d):null;
                    controller=(c is UnityEngine.Object o && o)?"ok":c!=null?"ok":"none";
                }
                catch(Exception){}
                text.Append(' ').Append(d.name).Append('[').Append(d.type).Append(d.enabled?"":",disabled")
                    .Append(",ctrl=").Append(controller).Append(',').Append((int)d.maskWidth).Append(']');
                if(text.Length>900)break;
            }
            Debug.Log(text.ToString());
        }

        private void AdvanceWoundReveals()
        {
            if(!woundsOutstanding)return;
            float since=ShrineNomad.ShrineFocusTime.Now-lastDamage-
                ShrineIncarnationProgress.RegenDelay;
            if(since<0f)return;
            float duration=ShrineIncarnationProgress.WoundFadeSeconds;
            bool done=since>=duration;
            if(!done && ShrineNomad.ShrineFocusTime.Now<nextDecalTick)return;
            nextDecalTick=ShrineNomad.ShrineFocusTime.Now+.10f;
            try
            {
                // The creature's registered decals plus any on its renderers (a possessed vessel's list
                // can be stale after the body swap).
                var list=new System.Collections.Generic.HashSet<RevealDecal>();
                if(owner.revealDecals!=null)foreach(RevealDecal d in owner.revealDecals)if(d)list.Add(d);
                foreach(RevealDecal d in owner.GetComponentsInChildren<RevealDecal>(true))if(d)list.Add(d);
                LogDecals(list);
                foreach(object item in list)
                {
                    RevealDecal decal=item as RevealDecal;
                    if(!decal)continue;
                    // Faded gradually below (the game's potion method), wiped clean at the end. Clothing is
                    // wiped too: blood used to stay on whatever the body was wearing.
                    if(done)decal.Reset();
                }
                // Gradual fade like a health potion: subtract this tick's share of the full mask.
                float now=ShrineNomad.ShrineFocusTime.Now;
                if(!done)
                {
                    float step=lastBlit<0f?.1f:Mathf.Clamp(now-lastBlit,0f,.5f);
                    FadeStep(list,step/Mathf.Max(.2f,duration)*1.1f);
                }
                lastBlit=now;
                woundRemaining=Mathf.Clamp01(1f-since/Mathf.Max(.01f,duration));
                if(done)
                {
                    woundsOutstanding=false;lastBlit=-1f;
                    Debug.Log("[SHRINE] Native wound decals faded out over "+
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
