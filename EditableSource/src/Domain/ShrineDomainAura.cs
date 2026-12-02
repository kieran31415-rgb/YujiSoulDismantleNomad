using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// The shrine's red aura. Not a screen filter: it exists in the world around the shrine.
    ///  (No real light: a per-pixel light was too expensive on Quest.)
    ///  - Nested translucent red haze shells around it (inner small and denser, outer large and faint).
    ///    From outside they read as a red glow around the building; walking in you pass inside more and
    ///    more of them, and each one you are inside tints everything seen through it, so the world
    ///    turns redder the closer you get. A slow breathing pulse keeps it alive.
    /// </summary>
    internal sealed class ShrineDomainAura
    {
        private const int Shells=5;
        private Material material;
        private Light light;
        private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        private static readonly int ColorId=Shader.PropertyToID("_Color");
        private Vector3 at;private float size,shown;
        private bool on;

        internal void Begin(Vector3 shrineCentre,float footprint)
        {
            at=shrineCentre;size=Mathf.Max(3f,footprint);on=true;shown=0f;
            if(!material)material=ShrineDomainShared.MakeMaterial("SHRINE aura",3020);
            // No real light: a per-pixel point light over ~45m redrew the whole area on Quest (lag).
        }

        /// <summary>level 0..1: overall strength (fades in with the shrine, out when it ends).</summary>
        internal void Draw(float level)
        {
            if(!on)return;
            shown=Mathf.MoveTowards(shown,Mathf.Clamp01(level),Time.unscaledDeltaTime*.8f);
            if(shown<=.002f){if(light)light.enabled=false;return;}
            Ensure();
            float pulse=.85f+.15f*Mathf.Sin(Time.unscaledTime*1.7f);
            Camera cam=Camera.main;
            float closeness=0f;
            if(cam)
            {
                float d=Vector3.Distance(new Vector3(cam.transform.position.x,at.y,cam.transform.position.z),at);
                closeness=1f-Mathf.Clamp01((d-size*.8f)/(size*3f));
            }
            if(light)
            {
                light.enabled=true;
                light.intensity=(1.2f+2.4f*closeness)*shown*pulse;
            }
            if(!material)return;
            // One mesh per frame. Each vertex's alpha fades with the view angle (silhouette = 0) and toward
            // the ground line, so no shell ever shows an edge or a circle: only a soft red glow that
            // thickens toward the shrine.
            // Rebuilt every other frame (the glow moves slowly); the last mesh is redrawn in between.
            if(mesh && (Time.frameCount&1)==1){Graphics.DrawMesh(mesh,Matrix4x4.identity,material,0,null,0,null,false,false);return;}
            Vector3 eye=cam?cam.transform.position:at+Vector3.up*2f;
            verts.Clear();cols.Clear();tris.Clear();
            for(int i=0;i<Shells;i++)
            {
                float k=i/(float)(Shells-1);
                float radius=size*Mathf.Lerp(1.15f,3.5f,k)*(1f+.02f*Mathf.Sin(Time.unscaledTime*1.1f+i));
                float alpha=Mathf.Lerp(.09f,.04f,k)*shown*pulse;
                Vector3 c=at+Vector3.up*radius*.15f;
                Vector3 sc=new Vector3(radius,radius*.8f,radius);
                int first=verts.Count;
                for(int v=0;v<unit.Length;v++)
                {
                    Vector3 n=unit[v];
                    Vector3 p=c+Vector3.Scale(n,sc);
                    Vector3 wn=new Vector3(n.x/sc.x,n.y/sc.y,n.z/sc.z).normalized;
                    float facing=Mathf.Abs(Vector3.Dot(wn,(eye-p).normalized));
                    float a=alpha*Mathf.Pow(facing,2.2f)*ground[v];
                    verts.Add(p);cols.Add(new Color(.75f,.04f,.03f,a));
                }
                for(int t=0;t<unitTris.Length;t++)tris.Add(first+unitTris[t]);
            }
            if(!mesh){mesh=new Mesh{name="SHRINE aura",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.MarkDynamic();}
            mesh.Clear(false);mesh.SetVertices(verts);mesh.SetColors(cols);mesh.SetTriangles(tris,0,false);
            mesh.bounds=new Bounds(at,Vector3.one*size*8f);
            Graphics.DrawMesh(mesh,Matrix4x4.identity,material,0,null,0,null,false,false);
        }
        private Mesh mesh;
        private readonly System.Collections.Generic.List<Vector3> verts=new System.Collections.Generic.List<Vector3>(8192);
        private readonly System.Collections.Generic.List<Color> cols=new System.Collections.Generic.List<Color>(8192);
        private readonly System.Collections.Generic.List<int> tris=new System.Collections.Generic.List<int>(16384);

        internal void End()
        {
            on=false;shown=0f;
            if(light)light.enabled=false;
        }
        internal void Destroy()
        {
            End();
            if(light)Object.Destroy(light.gameObject);light=null;
            if(mesh)Object.Destroy(mesh);mesh=null;
            if(material){ShrineDomainShared.ReleaseMaterial(material);material=null;}
        }

        private static Vector3[] unit;private static float[] ground;private static int[] unitTris;
        /// <summary>Unit sphere directions, a per-vertex ground fade (zero where the shell meets the floor,
        /// full higher up), and two-sided triangles so the inside draws too.</summary>
        private static void Ensure()
        {
            if(unit!=null)return;
            const int seg=40,rings=24;
            var v=new System.Collections.Generic.List<Vector3>();var g=new System.Collections.Generic.List<float>();
            var t=new System.Collections.Generic.List<int>();
            // Shell centre sits .15r above the floor and is squashed to .8 height: the floor is at el ~ -0.19.
            const float floorEl=-.19f;
            for(int r=0;r<=rings;r++)
            {
                float el=Mathf.Lerp(-Mathf.PI*.5f,Mathf.PI*.5f,r/(float)rings);
                float a=Mathf.SmoothStep(0f,1f,(el-floorEl)/.55f)*Mathf.SmoothStep(0f,1f,(Mathf.PI*.5f-el)/.6f);
                for(int s=0;s<=seg;s++)
                {
                    float az=s/(float)seg*Mathf.PI*2f;
                    v.Add(new Vector3(Mathf.Cos(el)*Mathf.Sin(az),Mathf.Sin(el),Mathf.Cos(el)*Mathf.Cos(az)));
                    g.Add(a);
                }
            }
            for(int r=0;r<rings;r++)for(int s=0;s<seg;s++)
            {
                int a=r*(seg+1)+s,b=a+seg+1;
                t.Add(a);t.Add(b);t.Add(a+1);t.Add(a+1);t.Add(b);t.Add(b+1);
                t.Add(a);t.Add(a+1);t.Add(b);t.Add(a+1);t.Add(b+1);t.Add(b);
            }
            unit=v.ToArray();ground=g.ToArray();unitTris=t.ToArray();
        }
    }
}
