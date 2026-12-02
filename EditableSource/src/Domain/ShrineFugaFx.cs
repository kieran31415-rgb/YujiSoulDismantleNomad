using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>
    /// R54: textured VFX builder for the Domain Furnace (Fuga). Geometry is rebuilt every frame into one mesh per
    /// "batch"; every batch has its own texture and render queue, so the draw order is fixed (glows behind, rays,
    /// ground, the column, pillar, ribbons, lines, sparks, flashes on top).
    /// Rendering is Sprites/Default (texture x vertex colour, alpha-blended): vertex colours above 1 are kept
    /// (float vertex colours), so a bright colour at a low alpha adds light almost like an additive blend
    /// without darkening what is behind it.
    /// R56: the column is real 3D geometry - three nested shells (and the eruption's rolling rings), each split into
    /// the half facing away from you (drawn first) and the half facing you (drawn last), so the volume layers
    /// correctly from any side. No more camera-facing flame sprites.
    /// Ported 1:1 from the offline preview (tools/fuga_preview/fuga_proto.py).
    /// </summary>
    internal sealed class ShrineFugaFx
    {
        // Shell 2 = outer, 1 = middle, 0 = core; B = the half facing away from you, F = the half facing you.
        internal const int Sky=0,Ray=1,Ring=2,GroundGlow=3,Vein=4,Sh2B=5,Sh1B=6,FilB=7,Sh0B=8,Sh0F=9,Halo=10,Sh1F=11,
            Sh2F=12,FilF=13,Pillar=14,Stream=15,Core=16,Lines=17,Spark=18,Smoke=19,Flash=20,Flare=21;
        // R76: untextured batches for the Furnace / Domain Furnace port (domain_ritual3.py): heat marks lying on the
        // hands (Flake) and the six onion shells of the heated air, each split into its back and front half.
        internal const int Flake=22,AirB0=23,AirF0=29;
        internal const int Count=35;
        private static readonly string[] BatchTex={"glow","ray","ring","glow","line","flow","flow","line","flow","flow","glow",
            "flow","flow","line","flame","wisp","line","line","spark","smoke","glow","flare",
            "solid","solid","solid","solid","solid","solid","solid","solid","solid","solid","solid","solid","solid"};
        // Draw order (the preview's ORDER): air back halves outer->inner before the shells, air front halves
        // inner->outer just before the core's front half, the heat marks last.
        private static readonly int[] DrawOrder={Sky,Ray,Ring,GroundGlow,Vein,AirB0,AirB0+1,AirB0+2,AirB0+3,AirB0+4,AirB0+5,
            Sh2B,Sh1B,FilB,Sh0B,AirF0+5,AirF0+4,AirF0+3,AirF0+2,AirF0+1,AirF0,Sh0F,Halo,Sh1F,Sh2F,FilF,Pillar,Stream,Core,Lines,
            Spark,Smoke,Flash,Flare,Flake};
        private static Material[] materials;
        private static int[] queueOf;

        private readonly List<Vector3>[] v=new List<Vector3>[Count];
        private readonly List<Vector2>[] uv=new List<Vector2>[Count];
        private readonly List<Color>[] c=new List<Color>[Count];
        private readonly List<int>[] t=new List<int>[Count];
        private readonly Mesh[] meshes=new Mesh[Count];
        internal Vector3 eye;

        internal ShrineFugaFx()
        {
            for(int i=0;i<Count;i++){v[i]=new List<Vector3>(512);uv[i]=new List<Vector2>(512);c[i]=new List<Color>(512);t[i]=new List<int>(1024);}
        }

        internal void Begin(Vector3 eyePosition)
        {
            eye=eyePosition;
            for(int i=0;i<Count;i++){v[i].Clear();uv[i].Clear();c[i].Clear();t[i].Clear();}
        }

        internal int VertexCount{get{int n=0;for(int i=0;i<Count;i++)n+=v[i].Count;return n;}}
        /// <summary>Writes every batch's current vertex count into mark (length Count), so geometry added after it can be
        /// post-processed (scaled, faded) with Vertices/Colors.</summary>
        internal void Mark(int[] mark){for(int i=0;i<Count;i++)mark[i]=v[i].Count;}
        internal List<Vector3> Vertices(int b){return v[b];}
        internal List<Color> Colors(int b){return c[b];}
        /// <summary>Fades vertices within `reach` of the eye down to `floor` alpha (never fire in your eyes).</summary>
        internal void FadeNear(float reach,float floor)
        {
            float r2=reach*reach;
            for(int b=0;b<Count;b++)
            {
                List<Vector3> vv=v[b];List<Color> cc=c[b];
                for(int i=0;i<vv.Count;i++)
                {
                    float d2=(vv[i]-eye).sqrMagnitude;
                    if(d2>=r2)continue;
                    Color col=cc[i];col.a*=Mathf.Lerp(floor,1f,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(reach*.35f,reach,Mathf.Sqrt(d2))));cc[i]=col;
                }
            }
        }

        // ---- primitives -------------------------------------------------------------------------------
        private void Quad(int b,Vector3 p0,Vector3 p1,Vector3 p2,Vector3 p3,Vector2 a0,Vector2 a1,Vector2 a2,Vector2 a3,Color c0,Color c1,Color c2,Color c3)
        {
            List<Vector3> vv=v[b];int first=vv.Count;
            vv.Add(p0);vv.Add(p1);vv.Add(p2);vv.Add(p3);
            uv[b].Add(a0);uv[b].Add(a1);uv[b].Add(a2);uv[b].Add(a3);
            c[b].Add(c0);c[b].Add(c1);c[b].Add(c2);c[b].Add(c3);
            List<int> tt=t[b];
            tt.Add(first);tt.Add(first+1);tt.Add(first+2);tt.Add(first);tt.Add(first+2);tt.Add(first+3);
        }

        /// <summary>A camera-facing square of full width `size`, turned by `rot` radians. cell 0..3 picks a quarter
        /// of a 2x2 atlas (-1 = the whole texture).</summary>
        internal void Billboard(int b,Vector3 centre,float size,float rot,Color col,int cell=-1)
        {
            if(col.a<=.003f || size<=0f)return;
            Vector3 to=eye-centre;
            if(to.sqrMagnitude<1e-8f)return;
            to.Normalize();
            Vector3 r=Mathf.Abs(to.y)<.98f?Vector3.Cross(Vector3.up,to).normalized:Vector3.right;
            Vector3 u=Vector3.Cross(to,r);
            float cs=Mathf.Cos(rot),sn=Mathf.Sin(rot);
            Vector3 rr=(r*cs+u*sn)*(size*.5f),uu=(u*cs-r*sn)*(size*.5f);
            float u0=0f,v0=0f,u1=1f,v1=1f;
            if(cell>=0){u0=(cell%2)*.5f;v0=(cell/2)*.5f;u1=u0+.5f;v1=v0+.5f;}
            Quad(b,centre-rr-uu,centre+rr-uu,centre+rr+uu,centre-rr+uu,
                new Vector2(u0,v0),new Vector2(u1,v0),new Vector2(u1,v1),new Vector2(u0,v1),col,col,col,col);
        }

        /// <summary>A quad from a to e (half widths wa, we) turned to face the eye round its own axis.</summary>
        internal void Axial(int b,Vector3 a,Vector3 e,float wa,float we,Color ca,Color ce,float v0=0f,float v1=1f)
        {
            if(ca.a<=.003f && ce.a<=.003f)return;
            Vector3 d=e-a;
            Vector3 mid=(a+e)*.5f;
            Vector3 side=Vector3.Cross(d,eye-mid);
            if(side.sqrMagnitude<1e-12f)return;
            side.Normalize();
            Quad(b,a-side*wa,a+side*wa,e+side*we,e-side*we,new Vector2(0f,v0),new Vector2(1f,v0),new Vector2(1f,v1),new Vector2(0f,v1),ca,ca,ce,ce);
        }

        /// <summary>A ribbon through pts[0..n) with half widths hw, colours cols and texture rows vs (u runs across).
        /// Faces the eye, unless `ground` is set: then it lies flat (normal up).</summary>
        internal void Strip(int b,Vector3[] pts,float[] hw,Color[] cols,float[] vs,int n,bool ground=false)
        {
            if(n<2)return;
            List<Vector3> vv=v[b];int first=vv.Count;
            for(int i=0;i<n;i++)
            {
                Vector3 tan=pts[Math.Min(n-1,i+1)]-pts[Math.Max(0,i-1)];
                Vector3 side=Vector3.Cross(tan,ground?Vector3.up:(eye-pts[i]));
                if(side.sqrMagnitude<1e-14f)side=Vector3.right;
                side=side.normalized*hw[i];
                vv.Add(pts[i]-side);vv.Add(pts[i]+side);
                uv[b].Add(new Vector2(0f,vs[i]));uv[b].Add(new Vector2(1f,vs[i]));
                c[b].Add(cols[i]);c[b].Add(cols[i]);
            }
            List<int> tt=t[b];
            for(int i=0;i<n-1;i++)
            {
                int a=first+i*2;
                tt.Add(a);tt.Add(a+1);tt.Add(a+3);tt.Add(a);tt.Add(a+3);tt.Add(a+2);
            }
        }

        /// <summary>Appends ready-made vertices to batch b; returns the index of the first, for Tri().</summary>
        internal int AddVerts(int b,Vector3[] p,Vector2[] a,Color[] col,int n)
        {
            int first=v[b].Count;
            for(int i=0;i<n;i++){v[b].Add(p[i]);uv[b].Add(a[i]);c[b].Add(col[i]);}
            return first;
        }
        /// <summary>Appends triangles to batch b (indices relative to `first`, as returned by AddVerts).</summary>
        internal void Tris(int b,int first,List<int> idx)
        {
            List<int> tt=t[b];
            for(int i=0;i<idx.Count;i++)tt.Add(first+idx[i]);
        }

        /// <summary>A square lying on the ground, full width `size`.</summary>
        internal void Ground(int b,Vector3 centre,float size,Color col,float rot=0f)
        {
            if(col.a<=.003f || size<=0f)return;
            float cs=Mathf.Cos(rot),sn=Mathf.Sin(rot);
            Vector3 x=new Vector3(cs,0f,sn)*(size*.5f),z=new Vector3(-sn,0f,cs)*(size*.5f);
            Quad(b,centre-x-z,centre+x-z,centre+x+z,centre-x+z,new Vector2(0f,0f),new Vector2(1f,0f),new Vector2(1f,1f),new Vector2(0f,1f),col,col,col,col);
        }

        // ---- drawing ----------------------------------------------------------------------------------
        private static void EnsureMaterials()
        {
            if(materials!=null)
            {
                bool ok=true;
                for(int i=0;i<Count;i++)if(!materials[i]){ok=false;break;}
                if(ok)return;
            }
            Shader shader=Shader.Find("Sprites/Default");
            materials=new Material[Count];queueOf=new int[Count];
            for(int k=0;k<Count;k++)queueOf[DrawOrder[k]]=3120+k;
            for(int i=0;i<Count;i++)
            {
                if(!shader)continue;
                var m=new Material(shader){name="SHRINE Fuga "+BatchTex[i]+" #"+i,renderQueue=queueOf[i]};
                m.mainTexture=ShrineFugaTextures.Get(BatchTex[i]);
                m.color=Color.white;
                materials[i]=m;
            }
        }

        private readonly bool[] live=new bool[Count];
        /// <summary>Redraws the meshes uploaded by the last Draw without rebuilding them (R78: the fire is rebuilt at
        /// ~36 Hz and simply redrawn in between - half the CPU cost, motion still smooth in VR).</summary>
        internal void DrawCached()
        {
            for(int i=0;i<Count;i++)
                if(live[i] && meshes[i] && materials[i]!=null)
                    Graphics.DrawMesh(meshes[i],Matrix4x4.identity,materials[i],0,null,0,null,ShadowCastingMode.Off,false);
        }
        internal void Draw()
        {
            EnsureMaterials();
            for(int i=0;i<Count;i++)
            {
                live[i]=false;
                if(t[i].Count==0 || materials[i]==null)continue;
                live[i]=true;
                Mesh m=meshes[i];
                if(!m){m=new Mesh{name="SHRINE Fuga batch "+i,indexFormat=IndexFormat.UInt32};m.MarkDynamic();meshes[i]=m;}
                m.Clear(false);
                m.SetVertices(v[i]);m.SetUVs(0,uv[i]);m.SetColors(c[i]);m.SetTriangles(t[i],0,true);
                Graphics.DrawMesh(m,Matrix4x4.identity,materials[i],0,null,0,null,ShadowCastingMode.Off,false);
            }
        }

        internal void Destroy()
        {
            for(int i=0;i<Count;i++){if(meshes[i])UnityEngine.Object.Destroy(meshes[i]);meshes[i]=null;}
        }
    }

    /// <summary>The Fuga textures (Assets/FX/fuga_*.png, authored offline by tools/fuga_preview/fx_textures.py).
    /// A missing file falls back to a soft procedural blob so nothing ever draws as a hard square.</summary>
    internal static class ShrineFugaTextures
    {
        private static readonly Dictionary<string,Texture2D> cache=new Dictionary<string,Texture2D>();
        internal static Texture2D Get(string name)
        {
            Texture2D tex;
            if(cache.TryGetValue(name,out tex) && tex)return tex;
            if(name=="solid"){tex=Texture2D.whiteTexture;cache[name]=tex;return tex;}
            bool repeatV=name=="flame"||name=="ribbon"||name=="flow"||name=="wisp";
            bool repeatU=name=="flow";
            try
            {
                string root=String.IsNullOrEmpty(ShrineFurnaceSpell.ModRoot)?Path.Combine(Application.persistentDataPath,"Mods","ShrineBeta"):ShrineFurnaceSpell.ModRoot;
                string path=Path.Combine(Path.Combine(Path.Combine(root,"Assets"),"FX"),"fuga_"+name+".png");
                if(File.Exists(path))
                {
                    tex=new Texture2D(2,2,TextureFormat.RGBA32,true);
                    if(ImageConversion.LoadImage(tex,File.ReadAllBytes(path),false))
                    {
                        tex.name="SHRINE fuga_"+name;
                        tex.wrapModeU=repeatU?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
                        tex.wrapModeV=repeatV?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
                        tex.filterMode=FilterMode.Bilinear;
                        cache[name]=tex;
                        return tex;
                    }
                }
                Debug.LogWarning("[SHRINE Fuga] texture missing: "+path+" (using a soft fallback)");
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Fuga] texture "+name+": "+e.Message);}
            tex=Fallback(repeatV,repeatU);
            cache[name]=tex;
            return tex;
        }
        private static Texture2D Fallback(bool repeatV,bool repeatU)
        {
            const int N=64;
            var tex=new Texture2D(N,N,TextureFormat.RGBA32,false){name="SHRINE fuga fallback"};
            tex.wrapModeU=repeatU?TextureWrapMode.Repeat:TextureWrapMode.Clamp;tex.wrapModeV=repeatV?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
            var px=new Color32[N*N];
            for(int y=0;y<N;y++)for(int x=0;x<N;x++)
            {
                float dx=repeatU?0f:(x+.5f)/N*2f-1f,dy=repeatV?0f:(y+.5f)/N*2f-1f;
                float a=Mathf.Clamp01(1f-Mathf.Sqrt(dx*dx+dy*dy));a*=a;
                px[y*N+x]=new Color32(255,255,255,(byte)(255*a));
            }
            tex.SetPixels32(px);tex.Apply(false,true);
            return tex;
        }
    }
}
