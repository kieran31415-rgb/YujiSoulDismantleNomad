#!/usr/bin/env python3
"""SHRINE v0.4.1: apply fixes after successful v0.4.0 source merge."""
from pathlib import Path
import sys

shrine=Path(sys.argv[1]) if len(sys.argv)>1 else Path("Shrine/src")
cleave=Path(sys.argv[2]) if len(sys.argv)>2 else Path("Cleave/src")

def patch(path, replacements):
    text=path.read_text(encoding="utf-8")
    for label,old,new in replacements:
        count=text.count(old)
        if count!=1:raise RuntimeError(f"{path} {label}: {count} anchors")
        text=text.replace(old,new,1)
    path.write_text(text,encoding="utf-8")

patch(shrine/"ShrineFingerVisual.cs",[
("native material acquisition",
'''            if (sharedMesh == null) Import(objPath);
            if (sharedMesh == null || sharedMaterials == null) return;''',
'''            if (sharedMesh == null)
            {
                Material nativeMaterial = null;
                foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer && renderer.sharedMaterial)
                    {
                        nativeMaterial = renderer.sharedMaterial;
                        break;
                    }
                }
                Import(objPath, nativeMaterial);
            }
            if (sharedMesh == null || sharedMaterials == null) return;'''),
("import signature","private static void Import(string path)","private static void Import(string path, Material nativeMaterial)"),
("Quest-compatible shader",
'''                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (!shader) shader = Shader.Find("Unlit/Texture");
                if (!shader) throw new InvalidOperationException("No usable lit/unlit shader for SHRINE finger");
                var material = new Material(shader);
                material.name = "SHRINE Sukuna Finger FBX Paint";
                material.color = Color.white;
                material.mainTexture = image;
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", image);
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);''',
'''                // Do not look up PC/URP Lit by name on Quest. Inherit the
                // already-usable material from this native food item's mesh.
                Material material;
                if (nativeMaterial != null && nativeMaterial.shader != null &&
                    nativeMaterial.shader.isSupported)
                    material = new Material(nativeMaterial);
                else
                {
                    Shader fallback=Shader.Find("Sprites/Default");
                    if (!fallback || !fallback.isSupported)
                        fallback=Shader.Find("Unlit/Texture");
                    if (!fallback || !fallback.isSupported)
                        throw new InvalidOperationException("No supported Quest finger shader");
                    material=new Material(fallback);
                }
                material.name="SHRINE Sukuna Finger (native material)";
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex",image);
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap",image);
                if (material.HasProperty("_BaseColorMap")) material.SetTexture("_BaseColorMap",image);
                if (material.HasProperty("_Color")) material.SetColor("_Color",Color.white);
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor",Color.white);
                if (material.HasProperty("_MainTex")) material.mainTexture=image;''')])

patch(shrine/"ShrineRuntime.cs",[
("split grants","        private bool combatGranted;",
'''        private bool cleaveGranted;
        private bool dismantleGranted;'''),
("creature switch",
'''                incarnationGranted=false;
                combatGranted=false;
                incarnationLockCleaned=false;''',
'''                incarnationGranted=false;
                cleaveGranted=false;
                dismantleGranted=false;
                incarnationLockCleaned=false;'''),
("independent grants",
'''                if (!combatLockCleaned || combatGranted)
                {
                    Revoke(player,"CleaveNomad");
                    Revoke(player,"ShrineDismantle");
                    combatGranted=false;
                    combatLockCleaned=true;
                }
            }
            else if (!combatGranted)
            {
                combatLockCleaned=false;
                bool cleave=Grant(player,"CleaveNomad");
                bool dismantle=Grant(player,"ShrineDismantle");
                combatGranted=cleave && dismantle;
            }''',
'''                if (!combatLockCleaned || cleaveGranted || dismantleGranted)
                {
                    Revoke(player,"CleaveNomad");
                    Revoke(player,"ShrineDismantle");
                    cleaveGranted=false;
                    dismantleGranted=false;
                    combatLockCleaned=true;
                }
            }
            else
            {
                combatLockCleaned=false;
                if (!cleaveGranted) cleaveGranted=Grant(player,"CleaveNomad");
                if (!dismantleGranted) dismantleGranted=Grant(player,"ShrineDismantle");
            }'''),
("progress before wheel",
'''            // Spell-wheel visibility is independent of spell casting; prevent''',
'''            bool oldActive=state.Active;
            state.Tick(dt);
            // Spell-wheel visibility is independent of spell casting; prevent'''),
("single progress tick",
'''            bool oldActive=state.Active;
            state.Tick(dt);
            if (state.Awakening && !firstAudioStarted)''',
'''            if (state.Awakening && !firstAudioStarted)''')])

patch(shrine/"ShrineProgression.cs",[
("immediate linear-time regeneration",
'''        public float RegenDelay { get { return 5f - 4.5f * FingerRatio; } }
        public float HealFractionPerSecond { get { return .05f + .15f * FingerRatio; } }
        public float FullHealSeconds { get { return 1f / HealFractionPerSecond; } }
        public float WoundFadeSeconds { get { return 7.5f - 6f * FingerRatio; } }''',
'''        // Healing starts immediately; time to heal an entire HP pool
        // and to clear wounds is 8s at one finger, 1.5s at twenty.
        public float RegenDelay { get { return 0f; } }
        public float FullHealSeconds { get { return 8f - 6.5f * FingerRatio; } }
        public float HealFractionPerSecond { get { return 1f / FullHealSeconds; } }
        public float WoundFadeSeconds { get { return FullHealSeconds; } }''')])

patch(cleave/"CleaveSpell.cs",[
("strong Cleave unlock",
'''            if (!armed || pressure < fullPressureThreshold ||
                Time.time < nextFullCut) return;

            // Pre-held trigger''',
'''            if (!armed || pressure < fullPressureThreshold ||
                Time.time < nextFullCut) return;
            if (!ShrineRuntime.CanStrong) return; // Strong requires five fingers

            // Pre-held trigger''')])

patch(shrine/"ShrineDismantleSpell.cs",[
("selection driver reuse",
'''            driver=caster.gameObject.AddComponent<ShrineDismantleSelectionDriver>();
            driver.Bind(this,caster);
            pose=caster.gameObject.AddComponent<ShrineDismantleHandPose>();''',
'''            if (driver) UnityEngine.Object.Destroy(driver);
            if (pose) { pose.Release(); UnityEngine.Object.Destroy(pose); }
            motion.Reset(); held=false; lastFrame=-1; trackedHand=null;
            driver=caster.gameObject.AddComponent<ShrineDismantleSelectionDriver>();
            driver.Bind(this,caster);
            pose=caster.gameObject.AddComponent<ShrineDismantleHandPose>();'''),
("real palm movement",
'''            motion.Step(hand.playerHand.transform.position,dt);''',
'''            Vector3 trackedPalm=hand.palmCollider
                ? hand.palmCollider.bounds.center : hand.playerHand.transform.position;
            motion.Step(trackedPalm,dt);''')])

patch(shrine/"ShrineDismantleProjectile.cs",[
("projectile spawn gate",
'''            if (direction.sqrMagnitude < 0.4f || cut.sqrMagnitude < 0.05f) return;
            GameObject go''',
'''            if (!ShrineRuntime.CanWeak || (isStrong && !ShrineRuntime.CanStrongDismantle)) return;
            if (direction.sqrMagnitude < 0.4f || cut.sqrMagnitude < 0.05f) return;
            GameObject go'''),
("in-flight gate",
'''        private void Update()
        {
            if (Time.time > expiry)''',
'''        private void Update()
        {
            if (!ShrineRuntime.CanWeak || (strong && !ShrineRuntime.CanStrongDismantle))
            { Destroy(gameObject); return; }
            if (Time.time > expiry)''')])

print("v0.4.1 patches applied")
