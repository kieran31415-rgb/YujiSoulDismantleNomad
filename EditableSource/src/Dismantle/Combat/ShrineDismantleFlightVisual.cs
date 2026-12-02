using System;
using CleaveNomad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Clean airborne razor silhouette shared with Cleave impact art.
    /// Its width and length change visuals only; physics remains separate.
    /// World-space orientation follows the recorded CUT axis, not head yaw.
    /// There is NO target-anchored flash in visible weak/karate modes.
    /// Objects are owned by pooled Dismantle projectiles and reused.
    /// </summary>
    internal sealed class ShrineDismantleFlightVisual : MonoBehaviour
    {
        private static Mesh outer, inner;
        private static Material white, black, glow;
        private MeshRenderer outerRenderer, innerRenderer, glowRenderer;
        private float length, width;
        private bool configured;
        private Vector3 alongWorld=Vector3.right;
        private static bool shaderWarning;

        private static bool Prepare()
        {
            if(outer && inner && white && black)return true;
            // v0.8.45: Sprites/Default renders both faces; Unlit/Transparent
            // culled one side so the slash vanished or looked broken.
            Shader shader=Shader.Find("Sprites/Default");
            if(!shader)shader=Shader.Find("Unlit/Transparent");
            if(!shader)
            {
                if(!shaderWarning)
                {
                    shaderWarning=true;
                    Debug.LogWarning("[SHRINE] Flying Dismantle slash has no Quest shader");
                }
                return false;
            }
            if(!outer)outer=CleaveShrineSlashShape.Create(true);
            if(!inner)inner=CleaveShrineSlashShape.Create(false);
            if(!white)
            {
                white=new Material(shader);
                white.name="SHRINE Airborne Silver Hairline";
                white.color=new Color(.82f,.87f,.95f,.66f);
                white.renderQueue=4000;
            }
            if(!black)
            {
                black=new Material(shader);
                black.name="SHRINE Airborne Razor Core";
                black.color=new Color(.008f,.009f,.014f,.96f);
                black.renderQueue=4001;
            }
            return true;
        }

        internal void Configure(bool isKarate,Vector3 forward,Vector3 axis)
        {
            if(!Prepare())return;
            white.color=ShrineDismantleVisibility.Rim(new Color(.82f,.87f,.95f,.66f));
            black.color=ShrineDismantleVisibility.Core(new Color(.008f,.009f,.014f,.96f));
            // R60 High VFX: the same shape and colours, with anti-aliased edges (a soft blade profile across the
            // slash instead of hard polygon edges) and a faint cool glow round it. Simple keeps the original look.
            bool high=ShrineVfx.IsHigh;
            Texture blade=high?ShrineVfxTextures.Blade(true):null;
            white.mainTexture=blade;black.mainTexture=blade;
            bool glowOn=high && ShrineDismantleVisibility.SlashGlow;   // R61: Visuals > Slash Glow (off by default)
            if(glowOn && !glow)
            {
                glow=new Material(white.shader){name="SHRINE Airborne Slash Glow",renderQueue=3999};
                glow.mainTexture=ShrineVfxTextures.GlowAcrossV();
            }
            if(glow)glow.color=ShrineDismantleVisibility.Rim(new Color(1.25f,1.35f,1.65f,.14f));
            if(!outerRenderer)
                outerRenderer=CreateLayer("Original Slash White Edge",outer,white,0f);
            if(!innerRenderer)
                innerRenderer=CreateLayer("Original Slash Black Core",inner,black,.0015f);
            // Physical cut region is unchanged. A narrow visible edge,
            // rather than a broad flying ribbon, communicates slicing.
            length=isKarate?3.9f:1.55f;   // Karate (strong) 50% longer
            width=isKarate?.026f:.0195f;   // Karate thinner (was .042)
            // Visual Intensity: Impact / High VFX slashes are longer and bolder (art only; hits are unchanged).
            length*=ShrineVfx.Scale(1.1f,1.2f);
            width*=ShrineVfx.Scale(1.3f,1.6f);
            outerRenderer.transform.localScale=new Vector3(length,width,1f);
            innerRenderer.transform.localScale=new Vector3(length*.992f,width*.68f,1f);
            outerRenderer.enabled=true;
            innerRenderer.enabled=true;
            if(glowOn)
            {
                if(!glowRenderer)glowRenderer=CreateLayer("Slash Glow",outer,glow,-.001f);
                glowRenderer.transform.localScale=new Vector3(length*1.04f,width*3.4f,1f);
                glowRenderer.enabled=true;
            }
            else if(glowRenderer)glowRenderer.enabled=false;
            configured=true;
            Orient(forward,axis);
        }

        private MeshRenderer CreateLayer(string name,Mesh geometry,
            Material ink,float depth)
        {
            GameObject layer=new GameObject(name);
            layer.transform.SetParent(transform,false);
            layer.transform.localPosition=new Vector3(0f,0f,depth);
            layer.transform.localRotation=Quaternion.identity;
            layer.AddComponent<MeshFilter>().sharedMesh=geometry;
            MeshRenderer renderer=layer.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=ink;
            renderer.receiveShadows=false;
            return renderer;
        }

        internal void Orient(Vector3 forward,Vector3 axis)
        {
            if(!configured || forward.sqrMagnitude<.25f)return;
            forward.Normalize();
            Vector3 along=Vector3.ProjectOnPlane(axis,forward);
            if(along.sqrMagnitude<.02f)return;
            along.Normalize();
            // Local X of the existing slash mesh must equal the REAL
            // hand-swing direction. For a downward karate chop the visible
            // cut is therefore vertical, not upward or screen-horizontal.
            Vector3 up=Vector3.Cross(forward,along);
            if(up.sqrMagnitude<.02f)return;
            // Face once toward the caster on launch. Preserve the original
            // recorded cut axis for the entire flight; head turning cannot
            // rotate a projectile that is already in the world.
            Vector3 cameraFacing=Vector3.zero;
            Camera camera=Camera.main;
            if(camera)
                cameraFacing=Vector3.ProjectOnPlane(
                    camera.transform.position-transform.position,along);
            Vector3 normal=cameraFacing.sqrMagnitude>.01f
                ? cameraFacing.normalized : forward;
            Vector3 vertical=Vector3.Cross(normal,along);
            if(vertical.sqrMagnitude<.02f)vertical=up;
            transform.rotation=Quaternion.LookRotation(normal,vertical.normalized);
            alongWorld=along;
        }

        /// <summary>The visible slash length (for the High VFX after-images).</summary>
        internal float Length{get{return configured?length:0f;}}

        internal void Hide()
        {
            configured=false;
            if(outerRenderer)outerRenderer.enabled=false;
            if(innerRenderer)innerRenderer.enabled=false;
            if(glowRenderer)glowRenderer.enabled=false;
        }
        private void OnDisable(){Hide();}
    }
}
