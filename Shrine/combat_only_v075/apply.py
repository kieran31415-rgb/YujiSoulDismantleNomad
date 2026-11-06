from pathlib import Path
p=Path("Shrine/src/src/Cleave/Combat/CleaveSpell.cs")
s=p.read_text()
old='''bool minorAdhered = !actualGrab && hasContact && follower &&
                follower.IsAdhered;'''
new='''// Repeated weak cuts can run throughout a valid magnetic attachment.
            // The old IsAdhered gate required full settling every frame,
            // interrupting the barrage during normal NPC/hand movement.
            bool minorAdhered = !actualGrab && hasContact && follower &&
                follower.Attached;'''
assert s.count(old)==1
s=s.replace(old,new)
old='''                bool validWeak = actualGrab
                    ? GrabContact(grabbedPart, palm, inward, out weakCut)
                    : follower.TryGetCutSurface(out weakCut.position,
                        out weakCut.outward);'''
new='''                bool validWeak = actualGrab
                    ? GrabContact(grabbedPart, palm, inward, out weakCut)
                    : follower.TryGetCutSurface(out weakCut.position,
                        out weakCut.outward);
                // A follower can be attached before it reports fully settled.
                // Its original contact is still the real NPC collider and
                // valid for native hits when a fresh surface isn't available.
                if (!validWeak && minorAdhered && weakCut.collider &&
                    weakCut.part && weakCut.creature==minorTarget)
                    validWeak=true;'''
assert s.count(old)==1
s=s.replace(old,new)
p.write_text(s)
print("v0.7.5: weak Cleave repeats during attached contact, not just settled adhesion")
