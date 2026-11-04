#!/usr/bin/env python3
"""Cleave 1.5: native sword-hit context, palm-up contact, blood and fallback.
These checks cannot replace Quest in-game native effect testing.
"""
import json
from pathlib import Path

core=Path("Cleave/src/CleaveSpell.cs").read_text()
minor=Path("Cleave/src/CleaveMinor.cs").read_text()
blood=Path("Cleave/src/CleaveBloodWounds.cs").read_text()
native=Path("Cleave/src/CleaveNativeSwordSlash.cs").read_text()
meta=json.loads(Path("Cleave/manifest.json").read_text())
config=json.loads(Path("Cleave/Spells/Spell_Cleave.json").read_text())
assert meta["ModVersion"] in ("1.5.0", "1.5.1")
assert config["fullPressureThreshold"] == .98
assert config["rearmPressureThreshold"] == .12
assert 'public bool nativeWoundEffect;' in minor
assert 'CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit)' in minor
assert 'CleaveHitBus.TryPrepareMinor(ref hit)' in minor
assert minor.index('CleaveHitBus.TryPrepareMinor(ref hit)') < minor.index('CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit)')
assert minor.index('CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit)') < minor.index('CleaveHitBus.Minor(hit);')
assert 'Vector3.Cross(outward, Vector3.up)' in minor
assert 'Vector3.Cross(outward, Vector3.right)' in minor
assert 'public sealed class CleaveNativeSwordSlash : ThunderScript' in native
for token in (
    'DamagerData>("AxeSlashMassive")',
    'MaterialData>("Blade")',
    'new DamageStruct(',
    'DamageType.Slash',
    'hitRagdollPart = hit.part',
    'damager = hasDamager ? nativeDamager : null',
    'pushLevel = 0',
    'CollisionInstance strike = new CollisionInstance(wound)',
    'contactPoint = hit.position',
    'contactNormal = normal',
    'targetCollider = hit.collider',
    'targetColliderGroup = group',
    'Quaternion.LookRotation(-normal, tangent)',
    'hit.creature.Damage(strike)',
    'strike.SpawnEffect(bladeMaterial, npcMaterial,',
    'EffectReveal',
    'hit.nativeWoundEffect = includesNativeReveal',
    'effect.Play();',
):
    assert token in native, 'Missing native sword invariant: '+token
assert 'if (!hit.nativeWoundEffect && !mark) return;' in blood
assert 'hit.nativeWoundEffect' in blood
assert 'nativeSwordEffect' in blood
assert '(!w.nativeSwordEffect && !w.mark)' in blood
assert 'if (minor.CanStrike(pressure))' in core
assert 'if (!actualGrab && !adhered) return;' in core
# Palm-facing gate must remain absent in the capture logic
assert 'minimumFacing' not in core
assert 'normalDistance > pullAwayNormalDistance' in core
assert 'ZandatsuScript.TryCleave(' not in native
assert 'hand.UnGrab(' not in native
assert 'Physics.IgnoreCollision' not in native
print("Cleave 1.5 native sword-hit / palm-up / wound checks: PASS")
