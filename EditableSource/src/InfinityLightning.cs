using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using ThunderRoad.Skill.Spell;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Lightning is instant, so the game decides it has hit you the moment it is cast. While Infinity is up an
    /// invisible copy of your hitbox (a little bigger than the shell, on a layer nothing physically touches) sits on
    /// the enemy's bolt ray, so their bolt hits that instead of you: no damage, no shock, no explosion. The bolt is then
    /// held where it meets the shell, played slowed down, creeping in by half its remaining distance each second.
    /// Push into it and it backs off; step out of its line and it carries on and strikes whatever is behind you;
    /// drop Infinity and it strikes you.
    /// </summary>
    internal static class InfinityLightning
    {
        private sealed class HeldBolt
        {
            public SpellCastLightning spell;
            public Vector3 source, dir;
            public float tipT;          // distance from source to the tip
            public Halving zeno;        // the tip's journey through Infinity
            public Transform srcT, tipT_;
            public readonly List<EffectInstance> effects = new List<EffectInstance>();
            public readonly List<float> effectBorn = new List<float>();
            public float lifeGuess = 0.3f;  // how long one replay of the game's bolt lasts (measured as it plays)
            public bool fallback;       // the game's bolt effect couldn't be played: draw a line instead
            public LineRenderer core, glow;
            public float jagPhase;
            public Vector3[] jag;
            public Gradient gradient;
            public float born;
            public EffectData fx;                       // the game effect replayed along the held line
            public Action<HeldBolt, bool> release;      // how it finishes (bool: Infinity went down, so it hits you)
        }

        private static int layer = -1;
        private static GameObject root;
        private static readonly List<Collider> proxies = new List<Collider>();
        private static readonly List<Collider> proxySources = new List<Collider>();
        private static readonly HashSet<Collider> proxySet = new HashSet<Collider>();
        private static Creature proxiesFor;
        private static int proxyCount;
        private static readonly HashSet<SpellCastLightning> hooked = new HashSet<SpellCastLightning>();
        private static readonly List<HeldBolt> bolts = new List<HeldBolt>();
        private static float nextScan;
        private static FieldInfo boltIndexField;
        private static Material lineMaterial;
        private const int MaxBolts = 12;
        private const float ProxyMargin = 0.07f;   // the copy sits this far outside the shell (armour, latency)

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
            bool needed = up && player != null && (EnemyCasting(player) || bolts.Count > 0);
            if (needed) { BuildProxies(player); SyncProxies(); }
            if (root && root.activeSelf != needed) root.SetActive(needed);
            if (!up) { if (bolts.Count > 0) ReleaseAll(); return; }
            UpdateBolts();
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

        private static void OnBoltHit(SpellCastLightning spell, SpellCastLightning.BoltHit hit)
        {
            try
            {
                if (!hit.collider || !proxySet.Contains(hit.collider) || !InfinityState.Active) return;
                // The bolt is about to "hit" the catcher: skip its impact flash there.
                if (boltIndexField != null) boltIndexField.SetValue(spell, 1);
                Vector3 source = spell.spellCaster ? spell.spellCaster.Orb.position : hit.closestPoint - hit.direction.normalized;
                Vector3 dir = (hit.closestPoint - source).normalized;
                Catch(spell, source, dir, Vector3.Distance(source, hit.closestPoint));
            }
            catch (Exception e) { Debug.LogWarning("[Infinity] Bolt catch: " + e.Message); }
        }

        private static void Catch(SpellCastLightning spell, Vector3 source, Vector3 dir, float proxyT)
        {
            float range = InfinitySettings.Range;
            // Find where this ray really meets the shell, past the catcher.
            float enter = InfinityShell.RayEnter(source + dir * Mathf.Max(0f, proxyT - 0.02f), dir, ProxyMargin + 0.6f, range);
            if (enter < 0f)
            {
                // It only grazed the catcher: it never really reached Infinity, so it strikes what's behind.
                Strike(spell, source, dir, proxyT, null);
                return;
            }
            float tip = Mathf.Max(0f, proxyT - 0.02f) + enter;
            Vector3 tipPoint = source + dir * tip;
            for (int i = 0; i < bolts.Count; i++)
            {
                HeldBolt b = bolts[i];
                if (b.spell == spell && (b.source + b.dir * b.tipT - tipPoint).sqrMagnitude < 0.15f * 0.15f) return;   // same bolt, still held
            }
            if (bolts.Count >= MaxBolts) return;
            var hb = new HeldBolt { spell = spell, source = source, dir = dir, tipT = tip, zeno = new Halving(range), born = Time.time };
            hb.gradient = spell.boltColorOverride;
            hb.srcT = new GameObject("Infinity_BoltSource").transform;
            hb.tipT_ = new GameObject("Infinity_BoltTip").transform;
            UnityEngine.Object.DontDestroyOnLoad(hb.srcT.gameObject);
            UnityEngine.Object.DontDestroyOnLoad(hb.tipT_.gameObject);
            hb.srcT.position = source;
            hb.tipT_.position = tipPoint;
            hb.fx = spell.boltEffectData;
            hb.fallback = hb.fx == null;
            if (hb.fallback) MakeLines(hb);
            bolts.Add(hb);
            Debug.Log("[Infinity] Holding a lightning bolt " + (tip).ToString("0.00") + "m out");
        }

        // ---------------------------------------------------------------- held bolts
        private static void UpdateBolts()
        {
            if (bolts.Count == 0) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float range = InfinitySettings.Range;
            for (int i = bolts.Count - 1; i >= 0; i--)
            {
                HeldBolt b = bolts[i];
                Vector3 tip = b.source + b.dir * b.tipT;
                Vector3 n, v;
                float d = InfinityShell.Distance(tip, range + 1f, out n, out v);
                // Is your body still in its path beyond the tip?
                float ahead = InfinityShell.RayEnter(tip, b.dir, 2.5f, range);
                if (d > range + 0.01f)
                {
                    if (ahead < 0f) { bolts.RemoveAt(i); Finish(b, false); continue; }
                    // You moved back along its line: it reaches the shell again at once (it is instant).
                    b.tipT += ahead;
                    b.zeno = new Halving(range);
                    tip = b.source + b.dir * b.tipT;
                    d = InfinityShell.Distance(tip, range + 1f, out n, out v);
                }
                float next = b.zeno.Step(dt, d);
                float along = Mathf.Max(0.25f, -Vector3.Dot(b.dir, n));   // how much moving along the ray closes on you
                b.tipT += Mathf.Clamp((d - next) / along, -0.5f, Mathf.Max(d, 0f));   // creeps in, or is pushed back
                b.tipT = Mathf.Max(b.tipT, 0.05f);
                tip = b.source + b.dir * b.tipT;
                b.tipT_.position = tip;
                float slow = Mathf.Clamp(next / range, 0f, 1f);
                Animate(b, slow, dt);
            }
        }

        private static void Animate(HeldBolt b, float slow, float dt)
        {
            // The game's own bolt, kept playing along the held line and slowed down (never frozen solid, so it still
            // crackles). Replays overlap so there's never a gap between one finishing and the next.
            float speed = Mathf.Lerp(0.2f, 0.6f, slow);
            if (!b.fallback && b.fx != null)
            {
                float now = Time.time;
                float youngest = float.MaxValue;
                for (int k = b.effects.Count - 1; k >= 0; k--)
                {
                    EffectInstance fx = b.effects[k];
                    float age = now - b.effectBorn[k];
                    bool playing = false;
                    try { playing = fx != null && fx.isPlaying; } catch (Exception) { }
                    if (!playing)
                    {
                        b.lifeGuess = Mathf.Clamp(Mathf.Lerp(b.lifeGuess, age, 0.5f), 0.08f, 3f);
                        b.effects.RemoveAt(k); b.effectBorn.RemoveAt(k);
                        continue;
                    }
                    try { fx.SetSpeed(speed); } catch (Exception) { }
                    if (age < youngest) youngest = age;
                }
                if (b.effects.Count == 0 || (youngest >= b.lifeGuess * 0.5f && b.effects.Count < 3))
                {
                    try
                    {
                        EffectInstance fx = b.fx.Spawn(Vector3.zero, Quaternion.identity, null, null, true, null, false, 1f, 1f, Array.Empty<Type>());
                        if (fx != null)
                        {
                            if (b.gradient != null) fx.SetMainGradient(b.gradient);
                            fx.SetSource(b.srcT);
                            fx.SetTarget(b.tipT_);
                            fx.Play(0, false, false);
                            fx.SetSpeed(speed);
                            b.effects.Add(fx); b.effectBorn.Add(now);
                        }
                    }
                    catch (Exception)
                    {
                        b.fallback = true;
                        MakeLines(b);
                    }
                }
                return;
            }
            // Fallback only (no bolt effect to replay): a drawn bolt.
            if (b.core)
            {
                b.jagPhase += dt * 18f * speed;
                Vector3 a = b.source, z = b.tipT_.position;
                int n = b.jag.Length;
                Vector3 side = Vector3.Cross(b.dir, Mathf.Abs(b.dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 side2 = Vector3.Cross(b.dir, side);
                float len = (z - a).magnitude;
                float amp = Mathf.Min(0.06f, len * 0.03f);
                for (int k = 0; k < n; k++)
                {
                    float t = k / (float)(n - 1);
                    float env = Mathf.Sin(t * Mathf.PI);
                    float s1 = Mathf.Sin(b.jagPhase * 1.7f + k * 2.3f) + 0.5f * Mathf.Sin(b.jagPhase * 3.1f + k * 5.7f);
                    float s2 = Mathf.Cos(b.jagPhase * 1.3f + k * 1.9f) + 0.5f * Mathf.Sin(b.jagPhase * 2.7f + k * 4.1f);
                    b.jag[k] = Vector3.Lerp(a, z, t) + (side * s1 + side2 * s2) * amp * env;
                }
                b.core.SetPositions(b.jag);
                b.glow.SetPositions(b.jag);
                float flicker = 0.75f + 0.25f * Mathf.Sin(b.jagPhase * 6f);
                Color c = BoltColour(b);
                b.core.startColor = b.core.endColor = new Color(1f, 1f, 1f, 0.95f * flicker);
                b.glow.startColor = b.glow.endColor = new Color(c.r, c.g, c.b, 0.35f * flicker);
            }
        }

        private static Color BoltColour(HeldBolt b)
        {
            try { if (b.gradient != null) return b.gradient.Evaluate(0.5f); } catch (Exception) { }
            return new Color(0.55f, 0.75f, 1f, 1f);
        }

        private static void MakeLines(HeldBolt b)
        {
            if (b.core) return;
            if (!lineMaterial)
            {
                Shader sh = Shader.Find("Legacy Shaders/Particles/Additive");
                if (!sh) sh = Shader.Find("Mobile/Particles/Additive");
                if (!sh) sh = Shader.Find("Sprites/Default");
                if (sh) lineMaterial = new Material(sh);
            }
            if (!lineMaterial) return;
            b.jag = new Vector3[14];
            b.core = Line(b.srcT.gameObject, "core", 0.006f, 4001);
            GameObject g = new GameObject("Infinity_BoltGlow");
            g.transform.SetParent(b.srcT, false);
            b.glow = Line(g, "glow", 0.035f, 4000);
        }

        private static LineRenderer Line(GameObject go, string name, float width, int queue)
        {
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 14;
            lr.startWidth = lr.endWidth = width;
            lr.numCapVertices = 2;
            Material m = new Material(lineMaterial);
            m.renderQueue = queue;
            lr.material = m;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        /// <summary>The bolt carries on along its line and strikes the first thing it meets.</summary>
        private static void Strike(SpellCastLightning spell, Vector3 source, Vector3 dir, float fromT, HeldBolt b)
        {
            if (b != null) Dispose(b);
            if (spell == null) return;
            try
            {
                float max = 30f;
                try { max = Mathf.Max(spell.boltMaxRange, 5f) + 2f; } catch (Exception) { }
                int mask = (int)spell.rayMaskNpc;
                if (layer >= 0) mask &= ~(1 << layer);
                Vector3 start = source + dir * Mathf.Max(0f, fromT - 0.01f);
                RaycastHit hit;
                if (Physics.Raycast(start, dir, out hit, max, mask, QueryTriggerInteraction.Ignore))
                {
                    if (boltIndexField != null) boltIndexField.SetValue(spell, 0);   // let its impact flash play
                    ColliderGroup cg = hit.collider.GetComponentInParent<ColliderGroup>();
                    spell.Hit(cg, hit.point, hit.normal, dir, 1f, 1f, false, null, 1f, null, hit.collider);
                    spell.PlayBolt(source, hit.point);
                }
                else spell.PlayBolt(source, source + dir * max);
            }
            catch (Exception e) { Debug.LogWarning("[Infinity] Bolt release: " + e.Message); }
        }

        private static void Dispose(HeldBolt b)
        {
            for (int k = 0; k < b.effects.Count; k++)
            {
                try { if (b.effects[k] != null) b.effects[k].End(false, -1f); } catch (Exception) { }
            }
            b.effects.Clear(); b.effectBorn.Clear();
            if (b.srcT) UnityEngine.Object.Destroy(b.srcT.gameObject);
            if (b.tipT_) UnityEngine.Object.Destroy(b.tipT_.gameObject);
        }

        private static void Finish(HeldBolt b, bool infinityDown)
        {
            if (b.release != null)
            {
                Dispose(b);
                try { b.release(b, infinityDown); } catch (Exception e) { Debug.LogWarning("[Infinity] Bolt release: " + e.Message); }
            }
            else Strike(b.spell, b.source, b.dir, b.tipT, b);
        }

        /// <summary>Infinity is down: every held bolt finishes its strike (with the catcher gone, on you).</summary>
        internal static void ReleaseAll()
        {
            if (root) root.SetActive(false);
            var all = new List<HeldBolt>(bolts);
            bolts.Clear();
            for (int i = 0; i < all.Count; i++) Finish(all[i], true);
        }

        // ---------------------------------------------------------------- Thunderbolt (the big thrown bolt)
        // It isn't a ray the catcher can sit on: the skill locks onto you and strikes in the same instant it's thrown.
        // So the enemy's throw is intercepted: aimed at you while Infinity is up, the bolt stops at the shell and is
        // held like any other; dodge it and it strikes past you, drop Infinity and the real strike lands on you.
        private static FieldInfo throwField, mainBoltField;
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
            if (bolts.Count >= MaxBolts) return;   // swallowed: too many already held

            EffectData fx = null;
            try
            {
                if (mainBoltField == null)
                    mainBoltField = typeof(SkillThunderbolt).GetField("mainBoltEffectData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (mainBoltField != null) fx = mainBoltField.GetValue(skill) as EffectData;
            }
            catch (Exception) { }
            var hb = new HeldBolt { spell = spell as SpellCastLightning, source = source, dir = dir, tipT = enter, zeno = new Halving(range), born = Time.time };
            hb.gradient = skill.defaultBoltGradient;
            hb.fx = fx;
            hb.srcT = new GameObject("Infinity_BoltSource").transform;
            hb.tipT_ = new GameObject("Infinity_BoltTip").transform;
            UnityEngine.Object.DontDestroyOnLoad(hb.srcT.gameObject);
            UnityEngine.Object.DontDestroyOnLoad(hb.tipT_.gameObject);
            hb.srcT.position = source;
            hb.tipT_.position = source + dir * enter;
            hb.fallback = fx == null;
            if (hb.fallback) MakeLines(hb);
            hb.release = (b, down) =>
            {
                if (down) { Original(spell, velocity, originals); return; }   // the real strike, on you
                Vector3 tip = b.source + b.dir * b.tipT;
                int mask = (int)skill.layerMask;
                if (layer >= 0) mask &= ~(1 << layer);
                RaycastHit hit;
                Vector3 point = Physics.Raycast(tip, b.dir, out hit, 60f, mask, QueryTriggerInteraction.Ignore) ? hit.point : tip + b.dir * 30f;
                Transform from = spell.spellCaster ? spell.spellCaster.Orb : b.srcT;
                skill.FireBoltAt(from, point);
            };
            bolts.Add(hb);
            Debug.Log("[Infinity] Holding a Thunderbolt " + enter.ToString("0.00") + "m out");
        }
    }
}
