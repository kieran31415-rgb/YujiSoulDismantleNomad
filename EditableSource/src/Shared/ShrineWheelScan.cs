using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    internal static class ShrineWheelScan
    {
        private static WheelMenuSpell[] wheels;
        private static float nextRefresh = -1f;

        internal static WheelMenuSpell[] Get()
        {
            float now = ShrineNomad.ShrineFocusTime.Now;
            if (wheels == null || now >= nextRefresh)
            {
                wheels = UnityEngine.Object.FindObjectsOfType<WheelMenuSpell>(true);
                nextRefresh = now + 1f;
            }
            return wheels;
        }
    }
}
