using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Shared state of the Karate hand-sign charge, read by True Form: while the sign is charging with the hand held
    /// out in front (clearly aiming), the lower arms form Sukuna's domain hand sign and the stomach mouth opens.
    /// The charge reports itself every frame; it counts as stopped 0.15s after the last report.
    /// </summary>
    internal static class ShrineHandSignState
    {
        private static float lastAt=-10f,held;
        private static bool aiming;
        private static RagdollHand hand;

        internal static void Charging(RagdollHand h,float heldSeconds,bool aimingForward)
        {lastAt=Time.unscaledTime;held=heldSeconds;aiming=aimingForward;hand=h;}
        internal static void Stop(){lastAt=-10f;held=0f;aiming=false;}

        internal static bool Active{get{return Time.unscaledTime-lastAt<.15f;}}
        internal static bool Aiming{get{return Active && aiming;}}
        internal static float Held{get{return Active?held:0f;}}
        internal static RagdollHand Hand{get{return Active?hand:null;}}
    }
}
