# Midas Touch spell — experimental Nomad 1.3.2 build

**Not yet Quest-tested.** Select Midas Touch on the spell wheel, hold cast and physically touch a target.
- Living NPC: gold appearance and lethal touch.
- Weapon, Item, or loose physics prop: gold material without deleting its physical shape.
- Small static props: golds only the contacted mesh; avoids converting terrain and entire levels.
- Gold resets when a pooled object is disabled; it is not saved across levels.
- Does not alter the original Golden Pan DLL or package its assets.

**Optional exact finish:** Install the original, unmodified **The Golden Pan (Nomad)** mod alongside this addon. Our spell tries to load the gold material from its existing prefab using a read-only reference. If that fails or the other mod is absent, this add-on creates gold-tinted high-metallic material copies from the target's own shaders.

This is a separate project from Yuji Soul Dismantle. Early spell registration, Android assembly load, and the material bridge still require on-device testing.