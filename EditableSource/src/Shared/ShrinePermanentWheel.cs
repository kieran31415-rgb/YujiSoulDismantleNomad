using System;
using System.Collections;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Hide only The Fallen's obsolete toggle after one-time vessel transfer.
    /// The Fallen's COMBAT TECHNIQUES must remain unlocked and usable.
    /// Never clear the player's full spell inventory or reset their save.
    /// </summary>
    internal static class ShrinePermanentWheel
    {
        private const string SpellId = "ShrineIncarnation";
        private const BindingFlags Flags = BindingFlags.Instance|BindingFlags.Static|
            BindingFlags.Public|BindingFlags.NonPublic;
        private static float nextCleanupAt;
        private static bool warningLogged;

        internal static void RemoveFallenToggle(Creature creature)
        {
            if(!creature || !ShrinePermanentIncarnation.HasCompleted)return;
            if(Time.unscaledTime<nextCleanupAt)return;
            nextCleanupAt=Time.unscaledTime+2f;
            try
            {
                object mana=Get(creature,"mana");
                if(mana!=null)TryRemoveManaSpell(mana);
                // A previous save may already contain this default spell.
                // Removing only this entry leaves Cleave, Dismantle, Furnace
                // and all Crystal Hunt skills untouched.
                object live=Get(creature,"container");
                if(live!=null)TryRemoveContainerSpell(live);
                object character=GetStatic(typeof(Player),"characterData");
                if(character!=null)TryRemoveContainerSpell(character);
            }
            catch(Exception ex)
            {
                if(!warningLogged)
                {
                    warningLogged=true;
                    Debug.LogWarning("[SHRINE Soul] Fallen toggle wheel cleanup: "+ex.GetBaseException().Message);
                }
            }
        }

        private static void TryRemoveManaSpell(object mana)
        {
            SpellData target=Catalog.GetData<SpellData>(SpellId);
            foreach(MethodInfo method in mana.GetType().GetMethods(Flags))
            {
                if(method.Name!="RemoveSpell")continue;
                ParameterInfo[] parameters=method.GetParameters();
                if(parameters.Length<1 || parameters.Length>3)continue;
                object[] values=new object[parameters.Length];
                bool valid=true;
                for(int i=0;i<parameters.Length;i++)
                {
                    Type t=parameters[i].ParameterType;
                    if(i==0)
                    {
                        if(target!=null && t.IsInstanceOfType(target))values[i]=target;
                        else if(t==typeof(string))values[i]=SpellId;
                        else {valid=false;break;}
                    }
                    else if(parameters[i].HasDefaultValue)values[i]=parameters[i].DefaultValue;
                    else if(t==typeof(bool))values[i]=true;
                    else {valid=false;break;}
                }
                if(!valid)continue;
                try {method.Invoke(mana,values);return;}
                catch(TargetInvocationException){} // Other overload may be valid.
            }
        }

        private static void TryRemoveContainerSpell(object container)
        {
            object inventory=Get(container,"container")??container;
            object existing=null;
            IEnumerable contents=Get(inventory,"contents") as IEnumerable;
            if(contents!=null)
            {
                foreach(object entry in contents)
                {
                    object data=Get(entry,"Value")??entry;
                    if((Get(data,"spellId") as string)==SpellId ||
                       (Get(data,"referenceID") as string)==SpellId ||
                       (Get(Get(data,"spellData"),"id") as string)==SpellId)
                    {existing=data;break;}
                }
            }
            SpellData spellData=Catalog.GetData<SpellData>(SpellId);
            foreach(MethodInfo method in inventory.GetType().GetMethods(Flags))
            {
                if(method.Name!="RemoveSpellContent")continue;
                ParameterInfo[] p=method.GetParameters();
                if(p.Length!=1)continue;
                Type t=p[0].ParameterType;
                object argument=t==typeof(string)?(object)SpellId:
                    existing!=null && t.IsInstanceOfType(existing)?existing:
                    spellData!=null && t.IsInstanceOfType(spellData)?spellData:null;
                if(argument==null)continue;
                try {method.Invoke(inventory,new object[]{argument});return;}
                catch(TargetInvocationException){}
            }
        }

        private static object Get(object owner,string name)
        {
            if(owner==null)return null;
            Type t=owner.GetType();
            return (object)t.GetField(name,Flags)?.GetValue(owner)??
                t.GetProperty(name,Flags)?.GetValue(owner,null);
        }
        private static object GetStatic(Type type,string name)
        {
            return (object)type.GetField(name,Flags)?.GetValue(null)??
                type.GetProperty(name,Flags)?.GetValue(null,null);
        }
    }
}
