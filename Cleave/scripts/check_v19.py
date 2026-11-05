#!/usr/bin/env python3
"""Static tests for Cleave 1.9. Runtime Quest testing is still required."""
import json
from pathlib import Path

p=Path("Cleave")
root=lambda n:(p/n).read_text()
spell=root("src/CleaveSpell.cs")
minor=root("src/CleaveMinor.cs")
native=root("src/CleaveNativeSwordSlash.cs")
audio=root("src/CleaveV1Cosmetics.cs")
bleed=root("src/CleaveNativeBleeding.cs")
config=json.loads(root("Spells/Spell_Cleave.json"))
meta=json.loads(root("manifest.json"))
item=json.loads(root("Items/Item_Spell_Cleave.json"))
effect=json.loads(root("Effects/Effect_CleaveLongFleshSlash.json"))

assert meta["ModVersion"] in ("1.9.0", "1.10.0")
assert meta["Name"]==config["wheelDisplayName"]==item["displayName"] in ("Cleave 1.9", "Cleave 1.10")
assert config["minorPressureThreshold"]==0.05
assert config["minorInterval"]==0.25
assert config["fullPressureThreshold"]==0.98
assert "public float minorPressureThreshold = 0.05f;" in minor
assert "public float slashIntervalSeconds = 0.25f;" in minor
assert "public float minorPressureThreshold = 0.05f;" in spell
assert "public float minorInterval = 0.25f;" in spell
assert "Mathf.Clamp(minorPressureThreshold, 0.02f, 0.50f)" in spell
assert "minor.CanStrike(pressure)" in spell
assert "bool minorAdhered = !actualGrab && hasContact" in spell
assert "holdingMinor && minor.CanStrike(pressure)" in spell
assert "Time.time + Mathf.Clamp(slashIntervalSeconds" in minor
assert "pressure < strongPressureThreshold" in minor
assert "if (!armed || pressure < fullPressureThreshold" in spell
assert "ZandatsuScript.TryCleave(cut.creature, cut.part," in spell
assert "rearmPressureThreshold" in spell

assert effect["id"]=="CleaveLongFleshSlash"
modules=effect["modules"]
assert len(modules)==1
m=modules[0]
assert m["$type"]=="ThunderRoad.EffectModuleReveal, ThunderRoad"
assert m["maskTextureContainerAddress"]=="Bas.TextureContainer.RevealMask.FleshSlash"
assert m["platformFilter"]=="Windows, Android"
assert m["applyOn"]=="Target"
assert m["allowRagdollPart"] is True
assert m["minSize"]==0.1 and m["maxSize"]==0.18
assert m["revealData"][0]["widthMultiplier"]==1.0
assert m["revealData"][0]["heightMultiplier"]==2.5
assert '"CleaveLongFleshSlash"' in native
assert "hit.part.transform, strike, true, null, false" in native
assert "elongated.Play();" in native
assert "reveal.minSize = original.min" not in native
assert "hit.creature.Damage(strike);" in native
assert native.count("hit.creature.Damage(strike);")==1
assert "CleaveNativeBleeding.TryBleed(hit, bleedingSeconds);" in native
assert 'Catalog.GetData<EffectData>("SliceFleshChild")' in bleed

assert "private object lightAudio;" in audio
assert '"light-slash.wav"' in audio and '"heavy-slash.wav"' in audio
assert "public static void PlayMinorCut(Vector3 position)" in audio
assert "CleaveV1Cosmetics.PlayMinorCut(hit.position);" in minor
assert "CleaveV1Cosmetics.PlayCut(cut.position);" in spell
assert "displayed == \"Cleave 1.9\"" in audio
print("Cleave 1.9 low trigger / 4Hz / native long reveal / real blood / paired sounds: PASS")
