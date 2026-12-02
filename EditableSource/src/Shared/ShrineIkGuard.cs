using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// After the Incarnation possession the game's IkController.UpdateBodyRotation threw a
    /// NullReferenceException every frame (log: 956x), so the body never turned with the head
    /// and hands and the possessed character fell apart. That routine runs for any creature whose
    /// IK is in "player" mode and reads: centre eyes, both IK hand targets, both RagdollHands,
    /// their upper-arm parts and those parts' animation bones. This finds a null among them
    /// before the engine does, logs which one, and repairs it: the player's hand targets are
    /// re-anchored to its hands; any other creature is taken out of player IK turning.
    /// </summary>
    internal static class ShrineIkGuard
    {
        private static float nextCheck;
        private static readonly HashSet<int> logged=new HashSet<int>();
        private static readonly List<Creature> scratch=new List<Creature>();
        private static readonly HashSet<IkController> disabled=new HashSet<IkController>();

        internal static void Tick()
        {
            if(Time.unscaledTime<nextCheck)return;
            nextCheck=Time.unscaledTime+.2f;
            scratch.Clear();
            try{scratch.AddRange(Creature.allActive);}catch(Exception){return;}
            Creature player=Player.local?Player.local.creature:null;
            if(player && !scratch.Contains(player))scratch.Add(player);
            foreach(Creature c in scratch)
            {
                try{Check(c,c==player);}
                catch(Exception e){Debug.LogWarning("[SHRINE Soul] IK guard: "+e.Message);}
            }
        }

        private static void Check(Creature c,bool isPlayer)
        {
            if(!c || !c.initialized || !c.ragdoll || c.ragdoll.ik==null)return;
            IkController ik=c.ragdoll.ik;
            if(!ik.turnBodyByHeadAndHands)
            {
                // A transient null (mid-possession) must not switch body turning off for good.
                if(disabled.Contains(ik) && isPlayer && Missing(c,ik)==null){ik.turnBodyByHeadAndHands=true;disabled.Remove(ik);}
                return;
            }
            string missing=Missing(c,ik);
            if(missing==null)return;
            if(logged.Add(c.GetInstanceID()))
                Debug.LogWarning("[SHRINE Soul] IK repair on "+c.name+" (player="+isPlayer+"): "+missing+" was null");
            if(isPlayer && c.handLeft && c.handRight)
            {
                if(!ik.handLeftTarget)ik.SetHandAnchor(Side.Left,c.handLeft.playerHand?c.handLeft.transform:null);
                if(!ik.handRightTarget)ik.SetHandAnchor(Side.Right,c.handRight.playerHand?c.handRight.transform:null);
                if(Missing(c,ik)==null)return;
            }
            // Still unsafe (or not the player): stop the body-turn routine for this creature.
            ik.turnBodyByHeadAndHands=false;
            if(isPlayer)disabled.Add(ik);
        }

        private static string Missing(Creature c,IkController ik)
        {
            if(!c.centerEyes)return "centerEyes";
            if(!c.handLeft)return "handLeft";
            if(!c.handRight)return "handRight";
            if(!ik.handLeftTarget)return "IK handLeftTarget";
            if(!ik.handRightTarget)return "IK handRightTarget";
            if(!c.handLeft.bone?.animation)return "handLeft bone";
            if(!c.handRight.bone?.animation)return "handRight bone";
            if(!c.handLeft.upperArmPart || c.handLeft.upperArmPart.bone==null || !c.handLeft.upperArmPart.bone.animation)return "left upper arm bone";
            if(!c.handRight.upperArmPart || c.handRight.upperArmPart.bone==null || !c.handRight.upperArmPart.bone.animation)return "right upper arm bone";
            return null;
        }
    }
}

namespace ShrineNomad
{
    /// <summary>
    /// A possessed vessel (the Incarnation body swap) is an NPC body driven by the player rig. If
    /// anything puts it back into NPC behaviour you "lose your limbs" (physical ragdoll instead of
    /// the kinematic player body) or "run like an NPC" (its own locomotion/animator brain). This
    /// keeps the vessel in the exact state Player.SetCreature leaves a player body in.
    /// </summary>
    internal static class ShrinePossessionWatch
    {
        private static float next;
        internal static void Tick(Creature c)
        {
            if(!c || !c.isPlayer || c.isKilled || Player.local==null || Player.local.creature!=c)return;
            if(UnityEngine.Time.unscaledTime<next)return;
            next=UnityEngine.Time.unscaledTime+.5f;
            try
            {
                if(c.ragdoll!=null && (c.ragdoll.state==Ragdoll.State.Destabilized || c.ragdoll.state==Ragdoll.State.Inert ||
                   c.ragdoll.state==Ragdoll.State.Standing))
                {
                    UnityEngine.Debug.LogWarning("[SHRINE Soul] Vessel ragdoll was "+c.ragdoll.state+"; restored player Kinematic state");
                    c.ragdoll.SetState(Ragdoll.State.Kinematic);
                    ShrineHandLinkRepair.Refresh(c);
                }
                if(c.locomotion && c.locomotion.enabled && Player.local.locomotion!=c.locomotion)
                {
                    c.locomotion.enabled=false;
                    UnityEngine.Debug.LogWarning("[SHRINE Soul] Vessel's own NPC locomotion was running; disabled");
                }
                if(c.brain!=null && c.brain.instance!=null && c.brain.instance.id!="Player")
                {
                    UnityEngine.Debug.LogWarning("[SHRINE Soul] Vessel brain was "+c.brain.instance.id+"; reloaded Player brain");
                    c.brain.Load("Player");
                }
            }
            catch(System.Exception e){UnityEngine.Debug.LogWarning("[SHRINE Soul] Possession watch: "+e.Message);}
        }
    }
}
