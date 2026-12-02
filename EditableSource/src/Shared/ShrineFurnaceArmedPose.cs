using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// DISPLAY-ONLY two-finger bow hands. The unchanged Furnace grip and
    /// trigger state machine decides when the arrow is fully armed (Ready).
    /// Never pose the hands during ignition, extension, compression or draw.
    /// Index/middle extended; ring/pinky curled on both hands. Only the
    /// casting hand has an extended thumb, the pulling hand tucks its thumb.
    /// </summary>
    [DefaultExecutionOrder(11000)]
    public sealed class ShrineFurnaceArmedPose : MonoBehaviour
    {
        private RagdollHand hand;
        private HandPoseData closingPose;
        private bool requested,poseApplied,pulling,logged;
        private int lastFrame=-1;

        internal void Request(RagdollHand target,bool isPulling)
        {
            if(hand!=target){Release();hand=target;}
            requested=true;
            pulling=isPulling;
            lastFrame=Time.frameCount;
        }

        internal void Release()
        {
            requested=false;
            if(poseApplied && hand && hand.poser && !hand.grabbedHandle)
            {
                try{hand.poser.ResetTargetPose();}
                catch(Exception e){Debug.LogWarning("[SHRINE] Furnace hand pose reset: "+e.Message);}
            }
            poseApplied=false;
        }

        private void LateUpdate()
        {
            if(!requested || Time.frameCount!=lastFrame ||
                !hand || !hand.poser || hand.grabbedHandle)
            {
                if(poseApplied)Release();
                return;
            }
            try
            {
                if(!poseApplied)
                {
                    if(closingPose==null)
                        closingPose=Catalog.GetData<HandPoseData>("DefaultClose");
                    if(closingPose==null)
                    {
                        if(!logged)
                        {
                            logged=true;
                            Debug.LogWarning("[SHRINE] Furnace: DefaultClose hand pose unavailable");
                        }
                        return;
                    }
                    hand.poser.SetTargetPose(closingPose,true,true,true,true,true);
                    poseApplied=true;
                }
                hand.poser.SetTargetWeight(.95f,false);
                hand.poser.UpdatePoseIndex(0f);
                hand.poser.UpdatePoseMiddle(0f);
                hand.poser.UpdatePoseRing(.98f);
                hand.poser.UpdatePoseLittle(.98f);
                hand.poser.UpdatePoseThumb(pulling?.96f:0f);
            }
            catch(Exception e)
            {
                if(!logged)
                {
                    logged=true;
                    Debug.LogWarning("[SHRINE] Furnace armed-hand pose unavailable: "+e.Message);
                }
                Release();
            }
        }
        private void OnDisable(){Release();}
        private void OnDestroy(){Release();}
    }
}
