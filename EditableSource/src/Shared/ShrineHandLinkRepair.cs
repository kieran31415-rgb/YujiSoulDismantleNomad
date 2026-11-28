using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Keeps the player's controller-to-hand joints (PlayerLink) valid.
    /// The game gives the hand link a strong controller joint while grounded and a player joint
    /// while airborne, and rebuilds them only on certain events (grabbing is one). If either was
    /// left with a stale zero-strength drive (e.g. restored from a snapshot taken mid-air while
    /// you have since landed), the physical hand no longer follows the controller and the arms
    /// stretch until you grab something. This asks the game to rebuild them whenever Shrine
    /// changes joint state, and repairs a link found with a dead drive.
    /// </summary>
    internal static class ShrineHandLinkRepair
    {
        private static float nextCheck;

        /// <summary>Rebuild both hand links (and grabbed-handle joints) from the game's own config.</summary>
        internal static void Refresh(Creature c)
        {
            if(!c)return;
            try{c.RefreshJointForceMultipliers();}
            catch(Exception e){Debug.LogWarning("[SHRINE] Hand link refresh: "+e.Message);}
        }

        internal static void Tick(Creature c)
        {
            if(!c || !c.isPlayer || ShrineFocusTime.Compensating || Time.unscaledTime<nextCheck)return;
            nextCheck=Time.unscaledTime+.25f;
            Player p=Player.local;
            if(p==null || !p.locomotion)return;
            Check(c.handLeft,p);Check(c.handRight,p);
        }

        private static void Check(RagdollHand hand,Player p)
        {
            try
            {
                if(!hand || !hand.playerHand || hand.grabbedHandle)return;
                PlayerLink link=hand.playerHand.link;
                if(!link || !link.isActive || !link.attachedPhysicBody || link.attachedPhysicBody.isKinematic ||
                   link.forcePlayerJoint || link.itemForcePlayerJoint)return;
                bool grounded=p.locomotion.isGrounded;
                ConfigurableJoint expected=grounded?link.controllerJoint:link.playerJoint;
                if(!expected)return;
                if(expected.xDrive.positionSpring>.01f && expected.xDrive.maximumForce>.01f)return;
                link.RefreshJointConfig();
                Debug.Log("[SHRINE] Repaired "+(hand.side==Side.Left?"left":"right")+
                    " hand link (dead "+(grounded?"controller":"player")+" joint drive)");
            }
            catch(Exception){}
        }
    }
}
