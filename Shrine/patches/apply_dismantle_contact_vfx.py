from pathlib import Path
import sys
source = Path(sys.argv[1]) if len(sys.argv) > 1 else Path('Shrine/src/ShrineDismantleProjectile.cs')
text = source.read_text(encoding='utf-8')
old_begin = '''            if (!info.Valid) return;
            bool landed = false;
'''
new_begin = '''            if (!info.Valid) return;
            // Cleave's existing animated black/white slash and matching cut audio
            // are contact cosmetics, NOT damage. Send the original hit surface
            // and palm-motion cut axis BEFORE Zandatsu can sever/destroy the part.
            // The CleaveHitBus listeners draw along info.surfaceLine through the
            // collider; this is identical to Light/Strong Cleave's own renderer.
            // On a validated NPC contact it plays even if the damage adapter is
            // unavailable on Quest. No duplicate hit or artificial wound is made.
            try
            {
                if (strong)
                {
                    CleaveHitBus.Strong(info);
                    CleaveV1Cosmetics.PlayCut(hit.point);
                }
                else
                {
                    CleaveHitBus.Minor(info);
                    CleaveV1Cosmetics.PlayMinorCut(hit.point);
                }
            }
            catch (Exception effectError)
            {
                Debug.LogWarning("[SHRINE] Dismantle contact VFX unavailable: " +
                    effectError.Message);
            }
            bool landed = false;
'''
old_end = '''            if (!landed) return;
            if (strong)
            {
                CleaveV1Cosmetics.PlayCut(hit.point);
                CleaveHitBus.Strong(info);
            }
            else
            {
                CleaveV1Cosmetics.PlayMinorCut(hit.point);
                CleaveHitBus.Minor(info);
            }
'''
new_end = '''            // Cleave's exact slash ribbon and impact audio were already played
            // once at contact; no late replay after Zandatsu part destruction.
            if (!landed) return;
'''
if text.count(old_begin) != 1 or text.count(old_end) != 1:
    raise SystemExit('Refusing to patch unexpected/already-patched Dismantle source')
new = text.replace(old_begin, new_begin).replace(old_end, new_end)
assert new.count('CleaveHitBus.Strong(info);') == 1
assert new.count('CleaveHitBus.Minor(info);') == 1
assert new.index('CleaveHitBus.Strong(info);') < new.index('ZandatsuScript.TryCleave')
assert new.index('CleaveHitBus.Minor(info);') < new.index('CleaveNativeSwordSlash.TrySlash')
source.write_text(new, encoding='utf-8')
print('Patched Dismantle contact FX:', source)
