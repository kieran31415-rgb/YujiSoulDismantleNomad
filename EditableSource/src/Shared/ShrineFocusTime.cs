using UnityEngine;
using ThunderRoad;
namespace ShrineNomad
{
    // One continuous clock; never switch between absolute scaled/unscaled epochs.
    internal static class ShrineFocusTime
    {
        private static int frame=-1;
        private static float now;
        private static bool initialized;
        internal static bool Compensating;
        internal static float Delta { get { return Time.timeScale<=0f ? 0f : Compensating ? Time.unscaledDeltaTime : Time.deltaTime; } }
        internal static float Now { get { Tick();return now; } }
        internal static void Tick()
        {
            if(frame==Time.frameCount)return;
            frame=Time.frameCount;
            if(!initialized){now=Time.time;initialized=true;return;}
            now+=Delta;
        }
    }
}
