using System;
using System.Collections;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// A SpellContent is not a SkillContent in 1.3.2 (verified on Quest).
    /// Do not call Creature.TryAddSkill("ShrineFurnace"). Instead request a
    /// spell grant, or add a SpellContent to the player's actual inventory
    /// container via the installed game's API.
    /// </summary>
    internal static class ShrineFurnaceGrant
    {
        private static Creature last;
        private static float nextAt;
        private static bool once;
        private const BindingFlags Flags=BindingFlags.Instance|
            BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;

        internal static void Ensure(Creature creature)
        {
            if(!creature)return;
            if(last!=creature){last=creature;once=false;nextAt=0f;}
            if(once || Time.unscaledTime<nextAt)return;
            nextAt=Time.unscaledTime+3.5f;
            try
            {
                // Prefer a genuine Creature spell grant in the 1.3.2
                // runtime if one exists, instead of assuming a PC-only API.
                foreach(MethodInfo method in creature.GetType().GetMethods(Flags))
                {
                    if(method.Name!="TryAddSpell" &&
                       method.Name!="AddSpell")continue;
                    ParameterInfo[] args=method.GetParameters();
                    if(args.Length!=1 || args[0].ParameterType!=typeof(string))
                        continue;
                    object result=method.Invoke(creature,
                        new object[]{"ShrineFurnace"});
                    if(!(result is bool) || (bool)result)
                    {
                        once=true;
                        Debug.Log("[SHRINE] Furnace unlocked through native Creature."+method.Name);
                        return;
                    }
                }

                // CharacterData owns the player's persistent spell container
                // on supported engine builds.
                object charData=StaticMember(typeof(Player),"characterData");
                if(charData!=null && AddToContainer(charData))
                {once=true;return;}
                // Some builds put a live inventory on Creature instead.
                object live=Member(creature,"container");
                if(live!=null && AddToContainer(live))
                {once=true;return;}
                if(nextAt<Time.unscaledTime+4f)
                    nextAt=Time.unscaledTime+8f;
                Debug.LogWarning("[SHRINE] Furnace present in catalog but not "+
                    "yet in spell wheel. PlayerDefault inventory adapter unavailable.");
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] Furnace grant retry: "+e.Message);
            }
        }

        internal static void Clear(Creature creature)
        {
            if(last==creature)nextAt=Time.unscaledTime+2.0f;
            // No destructive removal of inventory entries: this could
            // remove a saved spell from the player's permanent spell wheel.
            // The Furnace ability itself checks ShrineRuntime.CanWeak.
        }

        private static object StaticMember(Type t,string name)
        {
            for(;t!=null;t=t.BaseType)
            {
                PropertyInfo p=t.GetProperty(name,Flags);
                if(p!=null && p.GetIndexParameters().Length==0)
                    return p.GetValue(null,null);
                FieldInfo f=t.GetField(name,Flags);
                if(f!=null)return f.GetValue(null);
            }
            return null;
        }

        private static object Member(object obj,string name)
        {
            if(obj==null)return null;
            for(Type t=obj.GetType();t!=null;t=t.BaseType)
            {
                PropertyInfo p=t.GetProperty(name,Flags);
                if(p!=null && p.GetIndexParameters().Length==0)
                    return p.GetValue(obj,null);
                FieldInfo f=t.GetField(name,Flags);
                if(f!=null)return f.GetValue(obj);
            }
            return null;
        }

        private static bool Assign(object obj,string name,object value)
        {
            if(obj==null || value==null)return false;
            for(Type t=obj.GetType();t!=null;t=t.BaseType)
            {
                PropertyInfo p=t.GetProperty(name,Flags);
                if(p!=null && p.CanWrite && p.PropertyType.IsAssignableFrom(value.GetType()))
                {p.SetValue(obj,value,null);return true;}
                FieldInfo f=t.GetField(name,Flags);
                if(f!=null && f.FieldType.IsAssignableFrom(value.GetType()))
                {f.SetValue(obj,value);return true;}
            }
            return false;
        }

        private static object NewSpellContent()
        {
            Type type=typeof(Creature).Assembly.GetType("ThunderRoad.SpellContent");
            if(type==null)return null;
            foreach(ConstructorInfo ctor in type.GetConstructors(Flags))
            {
                ParameterInfo[] pars=ctor.GetParameters();
                try
                {
                    object result=null;
                    if(pars.Length==0)
                        result=ctor.Invoke(new object[0]);
                    else if(pars.Length==1 && pars[0].ParameterType==typeof(string))
                        result=ctor.Invoke(new object[]{"ShrineFurnace"});
                    if(result==null)continue;
                    Assign(result,"referenceID","ShrineFurnace");
                    return result;
                }
                catch { }
            }
            return null;
        }

        private static bool AddToContainer(object inventory)
        {
            if(inventory==null)return false;
            object content=NewSpellContent();
            if(content==null)return false;
            MethodInfo[] methods=inventory.GetType().GetMethods(Flags);
            foreach(MethodInfo method in methods)
            {
                if(method.Name!="AddToContainer" &&
                   method.Name!="AddContent")continue;
                ParameterInfo[] pars=method.GetParameters();
                try
                {
                    if(pars.Length==2 &&
                       pars[0].ParameterType==typeof(string) &&
                       pars[1].ParameterType.IsInstanceOfType(content))
                    {
                        method.Invoke(inventory,new object[]{
                            "PlayerDefault",content});
                        Debug.Log("[SHRINE] Furnace SpellContent added to PlayerDefault inventory");
                        return true;
                    }
                    if(pars.Length==1 &&
                       pars[0].ParameterType.IsInstanceOfType(content))
                    {
                        method.Invoke(inventory,new object[]{content});
                        Debug.Log("[SHRINE] Furnace SpellContent added to live inventory");
                        return true;
                    }
                }
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE] Furnace container grant: "+
                        e.GetBaseException().Message);
                }
            }
            return false;
        }
    }
}
