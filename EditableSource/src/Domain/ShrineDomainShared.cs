using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>Small helpers shared by the domain's visual systems.</summary>
    internal static class ShrineDomainShared
    {
        private static readonly List<Material> owned=new List<Material>();
        private static Material cachedDonor;
        internal static Material MakeMaterial(string name,int queue,Texture texture=null,bool solid=false)
        {
            // Sprites/Default is the one shader every other SHRINE effect already renders correctly with
            // on Quest. The URP Unlit / Lit_Moss / Mobile candidates the model used before were found by
            // Shader.Find but are not compiled into the Quest build, which is exactly what draws pink.
            Material m;
            if(solid)
            {
                // Clone a material already rendering opaquely in this Quest scene.
                // Sprite shaders have fixed ZWrite Off and cannot be made solid by queue alone.
                // One stable donor for open AND closed domains. Without this the closed interior's
                // own renderers (water, dome) could be picked and the shrine looked different.
                // Some maps' first opaque material keeps its colour in a property we don't set: copying it gave
                // a pure white shrine/rubble. A donor must already SHOW a texture through _BaseMap/_MainTex, and
                // the game's own lit shaders are preferred.
                Material donor=cachedDonor;
                if(!donor)
                {
                    int bestScore=-1;
                    foreach(Renderer renderer in UnityEngine.Object.FindObjectsOfType<Renderer>())
                    {
                        if(renderer is SkinnedMeshRenderer || !(renderer is MeshRenderer))continue;
                        // Only what the level really shows: enabled, active, not inventory / UI / book props
                        // (R21 picked a hidden "Inventory_Artifact" moss material: the shrine came out white).
                        if(!renderer.enabled || !renderer.gameObject.activeInHierarchy)continue;
                        string rn=(renderer.gameObject.name+" "+(renderer.transform.root?renderer.transform.root.name:"")).ToLowerInvariant();
                        if(rn.Contains("inventory")||rn.Contains("artifact")||rn.Contains("ui_")||rn.Contains("_ui")||rn.Contains("canvas")||rn.Contains("book")||
                           rn.Contains("holder")||rn.Contains("preview")||rn.Contains("icon")||rn.Contains("player"))continue;
                        if(renderer.gameObject.layer==LayerMask.NameToLayer("UI"))continue;
                        if(renderer.gameObject.name.StartsWith("SHRINE")||
                           (renderer.transform.parent&&renderer.transform.parent.name.StartsWith("SHRINE")))continue;
                        foreach(Material candidate in renderer.sharedMaterials)
                        {
                            if(!candidate || !candidate.shader || !candidate.shader.isSupported ||
                                candidate.renderQueue>2500 || candidate.renderQueue<0)continue;
                            if(candidate.HasProperty("_ZWrite") && candidate.GetFloat("_ZWrite")<.5f)continue;
                            string albedo=candidate.HasProperty("_BaseMap")?"_BaseMap":candidate.HasProperty("_MainTex")?"_MainTex":null;
                            if(albedo==null || !candidate.GetTexture(albedo))continue;
                            string sh=candidate.shader.name.ToLowerInvariant(),mn=candidate.name.ToLowerInvariant();
                            if(mn.Contains("inventory")||mn.Contains("artifact")||mn.Contains("ui_"))continue;
                            // Moss shaders lay a second (moss) layer over upward faces: stripped of its texture
                            // that layer is plain white. Avoid them unless nothing else exists.
                            int score=1+(sh.Contains("thunderroad")?4:0)+(sh.Contains("lit")?2:0)+(sh.Contains("terrain")||sh.Contains("water")||sh.Contains("foliage")||sh.Contains("tree")?-3:0)+
                                      (sh.Contains("moss")||sh.Contains("asshader")?-4:0)+(renderer.isVisible?1:0)+(renderer.isPartOfStaticBatch||renderer.gameObject.isStatic?1:0);
                            if(score>bestScore){bestScore=score;donor=candidate;}
                        }
                    }
                    if(donor)Debug.Log("[SHRINE Domain] Solid material donor: "+donor.name+" / "+donor.shader.name+" (score "+bestScore+", tiling "+(donor.HasProperty("_BaseMap")?donor.GetTextureScale("_BaseMap").ToString():donor.HasProperty("_MainTex")?donor.GetTextureScale("_MainTex").ToString():"-")+", keywords "+string.Join(" ",donor.shaderKeywords)+"; reset to 1x)");
                }
                if(!donor){Debug.LogError("[SHRINE Domain] No native opaque material available for "+name);return null;}
                cachedDonor=donor;
                m=new Material(donor){name=name,renderQueue=2000};
                // The donor is some level material: its normal/detail/mask/occlusion/emission maps were
                // still applied under our texture, painting blotches over the shrine. Strip them all.
                foreach(string prop in m.GetTexturePropertyNames())
                    if(prop!="_BaseMap" && prop!="_MainTex")m.SetTexture(prop,null);
                foreach(string kw in new[]{"_NORMALMAP","_DETAIL_MULX2","_DETAIL_SCALED","_METALLICSPECGLOSSMAP","_OCCLUSIONMAP","_EMISSION","_PARALLAXMAP","_MASKMAP"})
                    m.DisableKeyword(kw);
                foreach(string f in new[]{"_Metallic","_DetailAlbedoMapScale","_DetailNormalMapScale","_OcclusionStrength"})
                    if(m.HasProperty(f))m.SetFloat(f,0f);
                if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.15f);
                if(m.HasProperty("_Glossiness"))m.SetFloat("_Glossiness",.15f);
                foreach(string key in new[]{"_Surface","_SurfaceType","_AlphaClip"})if(m.HasProperty(key))m.SetFloat(key,0f);
                foreach(string key in new[]{"_ZWrite","_SrcBlend"})if(m.HasProperty(key))m.SetFloat(key,1f);
                if(m.HasProperty("_DstBlend"))m.SetFloat("_DstBlend",0f);
                m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");m.DisableKeyword("_ALPHATEST_ON");
                // Any moss / overlay layer the donor shader has: off.
                foreach(string kw in m.shaderKeywords)
                    {string k=kw.ToUpperInvariant();if(k.Contains("MOSS")||k.Contains("TRIPLANAR")||k.Contains("WORLDUV")||k.Contains("WORLD_UV"))m.DisableKeyword(kw);}
                try
                {
                    var sh2=m.shader;
                    for(int i=0;i<sh2.GetPropertyCount();i++)
                    {
                        string pn=sh2.GetPropertyName(i),pl=pn.ToLowerInvariant();
                        if(sh2.GetPropertyType(i)==ShaderPropertyType.Float||sh2.GetPropertyType(i)==ShaderPropertyType.Range)
                        {if(pl.Contains("moss")||pl.Contains("triplanar")||pl.Contains("worlduv"))m.SetFloat(pn,0f);}
                        // The donor's own texture tiling/offset (R22's donor tiled its stone several times:
                        // the shrine came out as small repeated stripes). Our UVs map the texture exactly once.
                        else if(sh2.GetPropertyType(i)==ShaderPropertyType.Texture)
                        {m.SetTextureScale(pn,Vector2.one);m.SetTextureOffset(pn,Vector2.zero);}
                        else if(sh2.GetPropertyType(i)==ShaderPropertyType.Vector && pn.EndsWith("_ST"))
                            m.SetVector(pn,new Vector4(1f,1f,0f,0f));
                    }
                }
                catch(Exception){}
            }
            else
            {
                Shader shader=Shader.Find("Sprites/Default");
                if(!shader || !shader.isSupported)return null;
                m=new Material(shader){name=name,renderQueue=queue};
            }
            Texture tex=texture?texture:Texture2D.whiteTexture;
            foreach(string property in new[]{"_MainTex","_BaseMap","_AlbedoMap"})
                if(m.HasProperty(property))m.SetTexture(property,tex);
            SetTint(m,Color.white);
            // The closed interior is dark; a lit stone material would look black there. Self-light it
            // with its own texture so the closed shrine reads like the open-domain one.
            if(solid && ShrineDomainConfig.Closed && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor",new Color(.33f,.31f,.31f,1f));
                if(m.HasProperty("_EmissionMap"))m.SetTexture("_EmissionMap",tex);
                m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
            }
            owned.Add(m);
            return m;
        }
        internal static void SetTint(Material material,Color color)
        {
            if(!material)return;
            foreach(string property in new[]{"_Color","_BaseColor","_Tint"})
                if(material.HasProperty(property))material.SetColor(property,color);
        }
        internal static void ReleaseMaterial(Material material)
        {
            if(!material)return;
            owned.Remove(material);UnityEngine.Object.Destroy(material);
        }
        internal static void DestroyMaterials()
        {
            foreach(Material m in owned)if(m)UnityEngine.Object.Destroy(m);
            owned.Clear();
        }
        internal static float Frac(float v){return v-(float)Math.Floor(v);}
        internal static float Smooth(float v){v=Mathf.Clamp01(v);return v*v*(3f-2f*v);}
        internal static float EaseOutCubic(float v){v=1f-Mathf.Clamp01(v);return 1f-v*v*v;}
        /// <summary>Deterministic 0..1 hash.</summary>
        internal static float Hash(int a,int b=0)
        {
            unchecked
            {
                uint h=(uint)(a*374761393+b*668265263);
                h=(h^(h>>13))*1274126177u;h^=h>>16;
                return (h&0xFFFFFF)/16777216f;
            }
        }
        /// <summary>Palm centre, same definition the Furnace uses.</summary>
        internal static Vector3 Palm(RagdollHand hand)
        {
            if(!hand)return Vector3.zero;
            Vector3 middle=hand.palmCollider?hand.palmCollider.bounds.center:hand.transform.position;
            return middle;
        }
        private static Mesh sphere,quad;
        internal static Mesh Sphere
        {
            get
            {
                if(sphere)return sphere;
                GameObject g=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere=g.GetComponent<MeshFilter>().sharedMesh;
                UnityEngine.Object.Destroy(g);
                return sphere;
            }
        }
        internal static Mesh Quad
        {
            get
            {
                if(quad)return quad;
                quad=new Mesh{name="SHRINE domain quad"};
                quad.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
                quad.uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
                quad.triangles=new[]{0,1,2,0,2,3};
                quad.RecalculateBounds();
                return quad;
            }
        }
        private static Texture2D radial;
        /// <summary>Soft white radial gradient (alpha falls to 0 at the edge).</summary>
        internal static Texture2D Radial
        {
            get
            {
                if(radial)return radial;
                const int N=64;
                radial=new Texture2D(N,N,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
                for(int y=0;y<N;y++)for(int x=0;x<N;x++)
                {
                    float d=Mathf.Sqrt((x-N*.5f+.5f)*(x-N*.5f+.5f)+(y-N*.5f+.5f)*(y-N*.5f+.5f))/(N*.5f);
                    float a=Mathf.Clamp01(1f-d);a*=a;
                    radial.SetPixel(x,y,new Color(1,1,1,a));
                }
                radial.Apply(false,true);
                return radial;
            }
        }
    }
}
