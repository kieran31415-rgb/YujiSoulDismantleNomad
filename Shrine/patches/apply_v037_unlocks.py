from pathlib import Path
import sys
root = Path(sys.argv[1]) if len(sys.argv)>1 else Path('Shrine/src')
progression = root/'ShrineProgression.cs'
runtime = root/'ShrineRuntime.cs'
dismantle = root/'ShrineDismantleSpell.cs'

def exactly(text, old, new, label):
    if text.count(old) != 1: raise SystemExit(label+' changed or already patched')
    return text.replace(old,new)

p=progression.read_text()
p=exactly(p,
 'public bool Permanent { get { return fingers == MaxFingers; } }',
 '''// Full 20F is NOT permanent. Permanent possession requires the future
        // 20F Bath ritual; there is deliberately no ritual implementation yet.
        public bool Permanent { get { return false; } }''','permanent')
p=exactly(p,
 'public bool StrongUnlocked { get { return fingers >= 10 && !Awakening; } }',
 '''public bool StrongCleaveUnlocked { get { return fingers >= 5 && !Awakening; } }
        public bool StrongDismantleUnlocked { get { return fingers >= 10 && !Awakening; } }
        // Reserved milestones only: future Fuga and the Bath / True Form routes
        // are NOT implemented by these unlock properties.
        public bool FugaMilestoneReached { get { return fingers >= 15 && !Awakening; } }
        public bool EndgameMilestoneReached { get { return fingers >= 20 && !Awakening; } }''','strong progression')
progression.write_text(p)
r=runtime.read_text()
r=exactly(r,
 'public static bool CanStrong { get { return IsActive && FingerCount >= 10; } }',
 '''// CanStrong is consumed by the already-compiled Cleave reflection bridge.
        // Keep this name stable: from 5F it gates Strong Cleave only.
        public static bool CanStrong { get { return IsActive && FingerCount >= 5; } }
        // Do NOT let the 5F Cleave change unlock ranged Strong Dismantle early.
        public static bool CanStrongDismantle { get { return IsActive && FingerCount >= 10; } }
        // Future-only milestone checks; no Fuga, Bath or true form are added here.
        public static bool FugaMilestoneReached { get { return FingerCount >= 15; } }
        public static bool EndgameMilestoneReached { get { return FingerCount >= 20; } }''','runtime gates')
runtime.write_text(r)
d=dismantle.read_text()
d=exactly(d,
 'bool heavy=trigger>=.80f && ShrineRuntime.CanStrong;',
 'bool heavy=trigger>=.80f && ShrineRuntime.CanStrongDismantle;','dismantle gate')
dismantle.write_text(d)
assert '50f' not in d and '50f' not in r
assert 'CanStrongDismantle' in d and 'FingerCount >= 5' in r
print('SHRINE progression gates updated (Cleave=5F, Dismantle=10F, no auto-permanent at 20F).')
