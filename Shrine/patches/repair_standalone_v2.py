#!/usr/bin/env python3
"""Repair standalone spell visuals, point/gesture direction, and weak-mode reliability."""
from pathlib import Path
import sys

src=Path(sys.argv[1]) if len(sys.argv)>1 else Path("Shrine/src")

def replace_exact(path,old,new):
    text=path.read_text()
    count=text.count(old)
    if count!=1:
        raise RuntimeError(f"{path.name}: expected 1 occurrence, found {count}: {old[:85]!r}")
    path.write_text(text.replace(old,new,1))

spell=src/"ShrineDismantleSpell.cs"
replace_exact(spell,
    "private float nextShot,lastTickTime,pressedSince;",
    "private float nextWeakShot,nextStrongShot,lastTickTime,pressedSince;")

body='''        internal void SelectedTick()
        {
            if (spellCaster == null || !object.ReferenceEquals(spellCaster.spellInstance, this))
            {
                if (pose) pose.Release();
                motion.Reset(); held = false; lastTickTime = 0f;
                return;
            }
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            RagdollHand hand = spellCaster.ragdollHand;
            if (!hand || !hand.playerHand || hand.playerHand.controlHand == null) return;
            if (trackedHand != hand)
            {
                trackedHand = hand;
                motion.Reset(); held = false; lastTickTime = 0f;
            }
            float now = Time.unscaledTime;
            float trigger = Mathf.Clamp01(hand.playerHand.controlHand.useAxis);
            // A light trigger pull selects Weak; a deliberately held, firm pull selects Strong.
            // A fresh full pull may still emit a weak flick during the first 0.18 seconds.
            bool pressed = trigger >= 0.12f && ShrineRuntime.CanWeak && !hand.grabbedHandle;
            if (!pressed)
            {
                if (pose) pose.Release();
                motion.Reset(); held = false; lastTickTime = 0f;
                return;
            }
            if (!held)
            {
                pressedSince = now;
                motion.Reset();
                lastTickTime = 0f;
                lastHeavy = false;
            }
            bool heavy = trigger >= 0.80f &&
                now - pressedSince >= 0.18f &&
                ShrineRuntime.CanStrongDismantle;
            if (heavy != lastHeavy)
            {
                motion.Reset();
                lastTickTime = 0f;
            }
            held = true; lastHeavy = heavy;
            if (pose) pose.Request(hand, true, heavy);

            float dt = lastTickTime <= 0f ? 0f : now - lastTickTime;
            lastTickTime = now;
            Vector3 indexDirection = hand.PointDir;
            if (indexDirection.sqrMagnitude < 0.4f) return;
            indexDirection.Normalize();
            // Track the hand's motion from its index-finger side, not the palm.
            Vector3 trackedTip = hand.transform.position + indexDirection * 0.12f;
            motion.Step(trackedTip, dt);

            if (now - pressedSince < 0.04f) return;
            if (now < (heavy ? nextStrongShot : nextWeakShot)) return;

            Vector3 axis;
            // Weak: minimal true movement (~8mm). Strong: noticeable swing (~55mm).
            if (!motion.TryGetCutAxis(heavy ? 0.18f : 0.055f,
                                      heavy ? 0.055f : 0.008f, out axis)) return;
            // The projectile travels along the extended index finger like a hand-sword.
            // Movement across that finger supplies the orientation of the cut plane.
            Vector3 planarAxis = Vector3.ProjectOnPlane(axis, indexDirection);
            if (planarAxis.sqrMagnitude < 0.012f) return;
            Vector3 origin = hand.transform.position + indexDirection * 0.17f;
            ShrineDismantleProjectile.Spawn(origin, indexDirection, planarAxis.normalized, heavy);
            if (heavy) nextStrongShot = now + 0.675f; // 25% shorter than 0.90s.
            else nextWeakShot = now + 0.14f; // independent, faster Weak cooldown.
            motion.Reset();
        }
'''
s=spell.read_text()
start=s.index('        internal void SelectedTick()')
end=s.index('        public override void Unload()', start)
spell.write_text(s[:start]+body+s[end:])

proj=src/"ShrineDismantleProjectile.cs"
replace_exact(proj, "private static Material sharedWhite;", "private static Material sharedEdge;")
replace_exact(proj,
    'Shader shader = Shader.Find("Unlit/Color");\n            if (!shader) shader = Shader.Find("Sprites/Default");',
    'Shader shader = Shader.Find("Sprites/Default");\n            if (!shader) shader = Shader.Find("Unlit/Color");')
replace_exact(proj,
    'if (!sharedWhite) { sharedWhite = new Material(shader); sharedWhite.color = Color.white; }\n                if (!sharedBlack) { sharedBlack = new Material(shader); sharedBlack.color = Color.black; }\n                outside = BuildLine("SHRINE pale edge", sharedWhite,\n                    heavy ? 0.055f : 0.032f);\n                inside = BuildLine("SHRINE black core", sharedBlack,\n                    heavy ? 0.037f : 0.020f);',
    'if (!sharedEdge) { sharedEdge = new Material(shader); sharedEdge.color = new Color(0.16f, 0.17f, 0.19f, 0.75f); }\n                if (!sharedBlack) { sharedBlack = new Material(shader); sharedBlack.color = new Color(0.015f, 0.015f, 0.025f, 0.99f); }\n                outside = BuildLine("SHRINE muted outline", sharedEdge,\n                    heavy ? 0.013f : 0.009f);\n                inside = BuildLine("SHRINE narrow black slash", sharedBlack,\n                    heavy ? 0.009f : 0.006f);')
replace_exact(proj,"line.endWidth = width * 0.65f;", "line.endWidth = width * 0.82f;")
replace_exact(proj,"line.numCapVertices = 2;", "line.numCapVertices = 0;")

(src/"ShrineSpellIcons.cs").write_text('''using System;
using System.IO;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    // Load both actual supplied PNGs into the two catalog items. The earlier
    // standalone strip accidentally removed this step, leaving Dismantle blank.
    internal static class ShrineSpellIcons
    {
        private static Sprite cleave, dismantle;
        private static bool loggedCleave, loggedDismantle;
        private static bool errorCleave, errorDismantle;
        public static void Apply(string root)
        {
            if (string.IsNullOrEmpty(root)) return;
            if (!cleave) cleave = Load(root, "Cleave", ref errorCleave);
            if (!dismantle) dismantle = Load(root, "Dismantle", ref errorDismantle);
            Register("SpellCleaveNomad", cleave, ref loggedCleave);
            Register("SpellShrineDismantle", dismantle, ref loggedDismantle);
        }

        private static Sprite Load(string root, string name, ref bool errorLogged)
        {
            try
            {
                string path = Path.Combine(root, "Icons/SHRINE_" + name + "_512.png");
                byte[] bytes = File.ReadAllBytes(path);
                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                texture.filterMode = FilterMode.Bilinear;
                texture.wrapMode = TextureWrapMode.Clamp;
                Type t = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule");
                if (t == null) throw new MissingMemberException("ImageConversionModule unavailable");
                MethodInfo m = t.GetMethod("LoadImage", BindingFlags.Public|BindingFlags.Static,
                    null, new [] { typeof(Texture2D), typeof(byte[]), typeof(bool) }, null);
                if (m == null) throw new MissingMethodException("ImageConversion.LoadImage");
                if (!(bool)m.Invoke(null, new object[] { texture, bytes, false }))
                    throw new InvalidDataException("Image decoding failed");
                texture.name = "SHRINE " + name + " Wheel Icon";
                Debug.Log("[SHRINE COMBAT TEST] Loaded " + name + " icon: " +
                    texture.width + "x" + texture.height);
                return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f), 100f);
            }
            catch (Exception e)
            {
                if (!errorLogged) Debug.LogWarning("[SHRINE COMBAT TEST] " + name +
                    " icon load failed: " + e);
                errorLogged = true;
                return null;
            }
        }

        private static void Register(string id, Sprite sprite, ref bool logged)
        {
            if (!sprite) return;
            ItemData item = Catalog.GetData<ItemData>(id);
            if (item == null) return;
            item.icon = sprite;
            item.closeUpIcon = sprite;
            if (!logged) Debug.Log("[SHRINE COMBAT TEST] Registered image for " + id);
            logged = true;
        }
    }
}
''')

grant=src/"ShrineCombatTestGrant.cs"
s=grant.read_text()
replace_exact(grant,
    "private float nextReport;",
    "private float nextReport;\n        private float nextIcons;\n        private string modRoot;")
replace_exact(grant,
    'base.ScriptLoaded(modData);\n            Debug.Log("[SHRINE COMBAT TEST] v1 loaded.',
    'base.ScriptLoaded(modData);\n            modRoot=modData.fullPath;\n            nextIcons=0f;\n            Debug.Log("[SHRINE COMBAT TEST] v2 loaded.')
replace_exact(grant,
    "base.ScriptUpdate();\n            Creature player=",
    "base.ScriptUpdate();\n            if (Time.unscaledTime >= nextIcons)\n            {\n                nextIcons = Time.unscaledTime + 2f;\n                ShrineSpellIcons.Apply(modRoot);\n            }\n            Creature player=")

assert 'Vector3 indexDirection = hand.PointDir' in spell.read_text()
assert 'nextStrongShot = now + 0.675f' in spell.read_text()
assert 'nextWeakShot = now + 0.14f' in spell.read_text()
assert 'Color.white' not in proj.read_text()
assert (src/'ShrineSpellIcons.cs').is_file()
print('v2 standalone patch: index-finger aim, independent weak/strong rate, charcoal slim slash, PNG icon loader')
