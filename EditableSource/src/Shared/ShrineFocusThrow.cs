using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>Extra release momentum in Hyperfocus only. Does not alter NPC time.</summary>
    internal sealed class ShrineFocusThrow : MonoBehaviour
    {
        private Creature owner;
        private Handle heldLeft,heldRight;
        private Rigidbody bodyLeft,bodyRight;
        internal void Bind(Creature creature){owner=creature;heldLeft=heldRight=null;bodyLeft=bodyRight=null;}
        private void Update()
        {
            if(!owner || !ShrineRuntime.IsActive || owner.isKilled)
            {heldLeft=heldRight=null;bodyLeft=bodyRight=null;return;}
            Track(owner.handLeft,ref heldLeft,ref bodyLeft);
            Track(owner.handRight,ref heldRight,ref bodyRight);
        }
        private static void Track(RagdollHand hand,ref Handle held,ref Rigidbody body)
        {
            Handle now=hand?hand.grabbedHandle:null;
            if(now)
            {
                if(now!=held)
                {
                    held=now;
                    body=now.GetComponentInParent<Rigidbody>();
                    if(!body)
                    {
                        RagdollPart part=now.GetComponentInParent<RagdollPart>();
                        if(part && part.physicBody!=null)
                            body=part.physicBody.rigidBody;
                    }
                }
                return;
            }
            if(held && body && !body.isKinematic &&
               ShrineFocusPlayer.IsHyperfocusActive(Player.local?Player.local.creature:null) &&
               hand && hand.playerHand!=null && hand.playerHand.controlHand!=null)
            {
                Vector3 release=hand.playerHand.controlHand.GetHandVelocity();
                if(release.sqrMagnitude>2.25f)
                    body.AddForce(release*(ShrineIncarnationProgress.HyperfocusThrowImpulse-1f),
                        ForceMode.VelocityChange);
            }
            held=null;body=null;
        }
        private void OnDisable(){heldLeft=heldRight=null;bodyLeft=bodyRight=null;}
    }
}
