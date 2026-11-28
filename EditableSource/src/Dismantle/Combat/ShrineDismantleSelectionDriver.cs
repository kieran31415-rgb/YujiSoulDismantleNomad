using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    public sealed class ShrineDismantleSelectionDriver : MonoBehaviour
    {
        private ShrineDismantleSpell spell;
        private SpellCaster caster;
        internal void Bind(ShrineDismantleSpell value, SpellCaster sc)
        {
            spell = value;
            caster = sc;
        }
        private void Update()
        {
            if (spell != null && caster) spell.SelectedTick();
        }
    }
}
