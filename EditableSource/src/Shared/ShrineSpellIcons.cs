using System;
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
        private static Sprite combined, cleave, dismantle, fallen, furnace, soulTransfer, restoration;
        private static Sprite lastDismantleIcon;
        private static bool loggedCleave, loggedDismantle, loggedFallen, loggedFurnace, loggedSoulTransfer, loggedRestoration;
        private static bool errorCombined, errorCleave, errorDismantle, errorFallen, errorFurnace, errorSoulTransfer, errorRestoration;
        public static void Apply(string root)
        {
            if (string.IsNullOrEmpty(root)) return;
            if (!cleave) cleave = Load(root, "Cleave", ref errorCleave);
            if (!dismantle) dismantle = Load(root, "Dismantle", ref errorDismantle);
            if (!combined) combined = Load(root, "Combined", ref errorCombined);
            if(!fallen) fallen=Load(root,"Fallen",ref errorFallen);
            if(!furnace) furnace=Load(root,"Furnace",ref errorFurnace);
            if(!soulTransfer) soulTransfer=Load(root,"SoulTransfer",ref errorSoulTransfer);
            if(!restoration) restoration=Load(root,"TechniqueRestoration",ref errorRestoration);
            Register("SpellShrineIncarnation",fallen,ref loggedFallen);
            Register("SpellShrineSoulTransfer",soulTransfer,ref loggedSoulTransfer);
            Register("SpellShrineTechniqueRestoration",restoration,ref loggedRestoration);
            Register("SpellShrineFurnace",furnace,ref loggedFurnace);
            Register("SpellCleaveNomad", cleave, ref loggedCleave);
            // Combined Shrine: the Dismantle entry is "Shrine" and shows the two-knives icon.
            Sprite shown = ShrineAppearanceSettings.CombinedTechnique && combined ? combined : dismantle;
            if (shown != lastDismantleIcon) { loggedDismantle = false; lastDismantleIcon = shown; }
            Register("SpellShrineDismantle", shown, ref loggedDismantle);
        }

        private static Sprite Load(string root, string name, ref bool errorLogged)
        {
            try
            {
                string path = Path.Combine(root, "Icons/SHRINE_" + name + "_1024.png");
                if (!File.Exists(path)) path = Path.Combine(root, "Icons/SHRINE_" + name + "_512.png");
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
                    new Vector2(0.5f, 0.5f), texture.width * (100f / 512f));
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
