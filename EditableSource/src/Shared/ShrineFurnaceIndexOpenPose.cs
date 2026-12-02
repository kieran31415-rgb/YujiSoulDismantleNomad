using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>Keep the index finger extended during Furnace's initial charge.
    /// The spell trigger otherwise drives the native casting hand into a curl.</summary>
    [DefaultExecutionOrder(12000)]
    internal sealed class ShrineFurnaceIndexOpenPose : MonoBehaviour
    {
        private RagdollHand hand;
        private int requestedFrame=-1;

        internal void Request(RagdollHand target)
        {
            hand=target;
            requestedFrame=Time.frameCount;
        }

        private void LateUpdate()
        {
            if(!hand || requestedFrame!=Time.frameCount)
            {
                hand=null;
                return;
            }
            if(hand.poser)hand.poser.UpdatePoseIndex(0f);
        }
    }
}
