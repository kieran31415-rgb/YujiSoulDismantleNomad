using System;
using System.Collections;
using System.IO;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Renders the supplied Dismantle PNG above its own wheel orb. Cleave's
    /// separate, Quest-working wheel renderer is not modified. This is purely
    /// visual and never affects spell registration or combat state.
    /// </summary>
    public sealed class ShrineDismantleWheelIcon : ThunderScript
    {
        private Texture2D texture;
        private Material material;
        private Mesh mesh;
        private GameObject overlay;
        private Transform targetOrb;
        private float nextWheelScan;
        private Vector3 lastVisiblePoint;
        private float lastVisibleTime = -100f;
        private bool warned;
        private const float WheelReleaseFade = 0.27f;
        private const float WheelDiameter = 0.105f;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            try
            {
                string root = modData != null ? modData.fullPath : null;
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                    root = Path.Combine(Application.persistentDataPath,
                        "Mods", "ShrineCombatTest");
                LoadIcon(Path.Combine(root,"Icons","SHRINE_Dismantle_512.png"));
            }
            catch (Exception error)
            {
                Debug.LogWarning("[SHRINE] Dismantle wheel icon setup failed: " + error);
            }
        }

        private void LoadIcon(string path)
        {
            if (!File.Exists(path))
            {
                Debug.LogWarning("[SHRINE] Missing Dismantle wheel PNG: " + path);
                return;
            }
            texture = new Texture2D(2,2,TextureFormat.RGBA32,false);
            if (!texture.LoadImage(File.ReadAllBytes(path)))
                throw new InvalidDataException("Dismantle PNG could not be decoded");
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            Shader shader = Shader.Find("Unlit/Transparent");
            if (!shader) shader = Shader.Find("Sprites/Default");
            if (!shader) throw new InvalidOperationException("No wheel icon shader");
            material = new Material(shader);
            material.mainTexture = texture;
            material.color = Color.white;
            material.renderQueue = 4000;
            mesh = new Mesh();
            mesh.name = "ShrineDismantleWheelQuad";
            mesh.vertices = new[] {
                new Vector3(-0.5f,-0.5f,0f), new Vector3(0.5f,-0.5f,0f),
                new Vector3(0.5f,0.5f,0f), new Vector3(-0.5f,0.5f,0f)
            };
            mesh.uv = new[] {
                new Vector2(0,0), new Vector2(1,0),
                new Vector2(1,1), new Vector2(0,1)
            };
            mesh.triangles = new[] { 0,1,2,0,2,3 };
            mesh.RecalculateNormals();
            overlay = new GameObject("SHRINE_DismantleWheelIcon");
            overlay.AddComponent<MeshFilter>().sharedMesh = mesh;
            overlay.AddComponent<MeshRenderer>().sharedMaterial = material;
            overlay.SetActive(false);
            Debug.Log("[SHRINE] Dismantle wheel PNG loaded");
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            if (!ShrineRuntime.CanWeak)
            {
                if (overlay) overlay.SetActive(false);
                targetOrb = null;
                return;
            }
            if (!overlay || !texture) return;
            if (Time.time >= nextWheelScan)
            {
                nextWheelScan = Time.time + 0.085f;
                try { ScanWheel(); }
                catch (Exception error)
                {
                    targetOrb = null;
                    if (!warned)
                    {
                        warned = true;
                        Debug.LogWarning("[SHRINE] Dismantle wheel scan failed: " +
                            error.Message);
                    }
                }
            }
            UpdateIconPosition();
        }

        private void ScanWheel()
        {
            targetOrb = null;
            WheelMenuSpell[] wheels = UnityEngine.Object.FindObjectsOfType<WheelMenuSpell>();
            for (int i=0;i<wheels.Length;i++)
            {
                WheelMenuSpell wheel=wheels[i];
                if (!wheel || !wheel.isActiveAndEnabled) continue;
                object shown=Member(wheel,"isShown");
                if (shown is bool && !(bool)shown) continue;
                Transform found=FindDismantleOrb(Member(wheel,"orbs"),0);
                if (found)
                {
                    targetOrb=found;
                    break;
                }
            }
        }

        private static Transform FindDismantleOrb(object candidate,int depth)
        {
            if (candidate==null || depth>5 || candidate is string) return null;
            string id=Member(candidate,"id") as string;
            object linked=Member(candidate,"linkedObject");
            string linkedId=Member(linked,"id") as string;
            string displayed=Member(candidate,"displayName") as string;
            if (IsDismantle(id) || IsDismantle(linkedId) ||
                displayed=="Dismantle" || displayed=="Dismantle (Weak / Strong)")
                return Member(candidate,"transform") as Transform;
            IEnumerable entries=candidate as IEnumerable;
            if (entries!=null)
            {
                foreach(object entry in entries)
                {
                    Transform found=FindDismantleOrb(entry,depth+1);
                    if (found) return found;
                    found=FindDismantleOrb(Member(entry,"Value"),depth+1);
                    if (found) return found;
                }
            }
            return null;
        }

        private static bool IsDismantle(string id)
        {
            return id=="ShrineDismantle" || id=="SpellShrineDismantle";
        }

        private static object Member(object value,string name)
        {
            if (value==null) return null;
            Type type=value.GetType();
            const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|
                BindingFlags.Instance;
            while(type!=null)
            {
                FieldInfo f=type.GetField(name,flags);
                if(f!=null) return f.GetValue(value);
                PropertyInfo p=type.GetProperty(name,flags);
                if(p!=null && p.GetIndexParameters().Length==0)
                    return p.GetValue(value,null);
                type=type.BaseType;
            }
            return null;
        }

        private void UpdateIconPosition()
        {
            Camera camera=Camera.main;
            if (!camera)
            {
                if (overlay.activeSelf) overlay.SetActive(false);
                return;
            }
            bool visibleInWheel=targetOrb;
            if (visibleInWheel)
            {
                lastVisiblePoint=targetOrb.position;
                lastVisibleTime=Time.unscaledTime;
            }
            float since=Time.unscaledTime-lastVisibleTime;
            bool visible=visibleInWheel || since<WheelReleaseFade;
            if (overlay.activeSelf!=visible) overlay.SetActive(visible);
            if (!visible) return;
            float alpha=visibleInWheel ? 1f :
                Mathf.Clamp01(1f-since/WheelReleaseFade);
            if (material) material.color=new Color(1f,1f,1f,alpha);
            Vector3 centre=visibleInWheel ? targetOrb.position : lastVisiblePoint;
            Vector3 facing=camera.transform.position-centre;
            if (facing.sqrMagnitude<0.001f) return;
            facing.Normalize();
            overlay.transform.position=centre+facing*0.04f;
            overlay.transform.rotation=Quaternion.LookRotation(facing,
                camera.transform.up);
            overlay.transform.localScale=new Vector3(WheelDiameter,WheelDiameter,1f);
        }

        public override void ScriptUnload()
        {
            if (overlay) UnityEngine.Object.Destroy(overlay);
            if (mesh) UnityEngine.Object.Destroy(mesh);
            if (material) UnityEngine.Object.Destroy(material);
            if (texture) UnityEngine.Object.Destroy(texture);
            base.ScriptUnload();
        }
    }
}
