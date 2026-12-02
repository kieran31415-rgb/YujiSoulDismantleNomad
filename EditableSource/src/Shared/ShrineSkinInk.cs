using System;
using System.Collections.Generic;
using UnityEngine;
namespace ShrineNomad
{
    // Composite approved ink into an instance of the skin's albedo texture.
    // The native skin shader, mesh, blendshapes, lighting and reveal mask remain
    // responsible for rendering. There is no second visible body surface.
    internal sealed class ShrineSkinInk : IDisposable
    {
        private sealed class Stamp { internal Mesh mesh; internal Material ink; }
        private sealed class Surface
        {
            internal SkinnedMeshRenderer renderer;
            internal Material[] originals;
            internal string[] properties;
            internal readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
            internal Texture[] bases;
            internal RenderTexture[] targets;
            internal readonly List<Stamp> stamps=new List<Stamp>();
            internal Mesh mesh;        // the skin mesh this ink was made for
            internal bool dormant;     // the renderer is showing something else (a garment that replaces the body)
        }
        private readonly Dictionary<SkinnedMeshRenderer,Surface> surfaces=new Dictionary<SkinnedMeshRenderer,Surface>();
        private float lastAlpha=-1f,nextDraw,nextBind;
        internal void Add(SkinnedMeshRenderer renderer,Mesh projection,Material ink)
        {
            Vector2[] skinUv=projection.uv2;
            if(skinUv.Length!=projection.vertexCount)throw new InvalidOperationException("Ink projection missing native skin UV");
            Surface surface;
            if(!surfaces.TryGetValue(renderer,out surface))
            {
                surface=new Surface{renderer=renderer,originals=renderer.sharedMaterials,mesh=ShrineTrueForm.Unwrap(renderer.sharedMesh)};
                surface.bases=new Texture[surface.originals.Length];
                surface.targets=new RenderTexture[surface.originals.Length];
                surface.properties=new string[surface.originals.Length];
                for(int i=0;i<surface.originals.Length;i++)
                {
                    Material original=surface.originals[i];if(!original)continue;
                    if(!ShrineFallenMarkings.IsSkinMaterial(original))continue;   // R63: armour and clothing never take ink
                    string property=original.HasProperty("_BaseMap")?"_BaseMap":"_MainTex";
                    if(!original.HasProperty(property))continue;
                    Texture basis=original.GetTexture(property);if(!basis)continue;
                    // Match the native texture resolution; no CPU texture readback.
                    float resolution=Mathf.Min(1f,1024f/Mathf.Max(basis.width,basis.height));
                    var target=new RenderTexture(Mathf.Max(32,Mathf.RoundToInt(basis.width*resolution)),Mathf.Max(32,Mathf.RoundToInt(basis.height*resolution)),0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                    target.name="SHRINE Skin Albedo "+renderer.name;
                    target.wrapMode=basis.wrapMode;target.filterMode=basis.filterMode;target.Create();
                    Graphics.Blit(basis,target);
                    surface.properties[i]=property;surface.bases[i]=basis;surface.targets[i]=target;
                }
                surfaces.Add(renderer,surface);
            }
            var atlas=new Mesh();atlas.name="SHRINE ink UV projection";
            if(skinUv.Length>65535)atlas.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            var vertices=new Vector3[skinUv.Length];
            for(int i=0;i<vertices.Length;i++)vertices[i]=new Vector3(skinUv[i].x,skinUv[i].y,0f);
            atlas.vertices=vertices;atlas.uv=projection.uv;
            atlas.triangles=projection.triangles;
            var paint=new Material(ink);
            if(paint.HasProperty("_Cull"))paint.SetFloat("_Cull",0f);
            if(paint.HasProperty("_ZTest"))paint.SetFloat("_ZTest",8f);
            if(paint.HasProperty("_ZWrite"))paint.SetFloat("_ZWrite",0f);
            surface.stamps.Add(new Stamp{mesh=atlas,ink=paint});lastAlpha=-1f;
        }
        internal void Fade(float alpha)
        {
            alpha=Mathf.Clamp01(alpha);
            if(Mathf.Abs(alpha-lastAlpha)<.001f || (alpha>0f && alpha<1f && Time.unscaledTime<nextDraw))return;
            nextDraw=Time.unscaledTime+.04f;lastAlpha=alpha;
            RenderTexture previous=RenderTexture.active;
            try
            {
                foreach(Surface surface in surfaces.Values)
                {
                    if(!surface.renderer)continue;
                    for(int i=0;i<surface.targets.Length;i++)
                    {
                        RenderTexture target=surface.targets[i];if(!target)continue;
                        Graphics.Blit(surface.bases[i],target);
                        if(alpha<=0f)continue;
                        // Reference (Sukuna's first appearance): the marks do not fade, they
                        // bloom out of ink blots that spread and join into the full pattern.
                        // Below full, the ink is drawn into a scratch texture and composited
                        // through a UV grid whose alpha follows a growing blot field.
                        bool growing=alpha<.999f && Grid();
                        RenderTexture scratch=null;
                        if(growing)
                        {
                            scratch=RenderTexture.GetTemporary(target.width,target.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                            RenderTexture.active=scratch;GL.Clear(false,true,new Color(0f,0f,0f,0f));
                        }
                        else RenderTexture.active=target;
                        GL.PushMatrix();
                        try
                        {
                            GL.LoadOrtho();
                            foreach(Stamp stamp in surface.stamps)
                            {
                                stamp.ink.color=Color.white;
                                if(stamp.ink.HasProperty("_BaseColor"))stamp.ink.SetColor("_BaseColor",Color.white);
                                if(stamp.ink.SetPass(0))Graphics.DrawMeshNow(stamp.mesh,Matrix4x4.identity);
                            }
                            if(growing)
                            {
                                RenderTexture.active=target;
                                UpdateGrid(alpha);
                                gridMaterial.mainTexture=scratch;
                                if(gridMaterial.SetPass(0))Graphics.DrawMeshNow(gridMesh,Matrix4x4.identity);
                            }
                        }
                        finally{GL.PopMatrix();if(scratch)RenderTexture.ReleaseTemporary(scratch);}
                    }
                }
            }
            finally{RenderTexture.active=previous;}
            nextBind=0f;Maintain();
        }
        // ---- spreading-blot reveal grid -------------------------------------------------
        private const int GridN=72;
        private Mesh gridMesh;private Material gridMaterial;
        private float[] gridThreshold;private Color[] gridColors;
        private bool Grid()
        {
            if(gridMesh)return gridMaterial;
            Shader shader=Shader.Find("Sprites/Default");
            if(!shader)return false;
            gridMaterial=new Material(shader){name="SHRINE ink reveal"};
            int n=GridN+1;
            var v=new Vector3[n*n];var uv=new Vector2[n*n];gridColors=new Color[n*n];gridThreshold=new float[n*n];
            // Blot seeds over the whole atlas; each texel unlocks when the blot nearest to it
            // has grown far enough, with ragged noise on the front.
            var rnd=new System.Random(1999);
            var seeds=new Vector2[90];var size=new float[seeds.Length];
            for(int s=0;s<seeds.Length;s++){seeds[s]=new Vector2((float)rnd.NextDouble(),(float)rnd.NextDouble());size[s]=.6f+.8f*(float)rnd.NextDouble();}
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                int k=y*n+x;Vector2 p=new Vector2(x/(float)GridN,y/(float)GridN);
                v[k]=new Vector3(p.x,p.y,0f);uv[k]=p;
                float best=9f;
                for(int s=0;s<seeds.Length;s++){float d=(p-seeds[s]).magnitude/size[s];if(d<best)best=d;}
                float noise=Mathf.PerlinNoise(p.x*23f,p.y*23f)*.35f;
                gridThreshold[k]=Mathf.Clamp01(best*5.5f+noise);
            }
            var t=new int[GridN*GridN*6];int q=0;
            for(int y=0;y<GridN;y++)for(int x=0;x<GridN;x++)
            {
                int a=y*n+x,b=a+1,c=a+n,d=c+1;
                t[q++]=a;t[q++]=c;t[q++]=b;t[q++]=b;t[q++]=c;t[q++]=d;
            }
            gridMesh=new Mesh{name="SHRINE ink reveal grid"};
            gridMesh.vertices=v;gridMesh.uv=uv;gridMesh.colors=gridColors;gridMesh.triangles=t;
            return true;
        }
        private void UpdateGrid(float progress)
        {
            // Ink-black blots first, then the bands snap together: a sharp front, not a fade.
            float front=progress*1.25f;
            for(int k=0;k<gridColors.Length;k++)
            {
                float a=Mathf.Clamp01((front-gridThreshold[k])/.08f);
                gridColors[k]=new Color(1f,1f,1f,a);
            }
            gridMesh.colors=gridColors;
        }
        private readonly MaterialPropertyBlock rendererBlock=new MaterialPropertyBlock();
        private static readonly string[] RevealProps={"_RevealMask","_RevealMask2","_BloodMask","_DamageMask"};
        private static bool loggedCarry,loggedEmpty;
        /// <summary>A per-material block hides the renderer-wide block for that material, so EVERY value the game
        /// keeps renderer-wide (wound mask, reveal params, colours) is carried into ours, not just a few textures.
        /// Missing values left the wound shader on defaults: Fallen wounds drew as big smeared blotches.</summary>
        private void CarryRendererBlock(Material mat,MaterialPropertyBlock into,string albedo)
        {
            if(!mat || !mat.shader)return;
            var carried=loggedCarry?null:new System.Text.StringBuilder();
            Shader sh=mat.shader;
            for(int p=0;p<sh.GetPropertyCount();p++)
            {
                string n=sh.GetPropertyName(p);
                if(n==albedo)continue;
                int id=sh.GetPropertyNameId(p);
                bool hit=false;
                switch(sh.GetPropertyType(p))
                {
                    case UnityEngine.Rendering.ShaderPropertyType.Texture:
                        if(rendererBlock.HasTexture(id)){Texture tex=rendererBlock.GetTexture(id);if(tex){into.SetTexture(id,tex);hit=true;}}
                        break;
                    case UnityEngine.Rendering.ShaderPropertyType.Color:
                        if(rendererBlock.HasColor(id)){into.SetColor(id,rendererBlock.GetColor(id));hit=true;}
                        else if(rendererBlock.HasVector(id)){into.SetVector(id,rendererBlock.GetVector(id));hit=true;}
                        break;
                    case UnityEngine.Rendering.ShaderPropertyType.Vector:
                        if(rendererBlock.HasVector(id)){into.SetVector(id,rendererBlock.GetVector(id));hit=true;}
                        break;
                    default:
                        if(rendererBlock.HasFloat(id)){into.SetFloat(id,rendererBlock.GetFloat(id));hit=true;}
                        else if(rendererBlock.HasInt(id)){into.SetInt(id,rendererBlock.GetInt(id));hit=true;}
                        break;
                }
                if(hit && carried!=null)carried.Append(n).Append(' ');
            }
            // Mask textures the shader may not declare as properties.
            foreach(string name in RevealProps)
                if(rendererBlock.HasTexture(name)){Texture tex=rendererBlock.GetTexture(name);if(tex)into.SetTexture(name,tex);}
            if(carried!=null && carried.Length>0)
            {loggedCarry=true;Debug.Log("[SHRINE] Fallen skin keeps native wound values: "+carried+"("+mat.shader.name+")");}
        }
        internal void Maintain()
        {
            if(Time.unscaledTime<nextBind)return;
            nextBind=Time.unscaledTime+.10f;
            bool changed=false;
            foreach(Surface surface in surfaces.Values)
            {
                if(!surface.renderer)continue;
                // Clothing that REPLACES the body (Manikin swaps this renderer's mesh and material for the garment's):
                // the ink must not follow onto the garment. Step aside until the skin mesh comes back, then rebind
                // at once, so taking the garment off shows the markings with no gap.
                if(ShrineTrueForm.Unwrap(surface.renderer.sharedMesh)!=surface.mesh)
                {
                    if(!surface.dormant)
                    {
                        surface.dormant=true;
                        for(int i=0;i<surface.targets.Length;i++)if(surface.targets[i])surface.renderer.SetPropertyBlock(null,i);
                        Debug.Log("[SHRINE] Markings step aside: "+surface.renderer.name+" now shows a garment");
                    }
                    continue;
                }
                if(surface.dormant){surface.dormant=false;Debug.Log("[SHRINE] Markings back on "+surface.renderer.name);}
                Material[] current=surface.renderer.sharedMaterials;
                for(int i=0;i<surface.targets.Length && i<current.Length;i++)
                {
                    if(!surface.targets[i] || !current[i])continue;
                    string property=surface.properties[i];
                    // Manikin can reuse a renderer and replace only its material.
                    // Do not reapply a skin atlas to a newly equipped garment.
                    if(!ShrineFallenMarkings.IsSkinMaterial(current[i]))
                    {
                        surface.renderer.GetPropertyBlock(surface.block,i);
                        if(current[i].HasProperty(property))surface.block.SetTexture(property,current[i].GetTexture(property));
                        surface.renderer.SetPropertyBlock(surface.block,i);
                        continue;
                    }
                    if(current[i].HasProperty(property))
                    {
                        Texture native=current[i].GetTexture(property);
                        if(native && native!=surface.targets[i] && native!=surface.bases[i])
                        {surface.bases[i]=native;changed=true;}
                    }
                    // Merge with native reveal properties; never clear the block
                    // or replace the skin material when a wound is painted.
                    // A per-material block hides the renderer-wide block for that material, so the
                    // renderer-wide reveal values (mask texture, wound params) are carried into ours;
                    // otherwise the wound shader fell back to defaults and a bruise flooded the limb.
                    surface.renderer.GetPropertyBlock(rendererBlock);
                    surface.renderer.GetPropertyBlock(surface.block,i);
                    if(!rendererBlock.isEmpty)CarryRendererBlock(current[i],surface.block,property);
                    else if(!loggedEmpty){loggedEmpty=true;Debug.Log("[SHRINE] Fallen skin: no renderer-wide values on "+surface.renderer.name+" ("+current[i].name+" / "+current[i].shader.name+", reveal mask "+(current[i].HasProperty("_RevealMask")&&current[i].GetTexture("_RevealMask")?"on material":"none")+")");}
                    surface.block.SetTexture(property,surface.targets[i]);
                    surface.renderer.SetPropertyBlock(surface.block,i);
                }
            }
            if(changed){float alpha=lastAlpha;lastAlpha=-1f;Fade(alpha);}
        }
        /// <summary>R72: one line per inked skin renderer, for "markings not appearing" reports: whether it is
        /// drawn at all, which material/shader it now uses, and whether our inked albedo is still bound to it
        /// (another mod writing the same slot would show "bound=False").</summary>
        internal void Report()
        {
            var b=new System.Text.StringBuilder("[SHRINE MARKINGS] state:");
            foreach(Surface surface in surfaces.Values)
            {
                SkinnedMeshRenderer r=surface.renderer;
                if(!r){b.Append(" | (destroyed)");continue;}
                b.Append(" | ").Append(r.name).Append(" on=").Append(r.enabled && r.gameObject.activeInHierarchy)
                 .Append(" seen=").Append(r.isVisible).Append(" dormant=").Append(surface.dormant);
                Material[] live=r.sharedMaterials;
                for(int i=0;i<surface.targets.Length && i<live.Length;i++)
                {
                    if(!surface.targets[i])continue;
                    r.GetPropertyBlock(surface.block,i);
                    Texture bound=surface.block.GetTexture(surface.properties[i]);
                    b.Append(" [").Append(i).Append(' ').Append(live[i]?live[i].shader.name:"null")
                     .Append(" bound=").Append(bound==surface.targets[i]).Append(']');
                }
            }
            Debug.Log(b.ToString());
        }
        public void Dispose()
        {
            foreach(Surface surface in surfaces.Values)
            {
                if(surface.renderer)
                {
                    Material[] live=surface.renderer.sharedMaterials;
                    for(int i=0;i<surface.targets.Length && i<live.Length;i++)if(surface.targets[i])
                    {
                        // Equipment may have replaced this material since Add.
                        // Restore its own albedo, not the former skin's texture.
                        string property=surface.properties[i];
                        Texture native=live[i] && live[i].HasProperty(property)?live[i].GetTexture(property):surface.bases[i];
                        surface.renderer.GetPropertyBlock(surface.block,i);
                        surface.block.SetTexture(property,native);
                        surface.renderer.SetPropertyBlock(surface.block,i);
                        // Only our albedo override lived in this per-material block: drop it entirely so the
                        // native reveal/wound values apply untouched again.
                        surface.block.Clear();surface.renderer.SetPropertyBlock(null,i);
                    }
                }
                for(int i=0;i<surface.targets.Length;i++)if(surface.targets[i])
                {
                    surface.targets[i].Release();UnityEngine.Object.Destroy(surface.targets[i]);
                }
                foreach(Stamp stamp in surface.stamps){UnityEngine.Object.Destroy(stamp.mesh);UnityEngine.Object.Destroy(stamp.ink);}
            }
            surfaces.Clear();lastAlpha=-1f;
        }
    }
}
