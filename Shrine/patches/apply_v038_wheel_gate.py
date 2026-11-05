from pathlib import Path
import sys
root = Path(sys.argv[1]) if len(sys.argv)>1 else Path('Shrine/src')
runtime = root/'ShrineRuntime.cs'
text = runtime.read_text(encoding='utf-8')
replacements = [
('private readonly ShrineMarkings marks = new ShrineMarkings();',
 'private readonly ShrineMarkings marks = new ShrineMarkings();\n        private readonly ShrineCleaveWheelGate cleaveWheel = new ShrineCleaveWheelGate();'),
('if(Time.unscaledTime>=nextIcons) { nextIcons=Time.unscaledTime+2f;ShrineSpellIcons.Apply(modPath); }',
 'if(Time.unscaledTime>=nextIcons) { nextIcons=Time.unscaledTime+2f;ShrineSpellIcons.Apply(modPath); }\n            // Spell-wheel visibility is independent of spell casting; prevent\n            // Cleave showing before/without active possession.\n            cleaveWheel.Tick(CanWeak);'),
('Persist(); RemoveAugments();',
 'Persist(); cleaveWheel.Restore(); RemoveAugments();')
]
for old,new in replacements:
    if text.count(old)!=1:
        raise SystemExit('Unexpected ShrineRuntime source for: '+old[:65])
    text=text.replace(old,new)
needle = '        private void Regenerate(Creature p,float dt)'
if text.count(needle)!=1: raise SystemExit('LateUpdate insertion anchor missing')
text=text.replace(needle, '''        // Executes after ordinary wheel/UI updates, so Cleave 1.10's
        // separate cosmetic knife icon cannot remain visible when locked.
        private void LateUpdate()
        {
            if (initialised && current==this)
                cleaveWheel.SuppressKnifeIconWhenLocked(!CanWeak);
        }
'''+needle)
runtime.write_text(text,encoding='utf-8')
print('Patched ShrineRuntime Cleave visibility gate.')
