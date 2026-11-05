using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Keeps standalone, already-functional Cleave hidden from the spell wheel
    /// until SHRINE Incarnation is active with at least one finger. Do not
    /// remove it from the Catalog or alter the known-working Cleave/Zandatsu
    /// cutting DLLs. It is the game's default-skill orb that was leaking.
    /// </summary>
    internal sealed class ShrineCleaveWheelGate
    {
        private readonly List<GameObject> hidden = new List<GameObject>(4);
        private float nextScan;
        private bool warned;
        private static readonly BindingFlags Flags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        public void Tick(bool allowCleave)
        {
            if (allowCleave)
            {
                Restore();
                return;
            }
            // Scan only while an actual spell-wheel object is active.
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.10f;
            try
            {
                WheelMenuSpell[] wheels =
                    UnityEngine.Object.FindObjectsOfType<WheelMenuSpell>();
                foreach (WheelMenuSpell wheel in wheels)
                {
                    if (!wheel || !wheel.isActiveAndEnabled) continue;
                    object shown = Member(wheel, "isShown");
                    if (shown is bool && !(bool)shown) continue;
                    object orbs = Member(wheel, "orbs");
                    Transform orb = FindCleaveOrb(orbs, 0);
                    if (!orb || orb == wheel.transform) continue;
                    GameObject go = orb.gameObject;
                    if (!go || !go.activeSelf || hidden.Contains(go)) continue;
                    hidden.Add(go);
                    // Disables the clickable orb, not merely its icon.
                    // Do not destroy: it can be restored as soon as The Fallen
                    // is active or when the mod unloads.
                    go.SetActive(false);
                }
            }
            catch (Exception e)
            {
                if (warned) return;
                warned = true;
                Debug.LogWarning("[SHRINE] Optional Cleave wheel visibility gate: "
                    + e.Message);
            }
        }

        // Cleave 1.10 has a SECOND independent GameObject for the knife
        // icon, which can otherwise stay visible even if its real orb is
        // hidden. Only its private cosmetic GameObject is suppressed; the
        // Cleave cutting implementation and input code are untouched.
        private static FieldInfo cosmeticSingletonField;
        private static FieldInfo cosmeticIconField;
        private static bool cosmeticFieldsChecked;

        public void SuppressKnifeIconWhenLocked(bool locked)
        {
            if (!locked) return;
            try
            {
                if (!cosmeticFieldsChecked)
                {
                    cosmeticFieldsChecked = true;
                    Type type = Type.GetType(
                        "CleaveNomad.CleaveV1Cosmetics, CleaveNomad", false);
                    if (type != null)
                    {
                        cosmeticSingletonField = type.GetField("instance",
                            BindingFlags.Static | BindingFlags.NonPublic);
                        cosmeticIconField = type.GetField("iconObject",
                            BindingFlags.Instance | BindingFlags.NonPublic);
                    }
                }
                if (cosmeticSingletonField == null ||
                    cosmeticIconField == null) return;
                object cosmetics = cosmeticSingletonField.GetValue(null);
                if (cosmetics == null) return;
                GameObject icon = cosmeticIconField.GetValue(cosmetics) as GameObject;
                if (icon && icon.activeSelf) icon.SetActive(false);
            }
            catch (Exception e)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("[SHRINE] Cleave wheel icon suppression: " +
                        e.Message);
                }
            }
        }

        public void Restore()
        {
            for (int i = 0; i < hidden.Count; i++)
                if (hidden[i]) hidden[i].SetActive(true);
            hidden.Clear();
        }

        private static Transform FindCleaveOrb(object candidate, int depth)
        {
            if (candidate == null || depth > 5 || candidate is string) return null;
            string id = Member(candidate, "id") as string;
            object linked = Member(candidate, "linkedObject");
            string linkedId = Member(linked, "id") as string;
            string linkedSpellId = Member(linked, "spellId") as string;
            string displayed = Member(candidate, "displayName") as string;
            if (id == "SpellCleaveNomad" || id == "CleaveNomad" ||
                linkedId == "SpellCleaveNomad" || linkedId == "CleaveNomad" ||
                linkedSpellId == "CleaveNomad" ||
                displayed == "Cleave 1.10" ||
                (displayed == "Cleave" && id != "SpellShrineIncarnation"))
            {
                return Member(candidate, "transform") as Transform;
            }
            IEnumerable entries = candidate as IEnumerable;
            if (entries != null)
                foreach (object entry in entries)
                {
                    Transform found = FindCleaveOrb(entry, depth + 1);
                    if (found) return found;
                    found = FindCleaveOrb(Member(entry, "Value"), depth + 1);
                    if (found) return found;
                }
            return null;
        }

        private static object Member(object value, string name)
        {
            if (value == null) return null;
            Type type = value.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(name, Flags);
                if (field != null) return field.GetValue(value);
                PropertyInfo prop = type.GetProperty(name, Flags);
                if (prop != null && prop.GetIndexParameters().Length == 0)
                    return prop.GetValue(value, null);
                type = type.BaseType;
            }
            return null;
        }
    }
}
