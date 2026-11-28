using System;
using System.Collections;
using System.Reflection;
using ThunderRoad;
using ThunderRoad.Skill.Spell;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Adjust only the player's native Fire skills during Incarnation. Preserve
    /// native Heatwave and clone only the remote-detonation effect data.
    /// All catalog fields return to their original values on unload.
    /// </summary>
    internal static class ShrineNativeFireTuning
    {
        private static readonly BindingFlags Flags=BindingFlags.Instance|
            BindingFlags.Public|BindingFlags.NonPublic;
        private static readonly MethodInfo ShallowClone=typeof(object).GetMethod(
            "MemberwiseClone",Flags);
        private static SkillHeatwave heatwave;
        private static SkillRemoteDetonation detonation;
        private static EffectData originalHeatwave,originalExplosion;
        private static EffectData heatwaveTriple,explosionLarge;
        private static float originalHeatwaveRadius,originalDetonationRadius;
        private static bool ready,reported;
        private static float retryAt;

        private static EffectData ScaledCopy(EffectData source,float multiplier,string name)
        {
            if(source==null || ShallowClone==null)return null;
            EffectData copy=ShallowClone.Invoke(source,null) as EffectData;
            if(copy==null || ReferenceEquals(copy,source))return null;
            copy.id=name;
            FieldInfo listField=typeof(EffectData).GetField("modules",Flags);
            if(listField==null)return null;
            IList src=listField.GetValue(source) as IList;
            if(src==null)return null;
            IList dest=Activator.CreateInstance(src.GetType()) as IList;
            if(dest==null)return null;
            FieldInfo owner=typeof(EffectModule).GetField("rootData",Flags);
            foreach(object module in src)
            {
                if(module==null)continue;
                object clone=ShallowClone.Invoke(module,null);
                FieldInfo scale=clone.GetType().GetField("localScale",Flags);
                if(scale!=null && scale.FieldType==typeof(Vector3))
                {
                    Vector3 value=(Vector3)scale.GetValue(clone);
                    if(value.sqrMagnitude>.00001f)scale.SetValue(clone,value*multiplier);
                }
                FieldInfo size=clone.GetType().GetField("size",Flags);
                if(size!=null)
                {
                    if(size.FieldType==typeof(float))
                        size.SetValue(clone,(float)size.GetValue(clone)*multiplier);
                    else if(size.FieldType==typeof(Vector3))
                        size.SetValue(clone,(Vector3)size.GetValue(clone)*multiplier);
                    else if(size.FieldType==typeof(Vector2))
                        size.SetValue(clone,(Vector2)size.GetValue(clone)*multiplier);
                }
                if(owner!=null)owner.SetValue(clone,copy);
                dest.Add(clone);
            }
            listField.SetValue(copy,dest);
            return copy;
        }

        internal static void Apply()
        {
            if(!ShrineRuntime.IsActive){Restore();return;}
            if(!ready)
            {
                if(Time.unscaledTime<retryAt)return;
                retryAt=Time.unscaledTime+3f;
                try
                {
                    foreach(SkillData skill in Catalog.GetDataList<SkillData>())
                    {
                        if(heatwave==null)heatwave=skill as SkillHeatwave;
                        if(detonation==null)detonation=skill as SkillRemoteDetonation;
                    }
                    if(heatwave==null || detonation==null ||
                       detonation.explosionEffectData==null)return;
                    originalHeatwave=heatwave.effectData;
                    originalExplosion=detonation.explosionEffectData;
                    originalHeatwaveRadius=heatwave.radius;
                    originalDetonationRadius=detonation.radius;
                    heatwaveTriple=originalHeatwave;
                    explosionLarge=ScaledCopy(originalExplosion,
                        2.5f,"SHRINE_RemoteDetonation_2_5x");
                    if(heatwaveTriple==null || explosionLarge==null)return;
                    ready=true;
                    Debug.Log("[SHRINE] Native Heatwave preserved; remote detonation radius/visual 2.5x");
                }
                catch(Exception exception)
                {
                    if(!reported)
                    { reported=true;Debug.LogWarning("[SHRINE] Native Fire tuning unavailable: "+exception.GetBaseException().Message); }
                    return;
                }
            }
            // Native skills may refresh their original EffectData after a
            // level load; keep pointing them at the isolated visual copies.
            if(heatwave!=null)
            {
                heatwave.effectData=heatwaveTriple;
                heatwave.radius=originalHeatwaveRadius;
            }
            if(detonation!=null)
            {
                detonation.explosionEffectData=explosionLarge;
                detonation.radius=originalDetonationRadius*2.5f;
            }
        }

        // Sample hand extension at VR frame rate, independently of the
        // quarter-second catalog skill scaling refresh.
        internal static void Tick(Creature owner)
        {
            ShrineHeatwaveHold.Reset();
        }

        internal static void Restore()
        {
            ShrineHeatwaveHold.Reset();
            if(!ready)return;
            if(heatwave!=null)
            { heatwave.effectData=originalHeatwave;heatwave.radius=originalHeatwaveRadius; }
            if(detonation!=null)
            { detonation.explosionEffectData=originalExplosion;detonation.radius=originalDetonationRadius; }
            ready=false;heatwave=null;detonation=null;
            originalHeatwave=null;originalExplosion=null;
            heatwaveTriple=null;explosionLarge=null;retryAt=0f;
        }
    }
}
