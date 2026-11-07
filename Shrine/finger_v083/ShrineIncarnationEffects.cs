using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    // Incarnation visuals only. No movement, lifting, striking, or healing changes.
    public sealed class ShrineIncarnationEffects : ThunderScript
    {
        private Creature attached;
        private readonly ShrineMarkings markings = new ShrineMarkings();
        private bool markingsApplied;

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            Creature current = Player.local == null ? null : Player.local.creature;
            if (current != attached)
            {
                markings.Reset();
                markingsApplied = false;
                attached = current;
            }
            bool active = attached && ShrineRuntime.IsActive && ShrineRuntime.FingerCount > 0;
            if (!active)
            {
                if (markingsApplied)
                {
                    markings.Reset();
                    markingsApplied = false;
                }
                return;
            }
            markings.Apply(attached);
            markingsApplied = true;
        }

        public override void ScriptUnload()
        {
            markings.Reset();
            markingsApplied = false;
            attached = null;
            base.ScriptUnload();
        }
    }
}
