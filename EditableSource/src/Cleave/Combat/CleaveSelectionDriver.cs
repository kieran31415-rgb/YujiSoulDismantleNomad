using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using ShrineNomad;

namespace CleaveNomad
{
    /// <summary>
    /// Selection-owned update: magnetic contact is automatic; only cuts use the trigger.
    /// </summary>
    public sealed class CleaveSelectionDriver : MonoBehaviour
    {
        private CleaveSpell spell;
        private SpellCaster caster;

        public void Bind(CleaveSpell selectedSpell, SpellCaster selectedCaster)
        {
            spell = selectedSpell;
            caster = selectedCaster;
        }

        private void Update()
        {
            // Also tick when deselected: SelectedTick drops the held hand.
            if (spell != null && caster)
                spell.SelectedTick();
        }
    }
}
