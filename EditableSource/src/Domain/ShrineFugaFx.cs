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
    /// ground, fire, pillar, ribbons, lines, sparks, flashes on top). All camera-facing.
    /// Rendering is Sprites/Default (texture x vertex colour, alpha-blended): vertex colours above 1 are kept
    /// (float vertex colours), so a bright colour at a low alpha adds light almost like an additive blend
    /// without darkening what is behind it.
    /// Ported 1:1 from the offline preview (tools/fuga_preview/fuga_proto.py).
    /// </summary>
    internal sealed class ShrineFugaFx
    {
        // R55: puffs and flame tongues come in a "behind the fire" and an "in front of the fire" batch, so a flame
        // between you and the column is drawn over it and one behind it is drawn under it.
        internal const int Sky=0,Ray=1,Ring=2,GroundGlow=3,Vein=4,TongueBack=5,PuffBack=6,Body=7,Pillar=8,BodyCore=9,
            PuffFront=10,TongueFront=11,Stream=12,Core=13,Trail=14,Lines=15,Spark=16,Smoke=17,Flash=18,Flare=19;
        internal const int Count=20;
        private static readonly string[] BatchTex={"glow","ray","ring","glow","line","tongue","puff","body","flame","line",
            "puff","tongue","ribbon","line","flame","line","spark","smoke","glow","flare"};
        /// <summary>Draw order (earliest first).</summary>
        private static readonly int[] Order={Sky,Ray,Ring,GroundGlow,Vein,TongueBack,PuffBack,Body,Pillar,BodyCore,
            PuffFront,TongueFront,Stream,Core,Trail,Lines,Spark,Smoke,Flash,Flare};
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

        /// <summary>A flame-tongue sprite (one quarter of the 2x2 tongue atlas) standing from base to tip, turned to face
        /// the eye round its own axis; hw = half width.</summary>
        internal void Tongue(int b,Vector3 basePos,Vector3 tip,float hw,Color col,int cell)
        {
            if(col.a<=.003f || hw<=0f)return;
            Vector3 d=tip-basePos;
            Vector3 side=Vector3.Cross(d,eye-(basePos+tip)*.5f);
            if(side.sqrMagnitude<1e-12f)return;
            side=side.normalized*hw;
            float u0=(cell%2)*.5f,v0=(cell/2)*.5f;
            Quad(b,basePos-side,basePos+side,tip+side,tip-side,
                new Vector2(u0,v0),new Vector2(u0+.5f,v0),new Vector2(u0+.5f,v0+.5f),new Vector2(u0,v0+.5f),col,col,col,col);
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
            for(int k=0;k<Order.Length;k++)queueOf[Order[k]]=3120+k;
            for(int i=0;i<Count;i++)
            {
                if(!shader)continue;
                var m=new Material(shader){name="SHRINE Fuga "+BatchTex[i]+" #"+i,renderQueue=queueOf[i]};
                m.mainTexture=ShrineFugaTextures.Get(BatchTex[i]);
                m.color=Color.white;
                materials[i]=m;
            }
        }

        internal void Draw()
        {
            EnsureMaterials();
            for(int i=0;i<Count;i++)
            {
                if(t[i].Count==0 || materials[i]==null)continue;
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
            bool repeatV=name=="flame"||name=="ribbon"||name=="body";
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
                        tex.wrapModeU=TextureWrapMode.Clamp;
                        tex.wrapModeV=repeatV?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
                        tex.filterMode=FilterMode.Bilinear;
                        cache[name]=tex;
                        return tex;
                    }
                }
                Debug.LogWarning("[SHRINE Fuga] texture missing: "+path+" (using a soft fallback)");
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Fuga] texture "+name+": "+e.Message);}
            tex=Fallback(repeatV);
            cache[name]=tex;
            return tex;
        }
        private static Texture2D Fallback(bool repeatV)
        {
            const int N=64;
            var tex=new Texture2D(N,N,TextureFormat.RGBA32,false){name="SHRINE fuga fallback"};
            tex.wrapModeU=TextureWrapMode.Clamp;tex.wrapModeV=repeatV?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
            var px=new Color32[N*N];
            for(int y=0;y<N;y++)for(int x=0;x<N;x++)
            {
                float dx=(x+.5f)/N*2f-1f,dy=repeatV?0f:(y+.5f)/N*2f-1f;
                float a=Mathf.Clamp01(1f-Mathf.Sqrt(dx*dx+dy*dy));a*=a;
                px[y*N+x]=new Color32(255,255,255,(byte)(255*a));
            }
            tex.SetPixels32(px);tex.Apply(false,true);
            return tex;
        }
    }
}
