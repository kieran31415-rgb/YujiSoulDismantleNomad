from pathlib import Path
import sys
p=Path(sys.argv[1]) if len(sys.argv)>1 else Path("Shrine/src/ShrineRuntime.cs")
s=p.read_text(encoding="utf-8")
def patch(old,new,what):
    global s
    if s.count(old)!=1:raise SystemExit("Unexpected Runtime source: "+what)
    s=s.replace(old,new)
patch("private readonly ShrineCleaveWheelGate cleaveWheel = new ShrineCleaveWheelGate();",
"""private readonly ShrineCleaveWheelGate cleaveWheel = new ShrineCleaveWheelGate();
        private Creature cleaveSkillOwner;
        private bool cleaveGranted;
        private bool cleavePurgedOnLock;
        private float nextCleaveSync;
        private float nextFingerCheck;""","state fields")
patch("cleaveWheel.Tick(CanWeak);",
"""// Skill ownership must match actual possession; wheel hiding alone was
            // insufficient because Cleave used isDefaultSkill=true.
            if (Time.unscaledTime >= nextCleaveSync)
            {
                nextCleaveSync = Time.unscaledTime + 0.35f;
                UpdateCleaveOwnership();
            }
            // The custom mesh may not exist at ItemModule.OnItemLoaded time
            // if the mod startup order has not yet established ModRoot.
            if (Time.unscaledTime >= nextFingerCheck)
            {
                nextFingerCheck = Time.unscaledTime + 1.0f;
                RefreshFingerModels();
            }
            cleaveWheel.Tick(CanWeak);""","update sequence")
needle="        private void Regenerate(Creature p,float dt)"
addition="""        // Cleave is no longer a default skill in its SpellData JSON. Use the
        // game's supported skill API to grant it only during Incarnation.
        private void UpdateCleaveOwnership()
        {
            Creature player = Player.local == null ? null : Player.local.creature;
            if (player != cleaveSkillOwner)
            {
                if (cleaveGranted && cleaveSkillOwner)
                {
                    try { cleaveSkillOwner.TryRemoveSkill("CleaveNomad"); }
                    catch (Exception e) { Debug.LogWarning("[SHRINE] Old Cleave skill removal: " + e.Message); }
                }
                cleaveSkillOwner = player;
                cleaveGranted = false;
                cleavePurgedOnLock = false;
            }
            if (!player) return;
            if (!CanWeak)
            {
                // Also purge a stale spell from a previous v0.3.8 save that
                // registered it as a default, even if SHRINE did not grant it.
                if (!cleavePurgedOnLock || cleaveGranted)
                {
                    try
                    {
                        player.TryRemoveSkill("CleaveNomad");
                        cleaveGranted = false;
                        cleavePurgedOnLock = true;
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning("[SHRINE] Cleave lock removal: " + e.Message);
                    }
                }
                return;
            }
            cleavePurgedOnLock = false;
            if (!cleaveGranted)
            {
                try
                {
                    cleaveGranted = player.TryAddSkill("CleaveNomad");
                    if (cleaveGranted)
                        Debug.Log("[SHRINE] Cleave granted for active Incarnation");
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[SHRINE] Cleave grant retry: " + e.Message);
                }
            }
        }

        // Defensive, visual-only fallback. This cannot repair an invalid
        // catalog/spawn entry but guarantees the OBJ swaps in after spawn
        // even if ItemModule.OnItemLoaded fired before SHRINE initialised.
        private void RefreshFingerModels()
        {
            if (string.IsNullOrEmpty(modPath)) return;
            string obj = Path.Combine(modPath, "Assets", "Shrine_Sukuna_Finger.obj");
            foreach (Item item in Item.allActive)
            {
                if (!item || item.itemId != "ShrineSukunaFinger") continue;
                try { ShrineFingerVisual.Apply(item, obj); }
                catch (Exception e)
                {
                    if (Time.unscaledTime - lastError > 8f)
                    {
                        lastError = Time.unscaledTime;
                        Debug.LogWarning("[SHRINE] Finger model activation: " + e.Message);
                    }
                }
            }
        }

"""
patch(needle,addition+needle,"methods anchor")
patch("Persist(); cleaveWheel.Restore(); RemoveAugments();",
"""Persist();
                if (cleaveSkillOwner && cleaveGranted)
                {
                    try { cleaveSkillOwner.TryRemoveSkill("CleaveNomad"); }
                    catch (Exception) { }
                }
                cleaveSkillOwner = null;
                cleaveGranted = false;
                cleaveWheel.Restore();
                RemoveAugments();""","unload")
p.write_text(s,encoding="utf-8")
assert 'TryAddSkill("CleaveNomad")' in s
assert 'TryRemoveSkill("CleaveNomad")' in s
print("Cleave runtime grant/removal & delayed finger visual check patched")
