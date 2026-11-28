using System;
using System.Collections;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>Only living AI that currently TARGET the player count.
    /// Nearby neutral characters and corpses cannot block regular Furnace.
    /// Uses the installed NPC brain instance so game-specific combat modules
    /// can be inspected without assuming one SDK's private target field name.
    /// No finger-count dependency is introduced.</summary>
    internal static class ShrineFurnaceEngagementGate
    {
        private static readonly string[] TargetMembers={"currentTarget","target","targetCreature",
            "currentEnemy","targetEntity","attackTarget","targetPlayer","currentAggroTarget",
            "currentTargetCreature","enemyTarget","enemy","targetRagdoll","lastTarget"};
        private static readonly string[] NestedMembers={"creature","targetCreature","owner","entity"};
        private static readonly string[] ModuleMembers={"modules","moduleInstances","allModules",
            "loadedModules","brainModules","moduleList"};
        private static float nextCountAt;
        private static int cachedCount;
        private static bool warned;
        internal static bool TooManyAttackers()
        { return CountAttackers()>=2; }
        internal static int CountAttackers()
        {
            if(Time.unscaledTime<nextCountAt)return cachedCount;
            nextCountAt=Time.unscaledTime+.25f;
            cachedCount=0;
            Creature player=Player.local==null?null:Player.local.creature;
            if(!player)return 0;
            try
            {
                foreach(Creature enemy in Creature.allActive)
                {
                    if(!enemy || enemy.isPlayer || enemy.isKilled ||
                       !enemy.gameObject.activeInHierarchy || enemy.brain==null)continue;
                    // An aggravated enemy more than 30m away does not count.
                    if((enemy.transform.position-player.transform.position).sqrMagnitude>RangeSqr)continue;
                    // The target lives on Brain itself (Brain.currentTarget); older builds
                    // also keep it on brain.instance and in the AI modules.
                    if(TargetsPlayer(enemy.brain,player) ||
                       (enemy.brain.instance!=null && TargetsPlayer(enemy.brain.instance,player)))
                    {cachedCount++;if(cachedCount>=2)break;continue;}
                    object brain=enemy.brain.instance!=null?(object)enemy.brain.instance:(object)enemy.brain;
                    // Some Nomad brain variants keep acquired targets inside
                    // AI modules rather than as a Brain property.
                    foreach(string key in ModuleMembers)
                    {
                        object modules=Member(brain,key);
                        IEnumerable sequence=modules as IEnumerable;
                        if(sequence==null || modules is string)continue;
                        bool engaged=false;
                        foreach(object module in sequence)
                        {if(TargetsPlayer(module,player)){engaged=true;break;}}
                        if(engaged){cachedCount++;break;}
                    }
                    if(cachedCount>=2)break;
                }
            }
            catch(Exception e)
            {
                if(!warned){warned=true;Debug.LogWarning("[SHRINE] Furnace AI engagement inspection: "+e.Message);}
            }
            if(cachedCount!=loggedCount)
            {loggedCount=cachedCount;Debug.Log("[SHRINE] Furnace gate: "+cachedCount+" NPC(s) targeting the player");}
            return cachedCount;
        }
        private static int loggedCount=-1;
        private const float RangeSqr=30f*30f;
        private static readonly System.Collections.Generic.List<Creature> attackerList=new System.Collections.Generic.List<Creature>();
        private static float nextListAt;
        /// <summary>Living NPCs currently targeting the player (cached 0.25s).</summary>
        internal static System.Collections.Generic.List<Creature> Attackers()
        {
            if(Time.unscaledTime<nextListAt)return attackerList;
            nextListAt=Time.unscaledTime+.25f;
            attackerList.Clear();
            Creature player=Player.local==null?null:Player.local.creature;
            if(!player)return attackerList;
            try
            {
                foreach(Creature enemy in Creature.allActive)
                {
                    if(!enemy||enemy.isPlayer||enemy.isKilled||!enemy.gameObject.activeInHierarchy||enemy.brain==null)continue;
                    if((enemy.transform.position-player.transform.position).sqrMagnitude>RangeSqr)continue; // beyond 30m
                    if(TargetsPlayer(enemy.brain,player)||
                       (enemy.brain.instance!=null&&TargetsPlayer(enemy.brain.instance,player)))attackerList.Add(enemy);
                }
            }
            catch(Exception e){if(!warned){warned=true;Debug.LogWarning("[SHRINE] Furnace attackers: "+e.Message);}}
            return attackerList;
        }
        private static bool TargetsPlayer(object owner,Creature player)
        {
            if(owner==null)return false;
            foreach(string key in TargetMembers)
            {
                object target=Member(owner,key);
                if(target==null)continue;
                if(ObjectIsPlayer(target,player,0))return true;
            }
            return false;
        }
        private static bool ObjectIsPlayer(object target,Creature player,int depth)
        {
            if(ReferenceEquals(target,player) || ReferenceEquals(target,Player.local))return true;
            if(target==null || depth>=2)return false;
            if(target is Creature)return false; // another NPC, not the user
            foreach(string key in NestedMembers)
            {
                object nested=Member(target,key);
                if(nested!=null && !ReferenceEquals(nested,target) &&
                   ObjectIsPlayer(nested,player,depth+1))return true;
            }
            return false;
        }
        private static object Member(object owner,string key)
        {
            try{return ShrineCachedReflection.Get(owner,key);}
            catch{return null;} // Preserve native brain variants with throwing properties.
        }
    }
}
