using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using ThunderRoad.Skill.Spell;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Lightning is instant: the game decides what a bolt hits the moment it is cast and draws it as a short flash. So
    /// a bolt can't hang in the air; there's nothing left of it to hold once it has been spent. While Infinity is up a
    /// bolt aimed at you reaches the edge of Infinity, never touches you, and dies there: it crackles against the shell
    /// (in Infinity's slowed time, so the crackle lingers) and fizzles out. Nothing is stored, so nothing is fired
    /// again later, whether you move or drop Infinity.
    ///
    /// Enemy bolts: an invisible copy of your hitbox (a little bigger than the shell, on a layer nothing physically
    /// touches) sits on their bolt rays while an enemy is casting, so their bolt hits that instead of you; the game
    /// draws it to that point and it does nothing there. The Thunderbolt (the big thrown bolt) locks on and strikes in
    /// the same instant it's thrown, so that throw is intercepted and drawn from their hand to the shell instead.
    /// </summary>
    internal static class InfinityLightning
    {
        private static int layer = -1;
        private static GameObject root;
        private static readonly List<Collider> proxies = new List<Collider>();
        private static readonly List<Collider> proxySources = new List<Collider>();
        private static readonly HashSet<Collider> proxySet = new HashSet<Collider>();
        private static Creature proxiesFor;
        private static int proxyCount;
        private static readonly HashSet<SpellCastLightning> hooked = new HashSet<SpellCastLightning>();
        private static readonly Dictionary<SpellCastLightning, float> lastCrackle = new Dictionary<SpellCastLightning, float>();
        private static float nextScan;
        private static FieldInfo boltIndexField;
        private const float ProxyMargin = 0.07f;    // the copy sits this far outside the shell (armour, latency)
        private const float CrackleSlow = 0.35f;    // a dying discharge at the shell plays at this fraction of normal speed
        private const float CrackleLife = 2.6f;     // ...and lasts this many times longer, so it lingers and fades
        private const float CrackleGap = 0.12f;     // at most one crackle this often per caster (a spray is many bolts)
        private static readonly Type[] NoMarks = { typeof(EffectModuleDecal), typeof(EffectModuleReveal) };   // no scorch marks on you

        internal static int Layer { get { return layer; } }

        internal static void Init()
        {
            if (layer >= 0) return;
            for (int l = 31; l >= 29; l--)
                if (string.IsNullOrEmpty(LayerMask.LayerToName(l))) { layer = l; break; }
            if (layer < 0) layer = 31;
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(layer, i, true);
            root = new GameObject("Infinity_LightningShell");
            UnityEngine.Object.DontDestroyOnLoad(root);
            root.layer = layer;
            root.SetActive(false);
            boltIndexField = typeof(SpellCastLightning).GetField("boltIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Debug.Log("[Infinity] Lightning catcher on layer " + layer);
        }

        internal static void Tick()
        {
            if (layer < 0) Init();
            bool up = InfinityState.Active;
            Creature player = InfinityPlayer.Creature;
            if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 0.5f; HookCasters(); }
            // The catcher only exists while an enemy is actually casting lightning, so nothing else ever sees it.
            bool needed = up && player != null && EnemyCasting(player);
            if (needed) { BuildProxies(player); SyncProxies(); }
            if (root && root.activeSelf != needed) root.SetActive(needed);
        }

        /// <summary>Infinity went down: the catcher goes with it (nothing is ever held, so nothing is released).</summary>
        internal static void ReleaseAll()
        {
            if (root) root.SetActive(false);
        }

        // ---------------------------------------------------------------- proxies
        private static void BuildProxies(Creature player)
        {
            int count = 0;
            try { foreach (RagdollPart p in player.ragdoll.parts) if (p && p.colliderGroup != null) count += p.colliderGroup.colliders.Count; }
            catch (Exception) { }
            if (player == proxiesFor && count == proxyCount && proxies.Count > 0) return;
            proxiesFor = player; proxyCount = count;
            foreach (Collider c in proxies) if (c) UnityEngine.Object.Destroy(c.gameObject);
            proxies.Clear(); proxySources.Clear(); proxySet.Clear();
            try
            {
                foreach (RagdollPart part in player.ragdoll.parts)
                {
                    if (!part || part.colliderGroup == null) continue;
                    foreach (Collider src in part.colliderGroup.colliders)
                    {
                        if (!src || src.isTrigger) continue;
                        GameObject go = new GameObject("Infinity_Catch_" + src.name);
                        go.layer = layer;
                        go.transform.SetParent(root.transform, false);
                        Collider made = null;
                        CapsuleCollider cap = src as CapsuleCollider;
                        SphereCollider sph = src as SphereCollider;
                        BoxCollider box = src as BoxCollider;
                        if (cap) { CapsuleCollider c = go.AddComponent<CapsuleCollider>(); c.direction = cap.direction; made = c; }
                        else if (sph) made = go.AddComponent<SphereCollider>();
                        else if (box) made = go.AddComponent<BoxCollider>();
                        else made = go.AddComponent<SphereCollider>();
                        proxies.Add(made); proxySources.Add(src); proxySet.Add(made);
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("[Infinity] Lightning catcher build: " + e.Message); }
        }

        private static void SyncProxies()
        {
            float grow = InfinitySettings.Range + ProxyMargin;
            for (int i = 0; i < proxies.Count; i++)
            {
                Collider made = proxies[i], src = proxySources[i];
                if (!made || !src) continue;
                Transform s = src.transform;
                Transform t = made.transform;
                t.SetPositionAndRotation(s.position, s.rotation);
                Vector3 ls = s.lossyScale;
                t.localScale = ls;
                float scale = Mathf.Max(Mathf.Abs(ls.x), Mathf.Max(Mathf.Abs(ls.y), Mathf.Abs(ls.z)), 1e-4f);
                float g = grow / scale;
                CapsuleCollider cap = src as CapsuleCollider;
                SphereCollider sph = src as SphereCollider;
                BoxCollider box = src as BoxCollider;
                if (cap)
                {
                    CapsuleCollider c = (CapsuleCollider)made;
                    c.center = cap.center; c.radius = cap.radius + g; c.height = cap.height + 2f * g;
                }
                else if (sph)
                {
                    SphereCollider c = (SphereCollider)made;
                    c.center = sph.center; c.radius = sph.radius + g;
                }
                else if (box)
                {
                    BoxCollider c = (BoxCollider)made;
                    c.center = box.center; c.size = box.size + Vector3.one * (2f * g);
                }
                else
                {
                    SphereCollider c = made as SphereCollider;
                    if (c)
                    {
                        Bounds b = src.bounds;
                        t.SetPositionAndRotation(b.center, Quaternion.identity);
                        t.localScale = Vector3.one;
                        c.center = Vector3.zero; c.radius = b.extents.magnitude + grow;
                    }
                }
            }
        }

        private static bool EnemyCasting(Creature player)
        {
            if (hooked.Count == 0) return false;
            Vector3 me = player.transform.position;
            foreach (SpellCastLightning spell in hooked)
            {
                if (spell == null || !spell.spellCaster) continue;
                SpellCaster caster = spell.spellCaster;
                if (!ReferenceEquals(caster.spellInstance, spell)) continue;
                if (!(spell.isSpraying || caster.isFiring)) continue;
                Creature c = caster.mana ? caster.mana.creature : null;
                if (!c || c.isKilled || c.isPlayer) continue;
                if ((c.transform.position - me).sqrMagnitude > 60f * 60f) continue;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- enemy casters
        private static void HookCasters()
        {
            List<Creature> list = Creature.allActive;
            if (list == null) return;
            hooked.RemoveWhere(s => s == null || s.spellCaster == null);
            if (lastCrackle.Count > 32) lastCrackle.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                Creature c = list[i];
                if (!c || c.isPlayer || !c.mana) continue;
                Hook(c.mana.casterLeft);
                Hook(c.mana.casterRight);
            }
        }

        private static void Hook(SpellCaster caster)
        {
            if (!caster) return;
            SpellCastLightning spell = caster.spellInstance as SpellCastLightning;
            if (spell == null) return;
            if (layer >= 0) spell.rayMaskNpc = spell.rayMaskNpc | (1 << layer);
            WrapThunderbolt(spell);
            if (hooked.Contains(spell)) return;
            hooked.Add(spell);
            spell.OnBoltHitEvent += OnBoltHit;
        }

        /// <summary>
        /// An enemy bolt hit the catcher: the game draws it to that point (the edge of Infinity) and it does nothing
        /// there. Its usual impact flash is skipped; instead the discharge crackles against the shell and fizzles out.
        /// Every bolt that touches the catcher ends there, even one only grazing you on its way past.
        /// </summary>
        private static void OnBoltHit(SpellCastLightning spell, SpellCastLightning.BoltHit hit)
        {
            try
            {
                if (!hit.collider || !proxySet.Contains(hit.collider) || !InfinityState.Active) return;
                if (boltIndexField != null) boltIndexField.SetValue(spell, 1);
                float last;
                if (lastCrackle.TryGetValue(spell, out last) && Time.time - last < CrackleGap) return;
                lastCrackle[spell] = Time.time;
                Vector3 normal = hit.normal.sqrMagnitude > 1e-6f ? hit.normal : -hit.direction;
                Crackle(spell.boltHitEffectData, hit.closestPoint, normal, 0.8f);
            }
            catch (Exception e) { Debug.LogWarning("[Infinity] Bolt catch: " + e.Message); }
        }

        /// <summary>A discharge dying against the shell: played in Infinity's slowed time, so it lingers and fades.</summary>
        private static void Crackle(EffectData fx, Vector3 point, Vector3 normal, float intensity)
        {
            if (fx == null) return;
            EffectInstance e = fx.Spawn(point, Quaternion.LookRotation(normal.normalized), null, null, true, null, false, intensity, 1f, NoMarks);
            if (e == null) return;
            e.SetIntensity(intensity);
            e.Play(0, false, false);
            InfinityTime.Slow(e, CrackleSlow, CrackleLife);
        }

        // ---------------------------------------------------------------- Thunderbolt (the big thrown bolt)
        // It isn't a ray the catcher can sit on: the skill locks onto you and strikes in the same instant it's thrown.
        // So the enemy's throw is intercepted: aimed at you while Infinity is up, the bolt is drawn from their hand to
        // the shell and dies there. Anything else (not aimed at you, Infinity down) is the game's own Thunderbolt.
        private static FieldInfo throwField, mainBoltField, impactField;
        private static readonly Dictionary<SpellCastCharge, List<Delegate>> thunder = new Dictionary<SpellCastCharge, List<Delegate>>();
        private static readonly SpellCastCharge.SpellThrowEvent throwWrapper = OnEnemyThrow;

        private static void WrapThunderbolt(SpellCastLightning spell)
        {
            try
            {
                if (throwField == null)
                    throwField = typeof(SpellCastCharge).GetField("OnSpellThrowEvent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (throwField == null) return;
                Delegate d = throwField.GetValue(spell) as Delegate;
                if (d == null) return;
                List<Delegate> found = null;
                foreach (Delegate inv in d.GetInvocationList())
                    if (inv.Target is SkillThunderbolt) { if (found == null) found = new List<Delegate>(); found.Add(inv); }
                if (found == null) return;
                foreach (Delegate inv in found) d = Delegate.Remove(d, inv);
                d = Delegate.Remove(d, throwWrapper);
                d = Delegate.Combine(d, throwWrapper);
                throwField.SetValue(spell, d);
                List<Delegate> list;
                if (!thunder.TryGetValue(spell, out list)) { list = new List<Delegate>(); thunder[spell] = list; }
                foreach (Delegate inv in found)
                {
                    bool dup = false;
                    foreach (Delegate have in list) if (have.Target == inv.Target && have.Method == inv.Method) dup = true;
                    if (!dup) list.Add(inv);
                }
            }
            catch (Exception e) { Debug.LogWarning("[Infinity] Thunderbolt hook: " + e.Message); }
        }

        private static void Original(SpellCastCharge spell, Vector3 velocity, List<Delegate> originals)
        {
            for (int i = 0; i < originals.Count; i++)
            {
                try { ((SpellCastCharge.SpellThrowEvent)originals[i])(spell, velocity); }
                catch (Exception e) { Debug.LogWarning("[Infinity] Thunderbolt: " + e.Message); }
            }
        }

        private static void OnEnemyThrow(SpellCastCharge spell, Vector3 velocity)
        {
            List<Delegate> originals;
            if (spell == null || !thunder.TryGetValue(spell, out originals) || originals.Count == 0) return;
            Creature player = InfinityPlayer.Creature;
            SkillThunderbolt skill = originals[0].Target as SkillThunderbolt;
            if (!InfinityState.Active || !player || skill == null || !spell.spellCaster) { Original(spell, velocity, originals); return; }
            Transform orb = spell.spellCaster.Orb;
            Vector3 source = orb.position;
            Vector3 target = InfinityShell.Ready ? InfinityShell.Centre : player.transform.position + Vector3.up;
            Vector3 toYou = target - source;
            float dist = toYou.magnitude;
            float cone = Mathf.Max(skill.angle, 15f) + 10f;
            bool aimed = velocity.sqrMagnitude < 1e-4f || Vector3.Angle(velocity, toYou) <= cone;
            if (!aimed || dist > 80f) { Original(spell, velocity, originals); return; }
            Vector3 dir = toYou / Mathf.Max(dist, 1e-3f);
            float range = InfinitySettings.Range;
            float enter = InfinityShell.RayEnter(source, dir, dist + 1f, range);
            if (enter < 0f) { Original(spell, velocity, originals); return; }
            StopAtShell(spell, skill, orb, source + dir * enter, -dir);
            Debug.Log("[Infinity] Thunderbolt stopped at Infinity " + enter.ToString("0.00") + "m from the caster");
        }

        /// <summary>The Thunderbolt's own bolt, from the caster's hand to the shell (it stays joined to their hand for
        /// its normal flash), and its impact dying against the shell in Infinity's slowed time. No damage, no knockback.</summary>
        private static void StopAtShell(SpellCastCharge spell, SkillThunderbolt skill, Transform orb, Vector3 point, Vector3 normal)
        {
            EffectData main = null, impact = null;
            try
            {
                if (mainBoltField == null)
                    mainBoltField = typeof(SkillThunderbolt).GetField("mainBoltEffectData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (impactField == null)
                    impactField = typeof(SkillThunderbolt).GetField("impactEffectData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (mainBoltField != null) main = mainBoltField.GetValue(skill) as EffectData;
                if (impactField != null) impact = impactField.GetValue(skill) as EffectData;
            }
            catch (Exception) { }
            try
            {
                if (main != null)
                {
                    GameObject tip = new GameObject("Infinity_ThunderboltEnd");
                    tip.transform.position = point;
                    UnityEngine.Object.Destroy(tip, 3f);
                    EffectInstance bolt = main.Spawn(orb, true, null, false);
                    if (bolt != null)
                    {
                        SpellCastLightning lightning = spell as SpellCastLightning;
                        Gradient colour = lightning != null && lightning.boltColorOverride != null ? lightning.boltColorOverride : skill.defaultBoltGradient;
                        if (colour != null) bolt.SetMainGradient(colour);
                        bolt.SetSource(orb);
                        bolt.SetTarget(tip.transform);
                        bolt.Play(0, false, false);
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("[Infinity] Thunderbolt bolt: " + e.Message); }
            try { Crackle(impact, point, normal, 1f); }
            catch (Exception e) { Debug.LogWarning("[Infinity] Thunderbolt impact: " + e.Message); }
        }
    }
}
