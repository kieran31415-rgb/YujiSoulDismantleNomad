using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Session-local Incarnation state. The Fallen is always selectable;
    /// Cleave and Dismantle become available only while Incarnated.
    /// Finger collection is deliberately outside this combat test.
    /// </summary>
    internal static class ShrineRuntime
    {
        public static bool IsActive { get; private set; }
        public static bool CanWeak { get { return IsActive; } }
        public static bool CanStrong { get { return IsActive; } }
        public static bool CanStrongDismantle { get { return IsActive; } }

        public static void ToggleIncarnation()
        {
            IsActive = !IsActive;
            Debug.Log("[SHRINE] The Fallen: " + (IsActive ? "incarnated" : "released"));
        }

        public static void Reset()
        {
            IsActive = false;
        }
    }
}
