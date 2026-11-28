using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>Irregular block debris that slowly rises out of the floor in the
    /// floor's own colour, then heats to burning yellow, plus rising embers, a heat
    /// light and a screen tint. ONE combined mesh for all blocks and ONE for all
    /// embers (two draw calls), vertices rewritten each frame - no GameObjects,
    /// no physics, no particle systems.</summary>
    internal sealed class ShrineDomainDebris
    {
        private int N=ShrineDomainConfig.DebrisCount;
        private const int E=ShrineDomainConfig.EmberCount;
        private float nextGeometry;
        private static readonly int[][] Faces=
        {
            new[]{1,3,7,5},new[]{0,4,6,2},new[]{2,6,7,3},
            new[]{0,1,5,4},new[]{4,5,7,6},new[]{0,2,3,1}
        };
        // Per block
        private Vector3[] localV=new Vector3[0];
        private Vector3[] anchor=new Vector3[0];
        private Color[] baseCol=new Color[0];
        private float[] size=new float[0],height=new float[0],delay=new float[0],riseDur=new float[0];
        private float[] spin=new float[0],igniteAt=new float[0];
        private Vector3[] axis=new Vector3[0];
        private Quaternion[] rot0=new Quaternion[0];
        private bool[] valid=new bool[0];
        private int resolved;
        private Vector3 centre,avoid;
        private float avoidRadius,floorY;
        // Meshes
        private Mesh blockMesh,emberMesh;
        private Vector3[] bv=new Vector3[0];
        private Color[] bc=new Color[0];
        private readonly Vector3[] ev=new Vector3[E*4];
        private readonly Color[] ec=new Color[E*4];
        private Material blockMat,emberMat,tintMat;
        private Texture2D palette;private Color32[] palettePx=new Color32[0];private int paletteSide;
        private Light light;
        private GameObject lightObject;
        private readonly Vector3[] lightDirs={new Vector3(.4f,.8f,.3f).normalized};
        private static readonly Dictionary<Texture,Color> avgCache=new Dictionary<Texture,Color>();
        private static readonly RaycastHit[] hits=new RaycastHit[24];
        internal int ResolvedCount{get{return resolved;}}
        internal int ValidCount{get;private set;}
        internal float HeatAverage{get;private set;}

        internal void Begin(Vector3 domainCentre,float groundY,Vector3 shrineCentre,float shrineRadius)
        {
            centre=domainCentre;floorY=groundY;avoid=shrineCentre;avoidRadius=shrineRadius;
            N=Mathf.CeilToInt(110f*ShrineDomainConfig.Radius*ShrineDomainConfig.Radius/(33.5f*33.5f));
            localV=new Vector3[N*8];anchor=new Vector3[N];baseCol=new Color[N];
            size=new float[N];height=new float[N];delay=new float[N];riseDur=new float[N];
            spin=new float[N];igniteAt=new float[N];axis=new Vector3[N];rot0=new Quaternion[N];valid=new bool[N];
            bv=new Vector3[N*24];bc=new Color[N*24];nextGeometry=0f;
            resolved=0;ValidCount=0;
            System.Random rnd=new System.Random(Environment.TickCount);
            for(int i=0;i<N;i++)
            {
                // Annulus of 2..34m so blocks surround the player and fill the arena.
                float r=ShrineDomainConfig.Radius*(float)Math.Sqrt(rnd.NextDouble());
                float a=(float)(rnd.NextDouble()*Math.PI*2);
                anchor[i]=centre+new Vector3((float)Math.Cos(a)*r,0f,(float)Math.Sin(a)*r);
                float big=(float)rnd.NextDouble();
                size[i]=Mathf.Lerp(.45f,1.15f,(float)rnd.NextDouble());   // random, never tiny or huge
                height[i]=Mathf.Lerp(.5f,7.5f,(float)Math.Pow(rnd.NextDouble(),1.2))*(size[i]>1.2f?.55f:1f);
                delay[i]=(float)rnd.NextDouble()*2.2f;           // staggered starts after 5s
                riseDur[i]=Mathf.Lerp(3.2f,5.5f,(float)rnd.NextDouble()); // SLOW rise
                spin[i]=Mathf.Lerp(3f,14f,(float)rnd.NextDouble())*(rnd.NextDouble()>.5?1f:-1f);
                axis[i]=new Vector3((float)rnd.NextDouble()-.5f,(float)rnd.NextDouble()-.5f,(float)rnd.NextDouble()-.5f).normalized;
                if(axis[i].sqrMagnitude<.1f)axis[i]=Vector3.up;
                rot0[i]=UnityEngine.Random.rotation;
                igniteAt[i]=(float)rnd.NextDouble()*.65f;
                // Irregular hexahedron: cube corners with heavy per-corner jitter and uneven axes.
                Vector3 s=new Vector3(Mathf.Lerp(.5f,1.5f,(float)rnd.NextDouble()),
                    Mathf.Lerp(.4f,1.3f,(float)rnd.NextDouble()),Mathf.Lerp(.5f,1.5f,(float)rnd.NextDouble()))*size[i];
                for(int k=0;k<8;k++)
                {
                    Vector3 corner=new Vector3((k&1)!=0?1f:-1f,(k&2)!=0?1f:-1f,(k&4)!=0?1f:-1f);
                    Vector3 jit=new Vector3((float)rnd.NextDouble()-.5f,(float)rnd.NextDouble()-.5f,(float)rnd.NextDouble()-.5f)*.7f;
                    localV[i*8+k]=Vector3.Scale(corner*.5f+jit*.5f,s);
                }
                valid[i]=false;
            }
            blockMesh=new Mesh{name="SHRINE domain debris",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};blockMesh.MarkDynamic();
            int[] tri=new int[N*36];
            for(int i=0;i<N;i++)for(int f=0;f<6;f++)
            {
                int v=i*24+f*4,t=i*36+f*6;
                tri[t]=v;tri[t+1]=v+1;tri[t+2]=v+2;tri[t+3]=v;tri[t+4]=v+2;tri[t+5]=v+3;
            }
            for(int i=0;i<bv.Length;i++)bv[i]=new Vector3(0,-500f,0);
            // Opaque blocks: each block reads its colour from its own texel of a small palette texture,
            // drawn with a solid (depth-writing) material, so debris never shows through debris.
            int side=Mathf.Max(1,Mathf.CeilToInt(Mathf.Sqrt(N)));
            palette=new Texture2D(side,side,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,name="SHRINE debris palette"};
            palettePx=new Color32[side*side];paletteSide=side;
            Vector2[] buv=new Vector2[N*24];
            for(int i=0;i<N;i++){Vector2 uv=new Vector2((i%side+.5f)/side,(i/side+.5f)/side);for(int k=0;k<24;k++)buv[i*24+k]=uv;}
            blockMesh.vertices=bv;blockMesh.colors=bc;blockMesh.uv=buv;blockMesh.triangles=tri;
            blockMesh.bounds=new Bounds(centre,Vector3.one*(ShrineDomainConfig.Radius*2f+40f));
            emberMesh=new Mesh{name="SHRINE domain embers"};emberMesh.MarkDynamic();
            int[] et=new int[E*6];
            for(int j=0;j<E;j++){int v=j*4,t=j*6;et[t]=v;et[t+1]=v+1;et[t+2]=v+2;et[t+3]=v;et[t+4]=v+2;et[t+5]=v+3;}
            for(int j=0;j<ev.Length;j++)ev[j]=new Vector3(0,-500f,0);
            emberMesh.vertices=ev;emberMesh.colors=ec;emberMesh.triangles=et;
            emberMesh.bounds=new Bounds(centre,Vector3.one*(ShrineDomainConfig.Radius*2f+40f));
            blockMat=ShrineDomainShared.MakeMaterial("SHRINE debris",2000,palette,true);
            if(blockMat && blockMat.HasProperty("_EmissionMap")){blockMat.EnableKeyword("_EMISSION");blockMat.SetTexture("_EmissionMap",palette);blockMat.SetColor("_EmissionColor",Color.black);}
            if(!blockMat)blockMat=ShrineDomainShared.MakeMaterial("SHRINE debris",3000);   // fallback: old transparent look
            emberMat=ShrineDomainShared.MakeMaterial("SHRINE embers",3120,ShrineDomainShared.Radial);
            tintMat=ShrineDomainShared.MakeMaterial("SHRINE screen tint",3900);
            lightObject=new GameObject("SHRINE domain heat light");
            light=lightObject.AddComponent<Light>();
            light.type=LightType.Point;light.range=48f;light.shadows=LightShadows.None;
            light.color=new Color(1f,.48f,.12f);light.intensity=0f;
            lightObject.transform.position=centre+Vector3.up*5f;
        }

        // Cast the floor rays a few per frame so the cast itself never hitches.
        internal void ResolveStep(int perFrame)
        {
            int readbacks=0; // at most one uncached texture average per frame (GPU readback)
            for(int n=0;n<perFrame && resolved<N;n++,resolved++)
            {
                int i=resolved;
                if((anchor[i]-avoid).sqrMagnitude<avoidRadius*avoidRadius)continue;
                Vector3 from=new Vector3(anchor[i].x,floorY+3.5f,anchor[i].z);
                int c=Physics.RaycastNonAlloc(from,Vector3.down,hits,12f,~0,QueryTriggerInteraction.Ignore);
                float best=float.MaxValue;int pick=-1;
                for(int h=0;h<c;h++)
                {
                    if(!ShrineCollisionResolver.IsWorld(hits[h].collider))continue;
                    if(hits[h].normal.y<.6f)continue;
                    if(hits[h].distance<best){best=hits[h].distance;pick=h;}
                }
                if(pick<0)continue;
                Color c0;
                if(!SampleFloor(hits[pick],ref readbacks,out c0))break; // retry this block next frame
                anchor[i]=hits[pick].point;
                // Same colour as the ground it came from, with slight per-block variation.
                float v=.88f+.24f*ShrineDomainShared.Hash(i,77);
                baseCol[i]=new Color(Mathf.Clamp01(c0.r*v),Mathf.Clamp01(c0.g*v),Mathf.Clamp01(c0.b*v),1f);
                valid[i]=true;ValidCount++;
            }
        }

        /// <summary>Floor colour = material tint x the floor texture's average colour.
        /// Returns false (nothing consumed) when it needs a new texture average but this
        /// frame's single readback has already been used.</summary>
        internal static bool SampleFloor(RaycastHit hit,ref int readbacks,out Color result)
        {
            Color fallback=new Color(.30f,.27f,.25f,1f);
            result=fallback;
            try
            {
                Renderer r=hit.collider.GetComponentInParent<Renderer>();
                if(!r)r=hit.collider.GetComponentInChildren<Renderer>();
                if(!r||!r.sharedMaterial)return true;
                Material m=r.sharedMaterial;
                Color tint=Color.white;
                if(m.HasProperty("_BaseColor"))tint=m.GetColor("_BaseColor");
                else if(m.HasProperty("_Color"))tint=m.GetColor("_Color");
                Texture tex=m.HasProperty("_BaseMap")?m.GetTexture("_BaseMap"):m.mainTexture;
                Color avg=new Color(.3f,.27f,.25f,1f);
                if(tex)
                {
                    if(!avgCache.ContainsKey(tex))
                    {
                        if(readbacks>=1)return false;
                        readbacks++;
                    }
                    avg=AverageColor(tex);
                }
                result=new Color(Mathf.Clamp01(tint.r*avg.r),Mathf.Clamp01(tint.g*avg.g),Mathf.Clamp01(tint.b*avg.b),1f);
                return true;
            }
            catch(Exception){result=fallback;return true;}
        }
        // Texture average via a tiny GPU blit (works for non-readable Quest textures).
        private static Color AverageColor(Texture tex)
        {
            Color cached;
            if(avgCache.TryGetValue(tex,out cached))return cached;
            Color result=new Color(.3f,.27f,.25f,1f);
            RenderTexture rt=null;RenderTexture prev=RenderTexture.active;
            try
            {
                rt=RenderTexture.GetTemporary(4,4,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                Graphics.Blit(tex,rt);
                RenderTexture.active=rt;
                Texture2D read=new Texture2D(4,4,TextureFormat.RGBA32,false);
                read.ReadPixels(new Rect(0,0,4,4),0,0);read.Apply();
                Color sum=Color.black;Color[] px=read.GetPixels();
                foreach(Color p in px)sum+=p;
                result=sum/px.Length;result.a=1f;
                UnityEngine.Object.Destroy(read);
            }
            catch(Exception){}
            finally{RenderTexture.active=prev;if(rt)RenderTexture.ReleaseTemporary(rt);}
            avgCache[tex]=result;
            return result;
        }

        private static Color HeatColour(float x,Color baseC)
        {
            x=Mathf.Clamp01(x);
            // A short ember red, then orange, and the climax burns bright yellow (not washed-out cream).
            Color red=new Color(.85f,.22f,.04f,1f),orange=new Color(1f,.52f,.08f,1f);
            Color gold=new Color(1f,.74f,.16f,1f),yellow=new Color(1f,.90f,.28f,1f),climax=new Color(1f,.99f,.52f,1f);
            if(x<.12f)return Color.Lerp(baseC,red,x/.12f);
            if(x<.32f)return Color.Lerp(red,orange,(x-.12f)/.20f);
            if(x<.56f)return Color.Lerp(orange,gold,(x-.32f)/.24f);
            if(x<.80f)return Color.Lerp(gold,yellow,(x-.56f)/.24f);
            return Color.Lerp(yellow,climax,(x-.80f)/.20f);
        }

        /// <summary>t=seconds since start, heat 0..1 global ignition progress,
        /// blast = seconds into the explosion (&lt;0 if none), fadeOut 0..1 natural expiry.</summary>
        internal void Update(float t,float heat,float blast,float fadeOut,Vector3 heatCentre)
        {
            if(blockMesh==null)return;
            if(Time.unscaledTime<nextGeometry)
            {
                if(blockMat)Graphics.DrawMesh(blockMesh,Matrix4x4.identity,blockMat,0);
                if(emberMat)Graphics.DrawMesh(emberMesh,Matrix4x4.identity,emberMat,0);
                return;
            }
            nextGeometry=Time.unscaledTime+1f/30f;
            Camera cam=Camera.main;
            float hs=0f;int hc=0;
            for(int i=0;i<N;i++)
            {
                int o=i*24;
                float h=ShrineDomainShared.Smooth(Mathf.Clamp01((heat-igniteAt[i])/.30f));
                if(blast>0f)h=1f;
                if(valid[i]){hs+=h;hc++;}
                if(cam && (anchor[i]-cam.transform.position).sqrMagnitude>80f*80f)
                {
                    for(int k=0;k<24;k++)bv[o+k]=new Vector3(0,-500f,0);
                    continue;
                }
                float rise=valid[i]?ShrineDomainShared.Smooth((t-ShrineDomainConfig.DebrisStartAt-delay[i])/riseDur[i]):0f;
                if(rise<=0f||(blast>0f&&blast>1.6f)||fadeOut>=1f)
                {
                    for(int k=0;k<24;k++)bv[o+k]=new Vector3(0,-500f,0);
                    continue;
                }
                float age=Mathf.Max(0f,t-ShrineDomainConfig.DebrisStartAt-delay[i]);
                Vector3 c=anchor[i]+Vector3.up*(-size[i]*1.3f+rise*(height[i]+size[i]*1.3f));
                c+=Vector3.up*(Mathf.Sin(age*.7f+i)*.12f*rise);
                float scale=1f-.22f*h;   // burning blocks shrink a little
                if(fadeOut>0f)c+=Vector3.down*fadeOut*fadeOut*(height[i]+size[i]*2f)*.9f;
                Vector3 dirOut=(anchor[i]-centre);dirOut.y=0;if(dirOut.sqrMagnitude<.01f)dirOut=Vector3.forward;dirOut.Normalize();
                if(blast>0f)
                {
                    // Blown outward and up, shrinking away as it vaporises.
                    float b=blast;
                    c+=(dirOut*(9f+8f*ShrineDomainShared.Hash(i,5))+Vector3.up*(3f+5f*ShrineDomainShared.Hash(i,6)))*b*(1f+b*.5f);
                    scale=1f-ShrineDomainShared.Smooth((b-.3f)/1.3f);
                }
                Quaternion rot=Quaternion.AngleAxis(spin[i]*age*(blast>0f?5f:1f),axis[i])*rot0[i];

                for(int f=0;f<6;f++)
                {
                    int[] q=Faces[f];
                    Vector3 p0=localV[i*8+q[0]],p1=localV[i*8+q[1]],p2=localV[i*8+q[2]];
                    Vector3 n=rot*Vector3.Cross(p1-p0,p2-p0).normalized;
                    float shade=.5f+.5f*Mathf.Max(0f,Vector3.Dot(n,lightDirs[0]));
                    Color lit=new Color(baseCol[i].r*shade,baseCol[i].g*shade,baseCol[i].b*shade,1f);
                    for(int k=0;k<4;k++)
                    {
                        int vi=o+f*4+k;
                        bv[vi]=c+rot*(localV[i*8+q[k]]*scale);
                        // Per-vertex heat noise = glowing cracks / hot patches across each face.
                        float hv=h*(.72f+.5f*ShrineDomainShared.Hash(i*24+f*4+k,3));
                        Color col=hv>.001f?HeatColour(hv*1.05f,lit):lit;
                        col.a=Mathf.Clamp01(1f-fadeOut);
                        bc[vi]=col;
                    }
                }
                // Palette texel: the block's floor colour, heated toward ember yellow.
                Color pc=h>.001f?HeatColour(h*1.05f,baseCol[i]):baseCol[i];
                palettePx[i]=new Color32((byte)(Mathf.Clamp01(pc.r)*255),(byte)(Mathf.Clamp01(pc.g)*255),(byte)(Mathf.Clamp01(pc.b)*255),255);
            }
            HeatAverage=hc>0?hs/hc:0f;
            if(palette){palette.SetPixels32(palettePx);palette.Apply(false);}
            // Hot blocks glow: emission follows the heat (the lit shader would otherwise dull the embers).
            if(blockMat && blockMat.HasProperty("_EmissionColor"))blockMat.SetColor("_EmissionColor",Color.Lerp(new Color(1f,.78f,.34f),new Color(1f,.97f,.62f),HeatAverage)*Mathf.Max(HeatAverage,blast>0f?1f:0f)*3.3f);
            blockMesh.vertices=bv;blockMesh.colors=bc;blockMesh.bounds=new Bounds(centre,Vector3.one*(ShrineDomainConfig.Radius*2f+60f));
            if(blockMat)Graphics.DrawMesh(blockMesh,Matrix4x4.identity,blockMat,0);

            // Embers: rising sparks that thicken with heat and flood the air at the blast.
            float emberHeat=Mathf.Max(heat,blast>0f?1f:0f);
            int visible=Mathf.RoundToInt(E*Mathf.Clamp01(emberHeat*1.1f));
            Vector3 right=cam?cam.transform.right:Vector3.right,up=cam?cam.transform.up:Vector3.up;
            for(int j=0;j<E;j++)
            {
                int o=j*4;
                if(j>=visible||fadeOut>=1f){for(int k=0;k<4;k++)ev[o+k]=new Vector3(0,-500f,0);continue;}
                float speed=Mathf.Lerp(.12f,.28f,ShrineDomainShared.Hash(j,1))*(blast>0f?2.2f:1f);
                float ph=ShrineDomainShared.Hash(j,2);
                float a=ShrineDomainShared.Frac(t*speed+ph);
                float r=ShrineDomainConfig.Radius*Mathf.Sqrt(ShrineDomainShared.Hash(j,3));
                float ang=ShrineDomainShared.Hash(j,4)*6.2831f+t*.05f;
                float hgt=Mathf.Lerp(10f,26f,ShrineDomainShared.Hash(j,5));
                Vector3 p=new Vector3(centre.x+Mathf.Cos(ang)*r+Mathf.Sin(t*.8f+j)*.9f,
                    floorY+.3f+a*hgt,centre.z+Mathf.Sin(ang)*r+Mathf.Cos(t*.7f+j)*.9f);
                float s=Mathf.Lerp(.07f,.20f,ShrineDomainShared.Hash(j,6))*(blast>0f?1.8f:1f);
                float alpha=Mathf.Sin(a*Mathf.PI)*Mathf.Clamp01(1f-fadeOut);
                Color col=Color.Lerp(new Color(1f,.66f,.14f),new Color(1f,.99f,.62f),
                    Mathf.Clamp01(ShrineDomainShared.Hash(j,7)*.65f+emberHeat*.55f));
                col.a=alpha;
                ev[o]=p-right*s-up*s;ev[o+1]=p+right*s-up*s;ev[o+2]=p+right*s+up*s;ev[o+3]=p-right*s+up*s;
                ec[o]=ec[o+1]=ec[o+2]=ec[o+3]=col;
            }
            // Emberquad UVs come from a static mesh; assign once.
            if(emberMesh.uv==null||emberMesh.uv.Length==0)
            {
                Vector2[] uv=new Vector2[E*4];
                for(int j=0;j<E;j++){uv[j*4]=new Vector2(0,0);uv[j*4+1]=new Vector2(1,0);uv[j*4+2]=new Vector2(1,1);uv[j*4+3]=new Vector2(0,1);}
                emberMesh.uv=uv;
            }
            emberMesh.vertices=ev;emberMesh.colors=ec;emberMesh.bounds=new Bounds(centre,Vector3.one*(ShrineDomainConfig.Radius*2f+60f));
            if(emberMat)Graphics.DrawMesh(emberMesh,Matrix4x4.identity,emberMat,0);

            // The whole arena swells with heat: a big warm light and a faint screen wash.
            if(light)
            {
                lightObject.transform.position=heatCentre+Vector3.up*4f;
                float lit=Mathf.Max(heat,blast>0f?1f:0f);
                light.color=Color.Lerp(new Color(1f,.48f,.12f),new Color(1f,.82f,.34f),lit);
                light.intensity=Mathf.Lerp(0f,5.4f,lit)*Mathf.Clamp01(1f-fadeOut);
            }
        }

        /// <summary>Very light screen tint: dark red for the domain, orange as it heats.</summary>
        internal void DrawTint(float domainStrength,float heat,float flash)
        {
            Camera cam=Camera.main;
            if(!cam||!tintMat)return;
            float a=.10f*domainStrength+.14f*heat;
            Color c=Color.Lerp(new Color(.55f,.02f,.02f),Color.Lerp(new Color(1f,.42f,.08f),new Color(1f,.76f,.22f),heat),heat);
            if(flash>0f){c=Color.Lerp(c,new Color(1f,.95f,.8f),flash);a=Mathf.Max(a,flash);}
            if(a<.005f)return;
            c.a=Mathf.Clamp01(a);
            tintMat.color=c;
            Transform t=cam.transform;
            Matrix4x4 m=Matrix4x4.TRS(t.position+t.forward*.22f,t.rotation,Vector3.one*.9f);
            Graphics.DrawMesh(ShrineDomainShared.Quad,m,tintMat,0);
        }

        internal void Destroy()
        {
            if(blockMesh)UnityEngine.Object.Destroy(blockMesh);
            if(palette)UnityEngine.Object.Destroy(palette);palette=null;
            if(emberMesh)UnityEngine.Object.Destroy(emberMesh);
            if(lightObject)UnityEngine.Object.Destroy(lightObject);
            blockMesh=emberMesh=null;lightObject=null;light=null;
            ShrineDomainShared.ReleaseMaterial(blockMat);ShrineDomainShared.ReleaseMaterial(emberMat);ShrineDomainShared.ReleaseMaterial(tintMat);
            blockMat=emberMat=tintMat=null;
        }
    }
}
