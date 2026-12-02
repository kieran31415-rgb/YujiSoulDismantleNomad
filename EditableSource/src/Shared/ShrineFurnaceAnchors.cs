using ThunderRoad;
using UnityEngine;
namespace ShrineNomad
{
    // Anatomical visual anchors only. No controller transform, collider move,
    // gameplay-origin adjustment or forced finger rotation.
    internal static class ShrineFurnaceAnchors
    {
        internal static void Apply(ShrineFurnaceVisuals visuals,RagdollHand hand,Vector3 palm)
        {
            Vector3 index=palm,middle=palm;
            bool valid=hand && Tip(hand.fingerIndex,palm,hand.PalmDir,out index);
            if(!valid)index=palm;
            bool second=hand && Tip(hand.fingerMiddle,palm,hand.PalmDir,out middle);
            if(!second)middle=palm;
            visuals.SetFingerAnchors(index,middle,valid&&second);
        }
        private static bool Tip(RagdollHand.Finger finger,Vector3 palm,Vector3 normal,out Vector3 tip)
        {
            tip=palm;
            if(finger==null || finger.distal==null || finger.intermediate==null ||
               !finger.distal.mesh || !finger.intermediate.mesh)return false;
            Vector3 bone=finger.distal.mesh.position;
            Vector3 direction=bone-finger.intermediate.mesh.position;
            if(direction.sqrMagnitude<.000001f || (bone-palm).sqrMagnitude>.0625f)return false;
            tip=bone+direction.normalized*.016f+normal.normalized*.009f;
            return true;
        }
    }
}
