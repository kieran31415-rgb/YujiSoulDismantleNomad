using System;
using System.Collections;
using System.IO;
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
        private Texture2D combinedTexture;   // the two-knives icon while Combined Shrine is on
        private Material material;
        private Material secondMaterial;
        private Mesh mesh;
        private GameObject overlay;
        private GameObject secondOverlay;
        private Transform targetOrb;
        private Transform secondTargetOrb;
        private float nextWheelScan;
        private Vector3 lastVisiblePoint;
        private Vector3 secondLastVisiblePoint;
        private float secondLastVisibleTime = -100f;
        private float lastVisibleTime = -100f;
        private bool warned;
        private Quaternion fixedFirstFacing, fixedSecondFacing;
        private Quaternion firstOrbLocalFacing, secondOrbLocalFacing;
        private Transform capturedFirstOrb, capturedSecondOrb;
        private bool capturedFirst, capturedSecond;
        private const float WheelReleaseFade = 0.27f;
        private const float WheelDiameter = 0.105f;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            ShrineNomad.ShrineLoopGuard.Register(this);
            try
            {
                string root = modData != null ? modData.fullPath : null;
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                    root = Path.Combine(Application.persistentDataPath,
                        "Mods", "ShrineBeta");
                LoadIcon(Path.Combine(root,"Icons","SHRINE_Dismantle_512.png"));
                string combined=Path.Combine(root,"Icons","SHRINE_Combined_512.png");
                if(File.Exists(combined))
                {
                    combinedTexture=new Texture2D(2,2,TextureFormat.RGBA32,false);
                    if(combinedTexture.LoadImage(File.ReadAllBytes(combined))){combinedTexture.filterMode=FilterMode.Bilinear;combinedTexture.wrapMode=TextureWrapMode.Clamp;}
                    else combinedTexture=null;
                }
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
                new Vector2(1,0), new Vector2(0,0),
                new Vector2(0,1), new Vector2(1,1)
            };
            mesh.triangles = new[] { 0,1,2,0,2,3 };
            mesh.RecalculateNormals();
            overlay = new GameObject("SHRINE_DismantleWheelIcon");
            overlay.AddComponent<MeshFilter>().sharedMesh = mesh;
            overlay.AddComponent<MeshRenderer>().sharedMaterial = material;
            overlay.SetActive(false);
            secondOverlay = new GameObject(overlay.name + "_OtherHand");
            secondOverlay.AddComponent<MeshFilter>().sharedMesh = mesh;
            secondMaterial = new Material(material);
            secondOverlay.AddComponent<MeshRenderer>().sharedMaterial = secondMaterial;
            secondOverlay.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(secondOverlay);
            UnityEngine.Object.DontDestroyOnLoad(overlay);
            Debug.Log("[SHRINE] Dismantle wheel PNG loaded");
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            if (!ShrineNomad.ShrineLoopGuard.Enter(this)) return;
            if (!ShrineRuntime.DismantleWheelOn)
            {
                if (overlay) overlay.SetActive(false);
                if (secondOverlay) secondOverlay.SetActive(false);
                targetOrb = null;
                secondTargetOrb = null;
                return;
            }
            if (!overlay || !texture) return;
            // Combined Shrine: Dismantle's orb is the "Shrine" entry, drawn with the two-knives icon.
            Texture wanted=ShrineAppearanceSettings.CombinedTechnique && combinedTexture ? (Texture)combinedTexture : texture;
            if(material && material.mainTexture!=wanted)material.mainTexture=wanted;
            if(secondMaterial && secondMaterial.mainTexture!=wanted)secondMaterial.mainTexture=wanted;
            if (ShrineNomad.ShrineFocusTime.Now >= nextWheelScan)
            {
                nextWheelScan = ShrineNomad.ShrineFocusTime.Now + 0.085f;
                try { ScanWheel(); }
                catch (Exception error)
                {
                    targetOrb = null;
                    secondTargetOrb = null;
                    if (!warned)
                    {
                        warned = true;
                        Debug.LogWarning("[SHRINE] Dismantle wheel scan failed: " +
                            error.Message);
                    }
                }
            }
            UpdateIconPosition();
            UpdateSecondIconPosition();
        }

        private void ScanWheel()
        {
            targetOrb = null;
            secondTargetOrb = null;
            WheelMenuSpell[] wheels = ShrineWheelScan.Get();
            for (int i=0;i<wheels.Length;i++)
            {
                WheelMenuSpell wheel=wheels[i];
                if (!wheel || !wheel.isActiveAndEnabled) continue;
                object shown=Member(wheel,"isShown");
                if (shown is bool && !(bool)shown) continue;
                Transform found=FindDismantleOrb(Member(wheel,"orbs"),0);
                if (found)
                {
                    if (!targetOrb) targetOrb=found;
                    else if (found != targetOrb) { secondTargetOrb=found; break; }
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
            return ShrineCachedReflection.Get(value,name);
        }

        private void UpdateIconPosition()
        {
            if (!targetOrb && Time.unscaledTime - lastVisibleTime >= WheelReleaseFade)
            {
                if (overlay.activeSelf) overlay.SetActive(false);
                capturedFirst=false;capturedFirstOrb=null;
                return;
            }
            Camera camera=Camera.main;
            if (!camera)
            {
                if (overlay.activeSelf) overlay.SetActive(false);
                capturedFirst=false;capturedFirstOrb=null;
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

            if (visibleInWheel && targetOrb && (!capturedFirst || capturedFirstOrb!=targetOrb))
            {
                fixedFirstFacing=Quaternion.LookRotation(facing,Vector3.up);
                
                firstOrbLocalFacing=Quaternion.Inverse(targetOrb.rotation)*fixedFirstFacing;
                capturedFirstOrb=targetOrb;
                capturedFirst=true;
            }
            overlay.transform.position=visibleInWheel && targetOrb
                ? targetOrb.position + (fixedFirstFacing * Vector3.forward) * .04f
                : centre + (fixedFirstFacing*Vector3.forward)*.04f;
            overlay.transform.rotation=visibleInWheel && targetOrb
                ? targetOrb.rotation*firstOrbLocalFacing
                : fixedFirstFacing;
            overlay.transform.localScale=new Vector3(WheelDiameter,WheelDiameter,1f);
        }


        private void UpdateSecondIconPosition()
        {
            if (!secondOverlay) return;
            if (!secondTargetOrb &&
                Time.unscaledTime - secondLastVisibleTime >= WheelReleaseFade)
            {
                if (secondOverlay.activeSelf) secondOverlay.SetActive(false);
                capturedSecond=false;capturedSecondOrb=null;
                return;
            }
            Camera camera = Camera.main;
            if (!camera) { secondOverlay.SetActive(false); return; }
            bool visibleInWheel = secondTargetOrb;
            if (visibleInWheel)
            {
                secondLastVisiblePoint = secondTargetOrb.position;
                secondLastVisibleTime = Time.unscaledTime;
            }
            float since = Time.unscaledTime - secondLastVisibleTime;
            bool visible = visibleInWheel || since < WheelReleaseFade;
            if (secondOverlay.activeSelf != visible) secondOverlay.SetActive(visible);
            if (!visible) return;
            if (secondMaterial)
                secondMaterial.color = new Color(1f,1f,1f,
                    visibleInWheel ? 1f : Mathf.Clamp01(1f-since/WheelReleaseFade));
            Vector3 centre = visibleInWheel ? secondTargetOrb.position : secondLastVisiblePoint;
            Vector3 facing = camera.transform.position - centre;
            if (facing.sqrMagnitude < 0.001f) return;
            facing.Normalize();

            if (visibleInWheel && secondTargetOrb && (!capturedSecond || capturedSecondOrb!=secondTargetOrb))
            {
                fixedSecondFacing=Quaternion.LookRotation(facing,Vector3.up);
                
                secondOrbLocalFacing=Quaternion.Inverse(secondTargetOrb.rotation)*fixedSecondFacing;
                capturedSecondOrb=secondTargetOrb;
                capturedSecond=true;
            }
            secondOverlay.transform.position=visibleInWheel && secondTargetOrb
                ? secondTargetOrb.position + (fixedSecondFacing * Vector3.forward) * .04f
                : centre + (fixedSecondFacing*Vector3.forward)*.04f;
            secondOverlay.transform.rotation=visibleInWheel && secondTargetOrb
                ? secondTargetOrb.rotation*secondOrbLocalFacing
                : fixedSecondFacing;
            secondOverlay.transform.localScale = new Vector3(WheelDiameter,WheelDiameter,1f);
        }

        public override void ScriptUnload()
        {
            if (overlay) UnityEngine.Object.Destroy(overlay);
            if (secondOverlay) UnityEngine.Object.Destroy(secondOverlay);
            if (mesh) UnityEngine.Object.Destroy(mesh);
            if (material) UnityEngine.Object.Destroy(material);
            if (secondMaterial) UnityEngine.Object.Destroy(secondMaterial);
            if (texture) UnityEngine.Object.Destroy(texture);
            base.ScriptUnload();
        }
    }
}
