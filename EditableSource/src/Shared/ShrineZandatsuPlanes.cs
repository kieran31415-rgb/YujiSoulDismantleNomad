using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R76: SHRINE's plane orders, run from SHRINE against an UNMODIFIED (vanilla) Zandatsu - no edited Zandatsu.dll.
    ///
    /// Stock Zandatsu takes one cut per creature at a time and drops a spell cut (no blade item) that arrives while one
    /// is being built; spell re-cuts of loose pieces were spaced out by SHRINE to stay inside its limits. That lost the
    /// second World Cutting Slash on whatever the first had just cut off, and paused cuts on an enemy just cut.
    ///
    /// An order is one PLANE. It lives a moment (2.5 s, longer while it keeps cutting) and cuts, the instant each is free:
    /// what is left of the creature (everything the plane crosses, not only the struck limb chain), and every loose
    /// piece near the cut that the plane really passes through - also pieces that only appear while the order is live.
    /// "Really passes through" is tested on the piece's current skinned mesh (vertices on both sides of the plane), so
    /// a piece that this very plane made (lying on one side, its cap on the plane) is never cut again along its own face.
    /// No cooldowns, no per-creature limit, no spacing between cuts.
    ///
    /// Everything is reached through reflection on Zandatsu's own members (names from its 0.7 source). If any member
    /// is missing (another Zandatsu version), Available stays false and SHRINE keeps its old retry queue.
    /// </summary>
    internal sealed class ShrineZandatsuPlanes : MonoBehaviour
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private const float OrderSeconds = 2.5f;   // how long a plane waits for busy targets / new pieces
        private const float OrderExtend = 1.5f;    // extra life after each cut it starts
        private const float MaxQueueSeconds = 8f; // longest a plane may wait for its turn on a creature
        private const float SideMargin = .012f;    // metres a vertex must be off the plane to count as one side
        private const int MaxBakesPerFrame = 3;    // exact crossing tests per frame (each bakes a skinned mesh)

        private sealed class Order
        {
            internal int id;
            internal Creature creature;    // null: a loose piece order
            internal Vector3 point, normal, near;
            internal float reach, until, born;
            internal bool creatureDone;
            internal readonly HashSet<int> decided = new HashSet<int>();   // pieces already cut or found not crossing
        }

        private static ShrineZandatsuPlanes current;
        private static bool resolved, ok;
        private static float nextResolve;
        private static Type scriptType, pieceType, pendingType;
        private static FieldInfo fPending, fClaimed, fClaimedBy, fAll, fBusy, fSmr, fMaxPieces, fEnabled, fRecut;
        private static FieldInfo pfCreature, pfHitPart, pfPoint, pfNormal, pfVelocity, pfItem, pfFire;
        private static PropertyInfo pIsDead, pGore;
        private static MethodInfo mCutPiece, mCanBeCut;
        private static int nextId = 1;
        private static readonly List<Order> orders = new List<Order>();
        private static readonly List<Vector3> baked = new List<Vector3>(8192);
        private static Mesh bakeMesh;
        private static bool loggedFirst;

        /// <summary>True when vanilla Zandatsu is loaded and every member the orders need was found.</summary>
        internal static bool Available { get { Resolve(); return ok && ShrineZandatsuBridgeInstance() != null; } }

        private static void Resolve()
        {
            if (resolved || Time.unscaledTime < nextResolve) return;
            nextResolve = Time.unscaledTime + 2f;
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!string.Equals(asm.GetName().Name, "Zandatsu", StringComparison.OrdinalIgnoreCase)) continue;
                    scriptType = asm.GetType("Zandatsu.ZandatsuScript", false);
                    pieceType = asm.GetType("Zandatsu.SlicedPiece", false);
                    break;
                }
                if (scriptType == null || pieceType == null) return;   // not loaded (yet): try again in 2 s
                resolved = true;
                pendingType = scriptType.GetNestedType("PendingCut", All);
                fPending = scriptType.GetField("pending", All);
                fClaimed = scriptType.GetField("claimed", All);
                fClaimedBy = scriptType.GetField("claimedBy", All);
                fMaxPieces = scriptType.GetField("MaxPieces", All);
                fEnabled = scriptType.GetField("Enabled", All);
                fRecut = scriptType.GetField("RecutPieces", All);
                pGore = scriptType.GetProperty("GoreAllowed", All);
                mCutPiece = FindCutPiece(scriptType);
                fAll = pieceType.GetField("all", All);
                fBusy = pieceType.GetField("busy", All);
                fSmr = pieceType.GetField("smr", All);
                pIsDead = pieceType.GetProperty("IsDead", All);
                mCanBeCut = pieceType.GetMethod("CanBeCut", All, null, new[] { typeof(float) }, null);
                if (pendingType != null)
                {
                    pfCreature = pendingType.GetField("creature", All); pfHitPart = pendingType.GetField("hitPart", All);
                    pfPoint = pendingType.GetField("point", All); pfNormal = pendingType.GetField("normal", All);
                    pfVelocity = pendingType.GetField("bladeVelocity", All); pfItem = pendingType.GetField("item", All);
                    pfFire = pendingType.GetField("fire", All);
                }
                var missing = new List<string>();
                void Need(object member, string name) { if (member == null) missing.Add(name); }
                Need(pendingType, "PendingCut"); Need(fPending, "pending"); Need(fClaimed, "claimed");
                Need(pfCreature, "PendingCut.creature"); Need(pfPoint, "PendingCut.point"); Need(pfNormal, "PendingCut.normal");
                // Re-cutting loose pieces is optional: without it the creature orders still run.
                pieceCuts = mCutPiece != null && fAll != null && fBusy != null && fSmr != null && pIsDead != null;
                if (!pieceCuts)
                    Debug.LogWarning("[SHRINE ZANDATSU] loose pieces cannot be re-cut by SHRINE on this Zandatsu (" +
                        (mCutPiece == null ? "no usable CutPiece; found: " + CutMethods(scriptType) : "SlicedPiece members missing") + ")");
                ok = missing.Count == 0;
                if (!ok) { Debug.LogWarning("[SHRINE ZANDATSU] plane orders off - this Zandatsu lacks: " + string.Join(", ", missing)); return; }
                // No cut limit: vanilla removes the oldest pieces above Max Pieces (default 60); SHRINE raises it to 200
                // (only ever up - a higher choice in the menu is kept).
                try
                {
                    if (fMaxPieces != null && fMaxPieces.FieldType == typeof(int) && (int)fMaxPieces.GetValue(null) < 200)
                        fMaxPieces.SetValue(null, 200);
                }
                catch (Exception e) { Debug.LogWarning("[SHRINE ZANDATSU] Max Pieces: " + e.Message); }
                // Several cuts at once each run nested Parallel.For work on the thread pool; Mono adds threads slowly
                // (about one every 0.5 s), so a burst of cuts queued behind a too-small pool. Start it warm.
                try
                {
                    System.Threading.ThreadPool.GetMinThreads(out int workers, out int io);
                    int want = Math.Max(workers, Environment.ProcessorCount * 2);
                    if (want > workers) System.Threading.ThreadPool.SetMinThreads(want, io);
                }
                catch (Exception e) { Debug.LogWarning("[SHRINE ZANDATSU] thread pool: " + e.Message); }
                Debug.Log("[SHRINE ZANDATSU] plane orders on vanilla Zandatsu: ready (no cooldowns, no per-creature limit, Max Pieces >= 200" +
                    (pieceCuts ? ", pieces via " + Signature(mCutPiece) : ", creature cuts only") + ")");
            }
            catch (Exception e)
            {
                resolved = true; ok = false;
                Debug.LogWarning("[SHRINE ZANDATSU] plane orders resolve failed: " + e.Message);
            }
        }

        private static bool pieceCuts;
        private static ParameterInfo[] cutParams;
        private static object[] cutArgs;

        /// <summary>CutPiece(SlicedPiece piece, Vector3 point, Vector3 normal, Vector3 bladeVelocity, Item cutter, int hitBody,
        /// float fire) in 0.7-0.8.1; any other shape whose first parameter is the piece and which has a point and a normal is
        /// accepted too - its arguments are matched by type and name (other parameters get neutral defaults).</summary>
        private static MethodInfo FindCutPiece(Type t)
        {
            MethodInfo best = null;
            foreach (MethodInfo m in t.GetMethods(All))
            {
                if (m.Name != "CutPiece" || m.IsStatic) continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length < 3 || ps[0].ParameterType != pieceType) continue;
                int vecs = 0;
                foreach (ParameterInfo pi in ps) if (pi.ParameterType == typeof(Vector3)) vecs++;
                if (vecs < 2) continue;
                if (best == null || ps.Length == 7) best = m;
            }
            if (best != null) { cutParams = best.GetParameters(); cutArgs = new object[cutParams.Length]; }
            return best;
        }
        private static void FillCutArgs(object piece, Vector3 point, Vector3 normal)
        {
            int vec = 0;
            for (int i = 0; i < cutParams.Length; i++)
            {
                ParameterInfo pi = cutParams[i]; Type pt = pi.ParameterType; string n = (pi.Name ?? "").ToLowerInvariant();
                object v;
                if (i == 0) v = piece;
                else if (pt == typeof(Vector3))
                {
                    if (n.Contains("normal")) v = normal;
                    else if (n.Contains("point") || n.Contains("pos")) v = point;
                    else if (n.Contains("vel")) v = Vector3.zero;
                    else v = vec == 0 ? point : vec == 1 ? normal : Vector3.zero;
                    vec++;
                }
                else if (pt == typeof(int)) v = -1;              // hitBody: every body the plane crosses
                else if (pt == typeof(float)) v = 0f;            // fire
                else if (pt == typeof(bool)) v = false;
                else if (pi.HasDefaultValue) v = pi.DefaultValue;
                else v = pt.IsValueType ? Activator.CreateInstance(pt) : null;   // cutter item: none (a spell)
                cutArgs[i] = v;
            }
        }
        private static string Signature(MethodInfo m)
        {
            var sb = new System.Text.StringBuilder(m.Name).Append('(');
            ParameterInfo[] ps = m.GetParameters();
            for (int i = 0; i < ps.Length; i++) { if (i > 0) sb.Append(", "); sb.Append(ps[i].ParameterType.Name).Append(' ').Append(ps[i].Name); }
            return sb.Append(')').ToString();
        }
        private static string CutMethods(Type t)
        {
            var names = new List<string>();
            try { foreach (MethodInfo m in t.GetMethods(All)) if (m.Name.IndexOf("Cut", StringComparison.OrdinalIgnoreCase) >= 0 || m.Name.IndexOf("Piece", StringComparison.OrdinalIgnoreCase) >= 0) names.Add(Signature(m)); }
            catch (Exception e) { names.Add("(" + e.GetType().Name + ")"); }
            return names.Count == 0 ? "nothing" : string.Join("; ", names);
        }

        private static object ShrineZandatsuBridgeInstance() { return ShrineZandatsuBridge.LiveScript(); }

        private static void Ensure()
        {
            if (current) return;
            var go = new GameObject("SHRINE Zandatsu Plane Orders");
            DontDestroyOnLoad(go);
            current = go.AddComponent<ShrineZandatsuPlanes>();
        }

        private static bool ZOn()
        {
            try
            {
                if (fEnabled != null && !(bool)fEnabled.GetValue(null)) return false;
                if (pGore != null && !(bool)pGore.GetValue(null, null)) return false;
            }
            catch { }
            return true;
        }
        private static bool Recut()
        {
            try { return fRecut == null || (bool)fRecut.GetValue(null); } catch { return true; }
        }

        /// <summary>Cut a creature and every piece of it the plane crosses (within reach metres of point). Returns the
        /// order id (> 0), or 0 when it cannot run.</summary>
        internal static int CutPlane(Creature creature, RagdollPart hitPart, Vector3 point, Vector3 normal, float reach)
        {
            if (!Available || !ZOn() || !creature || creature.isPlayer || normal.sqrMagnitude < 1e-8f) return 0;
            return AddOrder(creature, point, normal.normalized, reach, true);
        }

        /// <summary>Cut a loose piece (and the pieces next to it the plane crosses, within reach).</summary>
        internal static int CutPiecePlane(Component piece, Vector3 point, Vector3 normal, float reach)
        {
            if (!Available || !pieceCuts || !ZOn() || !piece || normal.sqrMagnitude < 1e-8f) return 0;
            return AddOrder(null, point, normal.normalized, reach > 0f ? reach : 1.5f, false);
        }

        private static int AddOrder(Creature creature, Vector3 point, Vector3 normal, float reach, bool cutCreature)
        {
            Ensure();
            // The same plane twice (two limbs on one slash line) is one order.
            foreach (Order o in orders)
                if (o.creature == creature && Mathf.Abs(Vector3.Dot(o.normal, normal)) > .999f && Mathf.Abs(Vector3.Dot(o.normal, point - o.point)) < .01f)
                {
                    o.until = Mathf.Max(o.until, Time.unscaledTime + OrderSeconds);
                    o.reach = Mathf.Max(o.reach, reach + Vector3.Distance(point, o.near));
                    return o.id;
                }
            var order = new Order
            {
                id = nextId++, creature = creature, point = point, normal = normal, near = point, reach = reach,
                until = Time.unscaledTime + OrderSeconds, born = Time.unscaledTime, creatureDone = !cutCreature
            };
            orders.Add(order);
            if (!loggedFirst) { loggedFirst = true; Debug.Log("[SHRINE ZANDATSU] first plane order " + order.id); }
            int budget = MaxBakesPerFrame;
            try { TickOrder(order, ref budget); } catch (Exception e) { Debug.LogWarning("[SHRINE ZANDATSU] order: " + e.GetBaseException().Message); }
            return order.id;
        }

        private void LateUpdate()
        {
            if (orders.Count == 0) return;
            int budget = MaxBakesPerFrame;
            for (int i = orders.Count - 1; i >= 0; i--)
            {
                Order o = orders[i];
                if (Time.unscaledTime > o.until) { orders.RemoveAt(i); continue; }
                try { TickOrder(o, ref budget); }
                catch (Exception e) { Debug.LogWarning("[SHRINE ZANDATSU] order " + o.id + ": " + e.GetBaseException().Message); orders.RemoveAt(i); }
            }
        }

        private static void TickOrder(Order o, ref int budget)
        {
            object script = ShrineZandatsuBridgeInstance();
            if (script == null || !ZOn()) return;
            // 1) What is left of the creature: the moment nothing else is cutting it, queue the whole-plane cut.
            if (!o.creatureDone)
            {
                Creature c = o.creature;
                if (!c || !c.gameObject.activeInHierarchy) o.creatureDone = true;
                else
                {
                    var claimed = fClaimed.GetValue(script) as HashSet<Creature>;
                    bool busy = (claimed != null && claimed.Contains(c)) || (c.ragdoll && c.ragdoll.sliceRunning);
                    // Waiting its turn behind the other cuts of this creature (one job at a time): never expire in the
                    // queue - eight planes at once run back to back (capped at MaxQueueSeconds).
                    if (busy) o.until = Mathf.Max(o.until, Mathf.Min(o.born + MaxQueueSeconds, Time.unscaledTime + .5f));
                    if (!busy && claimed != null)
                    {
                        object cut = Activator.CreateInstance(pendingType);
                        pfCreature.SetValue(cut, c);
                        if (pfHitPart != null) pfHitPart.SetValue(cut, null);       // hitBody -1: every part the plane crosses
                        pfPoint.SetValue(cut, o.point);
                        pfNormal.SetValue(cut, o.normal);
                        if (pfVelocity != null) pfVelocity.SetValue(cut, Vector3.zero);
                        if (pfItem != null) pfItem.SetValue(cut, null);
                        if (pfFire != null) pfFire.SetValue(cut, 0f);
                        claimed.Add(c);
                        if (fClaimedBy != null && fClaimedBy.GetValue(script) is IDictionary by) by[c] = null;
                        if (fPending.GetValue(script) is IList pending) pending.Add(cut);
                        o.creatureDone = true;
                        o.until = Mathf.Max(o.until, Time.unscaledTime + OrderExtend);
                    }
                }
            }
            if (!pieceCuts || !Recut()) return;
            // 2) Every loose piece near the cut that the plane really passes through, as soon as it is free.
            if (!(fAll.GetValue(null) is IList all)) return;
            float reach2 = o.reach > 0f ? o.reach * o.reach : float.MaxValue;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i] as Component;
                if (!p) continue;
                int id = p.GetInstanceID();
                if (o.decided.Contains(id)) continue;
                if ((bool)pIsDead.GetValue(p, null)) { o.decided.Add(id); continue; }
                var smr = fSmr.GetValue(p) as SkinnedMeshRenderer;
                if (!smr) continue;
                Bounds b = smr.bounds;
                if (b.SqrDistance(o.near) > reach2) continue;
                if (!BoxCrosses(b, o.point, o.normal)) { o.decided.Add(id); continue; }
                if ((bool)fBusy.GetValue(p)) continue;                 // being cut: it (or its halves) is cut when free
                if (budget <= 0) return;                                // exact tests spread over frames
                budget--;
                o.decided.Add(id);
                if (!MeshCrosses(smr, o.point, o.normal)) continue;    // e.g. a piece this plane made: its cap lies on it
                if (mCanBeCut != null && !(bool)mCanBeCut.Invoke(p, new object[] { 0f })) continue;   // a sliver: done
                FillCutArgs(p, o.point, o.normal);
                mCutPiece.Invoke(script, cutArgs);
                o.until = Mathf.Max(o.until, Time.unscaledTime + OrderExtend);
            }
        }

        private static bool BoxCrosses(Bounds b, Vector3 point, Vector3 normal)
        {
            Vector3 e = b.extents;
            float r = Mathf.Abs(normal.x) * e.x + Mathf.Abs(normal.y) * e.y + Mathf.Abs(normal.z) * e.z;
            return Mathf.Abs(Vector3.Dot(normal, b.center - point)) <= r;
        }

        /// <summary>The piece's current skinned mesh has real volume on both sides of the plane (not just a cap on it).</summary>
        private static bool MeshCrosses(SkinnedMeshRenderer smr, Vector3 point, Vector3 normal)
        {
            if (!bakeMesh) bakeMesh = new Mesh { name = "SHRINE plane test" };
            smr.BakeMesh(bakeMesh, true);
            baked.Clear();
            bakeMesh.GetVertices(baked);
            Transform t = smr.transform;
            Matrix4x4 m = t.localToWorldMatrix;
            int pos = 0, neg = 0, n = baked.Count;
            int step = n > 4000 ? n / 2000 : 1;                        // a sample is plenty for a side count
            int seen = 0;
            for (int i = 0; i < n; i += step)
            {
                float d = Vector3.Dot(m.MultiplyPoint3x4(baked[i]) - point, normal);
                if (d > SideMargin) pos++; else if (d < -SideMargin) neg++;
                seen++;
            }
            int need = Math.Max(6, seen / 50);                          // at least 2% of the mesh on each side
            return pos >= need && neg >= need;
        }

        private void OnDestroy() { if (bakeMesh) Destroy(bakeMesh); }
    }
}
