using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Keeps The Fallen visible, while Cleave and Dismantle are hidden and
    /// unusable until Incarnation. Also reconciles skills from older saves.
    /// Does not depend on Sukuna fingers (combat-test progression is disabled).
    /// </summary>
    public sealed class ShrineAbilityGate : ThunderScript
    {
        private const float ReconcileInterval = 1.0f;
        private const float IconRefreshInterval = 2.0f;

        private Creature player;
        private string modRoot;
        private bool? appliedIncarnation;
        private float nextReconcile;
        private float nextIconRefresh;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            ShrineRuntime.Reset();
            modRoot = modData != null ? modData.fullPath : null;
            player = null;
            appliedIncarnation = null;
            nextReconcile = 0f;
            nextIconRefresh = 0f;
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            float now = Time.unscaledTime;
            if (now >= nextIconRefresh)
            {
                nextIconRefresh = now + IconRefreshInterval;
                ShrineSpellIcons.Apply(modRoot);
            }

            Creature current = Player.local == null ? null : Player.local.creature;
            if (current != player)
            {
                player = current;
                ShrineRuntime.Reset(); // Incarnation never leaks between characters.
                appliedIncarnation = null;
                nextReconcile = 0f;
            }
            if (!player) return;

            bool active = ShrineRuntime.IsActive;
            if (appliedIncarnation == active && now < nextReconcile) return;
            appliedIncarnation = active;
            nextReconcile = now + ReconcileInterval;

            // The Fallen stays available even on saves created by earlier tests.
            AddSkill("ShrineIncarnation");
            if (active)
            {
                AddSkill("CleaveNomad");
                AddSkill("ShrineDismantle");
            }
            else
            {
                // Remove previously unlocked/default skills left by v0.7.7
                // and keep removing them if another save system restores them.
                RemoveSkill("CleaveNomad");
                RemoveSkill("ShrineDismantle");
            }
        }

        private void AddSkill(string id)
        {
            try { player.TryAddSkill(id); }
            catch (Exception exception)
            {
                Debug.LogWarning("[SHRINE] Could not grant " + id + ": " + exception.Message);
            }
        }

        private void RemoveSkill(string id)
        {
            try { player.TryRemoveSkill(id); }
            catch (Exception exception)
            {
                Debug.LogWarning("[SHRINE] Could not hide " + id + ": " + exception.Message);
            }
        }

        public override void ScriptUnload()
        {
            ShrineRuntime.Reset();
            player = null;
            base.ScriptUnload();
        }
    }
}
