using System;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Talks to an unmodified (vanilla) Zandatsu at runtime, with no compile-time
    /// reference to Zandatsu.dll. Shrine used to need a patched Zandatsu that
    /// exposed a static TryCleave(); that method only built Zandatsu's private
    /// PendingCut and handed it to its private Claim(). This bridge does the same
    /// through reflection on the live ZandatsuScript instance, so any player's
    /// stock Zandatsu works. If an augmented build that still has the public
    /// TryCleave is installed, that is used instead. With no Zandatsu at all,
    /// every call returns false and Shrine falls back to its native wounds.
    /// </summary>
    internal static class ShrineZandatsuBridge
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic |
                                         BindingFlags.Instance | BindingFlags.Static;

        private static bool resolved;
        private static float nextResolve;
        private static Type scriptType, pieceType, pendingType;
        private static MethodInfo claim, cutPiece, publicTryCleave, pieceCanBeCut, planeCut, piecePlaneCut;
        private static PropertyInfo pieceIsDead, goreAllowed;
        private static FieldInfo enabledField, recutField;
        private static FieldInfo pfCreature, pfHitPart, pfPoint, pfNormal, pfVelocity, pfItem, pfFire;
        private static object instance;
        private static bool loggedState;

        private static void Resolve()
        {
            if (resolved) return;
            if (Time.unscaledTime < nextResolve) return;
            nextResolve = Time.unscaledTime + 2f;
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    string name = asm.GetName().Name;
                    if (!string.Equals(name, "Zandatsu", StringComparison.OrdinalIgnoreCase)) continue;
                    scriptType = asm.GetType("Zandatsu.ZandatsuScript", false);
                    pieceType = asm.GetType("Zandatsu.SlicedPiece", false);
                    if (scriptType != null) break;
                }
                if (scriptType == null) return;
                pendingType = scriptType.GetNestedType("PendingCut", All);
                claim = ByArity(scriptType, "Claim", 1);
                cutPiece = ByArity(scriptType, "CutPiece", 7);
                publicTryCleave = ByArity(scriptType, "TryCleave", 5);
                if (publicTryCleave != null && !publicTryCleave.IsStatic) publicTryCleave = null;
                planeCut = scriptType.GetMethod("CutPlane", BindingFlags.Public | BindingFlags.Static);
                piecePlaneCut = scriptType.GetMethod("CutPiecePlane", BindingFlags.Public | BindingFlags.Static);
                enabledField = scriptType.GetField("Enabled", All);
                recutField = scriptType.GetField("RecutPieces", All);
                goreAllowed = scriptType.GetProperty("GoreAllowed", All);
                if (pendingType != null)
                {
                    pfCreature = pendingType.GetField("creature", All);
                    pfHitPart = pendingType.GetField("hitPart", All);
                    pfPoint = pendingType.GetField("point", All);
                    pfNormal = pendingType.GetField("normal", All);
                    pfVelocity = pendingType.GetField("bladeVelocity", All);
                    pfItem = pendingType.GetField("item", All);
                    pfFire = pendingType.GetField("fire", All);
                }
                if (pieceType != null)
                {
                    pieceIsDead = pieceType.GetProperty("IsDead", All);
                    pieceCanBeCut = pieceType.GetMethod("CanBeCut", All, null, new[] { typeof(float) }, null);
                }
                resolved = true;
                Debug.Log("[SHRINE ZANDATSU] bridge: vanilla API " +
                          (claim != null && pendingType != null ? "Claim(PendingCut) found" : "MISSING Claim") +
                          ", CutPiece " + (cutPiece != null ? "found" : "missing") +
                          (publicTryCleave != null ? ", augmented TryCleave present" : "") +
                          (planeCut != null ? ", SHRINE plane cuts (unlimited) present" : ""));
            }
            catch (Exception e)
            {
                resolved = true;   // never retry-spam; the bridge simply stays off
                Debug.LogWarning("[SHRINE ZANDATSU] bridge resolve failed: " + e.Message);
            }
        }

        private static MethodInfo ByArity(Type t, string name, int args)
        {
            foreach (MethodInfo m in t.GetMethods(All))
                if (m.Name == name && m.GetParameters().Length == args) return m;
            return null;
        }
        private static bool warnedPiece;

        /// <summary>The live ZandatsuScript ThunderScript (null when Zandatsu is absent or disabled).</summary>
        private static object Instance()
        {
            Resolve();
            if (scriptType == null) return null;
            if (instance is ThunderScript cached && ThunderScriptManager.thunderScripts.Contains(cached)) return instance;
            instance = null;
            try
            {
                foreach (ThunderScript s in ThunderScriptManager.thunderScripts)
                    if (s != null && scriptType.IsInstanceOfType(s)) { instance = s; break; }
            }
            catch { }
            if (!loggedState)
            {
                loggedState = true;
                Debug.Log("[SHRINE ZANDATSU] bridge: ZandatsuScript instance " + (instance != null ? "found" : "not found"));
            }
            return instance;
        }

        /// <summary>R74: plane orders (instant, unlimited, every piece) are available - from a SHRINE-augmented Zandatsu,
        /// or (R76) run by SHRINE itself against a vanilla Zandatsu (ShrineZandatsuPlanes).</summary>
        internal static bool Planes
        {
            get { Resolve(); return planeCut != null || ShrineZandatsuPlanes.Available; }
        }

        /// <summary>R76: the live ZandatsuScript, for ShrineZandatsuPlanes.</summary>
        internal static object LiveScript() { return Instance(); }

        internal static bool Available
        {
            get { return Instance() != null; }
        }

        private static bool ZEnabled()
        {
            try
            {
                if (enabledField != null && !(bool)enabledField.GetValue(null)) return false;
                if (goreAllowed != null && !(bool)goreAllowed.GetValue(null, null)) return false;
            }
            catch { }
            return true;
        }

        internal static bool RecutPieces
        {
            get
            {
                Resolve();
                try { return recutField == null || (bool)recutField.GetValue(null); }
                catch { return true; }
            }
        }

        /// <summary>
        /// Same contract as the augmented Zandatsu's TryCleave: cut plane contains the
        /// wrist-to-fingers line projected on the surface and the surface normal.
        /// True = queued (not finished).
        /// </summary>
        internal static bool TryCleave(Creature creature, RagdollPart part, Vector3 point,
                                       Vector3 wristToFingers, Vector3 surfaceOutward, float reach = 2.5f)
        {
            object script = Instance();
            if (script == null || !ZEnabled()) return false;
            if (!creature || creature.isPlayer || !creature.gameObject.activeInHierarchy || !part ||
                !creature.ragdoll || !part.ragdoll || part.ragdoll.creature != creature) return false;
            if (planeCut != null)
            {
                Vector3 pn;
                if (!PlaneNormal(wristToFingers, surfaceOutward, out pn)) return false;
                try { return (int)planeCut.Invoke(null, new object[] { creature, part, point, pn, reach }) > 0; }
                catch (Exception e) { Debug.LogWarning("[SHRINE ZANDATSU] CutPlane: " + e.GetBaseException().Message); return false; }
            }
            if (ShrineZandatsuPlanes.Available)
            {
                // R76: vanilla Zandatsu, plane orders run by SHRINE (no edited Zandatsu needed).
                Vector3 pn;
                if (!PlaneNormal(wristToFingers, surfaceOutward, out pn)) return false;
                return ShrineZandatsuPlanes.CutPlane(creature, part, point, pn, reach) > 0;
            }
            if (publicTryCleave != null)
            {
                try
                {
                    return (bool)publicTryCleave.Invoke(null, new object[] { creature, part, point, wristToFingers, surfaceOutward });
                }
                catch (Exception e) { Debug.LogWarning("[SHRINE ZANDATSU] TryCleave: " + e.GetBaseException().Message); }
            }
            if (surfaceOutward.sqrMagnitude < 1e-8f) return false;
            Vector3 n = surfaceOutward.normalized;
            Vector3 line = Vector3.ProjectOnPlane(wristToFingers, n);
            if (line.sqrMagnitude < 1e-6f) return false;
            Vector3 normal = Vector3.Cross(line.normalized, n);
            if (normal.sqrMagnitude < 1e-6f) return false;
            return ClaimPlane(script, creature, part, point, normal.normalized);
        }


        private static bool PlaneNormal(Vector3 wristToFingers, Vector3 surfaceOutward, out Vector3 normal)
        {
            normal = Vector3.zero;
            if (surfaceOutward.sqrMagnitude < 1e-8f) return false;
            Vector3 n = surfaceOutward.normalized;
            Vector3 line = Vector3.ProjectOnPlane(wristToFingers, n);
            if (line.sqrMagnitude < 1e-6f) return false;
            normal = Vector3.Cross(line.normalized, n);
            if (normal.sqrMagnitude < 1e-6f) return false;
            normal.Normalize();
            return true;
        }

        private static bool ClaimPlane(object script, Creature creature, RagdollPart part, Vector3 point, Vector3 normal)
        {
            if (claim == null || pendingType == null || pfCreature == null) return false;
            try
            {
                object cut = Activator.CreateInstance(pendingType);
                pfCreature.SetValue(cut, creature);
                if (pfHitPart != null) pfHitPart.SetValue(cut, part);
                if (pfPoint != null) pfPoint.SetValue(cut, point);
                if (pfNormal != null) pfNormal.SetValue(cut, normal);
                if (pfVelocity != null) pfVelocity.SetValue(cut, Vector3.zero);
                if (pfItem != null) pfItem.SetValue(cut, null);
                if (pfFire != null) pfFire.SetValue(cut, 0f);
                return (bool)claim.Invoke(script, new[] { cut });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SHRINE ZANDATSU] cut request failed: " + e.GetBaseException().Message);
                return false;
            }
        }

        /// <summary>The Zandatsu piece a collider belongs to, or null.</summary>
        internal static Component PieceOf(Component c)
        {
            Resolve();
            if (!c || pieceType == null) return null;
            Component piece = c.GetComponentInParent(pieceType);
            return piece ? piece : null;
        }

        /// <summary>R66: every loose Zandatsu piece in the scene (one search; for the Cube).</summary>
        internal static Component[] AllPieces()
        {
            Resolve();
            if (pieceType == null) return new Component[0];
            try
            {
                UnityEngine.Object[] found = UnityEngine.Object.FindObjectsOfType(pieceType);
                var list = new System.Collections.Generic.List<Component>(found.Length);
                foreach (UnityEngine.Object o in found) { Component c = o as Component; if (c && c.gameObject.activeInHierarchy) list.Add(c); }
                return list.ToArray();
            }
            catch (Exception) { return new Component[0]; }
        }

        internal static bool IsPiece(Component c)
        {
            return PieceOf(c) != null;
        }

        internal static bool PieceDead(Component piece)
        {
            if (!piece) return true;
            try { return pieceIsDead != null && (bool)pieceIsDead.GetValue(piece, null); }
            catch { return false; }
        }

        internal static bool PieceCanBeCut(Component piece, float delay)
        {
            if (!piece) return false;
            try { return pieceCanBeCut == null || (bool)pieceCanBeCut.Invoke(piece, new object[] { delay }); }
            catch { return false; }
        }

        /// <summary>Re-cuts a loose piece along a plane (Zandatsu's own private CutPiece).</summary>
        internal static bool CutPiece(Component piece, Vector3 at, Vector3 planeNormal)
        {
            object script = Instance();
            if (script == null || !piece) return false;
            if (piecePlaneCut != null)
            {
                try { return (int)piecePlaneCut.Invoke(null, new object[] { piece, at, planeNormal, 1.5f }) > 0; }
                catch (Exception e) { Debug.LogWarning("[SHRINE ZANDATSU] CutPiecePlane: " + e.GetBaseException().Message); return false; }
            }
            if (ShrineZandatsuPlanes.Available)
                return ShrineZandatsuPlanes.CutPiecePlane(piece, at, planeNormal, 1.5f) > 0;   // R76: vanilla Zandatsu
            if (cutPiece == null) return false;
            try
            {
                cutPiece.Invoke(script, new object[] { piece, at, planeNormal, Vector3.zero, null, -1, 0f });
                return true;
            }
            catch (Exception e)
            {
                if (!warnedPiece) { warnedPiece = true; Debug.LogWarning("[SHRINE ZANDATSU] piece re-cut failed: " + e.GetBaseException().Message); }
                cutPiece = null;
                return false;
            }
        }
    }
}
