using ThunderRoad;
using UnityEngine;
namespace ShrineNomad
{
    internal sealed class ShrineFallenPunchImpulse : MonoBehaviour
    {
        private Creature player;
        private RagdollHand hand;
        private float scale,nextHit,measuredSpeed,measuredAt;
        internal void Bind(Creature owner,RagdollHand source,float multiplier)
        {
            Disable();player=owner;hand=source;scale=multiplier;nextHit=0f;
            if(hand)hand.OnPunchHitEvent+=Hit;
            enabled=true;
        }
        private void Hit(RagdollHand source,CollisionInstance hit,bool fist)
        {
            if(!player || source!=hand || !fist || hand.grabbedHandle ||
               !ShrineRuntime.IsActive || ShrineNomad.ShrineFocusTime.Now<nextHit || hit==null ||
               !hand.playerHand || hand.playerHand.controlHand==null)return;
            float speed=hand.playerHand.controlHand.GetHandVelocity().magnitude;
            if(Time.unscaledTime-measuredAt<=.12f)speed=Mathf.Max(speed,measuredSpeed);
            if(speed<1.5f || speed>15f)return;
            bool hyper=ShrineFocusPlayer.IsHyperfocusActive(player);
            float knockback=ShrineIncarnationProgress.PunchKnockback*
                (hyper?ShrineIncarnationProgress.HyperfocusPunchFactor:1f);
            float damage=hyper?ShrineIncarnationProgress.HyperfocusPunchDamage:1f;
            if(ShrinePhysicalContact.Apply(player,hit,scale,speed,15f,
                knockback,damage))
                nextHit=ShrineNomad.ShrineFocusTime.Now+.20f;
        }
        private void Update()
        {
            if(!player || !hand || !hand.playerHand ||
               hand.playerHand.controlHand==null)return;
            float speed=hand.playerHand.controlHand.GetHandVelocity().magnitude;
            if(speed<=15f && (speed>=measuredSpeed || Time.unscaledTime-measuredAt>.10f))
            {measuredSpeed=speed;measuredAt=Time.unscaledTime;}
        }
        internal void Disable()
        {
            if(hand)hand.OnPunchHitEvent-=Hit;
            player=null;hand=null;measuredSpeed=0f;enabled=false;
        }
        private void OnDestroy(){Disable();}
    }
}
