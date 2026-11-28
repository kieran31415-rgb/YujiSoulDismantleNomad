using System;
using System.Collections;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// A SpellContent is not a SkillContent in 1.3.2 (verified on Quest).
    /// Do not call Creature.TryAddSkill("ShrineTechniqueRestoration"). Instead request a
    /// spell grant, or add a SpellContent to the player's actual inventory
    /// container via the installed game's API.
    /// </summary>
    internal static class ShrineTechniqueRestorationGrant
    {
        private static Creature last;
        private static float nextAt;
        private static bool once;
        private static bool inventoryGranted;
        private static bool liveGranted;
        private static float nextClearAt;
        private static bool removalWarning;
        private static bool inWheel, wheelApiLogged;
        private const BindingFlags Flags=BindingFlags.Instance|
            BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;

        internal static void Ensure(Creature creature)
        {
            if(!creature)return;
            // TechniqueRestoration is NOT a default spell. The live container owns the
            // wheel entry while Incarnation is active.
            if(last!=creature)
            {
                last=creature;
                once=false;
                inventoryGranted=false;
                liveGranted=false;
                inWheel=false;
                nextClearAt=0f;
                nextAt=0f;
            }
            if(once && inWheel)return;
            if(Time.unscaledTime<nextAt)return;
            nextAt=Time.unscaledTime+2.0f;
            try
            {
                // Prefer a genuine Creature spell grant in the 1.3.2
                // runtime if one exists, instead of assuming a PC-only API.
                if(!inventoryGranted)
                foreach(MethodInfo method in creature.GetType().GetMethods(Flags))
                {
                    if(method.Name!="TryAddSpell" &&
                       method.Name!="AddSpell")continue;
                    ParameterInfo[] args=method.GetParameters();
                    if(args.Length!=1 || args[0].ParameterType!=typeof(string))
                        continue;
                    object result=method.Invoke(creature,
                        new object[]{"ShrineTechniqueRestoration"});
                    if(!(result is bool) || (bool)result)
                    {
                        inventoryGranted=true;
                        Debug.Log("[SHRINE] TechniqueRestoration granted through Creature."+method.Name);
                        break;
                    }
                }

                // CharacterData owns the player's persistent spell container
                // on supported engine builds.
                object charData=StaticMember(typeof(Player),"characterData");
                if(!inventoryGranted && charData!=null && AddToContainer(charData))
                    inventoryGranted=true;
                // Some builds put a live inventory on Creature instead.
                // Saving PlayerDefault is not the live inventory. The old
                // short circuit skipped notifying Mana's live container.
                object live=Member(creature,"container");
                if(!liveGranted && live!=null)
                    liveGranted=ContainsTechniqueRestoration(live) || AddToContainer(live);
                if(live==null && !wheelApiLogged)
                {
                    wheelApiLogged=true;
                    Debug.LogWarning("[SHRINE] TechniqueRestoration has no creature.container; " +
                        "cannot use native live spell inventory");
                }
                if(liveGranted)inventoryGranted=true;
                // Mana's list alone does not create native wheel orbs. Only
                // consider the grant complete once the LIVE Container has
                // a SpellContent (not merely PlayerDefault saved content).
                // Only mark the wheel ready when the live operation actually
                // succeeded. A false return must be retried next reconcile.
                if(liveGranted && RefreshWheel(creature,true))
                {
                    once=true;
                    return;
                }
                once=false;
                if(nextAt<Time.unscaledTime+4f)
                    nextAt=Time.unscaledTime+8f;
                Debug.LogWarning("[SHRINE] TechniqueRestoration present in catalog but not "+
                    "yet in spell wheel. PlayerDefault inventory adapter unavailable.");
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] TechniqueRestoration grant retry: "+e.Message);
            }
        }

        internal static void Clear(Creature creature)
        {
            if(!creature)return;
            // Never toggle isDefaultSkill on a running wheel. Default stays
            // false in the release JSON to avoid a pre-Fallen ghost slot.
            if(Time.unscaledTime<nextClearAt)return;
            nextClearAt=Time.unscaledTime+2f;
            // Even a legacy invisible wheel entry may need removal.
            // A previous failed call is not proof that the entry is absent.
            object mana=Member(creature,"mana");
            object liveContainer=Member(creature,"container");
            bool hadLive=liveContainer!=null && ContainsTechniqueRestoration(liveContainer);
            bool hadMana=mana!=null && ManaHasTechniqueRestoration(mana);
            if(!hadLive && !hadMana && !inventoryGranted && !liveGranted && !once)
                return; // No change: don't log a futile removal each 2s.
            if(hadMana) RefreshWheel(creature,false);
            // The older 'default skill' incorrectly left an empty TechniqueRestoration
            // slot on the wheel while Fallen was off. Remove that one spell,
            // never clear the player's whole spell inventory.
            bool removed=false;
            try
            {
                foreach(MethodInfo method in creature.GetType().GetMethods(Flags))
                {
                    if(method.Name!="TryRemoveSpell" &&
                       method.Name!="RemoveSpell")continue;
                    ParameterInfo[] args=method.GetParameters();
                    if(args.Length!=1 || args[0].ParameterType!=typeof(string))
                        continue;
                    object result=method.Invoke(creature,
                        new object[]{"ShrineTechniqueRestoration"});
                    removed=!(result is bool) || (bool)result;
                    if(removed)break;
                }
                object save=StaticMember(typeof(Player),"characterData");
                if(save!=null)removed=RemoveSpellFromContainer(save) || removed;
                object live=Member(creature,"container");
                if(live!=null)removed=RemoveLiveSpellContent(live) ||
                    RemoveSpellFromContainer(live) || removed;
                if(removed)
                {
                    once=false;
                    inventoryGranted=false;
                    liveGranted=false;
                    Debug.Log("[SHRINE] TechniqueRestoration hidden outside Incarnation; "+
                        "removed only ShrineTechniqueRestoration from player inventory");
                }
                else if(!removalWarning)
                {
                    removalWarning=true;
                    Debug.LogWarning("[SHRINE] TechniqueRestoration spell removal API "+
                        "unresolved; the legacy saved slot may persist");
                }
            }
            catch(Exception e)
            {
                if(!removalWarning)
                {
                    removalWarning=true;
                    Debug.LogWarning("[SHRINE] TechniqueRestoration inventory hide: "+
                        e.GetBaseException().Message);
                }
            }
        }


        /// <summary>v0.8.45: the saved container alone never updates the
        /// already-built wheel, so TechniqueRestoration stayed invisible after Fallen.
        /// Add/remove the spell on the live Mana as well.</summary>
        private static bool RefreshWheel(Creature creature,bool add)
        {
            try
            {
                object mana=Member(creature,"mana");
                if(mana==null)
                {
                    Debug.LogWarning("[SHRINE] TechniqueRestoration wheel: creature.mana not found");
                    return false;
                }
                SpellData data=Catalog.GetData<SpellData>("ShrineTechniqueRestoration");
                if(data==null)
                {
                    Debug.LogWarning("[SHRINE] TechniqueRestoration wheel: SpellData ShrineTechniqueRestoration not in catalog");
                    return false;
                }
                string wanted=add?"AddSpell":"RemoveSpell";
                foreach(MethodInfo method in mana.GetType().GetMethods(Flags))
                {
                    if(method.Name!=wanted)continue;
                    ParameterInfo[] pars=method.GetParameters();
                    if(pars.Length<1)continue;
                    object[] values=new object[pars.Length];
                    bool valid=true;
                    for(int i=0;i<pars.Length;i++)
                    {
                        Type type=pars[i].ParameterType;
                        if(i==0)
                        {
                            if(type.IsInstanceOfType(data))values[i]=data;
                            else if(type==typeof(string))values[i]="ShrineTechniqueRestoration";
                            else {valid=false;break;}
                        }
                        else if(pars[i].HasDefaultValue)values[i]=pars[i].DefaultValue;
                        else if(type==typeof(bool))values[i]=true;
                        else {valid=false;break;}
                    }
                    if(!valid)continue;
                    object result=method.Invoke(mana,values);
                    // A boolean false is not success. Do not poison the
                    // once/inWheel latches or hide the next retry.
                    bool succeeded=!(result is bool) || (bool)result;
                    if(!succeeded)
                    {
                        Debug.LogWarning("[SHRINE] TechniqueRestoration Mana."+wanted+
                            " returned false; retrying on next reconcile");
                        continue;
                    }
                    bool present=ManaHasTechniqueRestoration(mana);
                    inWheel=add && present;
                    Debug.Log("[SHRINE] TechniqueRestoration Mana."+wanted+
                        " invoked; live registered="+present);
                    if(add && !present)return false;
                    return true;
                }
                if(!wheelApiLogged)
                {
                    wheelApiLogged=true;
                    string names="";
                    foreach(MethodInfo method in mana.GetType().GetMethods(Flags))
                        if(method.Name.IndexOf("Spell",StringComparison.OrdinalIgnoreCase)>=0)
                            names+=method.Name+"("+method.GetParameters().Length+") ";
                    Debug.LogWarning("[SHRINE] TechniqueRestoration wheel: no usable Mana."+wanted+
                        ". Mana spell methods: "+names);
                }
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] TechniqueRestoration wheel refresh: "+
                    e.GetBaseException().Message);
            }
            return false;
        }

        private static bool RemoveSpellFromContainer(object owner)
        {
            foreach(MethodInfo method in owner.GetType().GetMethods(Flags))
            {
                if(method.Name!="RemoveFromContainer" &&
                   method.Name!="RemoveContent")continue;
                ParameterInfo[] pars=method.GetParameters();
                if(pars.Length<1 || pars.Length>4)continue;
                object[] values=new object[pars.Length];
                bool specific=false, valid=true;
                int strings=0;
                for(int i=0;i<pars.Length;i++)
                {
                    Type type=pars[i].ParameterType;
                    string parameter=pars[i].Name==null?"":pars[i].Name.ToLowerInvariant();
                    if(type==typeof(string))
                    {
                        if(parameter.Contains("container") ||
                           (strings==0 && pars.Length>=2))
                            values[i]="PlayerDefault";
                        else
                        {
                            values[i]="ShrineTechniqueRestoration";
                            specific=true;
                        }
                        strings++;
                    }
                    else if(type.Name.Contains("SpellContent") ||
                            type.Name=="Content" ||
                            type.Name=="ContainerContent")
                    {
                        object spell=NewSpellContent();
                        if(spell==null || !type.IsInstanceOfType(spell))
                        {valid=false;break;}
                        values[i]=spell;
                        specific=true;
                    }
                    else if(type==typeof(int))values[i]=1;
                    else if(type==typeof(bool))values[i]=false;
                    else if(pars[i].HasDefaultValue)
                        values[i]=pars[i].DefaultValue;
                    else {valid=false;break;}
                }
                if(!valid || !specific)continue;
                try
                {
                    object outcome=method.Invoke(owner,values);
                    if(!(outcome is bool) || (bool)outcome)
                        return true;
                }
                catch(Exception exception)
                {
                    Debug.LogWarning("[SHRINE] TechniqueRestoration remove attempt "+
                        method.Name+": "+exception.GetBaseException().Message);
                }
            }
            return false;
        }

        private static bool ManaHasTechniqueRestoration(object mana)
        {
            System.Collections.IEnumerable collection=Member(mana,"spells")
                as System.Collections.IEnumerable;
            if(collection==null)return false;
            foreach(object item in collection)
            {
                if(item==null)continue;
                object value=Member(item,"Value")??item;
                if((Member(value,"id") as string)=="ShrineTechniqueRestoration")
                    return true;
                object data=Member(value,"data")??
                    Member(value,"spellData");
                if((Member(data,"id") as string)=="ShrineTechniqueRestoration")
                    return true;
            }
            return false;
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
                        result=ctor.Invoke(new object[]{"ShrineTechniqueRestoration"});
                    if(result==null)continue;
                    Assign(result,"referenceID","ShrineTechniqueRestoration");
                    return result;
                }
                catch { }
            }
            return null;
        }

        private static bool ContainsTechniqueRestoration(object inventory)
        {
            if(inventory==null)return false;
            IEnumerable contents=Member(inventory,"contents") as IEnumerable;
            if(contents==null)contents=Member(inventory,"content") as IEnumerable;
            if(contents==null)return false;
            foreach(object entry in contents)
            {
                object data=Member(entry,"Value")??entry;
                if((Member(data,"spellId") as string)=="ShrineTechniqueRestoration" ||
                   (Member(data,"referenceID") as string)=="ShrineTechniqueRestoration" ||
                   (Member(Member(data,"spellData"),"id") as string)=="ShrineTechniqueRestoration")
                    return true;
            }
            return false;
        }

        private static bool RemoveLiveSpellContent(object inventory)
        {
            // Only remove the TechniqueRestoration spell, never clear or rebuild the
            // player's entire inventory (which also holds Cleave/Dismantle).
            IEnumerable contents=Member(inventory,"contents") as IEnumerable;
            object existing=null;
            if(contents!=null)
                foreach(object entry in contents)
                {
                    object data=Member(entry,"Value")??entry;
                    if((Member(data,"spellId") as string)=="ShrineTechniqueRestoration" ||
                       (Member(data,"referenceID") as string)=="ShrineTechniqueRestoration")
                    {existing=data;break;}
                }
            foreach(MethodInfo method in inventory.GetType().GetMethods(Flags))
            {
                if(method.Name!="RemoveSpellContent" &&
                   method.Name!="RemoveContent")continue;
                ParameterInfo[] pars=method.GetParameters();
                if(pars.Length!=1)continue;
                try
                {
                    object param=pars[0].ParameterType==typeof(string)
                        ? (object)"ShrineTechniqueRestoration" :
                        existing!=null && pars[0].ParameterType.IsInstanceOfType(existing)
                        ? existing : (object)Catalog.GetData<SpellData>("ShrineTechniqueRestoration");
                    if(param==null || !pars[0].ParameterType.IsInstanceOfType(param))
                        continue;
                    object result=method.Invoke(inventory,new object[]{param});
                    if(result is bool && !(bool)result)continue;
                    Debug.Log("[SHRINE] TechniqueRestoration removed from live Container");
                    return true;
                }
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE] TechniqueRestoration live removal: "+
                        e.GetBaseException().Message);
                }
            }
            return false;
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
                   method.Name!="AddContent" &&
                   method.Name!="AddSpellContent")continue;
                ParameterInfo[] pars=method.GetParameters();
                try
                {
                    if(method.Name=="AddSpellContent" && pars.Length==1)
                    {
                        // Quest 1.3.2 has Container.AddSpellContent(string)
                        // and Container.AddSpellContent(SpellData).
                        object arg=pars[0].ParameterType==typeof(string)
                            ? (object)"ShrineTechniqueRestoration" :
                              (object)Catalog.GetData<SpellData>("ShrineTechniqueRestoration");
                        if(arg==null ||
                           !pars[0].ParameterType.IsInstanceOfType(arg))continue;
                        object result=method.Invoke(inventory,new object[]{arg});
                        if(result is bool && !(bool)result)continue;
                        Debug.Log("[SHRINE] TechniqueRestoration native Container.AddSpellContent " +
                            "invoked (live spell inventory)");
                        return true;
                    }
                    // Support live Container.AddContent(Content, optional args).
                    if(method.Name=="AddContent" && pars.Length>=1 &&
                       pars.Length<=4 &&
                       pars[0].ParameterType.IsInstanceOfType(content))
                    {
                        object[] arguments=new object[pars.Length];
                        arguments[0]=content;
                        bool compatible=true;
                        for(int j=1;j<pars.Length;j++)
                        {
                            if(pars[j].HasDefaultValue)
                                arguments[j]=pars[j].DefaultValue;
                            else if(pars[j].ParameterType==typeof(bool))
                                arguments[j]=true;
                            else if(pars[j].ParameterType==typeof(int))
                                arguments[j]=1;
                            else {compatible=false;break;}
                        }
                        if(!compatible)continue;
                        object result=method.Invoke(inventory,arguments);
                        if(result is bool && !(bool)result)continue;
                        Debug.Log("[SHRINE] TechniqueRestoration LIVE container received SpellContent");
                        return true;
                    }
                    if(pars.Length==2 &&
                       pars[0].ParameterType==typeof(string) &&
                       pars[1].ParameterType.IsInstanceOfType(content))
                    {
                        object outcome=method.Invoke(inventory,new object[]{
                            "PlayerDefault",content});
                        if(outcome is bool && !(bool)outcome)continue;
                        Debug.Log("[SHRINE] TechniqueRestoration SpellContent added to PlayerDefault inventory");
                        return true;
                    }
                    if(pars.Length==1 &&
                       pars[0].ParameterType.IsInstanceOfType(content))
                    {
                        object outcome=method.Invoke(inventory,new object[]{content});
                        if(outcome is bool && !(bool)outcome)continue;
                        Debug.Log("[SHRINE] TechniqueRestoration SpellContent added to live inventory");
                        return true;
                    }
                }
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE] TechniqueRestoration container grant: "+
                        e.GetBaseException().Message);
                }
            }
            return false;
        }
    }
}
