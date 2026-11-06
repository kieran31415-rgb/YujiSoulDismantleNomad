"""v0.7.8: restore Fallen-only skill unlocking and remove superseded combat code.

Run after v0.7.7 against the expanded, single-class-per-file C# source tree.
The current attack cadence, impact geometry and Dismantle implementation are kept.
"""
from pathlib import Path
import shutil

source = Path('Shrine/src/src')
patch = Path('Shrine/combat_only_v078')
assert source.is_dir() and patch.is_dir()

for name, relative in (
    ('ShrineRuntime.cs', 'Shared/ShrineRuntime.cs'),
    ('ShrineAbilityGate.cs', 'Shared/ShrineAbilityGate.cs'),
    ('CleaveMinor.cs', 'Cleave/Combat/CleaveMinor.cs'),
):
    shutil.copy2(patch / name, source / relative)

# The test-only auto-unlocking script and disabled finger prototype do not
# belong in the compiled Incarnation-gated build.
for name in (
    'Shared/ShrineCombatTestGrant.cs',
    'Shared/ShrineFingerEdible.cs',
    'Shared/ShrineFingerVisual.cs',
):
    path = source / name
    assert path.exists(), path
    path.unlink()

p = source / 'Cleave/Combat/CleaveSpell.cs'
s = p.read_text()

def replace_once(old, new):
    global s
    assert s.count(old) == 1, 'Unexpected CleaveSpell source: ' + repr(old[:80])
    s = s.replace(old, new)

replace_once('''        // The sample's nine individual onsets determine cadence, not a fixed rate.
        // Retained for compatibility with legacy spell catalog JSON.
        public float minorInterval = 0f;
''', '')
replace_once('''        // Weak hits scatter from the very FIRST strike. No wind-up timer.
        public float minorScatterDelay = 0f;
''', '''        // Every Weak Cleave scatters immediately around the contact point.
''')
replace_once('''        private float triggerPressAt = -100f;
''', '')
replace_once('''                triggerPressAt = Time.time;
''', '')
replace_once('''            triggerPressAt = -100f;
''', '')
replace_once('''            // Prevent the legacy 0.25s JSON interval from vetoing 80ms
            // sound onsets. The nine-onset cadence owns rate limiting.
            minor.slashIntervalSeconds = 0f;
''', '''            // The nine audio onsets own attack rate; no second rate limiter.
''')
replace_once('''            // CleaveMinor sees a virtual binary input: pressure no longer
            // selects attack strength, even when the controller is at 100%.
            minor.ObservePressure(minorEnabled ? 0.5f : 0f);
''', '')
replace_once('''            // Count only continuous trigger contact with the SAME
            // creature. The short double-tap detection window does not
            // postpone the half-second flurry timer.
''', '''            // Each hold tracks one creature; cadence begins with its first hit.
''')
replace_once('''            minor.Reset();
''', '')
p.write_text(s)

runtime = (source / 'Shared/ShrineRuntime.cs').read_text()
gate = (source / 'Shared/ShrineAbilityGate.cs').read_text()
minor = (source / 'Cleave/Combat/CleaveMinor.cs').read_text()
assert 'IsActive = !IsActive' in runtime
assert 'TryRemoveSkill' in gate and 'TryAddSkill' in gate
assert 'CleaveWeakCadence' in s and 'TryScatterMinor' in s
assert 'nextHitAt' not in minor and 'slashIntervalSeconds' not in minor
assert not any(source.rglob('*CombatTestGrant*.cs'))
print('v0.7.8: Fallen gating restored; old always-on grant, finger prototype and fixed-rate leftovers removed')
