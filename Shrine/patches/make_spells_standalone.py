#!/usr/bin/env python3
"""Compile ONLY the two combat spells + Cleave/Zandatsu bridge. No finger/Incarnation code."""
from pathlib import Path
import sys
src=Path(sys.argv[1]) if len(sys.argv)>1 else Path("Shrine/src")
keep={"Shrine.csproj","ShrineMotion.cs","ShrineDismantleSpell.cs","ShrineDismantleProjectile.cs"}
removed=[]
for p in src.iterdir():
    if p.is_file() and p.suffix==".cs" and p.name not in keep:
        removed.append(p.name)
        p.unlink()
(src/"ShrineRuntime.cs").write_text("""namespace ShrineNomad
{
    // Combat-test compatibility only. Never reads fingers or saves.
    // All checks intentionally always return true.
    internal static class ShrineRuntime
    {
        public static bool CanWeak { get { return true; } }
        public static bool CanStrong { get { return true; } }
        public static bool CanStrongDismantle { get { return true; } }
    }
}
""")
(src/"ShrineCombatTestGrant.cs").write_text("""using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    // Independent of the SHRINE finger / awakening / Incarnation system.
    public sealed class ShrineCombatTestGrant : ThunderScript
    {
        private Creature previous;
        private bool cleaveGranted, dismantleGranted;
        private float nextAttempt;
        private float nextReport;
        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            Debug.Log("[SHRINE COMBAT TEST] v1 loaded. Both spell modes enabled; no fingers, no Incarnation.");
        }
        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            Creature player=Player.local==null ? null : Player.local.creature;
            if (player != previous)
            {
                previous=player;
                cleaveGranted=false;
                dismantleGranted=false;
                nextAttempt=0f;
                Debug.Log("[SHRINE COMBAT TEST] Player changed: "+(player ? "present" : "not yet present"));
            }
            if (!player || Time.unscaledTime < nextAttempt) return;
            if (cleaveGranted && dismantleGranted) return;
            nextAttempt=Time.unscaledTime+3f;
            if (!cleaveGranted)
            {
                try
                {
                    cleaveGranted=player.TryAddSkill("CleaveNomad");
                    if (Time.unscaledTime>=nextReport || cleaveGranted)
                        Debug.Log("[SHRINE COMBAT TEST] TryAddSkill(CleaveNomad)="+cleaveGranted);
                }
                catch(Exception ex)
                {
                    Debug.LogWarning("[SHRINE COMBAT TEST] Cleave grant exception: "+ex);
                }
            }
            if (!dismantleGranted)
            {
                try
                {
                    dismantleGranted=player.TryAddSkill("ShrineDismantle");
                    if (Time.unscaledTime>=nextReport || dismantleGranted)
                        Debug.Log("[SHRINE COMBAT TEST] TryAddSkill(ShrineDismantle)="+dismantleGranted);
                }
                catch(Exception ex)
                {
                    Debug.LogWarning("[SHRINE COMBAT TEST] Dismantle grant exception: "+ex);
                }
            }
            if (Time.unscaledTime>=nextReport) nextReport=Time.unscaledTime+15f;
        }
    }
}
""")
assert (src/"ShrineDismantleSpell.cs").exists()
assert (src/"ShrineDismantleProjectile.cs").exists()
assert (src/"ShrineMotion.cs").exists()
assert (src/"ShrineCombatTestGrant.cs").exists()
assert not (src/"ShrineProgression.cs").exists()
assert not (src/"ShrineFingerEdible.cs").exists()
assert not (src/"ShrineIncarnationSpell.cs").exists()
print("STRIPPED NON-COMBAT SHRINE FILES:",",".join(removed))
print("STANDALONE SPELL SOURCE READY; always-on weak+strong gates, independent spell grants")
