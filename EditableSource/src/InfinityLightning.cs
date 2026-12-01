using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using ThunderRoad.Pools;
using ThunderRoad.Skill.Spell;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Lightning is instant: the game decides what a bolt hits the moment it is cast and draws it as a short flash. So
    /// a bolt can't hang in the air; there's nothing left of it to hold once it has been spent. While Infinity is up a
    /// bolt aimed at you reaches Infinity, never touches you, and dies there: the discharge bursts against Infinity at
    /// full speed (the game's own hit flash) and spreads over it in arcs of the bolt's own lightning that crawl across
    /// the shell around you and fade. Nothing is stored, so nothing is fired again later, whether you move or drop
    /// Infinity.
    ///
    /// Enemy bolts: an invisible copy of your hitbox (a little bigger than the shell, on a layer nothing in the game
    /// collides with) sits on their bolt rays while an enemy is casting, so their bolt hits that instead of you; the game
    /// draws it to that point and it does nothing there. The Thunderbolt (the big thrown bolt) locks on and strikes in the
    /// same instant it's thrown, so that throw is intercepted and drawn from their hand to Infinity instead.
    /// </summary>
    internal static class InfinityLightning
    {
        private static int layer = -1;
        private static GameObject root;
        private static bool catching;
        private static readonly List<Collider> proxies = new List<Collider>();
        private static readonly List<Collider> proxySources = new List<Collider>();
        private static readonly HashSet<Collider> proxySet = new HashSet<Collider>();
        private static Creature proxiesFor;
        private static int proxyCount;
        private static readonly HashSet<SpellCastLightning> hooked = new HashSet<SpellCastLightning>();
        private static readonly HashSet<SpellCastLightning> hadLayer = new HashSet<SpellCastLightning>();
        private static readonly Dictionary<SpellCastLightning, float> lastSplash = new Dictionary<SpellCastLightning, float>();
        private static float nextScan;
        private static FieldInfo boltIndexField;
        private static bool loggedBoltError;
        private const float ProxyMargin = 0.04f;    // the copy sits this far outside the shell (armour, fast movement)
        private const float SplashGap = 0.12f;      // at most one splash this often per caster (a spray is many bolts)
        private const string RootName = "Infinity_LightningCatcher";
        private static readonly Type[] NoMarks = { typeof(EffectModuleDecal), typeof(EffectModuleReveal) };   // no scorch marks on you
        // Layers nothing in the game collides with (only the Mirror layer, which collides with every layer).
        private static readonly string[] QuietLayers = { "LoadingCamera", "ObjectViewer", "SkyDome", "Highlighter", "SpectatorHide", "FPVHide", "Reflections" };
        // What your hands and feet collide with in the game's own settings.
        private static readonly string[] HandAndFootTouches = { "Default", "Mirror", "DroppedItem", "MovingItem", "PlayerLocomotionObject",
            "Ragdoll", "NoLocomotion", "MovingObjectOnly", "ItemAndRagdollOnly", "NPC", "PlayerHandAndFoot" };

        internal static int Layer { get { return layer; } }

        internal static void Init()
        {
            if (layer >= 0) return;
            RepairHandAndFoot();
            layer = PickQuietLayer();
            RemoveOldCatchers();
            root = new GameObject(RootName);
            UnityEngine.Object.DontDestroyOnLoad(root);
            root.layer = layer;
            root.SetActive(false);
            boltIndexField = typeof(SpellCastLightning).GetField("boltIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Debug.Log("[Infinity] Lightning catcher on layer " + layer + " (" + LayerMask.LayerToName(layer) + ")");
        }

        /// <summary>
        /// A layer that collides with nothing in the game's own settings, so the catcher can never block or push
        /// anything. The game's collision settings are never changed.
        /// </summary>
        private static int PickQuietLayer()
        {
            int mirror = LayerMask.NameToLayer("Mirror");
            for (int q = 0; q < QuietLayers.Length; q++)
            {
                int l = LayerMask.NameToLayer(QuietLayers[q]);
                if (l < 0) continue;
                bool quiet = true;
                for (int i = 0; i < 32 && quiet; i++)
                    if (i != mirror && !Physics.GetIgnoreLayerCollision(l, i)) quiet = false;
                if (quiet) return l;
            }
            int fallback = LayerMask.NameToLayer("LoadingCamera");
            return fallback >= 0 ? fallback : 19;
        }

        /// <summary>
        /// Infinity 1.2 and 1.3 put this catcher on your hands' and feet's own layer and switched that layer off for the
        /// whole session, so your hands and feet touched nothing (enemies included, Infinity on or off) until the game
        /// was restarted. If that has happened in this session (an older copy loaded before this one), it is undone.
        /// </summary>
        private static void RepairHandAndFoot()
        {
            int hand = LayerMask.NameToLayer("PlayerHandAndFoot");
            if (hand < 0) return;
            for (int i = 0; i < 32; i++) if (!Physics.GetIgnoreLayerCollision(hand, i)) return;   // not that fault: leave it alone
            for (int i = 0; i < HandAndFootTouches.Length; i++)
            {
                int l = LayerMask.NameToLayer(HandAndFootTouches[i]);
                if (l >= 0) Physics.IgnoreLayerCollision(hand, l, false);
            }
            Debug.LogWarning("[Infinity] Your hands and feet had been left unable to touch anything by an older Infinity loaded in this session: fixed");
        }

        /// <summary>Catchers left by an older copy of the mod loaded earlier in this session.</summary>
        private static void RemoveOldCatchers()
        {
            try
            {
                foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
                {
                    if (!go || go == root || !go.scene.IsValid()) continue;
                    if (go.name == "Infinity_LightningShell" || go.name == RootName) UnityEngine.Object.Destroy(go);
                }
            }
            catch (Exception) { }
        }

        internal static void Tick()
        {
            if (layer < 0) Init();
            bool up = InfinityState.Active;
            Creature player = InfinityPlayer.Creature;
            if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 0.5f; HookCasters(); }
            // The catcher only exists while an enemy is actually casting lightning, so nothing else ever sees it.
            bool needed = up && player != null && EnemyCasting(player);
            if (needed) BuildProxies(player);
            SetCatching(needed);
            if (needed) SyncProxies();
        }

        /// <summary>After every physics step: the catcher sits exactly where your body now is before anything casts.</summary>
        internal static void AfterPhysics()
        {
            if (catching) SyncProxies();
        }

        /// <summary>Infinity went down: the catcher goes with it (nothing is ever held, so nothing is released).</summary>
        internal static void ReleaseAll()
        {
            SetCatching(false);
        }

        private static void SetCatching(bool on)
        {
            if (root && root.activeSelf != on) root.SetActive(on);
            catching = on;
            if (layer < 0) return;
            int bit = 1 << layer;
            foreach (SpellCastLightning spell in hooked)
            {
                if (spell == null) continue;
                try
                {
                    int mask = spell.rayMaskNpc;
                    int want = on || hadLayer.Contains(spell) ? mask | bit : mask & ~bit;
                    if (want != mask) spell.rayMaskNpc = want;
                }
                catch (Exception) { }
            }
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
                        Collider made;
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

        /// <summary>
        /// Each copy goes where the physics engine has that part of your body right now (not where it was last drawn),
        /// and the physics engine is told at once, so a bolt cast before the next step still meets it.
        /// </summary>
        private static void SyncProxies()
        {
            float grow = InfinitySettings.Range + ProxyMargin;
            for (int i = 0; i < proxies.Count; i++)
            {
                Collider made = proxies[i], src = proxySources[i];
                if (!made || !src) continue;
                Transform s = src.transform;
                Transform t = made.transform;
                Vector3 pos = s.position;
                Quaternion rot = s.rotation;
                Rigidbody rb = src.attachedRigidbody;
                if (rb)
                {
                    Transform rt = rb.transform;
                    Quaternion inv = Quaternion.Inverse(rt.rotation);
                    pos = rb.position + rb.rotation * (inv * (s.position - rt.position));
                    rot = rb.rotation * (inv * s.rotation);
                }
                t.SetPositionAndRotation(pos, rot);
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
            try { Physics.SyncTransforms(); } catch (Exception) { }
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
            hadLayer.RemoveWhere(s => s == null || !hooked.Contains(s));
            if (lastSplash.Count > 32) lastSplash.Clear();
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
            WrapThunderbolt(spell);
            if (hooked.Contains(spell)) return;
            hooked.Add(spell);
            try { if (layer >= 0 && ((int)spell.rayMaskNpc & (1 << layer)) != 0) hadLayer.Add(spell); } catch (Exception) { }
            spell.OnBoltHitEvent += OnBoltHit;
            if (catching) SetCatching(true);
        }

        /// <summary>
        /// An enemy bolt hit the catcher: the game draws it to that point (just outside Infinity) and it does nothing
        /// there. It bursts against Infinity and spreads over it. Every bolt that touches the catcher ends there, even one
        /// only grazing you on its way past.
        /// </summary>
        private static void OnBoltHit(SpellCastLightning spell, SpellCastLightning.BoltHit hit)
        {
            try
            {
                if (!hit.collider || !proxySet.Contains(hit.collider) || !InfinityState.Active) return;
                if (boltIndexField != null) boltIndexField.SetValue(spell, 1);
                float last;
                if (lastSplash.TryGetValue(spell, out last) && Time.time - last < SplashGap) return;
                lastSplash[spell] = Time.time;
                Vector3 normal = hit.normal.sqrMagnitude > 1e-6f ? hit.normal : -hit.direction;
                Burst(spell.boltHitEffectData, hit.closestPoint, normal, 0.8f);
                Spread(spell.boltEffectData, spell.boltColorOverride, hit.closestPoint, false);
            }
            catch (Exception e) { Debug.LogWarning("[Infinity] Bolt catch: " + e.Message); }
        }

        // ---------------------------------------------------------------- the discharge against Infinity

        /// <summary>The game's own hit flash, at full speed, where the bolt meets Infinity (no scorch marks on you).</summary>
        private static void Burst(EffectData fx, Vector3 point, Vector3 normal, float intensity)
        {
            if (fx == null) return;
            EffectInstance e = fx.Spawn(point, Quaternion.LookRotation(normal.normalized), null, null, true, null, false, intensity, 1f, NoMarks);
            if (e == null) return;
            e.SetIntensity(intensity);
            e.Play(0, false, false);
        }

        /// <summary>
        /// The discharge spreads over Infinity: short arcs of the bolt's own lightning running across the shell from
        /// where it hit, each joined to the part of your body it runs over, so they move with you while they last.
        /// </summary>
        private static void Spread(EffectData arc, Gradient colour, Vector3 from, bool big)
        {
            if (arc == null) arc = Catalog.GetData<EffectData>("SpellLightningBolt", false);
            if (arc == null || !InfinityShell.Ready || !InfinityRunner.Host) return;
            InfinityRunner.Host.StartCoroutine(Arcs(arc, colour, from, big));
        }

        private struct Head
        {
            public Transform anchor;
            public Vector3 local;
            public Vector3 dir;     // anchor-local direction along the shell
            public bool alive;
        }

        private static IEnumerator Arcs(EffectData arc, Gradient colour, Vector3 from, bool big)
        {
            Creature player = InfinityPlayer.Creature;
            if (!player) yield break;
            float shell = InfinitySettings.Range + 0.004f;
            Vector3 start;
            Vector3 n0;
            if (!OntoShell(from, shell, out start, out n0)) yield break;
            // From where the bolt ended down onto Infinity itself.
            if ((start - from).sqrMagnitude > 0.03f * 0.03f) Bolt(arc, colour, from, start);
            // The Thunderbolt's discharge runs well over you; a single bolt of a spray just flickers across the spot it hit.
            int paths = big ? 6 : 2;
            int steps = big ? 3 : 1;
            float length = big ? 0.13f : 0.08f;
            float gap = big ? 0.06f : 0.05f;
            Vector3 t0 = Vector3.Cross(n0, Mathf.Abs(n0.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            float turn = UnityEngine.Random.Range(0f, 360f);
            var heads = new Head[paths];
            RagdollPart startPart = NearestPart(player, start);
            Transform startAnchor = startPart ? startPart.transform : player.transform;
            for (int i = 0; i < paths; i++)
            {
                float angle = turn + i * 360f / paths + UnityEngine.Random.Range(-20f, 20f);
                Vector3 dir = Quaternion.AngleAxis(angle, n0) * t0;
                heads[i] = new Head
                {
                    anchor = startAnchor,
                    local = startAnchor.InverseTransformPoint(start),
                    dir = startAnchor.InverseTransformDirection(dir),
                    alive = true
                };
            }
            for (int s = 0; s < steps; s++)
            {
                player = InfinityPlayer.Creature;
                if (!player || !InfinityState.Active) yield break;
                for (int i = 0; i < paths; i++)
                {
                    Head h = heads[i];
                    if (!h.alive || !h.anchor) { heads[i].alive = false; continue; }
                    Vector3 a = h.anchor.TransformPoint(h.local);
                    Vector3 dir = h.anchor.TransformDirection(h.dir);
                    Vector3 b, dirOut, nb;
                    if (!Walk(a, dir, length * UnityEngine.Random.Range(0.75f, 1.25f), shell, out b, out dirOut, out nb))
                    {
                        heads[i].alive = false;
                        continue;
                    }
                    Bolt(arc, colour, a, b);
                    dirOut = Quaternion.AngleAxis(UnityEngine.Random.Range(-30f, 30f), nb) * dirOut;
                    RagdollPart part = NearestPart(player, b);
                    Transform anchor = part ? part.transform : player.transform;
                    heads[i].anchor = anchor;
                    heads[i].local = anchor.InverseTransformPoint(b);
                    heads[i].dir = anchor.InverseTransformDirection(dirOut);
                }
                yield return new WaitForSeconds(gap);
            }
        }

        /// <summary>The point of Infinity's shell nearest to p (and the outward direction there).</summary>
        private static bool OntoShell(Vector3 p, float shell, out Vector3 onShell, out Vector3 normal)
        {
            Vector3 v;
            float d = InfinityShell.Distance(p, shell + 1f, out normal, out v);
            onShell = p;
            if (d > shell + 1f) return false;
            onShell = p - normal * (d - shell);
            return true;
        }

        /// <summary>Walk along Infinity's shell from p in direction dir for about this far.</summary>
        private static bool Walk(Vector3 p, Vector3 dir, float length, float shell, out Vector3 end, out Vector3 dirOut, out Vector3 normal)
        {
            const int Steps = 4;
            float step = length / Steps;
            Vector3 cur = p, t = dir;
            normal = Vector3.up;
            int done = 0;
            for (int i = 0; i < Steps; i++)
            {
                Vector3 q = cur + t * step;
                Vector3 n, v;
                float d = InfinityShell.Distance(q, shell + 0.3f, out n, out v);
                if (d > shell + 0.2f) break;          // ran off the end of you
                q -= n * (d - shell);                  // back onto the shell
                Vector3 moved = Vector3.ProjectOnPlane(q - cur, n);
                if (moved.sqrMagnitude < 1e-8f) break;
                t = moved.normalized;
                cur = q;
                normal = n;
                done++;
            }
            end = cur;
            dirOut = t;
            return done > 0;
        }

        private static void Bolt(EffectData arc, Gradient colour, Vector3 a, Vector3 b)
        {
            Creature player = InfinityPlayer.Creature;
            if (!player) return;
            RagdollPart pa = NearestPart(player, a), pb = NearestPart(player, b);
            try { SpellCastLightning.PlayBolt(arc, pa ? pa.transform : null, pb ? pb.transform : null, a, b, colour); }
            catch (Exception e)
            {
                if (!loggedBoltError) { loggedBoltError = true; Debug.LogWarning("[Infinity] Lightning arc: " + e.Message); }
            }
        }

        private static RagdollPart NearestPart(Creature player, Vector3 p)
        {
            RagdollPart best = null;
            float bestSq = float.MaxValue;
            try
            {
                foreach (RagdollPart part in player.ragdoll.parts)
                {
                    if (!part || part.colliderGroup == null) continue;
                    foreach (Collider c in part.colliderGroup.colliders)
                    {
                        if (!c || c.isTrigger) continue;
                        float sq = c.bounds.SqrDistance(p);
                        if (sq < bestSq) { bestSq = sq; best = part; }
                    }
                }
            }
            catch (Exception) { }
            return best;
        }

        // ---------------------------------------------------------------- Thunderbolt (the big thrown bolt)
        // It isn't a ray the catcher can sit on: the skill locks onto you and strikes in the same instant it's thrown.
        // So the enemy's throw is intercepted: aimed at you while Infinity is up, the bolt is drawn from their hand to
        // Infinity and dies there. Anything else (not aimed at you, Infinity down) is the game's own Thunderbolt.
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

        /// <summary>
        /// The Thunderbolt's own bolt, from the caster's hand to Infinity (its end held to the part of you it struck, so
        /// it stays on you for its flash), its own impact bursting there at full speed, and the discharge spreading over
        /// Infinity around you. No damage, no knockback.
        /// </summary>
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
            SpellCastLightning lightning = spell as SpellCastLightning;
            Gradient colour = lightning != null && lightning.boltColorOverride != null ? lightning.boltColorOverride : skill.defaultBoltGradient;
            Creature player = InfinityPlayer.Creature;
            try
            {
                if (main != null)
                {
                    // The bolt's end, on loan from the game's own pool like the game's own Thunderbolt uses, held to you.
                    TransformPoolManager pool = null;
                    Transform tip = null;
                    try { pool = PoolUtils.GetTransformPoolManager(); tip = pool != null ? pool.Get() : null; } catch (Exception) { tip = null; }
                    bool pooled = tip;
                    if (!tip) tip = new GameObject("Infinity_ThunderboltEnd").transform;
                    tip.SetPositionAndRotation(point, Quaternion.LookRotation(normal.normalized));
                    RagdollPart part = player ? NearestPart(player, point) : null;
                    if (part) tip.SetParent(part.transform, true);
                    EffectInstance bolt = main.Spawn(orb, true, null, false);
                    if (bolt != null)
                    {
                        if (colour != null) bolt.SetMainGradient(colour);
                        bolt.SetSource(orb);
                        bolt.SetTarget(tip);
                        bolt.Play(0, false, false);
                    }
                    if (InfinityRunner.Host) InfinityRunner.Host.StartCoroutine(GiveBack(tip, pooled ? pool : null, 3f));
                    else if (!pooled) UnityEngine.Object.Destroy(tip.gameObject, 3f);
                }
            }
            catch (Exception e) { Debug.LogWarning("[Infinity] Thunderbolt bolt: " + e.Message); }
            try { Burst(impact, point, normal, 1f); }
            catch (Exception e) { Debug.LogWarning("[Infinity] Thunderbolt impact: " + e.Message); }
            try { Spread(lightning != null ? lightning.boltEffectData : null, colour, point, true); }
            catch (Exception e) { Debug.LogWarning("[Infinity] Thunderbolt spread: " + e.Message); }
        }

        private static IEnumerator GiveBack(Transform tip, TransformPoolManager pool, float after)
        {
            yield return new WaitForSeconds(after);
            if (!tip) yield break;
            if (pool != null)
            {
                try { pool.Release(tip); } catch (Exception) { }
            }
            else UnityEngine.Object.Destroy(tip.gameObject);
        }
    }
}
