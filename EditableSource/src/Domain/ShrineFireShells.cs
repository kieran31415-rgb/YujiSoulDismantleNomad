using System.Collections.Generic;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Volumetric-looking fire for the domain Furnace blast, done the way fire VFX are usually built:
    ///  - additive blending (light adds to the scene) when the game ships an additive shader;
    ///  - several nested shells per fireball: inner small/bright/white, outer large/dim/orange-red;
    ///  - view-angle fade per vertex: faces pointing at you go transparent, the rim glows (fresnel);
    ///  - no depth write, so shells blend into each other instead of clipping;
    ///  - white -> yellow -> orange -> dark red from the inside out;
    ///  - animated vertex wobble so it never sits still;
    ///  - embers thrown off on top (see ShrineEmbers).
    /// All shells of a frame are written into one mesh and drawn with one call.
    /// </summary>
    internal sealed class ShrineFireShells
    {
        private static Vector3[] baseV;private static int[] baseT;
        private readonly List<Vector3> v=new List<Vector3>(8192);
        private readonly List<Color> c=new List<Color>(8192);
        private readonly List<int> t=new List<int>(16384);
        private Mesh mesh;
        internal static readonly Color White=new Color(1f,.98f,.92f),Yellow=new Color(1f,.82f,.28f),
            Orange=new Color(1f,.45f,.08f),DeepRed=new Color(.55f,.08f,.03f);

        internal void Begin(){v.Clear();c.Clear();t.Clear();}

        /// <summary>One shell. heat 1 = white core .. 0 = dark red edge. rim: how strongly faces toward
        /// the eye fade (1 = only the silhouette glows).</summary>
        internal void Shell(Vector3 centre,Vector3 scale,float heat,float alpha,float rim,float wobble,float time,Vector3 eye)
        {
            if(alpha<=.005f)return;
            Ensure();
            Color col=Heat(heat);
            int first=v.Count;
            for(int i=0;i<baseV.Length;i++)
            {
                Vector3 n=baseV[i];
                float w=1f+wobble*(Mathf.Sin(time*3.1f+n.y*4.3f+n.x*2.7f)*.6f+Mathf.Sin(time*5.3f-n.z*5.1f+n.y*1.9f)*.4f);
                Vector3 p=centre+Vector3.Scale(n*w,scale);
                Vector3 wn=new Vector3(n.x/Mathf.Max(.001f,scale.x),n.y/Mathf.Max(.001f,scale.y),n.z/Mathf.Max(.001f,scale.z)).normalized;
                Vector3 view=(eye-p).normalized;
                float facing=Mathf.Abs(Vector3.Dot(wn,view));
                float a=alpha*Mathf.Lerp(1f,Mathf.Pow(1f-facing,1.6f)*1.6f,rim);
                Color k=col;k.a=Mathf.Clamp01(a);
                v.Add(p);c.Add(k);
            }
            for(int i=0;i<baseT.Length;i++)t.Add(first+baseT[i]);
        }

        internal static Color Heat(float h)
        {
            // Weighted toward orange and deep red, like the rest of the Furnace fire.
            h=Mathf.Pow(Mathf.Clamp01(h),1.3f);
            if(h>.75f)return Color.Lerp(Yellow,White,(h-.75f)/.25f);
            if(h>.45f)return Color.Lerp(Orange,Yellow,(h-.45f)/.30f);
            return Color.Lerp(DeepRed,Orange,h/.45f);
        }

        internal void Draw(Material mat,Bounds bounds)
        {
            if(v.Count==0 || !mat)return;
            if(!mesh){mesh=new Mesh{name="SHRINE fire shells",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.MarkDynamic();}
            mesh.Clear(false);
            mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(t,0,false);mesh.bounds=bounds;
            Graphics.DrawMesh(mesh,Matrix4x4.identity,mat,0);
        }
        internal void Destroy(){if(mesh)Object.Destroy(mesh);mesh=null;}

        // Icosphere, subdivision 2 (162 vertices).
        private static void Ensure()
        {
            if(baseV!=null)return;
            float g=(1f+Mathf.Sqrt(5f))*.5f;
            var verts=new List<Vector3>{new Vector3(-1,g,0),new Vector3(1,g,0),new Vector3(-1,-g,0),new Vector3(1,-g,0),
                new Vector3(0,-1,g),new Vector3(0,1,g),new Vector3(0,-1,-g),new Vector3(0,1,-g),
                new Vector3(g,0,-1),new Vector3(g,0,1),new Vector3(-g,0,-1),new Vector3(-g,0,1)};
            for(int i=0;i<verts.Count;i++)verts[i]=verts[i].normalized;
            var tris=new List<int>{0,11,5,0,5,1,0,1,7,0,7,10,0,10,11,1,5,9,5,11,4,11,10,2,10,7,6,7,1,8,
                3,9,4,3,4,2,3,2,6,3,6,8,3,8,9,4,9,5,2,4,11,6,2,10,8,6,7,9,8,1};
            for(int s=0;s<2;s++)
            {
                var cache=new Dictionary<long,int>();var next=new List<int>();
                System.Func<int,int,int> mid=(a,b)=>
                {
                    long key=a<b?((long)a<<32)|(uint)b:((long)b<<32)|(uint)a;int idx;
                    if(cache.TryGetValue(key,out idx))return idx;
                    verts.Add(((verts[a]+verts[b])*.5f).normalized);idx=verts.Count-1;cache[key]=idx;return idx;
                };
                for(int i=0;i<tris.Count;i+=3)
                {
                    int a=tris[i],b=tris[i+1],cc=tris[i+2];
                    int ab=mid(a,b),bc=mid(b,cc),ca=mid(cc,a);
                    next.AddRange(new[]{a,ab,ca,b,bc,ab,cc,ca,bc,ab,bc,ca});
                }
                tris=next;
            }
            baseV=verts.ToArray();baseT=tris.ToArray();
        }
    }

    /// <summary>Additive material for fire: looks for an additive particle shader the game actually
    /// ships (none is assumed), else falls back to the alpha-blended Sprites shader.</summary>
    internal static class ShrineAdditive
    {
        private static Shader shader;private static bool searched;
        internal static Material Make(string name,int queue)
        {
            if(!searched)
            {
                searched=true;
                foreach(string n in new[]{"Legacy Shaders/Particles/Additive","Mobile/Particles/Additive","Particles/Additive",
                                           "Legacy Shaders/Particles/Additive (Soft)"})
                {Shader s=Shader.Find(n);if(s && s.isSupported){shader=s;break;}}
                // R11 picked up "ThunderRoad/VFX/vfx_fake_bloom_additive_flipbook" here: a flipbook shader that
                // ignores vertex colour, so every shell (the whole fire column) drew nothing. Only plain
                // vertex-coloured legacy particle shaders are accepted now; otherwise Sprites/Default.
                Debug.Log("[SHRINE Domain] Blast fire shader: "+(shader?shader.name+" (additive)":"Sprites/Default (alpha-blended fallback)"));
            }
            if(!shader)return ShrineDomainShared.MakeMaterial(name,queue);
            Material m=new Material(shader){name=name,renderQueue=queue};
            foreach(string tex in new[]{"_MainTex","_BaseMap"})if(m.HasProperty(tex))m.SetTexture(tex,Texture2D.whiteTexture);
            foreach(string col in new[]{"_TintColor","_Color","_BaseColor"})if(m.HasProperty(col))m.SetColor(col,col=="_TintColor"?new Color(.5f,.5f,.5f,.5f):Color.white);
            return m;
        }
    }

    /// <summary>Embers/sparks thrown off the blast: small additive streaks with gravity and drag.</summary>
    internal sealed class ShrineEmbers
    {
        private struct E{internal Vector3 p,v;internal float born,life,size;}
        private readonly List<E> list=new List<E>(512);
        private readonly List<Vector3> v=new List<Vector3>(2048);
        private readonly List<Color> c=new List<Color>(2048);
        private readonly List<int> t=new List<int>(3072);
        private Mesh mesh;
        internal void Emit(Vector3 at,float speed,int count,float now,float spread)
        {
            for(int i=0;i<count && list.Count<480;i++)
            {
                Vector3 d=Random.onUnitSphere;d.y=Mathf.Abs(d.y)*.9f+.1f;
                list.Add(new E{p=at+Random.insideUnitSphere*spread,v=d*speed*Random.Range(.4f,1.2f),born=now,life=Random.Range(.8f,2.4f),size=Random.Range(.03f,.09f)});
            }
        }
        internal void Draw(Material mat,float now,float dt,Vector3 eye,float fade)
        {
            v.Clear();c.Clear();t.Clear();
            for(int i=list.Count-1;i>=0;i--)
            {
                E e=list[i];float a=(now-e.born)/e.life;
                if(a>=1f){list.RemoveAt(i);continue;}
                e.v+=Physics.gravity*dt*.25f;e.v*=1f-dt*.6f;e.p+=e.v*dt;list[i]=e;
                Vector3 tail=e.p-e.v*.04f;
                Vector3 side=Vector3.Cross(e.v,eye-e.p).normalized*e.size*.5f;
                Color hot=ShrineFireShells.Heat(1f-a*.9f);hot.a=(1f-a)*fade;
                int b=v.Count;
                v.Add(e.p+side);v.Add(e.p-side);v.Add(tail);v.Add(tail);
                Color cool=hot;cool.a=0f;c.Add(hot);c.Add(hot);c.Add(cool);c.Add(cool);
                t.Add(b);t.Add(b+1);t.Add(b+2);t.Add(b+1);t.Add(b+3);t.Add(b+2);
            }
            if(v.Count==0 || !mat)return;
            if(!mesh){mesh=new Mesh{name="SHRINE embers"};mesh.MarkDynamic();}
            mesh.Clear(false);mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(t,0,true);
            Graphics.DrawMesh(mesh,Matrix4x4.identity,mat,0);
        }
        internal void Clear(){list.Clear();}
        internal void Destroy(){if(mesh)Object.Destroy(mesh);mesh=null;list.Clear();}
    }
}
