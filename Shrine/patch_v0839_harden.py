#!/usr/bin/env python3
"""Last v0.8.39 lifecycle hardening.
- A real NPC may grab the attacker's fingers while grip is pressed; allow
  the locked Strong grip cut to resolve on that tick.
- If clothing hides ALL skin while equipping, don't permanently exhaust the
  ink rebuild retry budget.
"""
from pathlib import Path
r=Path("Shrine/src/src")
p=r/"Dismantle/Combat/ShrineDismantleSpell.cs";s=p.read_text()
a="hand.playerHand.controlHand==null || hand.grabbedHandle)"
b="hand.playerHand.controlHand==null ||\n                (hand.grabbedHandle && mode!=CastMode.Aiming))"
assert s.count(a)==1,(p,a,s.count(a))
p.write_text(s.replace(a,b,1))
p=r/"Shared/ShrineFallenMarkings.cs";s=p.read_text()
a="            if (!built && attempts < 4 && UnityEngine.Time.unscaledTime >= retryAfter)"
b="""            // Wardrobe changes can temporarily disable every skin renderer.
            // Never permanently abandon the bands after four quick misses.
            if(!built && attempts>=4 && Time.unscaledTime>=retryAfter)
            {
                attempts=0;
                retryAfter=Time.unscaledTime+4f;
            }
            if (!built && attempts < 4 && UnityEngine.Time.unscaledTime >= retryAfter)"""
assert s.count(a)==1,(p,a,s.count(a))
p.write_text(s.replace(a,b,1))
print("Quest v0.8.39 lifecycle and grip checks hardened")
