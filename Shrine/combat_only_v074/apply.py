"""Temporary combat-only Quest build. No finger progression or gating."""
from pathlib import Path
root=Path("Shrine/src/src/Shared")
p=root/"ShrineRuntime.cs"
p.write_text("""namespace ShrineNomad {
 internal static class ShrineRuntime {
   public static bool IsActive { get { return true; } }
   public static bool CanWeak { get { return true; } }
   public static bool CanStrong { get { return true; } }
   public static bool CanStrongDismantle { get { return true; } }
   public static string ModRoot { get; set; }
   public static int FingerCount { get { return 20; } }
   public static void ToggleIncarnation() { UnityEngine.Debug.Log("[SHRINE COMBAT TEST] Combat always enabled"); }
   public static void Reset() {}
   public static bool RegisterConsumedFinger() { return false; }
 }
}
""")
p=root/"ShrineCombatTestGrant.cs"
p.write_text("""using System;
using ThunderRoad;
using UnityEngine;
namespace ShrineNomad {
 public sealed class ShrineCombatTestGrant : ThunderScript {
   private Creature player;
   private float nextSync,nextIcons;
   private string modRoot;
   public override void ScriptLoaded(ModManager.ModData data) {
     base.ScriptLoaded(data);
     modRoot=data.fullPath; ShrineRuntime.ModRoot=modRoot;
   }
   public override void ScriptUpdate() {
     base.ScriptUpdate();
     if(Time.unscaledTime>=nextIcons) {
       nextIcons=Time.unscaledTime+2f; ShrineSpellIcons.Apply(modRoot);
     }
     Creature current=Player.local==null?null:Player.local.creature;
     if(player!=current){player=current;nextSync=0f;}
     if(!player||Time.unscaledTime<nextSync)return;
     nextSync=Time.unscaledTime+2f;
     // Grant all three without checking finger counts or Incarnation.
     TryGrant("ShrineIncarnation");
     TryGrant("CleaveNomad");
     TryGrant("ShrineDismantle");
   }
   private void TryGrant(string id) {
     try { player.TryAddSkill(id); }
     catch(Exception e) { Debug.LogWarning("[SHRINE COMBAT TEST] Grant "+id+": "+e.Message); }
   }
 }
}
""")
print("Combat-only source: always unlocked; finger saving and gating disabled.")
