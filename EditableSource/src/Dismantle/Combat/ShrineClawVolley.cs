using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Claw sign (R33): Dismantle selected, palm facing UP, trigger held - the hand opens into Sukuna's spread claw.
    /// While it is held, pressing the spell-wheel button fires three Weak Dismantles at once where you look,
    /// instead of opening the wheel. No cooldown: every press fires.
    /// The wheel button is read from the controller (alternateUsePressed); as a fallback, the wheel appearing on
    /// that hand while the claw is held counts as a press. Either way the wheel is closed again at once and the
    /// hand is not locked out the way a real wheel visit locks it (ShrineInputGuard asks Intercept first).
    /// </summary>
    internal static class ShrineClawVolley
    {
        private const int Shots=3;
        private static readonly int[] armedFrame={-10,-10};
        private static readonly RagdollHand[] armedHand=new RagdollHand[2];
        private static readonly bool[] castWas=new bool[2];
        private static readonly float[] lastFired={-10f,-10f};
        // While the sign is held, that hand's spell wheel is disabled through the game's own handler, so the
        // wheel button only fires volleys and the wheel never opens (R35).
        private static readonly object WheelKey=new object();
        private static readonly SpellCaster[] wheelOff=new SpellCaster[2];

        private static int Index(Side side){return side==Side.Left?0:1;}

        /// <summary>Called every tick the claw is held (Dismantle, palm up, trigger down).</summary>
        internal static void Hold(RagdollHand hand)
        {
            if(!hand)return;
            int i=Index(hand.side);
            if(armedFrame[i]<Time.frameCount-2)
            {
                // Freshly armed: a wheel button already held down does not count as a press.
                try{castWas[i]=hand.playerHand.controlHand.alternateUsePressed;}catch(Exception){castWas[i]=false;}
            }
            armedFrame[i]=Time.frameCount;
            armedHand[i]=hand;
            if(wheelOff[i]!=hand.caster && hand.caster!=null)
            {
                ReleaseWheel(i);
                try{hand.caster.DisableSpellWheel(WheelKey);wheelOff[i]=hand.caster;}
                catch(Exception e){Debug.LogWarning("[SHRINE] Claw sign wheel lock: "+e.GetBaseException().Message);}
            }
        }
        private static void ReleaseWheel(int i)
        {
            if(wheelOff[i]==null)return;
            try{wheelOff[i].AllowSpellWheel(WheelKey);}catch(Exception){}
            wheelOff[i]=null;
        }
        internal static bool Armed(int i){return armedHand[i] && armedFrame[i]>=Time.frameCount-2;}

        /// <summary>From ShrineInputGuard, once per frame per hand, before it checks for an open wheel.
        /// True when the claw owns this hand's wheel button this frame (fired and/or closed the wheel).</summary>
        internal static bool Intercept(RagdollHand hand,int i)
        {
            if(!hand || !Armed(i) || armedHand[i]!=hand){castWas[i]=false;ReleaseWheel(i);return false;}
            bool cast=false;
            // R37: the spell-wheel button is the controller's "alternate use" button. (R36 read "cast", which
            // the game maps to the trigger: the log showed every trigger press firing a volley.)
            try{cast=hand.playerHand!=null && hand.playerHand.controlHand!=null && hand.playerHand.controlHand.alternateUsePressed;}
            catch(Exception){}
            bool rising=cast && !castWas[i];
            castWas[i]=cast;
            WheelMenuSpell wheel=null;
            bool shown=false;
            try{wheel=WheelMenuSpell.GetSide(hand.side);shown=wheel && wheel.isShown;}catch(Exception){}
            // Fallback when the button is not reported: the wheel opening on this hand is the press.
            if(rising || (shown && !cast && Time.unscaledTime-lastFired[i]>.15f))Fire(hand,i);
            if(shown)
            {
                try{wheel.Hide();}catch(Exception e){Debug.LogWarning("[SHRINE] Claw volley wheel close: "+e.GetBaseException().Message);}
            }
            return rising || shown || cast;
        }

        private static void Fire(RagdollHand hand,int i)
        {
            lastFired[i]=Time.unscaledTime;
            if(!ShrineRuntime.DismantleOn || !hand.playerHand)return;
            Camera eye=Camera.main;
            Vector3 forward=eye?eye.transform.forward:hand.PointDir;
            if(forward.sqrMagnitude<.2f)return;
            forward.Normalize();
            Vector3 right=Vector3.Cross(Vector3.up,forward);
            if(right.sqrMagnitude<.01f)right=eye?eye.transform.right:Vector3.right;
            right.Normalize();
            Vector3 up=Vector3.Cross(forward,right).normalized;
            Vector3 from=hand.playerHand.transform.position;
            float damage=ShrineTechniqueDamage.WeakHP;
            for(int k=0;k<Shots;k++)
            {
                // A tight fan: left, centre, right, with a little random lift.
                float yaw=(k-1)*2.2f,pitch=UnityEngine.Random.Range(-.8f,.8f);
                Vector3 travel=(Quaternion.AngleAxis(yaw,up)*Quaternion.AngleAxis(pitch,right))*forward;
                Vector3 axis=Quaternion.AngleAxis(UnityEngine.Random.Range(-180f,180f),travel)*Vector3.ProjectOnPlane(Vector3.up,travel);
                if(axis.sqrMagnitude<.02f)axis=right;
                Vector3 start=from+travel*.17f+right*((k-1)*.05f);
                ShrineDismantleProjectile.SpawnWeak(start,travel,axis.normalized,damage);
                ShrineVfx.Launch(start,travel,false,hand);
            }
            ShrineVfx.Haptic(hand,.6f);
            Debug.Log("[SHRINE] Claw volley: 3 Weak Dismantles");
        }
    }
}
