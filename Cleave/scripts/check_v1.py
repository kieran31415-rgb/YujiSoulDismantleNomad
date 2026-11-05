#!/usr/bin/env python3
"""Cleave V.1 cosmetic-only guardrails; separate from Quest runtime testing."""
import json
from pathlib import Path
old = Path("Cleave/src/CleaveSpell.cs").read_text()
new = Path("Cleave/src/CleaveV1Cosmetics.cs").read_text()
item = json.loads(Path("Cleave/Items/Item_Spell_Cleave.json").read_text())
spell = json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
manifest = json.loads(Path("Cleave/manifest.json").read_text())

assert manifest["Name"] in ("Cleave V.1", "Cleave 1.1", "Cleave 1.2", "Cleave 1.3", "Cleave 1.3.1", "Cleave 1.4", "Cleave 1.5", "Cleave 1.5.1", "Cleave 1.5.2", "Cleave 1.6", "Cleave 1.7", "Cleave 1.8", "Cleave 1.9", "Cleave 1.10")
assert manifest["ModVersion"] in ("1.0.0", "1.1.0", "1.2.0", "1.3.0", "1.3.1", "1.4.0", "1.5.0", "1.5.1", "1.5.2", "1.6.0", "1.7.0", "1.8.0", "1.9.0", "1.10.0")
assert spell["wheelDisplayName"] == item["displayName"] and "Cleave" in spell["wheelDisplayName"]
assert spell["id"] == "CleaveNomad" and item["id"] == "SpellCleaveNomad"
assert spell["fullPressureThreshold"] in (.85, .98)
assert spell["rearmPressureThreshold"] == .12
assert old.count("CleaveV1Cosmetics.PlayCut(cut.position);") == 1
assert old.index("if (!queued) return;") < old.index("CleaveV1Cosmetics.PlayCut(cut.position);")
assert "DropContact();" in old
for term in (
 "class CleaveV1Cosmetics : ThunderScript",
 "override void ScriptLoaded(ModManager.ModData modData)",
 "override void ScriptUpdate()",
 "override void ScriptUnload()",
 "playClipAtPoint.Invoke",
 "TryGetCutSurface",
 "FindAudioType(\"AudioClip\")",
 "LoadAudio(Path.Combine(root, \"Sounds\", \"heavy-slash.wav\"),",
 "LoadIcon(Path.Combine(root, \"Icons\", \"cleave-knife.png\"))",
 "FindObjectsOfType<WheelMenuSpell>()",
 "linkedId == \"SpellCleaveNomad\"",
 "iconMaterial.mainTexture = knifeTexture",
 "iconMaterial.renderQueue = 4000",
 "CleaveV1KnifeWheelIcon",
):
 if term == "TryGetCutSurface":
  assert term in old
 else: assert term in new, "Missing cosmetic: " + term
assert "UnGrab(" not in new and "IgnoreCollision(" not in new
assert spell["iconEffectId"] in ("SpellOrbGravity", "SpellOrbCleaveHidden")
assert item["iconEffectId"] == spell["iconEffectId"]
print("Cleave V.1 preflight: PASS (icon is runtime overlay, not an addressable)")
