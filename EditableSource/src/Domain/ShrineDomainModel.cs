using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>The Malevolent Shrine model. Data is loaded once (Preload) from
    /// Domain/shrine_domain.shdm (made by tools/convert_shrine_model.py) so the
    /// cast itself never hitches. Physical: static mesh colliders.</summary>
    internal sealed class ShrineDomainModel
    {
        private static Mesh[] meshes;
        /// <summary>Model-space height of the mouth: above it is the upper jaw (and roof).</summary>
        internal const float MouthSplitY=3.06f;
        internal const int UpperPart=2,BasePart=1;
        /// <summary>Model-space point just inside the front mouth, on the lower jaw.</summary>
        internal static readonly Vector3 MouthFloorLocal=new Vector3(0f,.05f,3.8f);
        internal static float ModelBottom{get{return modelBottom;}}
        internal static float ModelHeight{get{return modelHeight>0f?modelHeight:15.6f;}}
        private static Texture2D[] textures;
        private static bool tried;
        private static float modelBottom,modelHeight;
        private GameObject root,mirror;
        private Material[] mirrorMats;
        private float waterY;
        private Material[] mats;
        private Vector3 groundPoint;
        private float yaw;
        private float riseStart=-1f;

        /// <summary>Part role: 0 = building body, 1 = upper half that opens (the mouth), 2 = erupting skulls/horns/ribs.</summary>
        private static int[] roles;
        private static string[] partNames;
        internal static void Preload(string modRoot)
        {
            if(tried||string.IsNullOrEmpty(modRoot))return; // retried later if ModRoot isn't set yet
            tried=true;
            try
            {
                string dir=Path.Combine(modRoot??"","Domain");
                string file=Path.Combine(dir,"shrine_domain.shdm");
                if(!File.Exists(file)){Debug.LogWarning("[SHRINE Domain] Model file missing: "+file);return;}
                byte[] data=File.ReadAllBytes(file);
                int p=0;
                uint magic=BitConverter.ToUInt32(data,p);p+=4;
                if(magic!=0x32444853){Debug.LogWarning("[SHRINE Domain] Bad model magic (expected SHD2)");return;}
                int count=(int)BitConverter.ToUInt32(data,p);p+=4;
                int texCount=(int)BitConverter.ToUInt32(data,p);p+=4;
                var meshList=new System.Collections.Generic.List<Mesh>();
                var slotList=new System.Collections.Generic.List<int>();
                var roleList=new System.Collections.Generic.List<int>();
                var nameList=new System.Collections.Generic.List<string>();
                float minY=float.MaxValue,maxY=float.MinValue;
                for(int m=0;m<count;m++)
                {
                    int nl=(int)BitConverter.ToUInt32(data,p);p+=4;
                    string name=System.Text.Encoding.UTF8.GetString(data,p,nl);p+=nl;
                    int vc=(int)BitConverter.ToUInt32(data,p);p+=4;
                    int ic=(int)BitConverter.ToUInt32(data,p);p+=4;
                    int slot=(int)BitConverter.ToUInt32(data,p);p+=4;p+=4;
                    float[] f=new float[vc*3];Buffer.BlockCopy(data,p,f,0,vc*12);p+=vc*12;
                    float[] u=new float[vc*2];Buffer.BlockCopy(data,p,u,0,vc*8);p+=vc*8;
                    int[] idx=new int[ic];Buffer.BlockCopy(data,p,idx,0,ic*4);p+=ic*4;
                    Vector3[] v=new Vector3[vc];Vector2[] uv=new Vector2[vc];
                    for(int i=0;i<vc;i++)
                    {
                        v[i]=new Vector3(f[i*3],f[i*3+1],f[i*3+2]);uv[i]=new Vector2(u[i*2],u[i*2+1]);
                        if(v[i].y<minY)minY=v[i].y;if(v[i].y>maxY)maxY=v[i].y;
                    }
                    bool erupt=name.StartsWith("Bull")||name.StartsWith("Skulls")||name.StartsWith("Ribs")||
                               name.StartsWith("Branches")||name.StartsWith("Horns");
                    bool splits=name.StartsWith("Shrine")||name.StartsWith("Mouths");
                    if(splits)
                    {
                        // Split at the jaw gap: everything above opens like the upper jaw.
                        var lo=new System.Collections.Generic.List<int>();var hi=new System.Collections.Generic.List<int>();
                        for(int t=0;t+2<idx.Length;t+=3)
                        {
                            float cy=(v[idx[t]].y+v[idx[t+1]].y+v[idx[t+2]].y)/3f;
                            var dst=cy>MouthSplitY?hi:lo;dst.Add(idx[t]);dst.Add(idx[t+1]);dst.Add(idx[t+2]);
                        }
                        Add(meshList,slotList,roleList,nameList,name+" body",v,uv,lo.ToArray(),slot,0);
                        Add(meshList,slotList,roleList,nameList,name+" upper",v,uv,hi.ToArray(),slot,1);
                    }
                    else Add(meshList,slotList,roleList,nameList,name,v,uv,idx,slot,erupt?2:(name.StartsWith("pCylinder")?1:0));
                }
                modelBottom=minY;modelHeight=maxY-minY;
                meshes=meshList.ToArray();slotMap=slotList.ToArray();roles=roleList.ToArray();partNames=nameList.ToArray();
                textures=new Texture2D[texCount];
                for(int i=0;i<texCount;i++)
                {
                    string png=Path.Combine(dir,"tex"+i+".png");
                    if(!File.Exists(png))continue;
                    Texture2D t=new Texture2D(2,2,TextureFormat.RGBA32,true);
                    t.LoadImage(File.ReadAllBytes(png),false);
                    t.wrapMode=TextureWrapMode.Repeat;t.filterMode=FilterMode.Trilinear;t.anisoLevel=4;
                    textures[i]=t;
                }
                for(int i=0;i<meshes.Length;i++)DoubleSided(i);   // built at load, not at cast
                PrecomputeTrimmed();                                // mouth-view triangle lists, on a worker thread
                Debug.Log("[SHRINE Domain] Model preloaded: "+meshes.Length+" parts, "+texCount+" textures, height "+modelHeight.ToString("F1")+"m");
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Domain] Model preload failed: "+e.Message);meshes=null;}
        }
        // The weathered look is baked into tex0-4.png (graded offline): no per-pixel work at load.

        // ---------- standing points measured on the real geometry ----------
        // Measured once on the real geometry (log: roof y=7.88, lip y=2.14) so nothing scans 140k triangles at cast.
        private static readonly Vector3 TopStand=new Vector3(0f,7.88f,5.0f),MouthStand=new Vector3(0f,2.14f,4.6f);
        /// <summary>Where your feet go: on the front roof, or on the front lower lip between the teeth.</summary>
        internal static Vector3 StandLocal(bool onTop){return onTop?TopStand:MouthStand;}

        // ---------- the mouth seen from inside: a dark throat instead of the building's interior ----------
        private static readonly Vector3 CavityCentre=new Vector3(0f,2.4f,0f),CavityRadii=new Vector3(5.6f,3.0f,5.6f);
        private static bool InCavity(Vector3 p,float k)
        {
            Vector3 d=p-CavityCentre;
            return (d.x*d.x)/(CavityRadii.x*CavityRadii.x)+(d.y*d.y)/(CavityRadii.y*CavityRadii.y)+(d.z*d.z)/(CavityRadii.z*CavityRadii.z)<k*k;
        }
        /// <summary>The front mouth opening (between the lips, facing +z) that stays open in the throat.</summary>
        private static bool InFrontOpening(Vector3 p)
        {
            if(p.z<2.8f)return false;
            float ex=p.x/2.15f,ey=(p.y-2.95f)/1.15f;
            return ex*ex+ey*ey<1f;
        }
        private static Mesh[] trimmed;
        private static int[][] trimKeep;private static Vector3[][] trimVerts;private static int[][] trimTris;
        /// <summary>Which triangles of the two-sided mesh survive in the mouth view. Pure arithmetic: runs on a
        /// worker thread right after the model loads, so casting the domain never pays for it.</summary>
        private static int[] TrimIndices(Vector3[] v,int[] t,bool lips)
        {
            var keep=new System.Collections.Generic.List<int>(t.Length);
            for(int k=0;k+2<t.Length;k+=3)
            {
                Vector3 c=(v[t[k]]+v[t[k+1]]+v[t[k+2]])*(1f/3f);
                if(InCavity(c,.985f) && !(lips && c.z>3.2f && Mathf.Abs(c.x)<3.2f))continue;
                keep.Add(t[k]);keep.Add(t[k+1]);keep.Add(t[k+2]);
            }
            return keep.ToArray();
        }
        private static void PrecomputeTrimmed()
        {
            try
            {
                int n=meshes.Length;
                trimVerts=new Vector3[n][];trimTris=new int[n][];trimKeep=new int[n][];
                var lipsFlag=new bool[n];
                for(int i=0;i<n;i++)
                {
                    Mesh d=DoubleSided(i);
                    trimVerts[i]=d.vertices;trimTris[i]=d.triangles;
                    lipsFlag[i]=partNames!=null&&partNames[i].StartsWith("Mouths");
                }
                var verts=trimVerts;var tris=trimTris;var keepArr=trimKeep;
                System.Threading.Tasks.Task.Run(()=>
                {
                    for(int i=0;i<verts.Length;i++)
                    {
                        try{keepArr[i]=TrimIndices(verts[i],tris[i],lipsFlag[i]);}catch(Exception){}
                    }
                });
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Domain] mouth view precompute: "+e.Message);}
        }
        /// <summary>Two-sided mesh of part i without the triangles inside the throat (front lips kept).</summary>
        private static Mesh Trimmed(int i)
        {
            if(trimmed==null||trimmed.Length!=meshes.Length)trimmed=new Mesh[meshes.Length];
            if(trimmed[i])return trimmed[i];
            Mesh src=DoubleSided(i);
            int[] keep=trimKeep!=null&&i<trimKeep.Length?trimKeep[i]:null;
            Vector3[] v=trimVerts!=null&&trimVerts[i]!=null?trimVerts[i]:src.vertices;
            if(keep==null)
                keep=TrimIndices(v,trimTris!=null&&trimTris[i]!=null?trimTris[i]:src.triangles,partNames!=null&&partNames[i].StartsWith("Mouths"));
            Mesh m=new Mesh{name=src.name+" (mouth view)",indexFormat=IndexFormat.UInt32};
            m.vertices=v;m.uv=src.uv;m.normals=src.normals;m.triangles=keep;m.RecalculateBounds();
            return trimmed[i]=m;
        }
        private static Mesh darkness;
        /// <summary>The mouth's depths: one black shell on the cavity wall (the front opening left out), clear at
        /// the lips and smoothly turning pure black a little way in. The lit teeth and lips stay as they are and
        /// the throat behind them falls away into darkness; nothing is layered over them (R22's stacked shells
        /// made everything murky).</summary>
        private static Mesh Darkness()
        {
            if(darkness)return darkness;
            const int seg=40,rings=22,Shells=1;
            var v=new System.Collections.Generic.List<Vector3>();var col=new System.Collections.Generic.List<Color>();
            var t=new System.Collections.Generic.List<int>();
            for(int k=0;k<Shells;k++)
            {
                float f=1f-k*.12f;                       // 1.0 (the cavity wall) .. .40
                int first=v.Count;
                for(int r=0;r<=rings;r++)
                {
                    float el=Mathf.Lerp(-Mathf.PI*.5f,Mathf.PI*.5f,r/(float)rings);
                    for(int s2=0;s2<=seg;s2++)
                    {
                        float az=s2/(float)seg*Mathf.PI*2f;
                        Vector3 d=new Vector3(Mathf.Cos(el)*Mathf.Sin(az),Mathf.Sin(el),Mathf.Cos(el)*Mathf.Cos(az));
                        Vector3 p=CavityCentre+Vector3.Scale(d*f,CavityRadii);
                        float a=Mathf.Clamp01((3.0f-p.z)/1.3f);a=a*a*(3f-2f*a);   // clear at the lips, pure black past ~1.3m in
                        v.Add(p);col.Add(new Color(0f,0f,0f,a));
                    }
                }
                for(int r=0;r<rings;r++)for(int s2=0;s2<seg;s2++)
                {
                    int a=first+r*(seg+1)+s2,b=a+seg+1;
                    if(InFrontOpening((v[a]+v[b+1])*.5f))continue;
                    t.Add(a);t.Add(b);t.Add(a+1);t.Add(a+1);t.Add(b);t.Add(b+1);
                }
            }
            darkness=new Mesh{name="SHRINE mouth darkness",indexFormat=IndexFormat.UInt32};
            darkness.SetVertices(v);darkness.SetColors(col);darkness.SetTriangles(t,0);darkness.RecalculateBounds();
            return darkness;
        }

        private static void Add(System.Collections.Generic.List<Mesh> meshList,System.Collections.Generic.List<int> slotList,
            System.Collections.Generic.List<int> roleList,System.Collections.Generic.List<string> nameList,
            string name,Vector3[] v,Vector2[] uv,int[] idx,int slot,int role)
        {
            if(idx.Length<3)return;
            Mesh mesh=new Mesh{name="SHRINE "+name,indexFormat=IndexFormat.UInt32};
            mesh.vertices=v;mesh.uv=uv;mesh.triangles=idx;
            mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            // Cook collision now (load time) so making the shrine physical at cast costs nothing.
            try{Physics.BakeMesh(mesh.GetInstanceID(),false);}catch(Exception){}
            meshList.Add(mesh);slotList.Add(slot);roleList.Add(role);nameList.Add(name);
        }

        private static Mesh[] doubled;
        private static Mesh DoubleSided(int i)
        {
            if(doubled==null||doubled.Length!=meshes.Length)doubled=new Mesh[meshes.Length];
            if(doubled[i])return doubled[i];
            Mesh src=meshes[i];
            Vector3[] v=src.vertices;Vector2[] uv=src.uv;Vector3[] n=src.normals;int[] t=src.triangles;
            int vc=v.Length;
            Vector3[] v2=new Vector3[vc*2];Vector2[] uv2=new Vector2[vc*2];Vector3[] n2=new Vector3[vc*2];
            for(int k=0;k<vc;k++){v2[k]=v2[k+vc]=v[k];uv2[k]=uv2[k+vc]=uv[k];n2[k]=n[k];n2[k+vc]=-n[k];}
            int[] t2=new int[t.Length*2];
            for(int k=0;k<t.Length;k+=3)
            {t2[k]=t[k];t2[k+1]=t[k+1];t2[k+2]=t[k+2];int o=t.Length+k;t2[o]=t[k]+vc;t2[o+1]=t[k+2]+vc;t2[o+2]=t[k+1]+vc;}
            Mesh m=new Mesh{name=src.name+" (two-sided)",indexFormat=IndexFormat.UInt32};
            m.vertices=v2;m.uv=uv2;m.normals=n2;m.triangles=t2;m.RecalculateBounds();
            return doubled[i]=m;
        }

        private static int[] slotMap;
        internal static float Footprint{get{return ShrineDomainConfig.ModelScale*9.5f;}}   // skull ring included

        internal void Spawn(Vector3 ground,float facingYaw){Spawn(ground,facingYaw,false,false);}
        /// <summary>mirrored=true (closed domain) adds an upside-down copy under the water level as the reflection.
        /// mouthView=true: you stand in its front mouth, so the inside is a dark throat instead of the building.</summary>
        internal void Spawn(Vector3 ground,float facingYaw,bool mirrored,bool mouthView)
        {
            Despawn();
            if(meshes==null)return;
            groundPoint=ground;yaw=facingYaw;
            root=new GameObject("SHRINE Malevolent Shrine");
            root.transform.localScale=Vector3.one*ShrineDomainConfig.ModelScale;
            mats=new Material[meshes.Length];
            // Groups: body, the upper half that opens like a jaw, and the skulls/horns that erupt.
            Transform body=new GameObject("body").transform;body.SetParent(root.transform,false);
            upperPart=new GameObject("upper jaw").transform;upperPart.SetParent(root.transform,false);
            basePart=new GameObject("skulls").transform;basePart.SetParent(root.transform,false);
            eruptParts.Clear();
            for(int i=0;i<meshes.Length;i++)
            {
                GameObject part=new GameObject(partNames!=null&&i<partNames.Length?partNames[i]:"shrine part "+i);
                int role=roles!=null&&i<roles.Length?roles[i]:0;
                part.transform.SetParent(role==1?upperPart:role==2?basePart:body,false);
                if(role==2)eruptParts.Add(part.transform);
                part.AddComponent<MeshFilter>().sharedMesh=meshes[i];
                // The domain is physical: static mesh colliders (cooked at load).
                try{MeshCollider mc=part.AddComponent<MeshCollider>();mc.sharedMesh=meshes[i];mc.convex=false;mc.enabled=false;colliders.Add(mc);}catch(Exception){}
                MeshRenderer r=part.AddComponent<MeshRenderer>();
                Texture t=slotMap!=null&&slotMap[i]<textures.Length?textures[slotMap[i]]:null;
                mats[i]=ShrineDomainShared.MakeMaterial("SHRINE shrine "+i,2000,t,true);
                if(mats[i]==null){r.enabled=false;continue;}
                // The model is single-sided: seen from inside (mouth / on top) back faces vanished and
                // the walls looked broken. Render both sides.
                // Always a two-sided mesh with normal back-face culling: each side draws exactly once.
                foreach(string cull in new[]{"_Cull","_CullMode"})
                    if(mats[i].HasProperty(cull))mats[i].SetFloat(cull,2f);
                part.GetComponent<MeshFilter>().sharedMesh=mouthView?Trimmed(i):DoubleSided(i);
                // Opaque queue: the model is solid and must hide the ground it rises through.
                r.sharedMaterial=mats[i];
                r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
                r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
            }
            if(mouthView)
            {
                // Inside the mouth: no flesh wall, just a soft fade into darkness you cannot walk into.
                GameObject gullet=new GameObject("mouth darkness");
                gullet.transform.SetParent(body,false);
                gullet.AddComponent<MeshFilter>().sharedMesh=Darkness();
                MeshRenderer tr=gullet.AddComponent<MeshRenderer>();
                throatMat=ShrineDomainShared.MakeMaterial("SHRINE mouth darkness",2995);
                if(throatMat)tr.sharedMaterial=throatMat;else tr.enabled=false;
                tr.shadowCastingMode=ShadowCastingMode.Off;tr.receiveShadows=false;
                tr.lightProbeUsage=LightProbeUsage.Off;tr.reflectionProbeUsage=ReflectionProbeUsage.Off;
                // An invisible wall across the throat, just behind where you stand.
                GameObject wall=new GameObject("mouth wall");
                wall.transform.SetParent(body,false);
                wall.transform.localPosition=new Vector3(0f,2.9f,3.25f);
                BoxCollider bc=wall.AddComponent<BoxCollider>();
                bc.size=new Vector3(5.2f,3.4f,.4f);
                wall.layer=0;
            }
            if(mirrored)
            {
                waterY=ground.y-.02f;
                float ms=ShrineDomainConfig.ModelScale;
                mirror=new GameObject("SHRINE shrine reflection");
                mirror.transform.localScale=new Vector3(ms,-ms,ms);
                mirrorMats=new Material[meshes.Length];
                for(int i=0;i<meshes.Length;i++)
                {
                    GameObject part=new GameObject("reflection part "+i);
                    part.transform.SetParent(mirror.transform,false);
                    part.AddComponent<MeshFilter>().sharedMesh=meshes[i];
                    MeshRenderer r=part.AddComponent<MeshRenderer>();
                    Texture t=slotMap!=null&&slotMap[i]<textures.Length?textures[slotMap[i]]:null;
                    mirrorMats[i]=ShrineDomainShared.MakeMaterial("SHRINE reflection "+i,2970,t,false);
                    if(mirrorMats[i]==null){r.enabled=false;continue;}
                    // Drawn before the water (2980) so the translucent water tints it; the real shrine (2990) draws after.
                    mirrorMats[i].renderQueue=2970;
                    r.sharedMaterial=mirrorMats[i];
                    r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
                    r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                }
                mirror.SetActive(false);
            }
            riseStart=ShrineNomad.ShrineFocusTime.Now;
            Apply(0f,1f);
        }
        /// <summary>rise 0..1 (emerged), tint alpha 0..1.</summary>
        private void Apply(float rise,float alpha)
        {
            if(!root)return;
            float height=modelHeight*ShrineDomainConfig.ModelScale;
            // The base slab (bottom ~ -1.29) ends up slightly sunk so it reads as grown from the floor.
            float sink=-modelBottom*ShrineDomainConfig.ModelScale-.35f;
            float y=Mathf.Lerp(-height-1f,sink,rise);
            // Violent tremble that dies away as it settles.
            float tremble=(1f-rise)*(1f-rise)*.12f;
            Vector3 jitter=new Vector3(Mathf.Sin(ShrineNomad.ShrineFocusTime.Now*47f),0,Mathf.Cos(ShrineNomad.ShrineFocusTime.Now*53f))*tremble;
            root.transform.position=groundPoint+Vector3.up*y+jitter;
            // Solid only once it has fully risen (moving 140k-triangle colliders every frame is costly).
            bool wantSolid=rise>=.999f;
            if(wantSolid!=solid){solid=wantSolid;foreach(MeshCollider mc in colliders)if(mc)mc.enabled=solid;}
            root.transform.rotation=Quaternion.Euler(0,yaw,0);
            for(int i=0;i<mats.Length;i++)ShrineDomainShared.SetTint(mats[i],BaseTint);
            if(mirror)
            {
                // Reflection about the water plane; hidden until the shrine has fully emerged, then fades in.
                Vector3 rp=root.transform.position;
                mirror.transform.position=new Vector3(rp.x,2f*waterY-rp.y,rp.z);
                mirror.transform.rotation=Quaternion.Euler(0,yaw,0);
                float ra=ShrineDomainShared.Smooth((rise-.97f)/.03f);
                bool show=ra>0f;
                if(show!=mirror.activeSelf)mirror.SetActive(show);
                for(int i=0;i<mirrorMats.Length;i++)ShrineDomainShared.SetTint(mirrorMats[i],new Color(.50f,.70f,.80f,ra*.9f));
            }
        }
        private Light glow;private Material throatMat;
        internal static readonly Color BaseTint=new Color(.86f,.80f,.78f,1f);
        private readonly System.Collections.Generic.List<GameObject> pads=new System.Collections.Generic.List<GameObject>();
        /// <summary>A thin invisible box under the stand point: thin, single-sided mesh roofs/lips let a
        /// released player sink through; a box never does.</summary>
        internal void AddStandPad(Vector3 local,PhysicMaterial pm)
        {
            if(!root)return;
            GameObject pad=new GameObject("SHRINE stand pad");
            pad.transform.SetParent(root.transform,false);
            pad.transform.localPosition=local+Vector3.down*.15f;
            pad.transform.localRotation=Quaternion.identity;
            BoxCollider bc=pad.AddComponent<BoxCollider>();
            bc.size=new Vector3(2.6f,.3f,1.6f);
            if(pm)bc.sharedMaterial=pm;
            pad.layer=0;pads.Add(pad);
        }
        private Transform upperPart,basePart;
        private readonly System.Collections.Generic.List<Transform> eruptParts=new System.Collections.Generic.List<Transform>();
        private readonly System.Collections.Generic.List<MeshCollider> colliders=new System.Collections.Generic.List<MeshCollider>();
        private bool solid;
        private bool risen;
        /// <summary>Open-domain intro, u = 0..1 (real time): the shrine rises out of the darkness, its mouth
        /// opens wide, the skulls erupt around its base, and the mouth settles shut.</summary>
        internal void TickIntro(float u)
        {
            // u 0..1 across the shrine part of the opening: rises out of the vortex (0-.4),
            // the mouth gapes open (.3-.6), the skulls, horns and ribs burst up around it (.45-.85),
            // the jaw settles (.8-1).
            if(!root)return;
            float rise=ShrineDomainShared.EaseOutCubic(Mathf.Clamp01(u/.4f));
            Apply(rise,1f);
            float open=ShrineDomainShared.Smooth((u-.3f)/.25f)*(1f-ShrineDomainShared.Smooth((u-.82f)/.16f));
            if(upperPart){upperPart.localPosition=Vector3.up*(2.2f*open);upperPart.localRotation=Quaternion.identity;}
            for(int k=0;k<eruptParts.Count;k++)
            {
                Transform e=eruptParts[k];if(!e)continue;
                float start=.45f+.06f*k;
                float g=Mathf.Clamp01((u-start)/.22f);
                float sc=g<=0f?.001f:ShrineDomainShared.EaseOutCubic(g)*(1f+.15f*Mathf.Sin(g*Mathf.PI));
                e.localScale=Vector3.one*Mathf.Max(.001f,sc);
                e.localPosition=Vector3.down*(1f-g)*3f;
            }
            if(u>=1f)FinishIntro();
            else risen=false;   // also used backwards for the ending
        }
        /// <summary>Puts the whole model on `layer` (the opening's void layer) or back on Default.</summary>
        internal void SetLayer(int layer)
        {
            if(!root)return;
            foreach(Transform t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=layer;
        }
        private static PhysicMaterial stone;
        /// <summary>The game resolves impact material by the collider's physic material NAME (catalog id +
        /// " (Instance)"), so a material named after a catalog entry silences "physics material not found".</summary>
        private static PhysicMaterial CatalogMaterial()
        {
            if(stone)return stone;
            try
            {
                string pick=null;
                foreach(ThunderRoad.CatalogData d in ThunderRoad.Catalog.GetDataList(ThunderRoad.Category.Material))
                {
                    if(d==null||string.IsNullOrEmpty(d.id))continue;
                    if(d.id=="Stone"){pick=d.id;break;}
                    if(pick==null && (d.id.Contains("Stone")||d.id.Contains("Wood")))pick=d.id;
                }
                if(pick!=null){stone=new PhysicMaterial(pick){dynamicFriction=.6f,staticFriction=.6f};Debug.Log("[SHRINE Domain] Shrine physics material: "+pick);}
            }
            catch(Exception){}
            return stone;
        }
        internal void SetPhysicMaterial(PhysicMaterial pm)
        {
            PhysicMaterial m=CatalogMaterial();
            if(!m)m=pm;
            if(!m)return;
            foreach(MeshCollider mc in colliders)if(mc)mc.sharedMaterial=m;
            foreach(GameObject pad in pads)if(pad){BoxCollider bc=pad.GetComponent<BoxCollider>();if(bc)bc.sharedMaterial=m;}
        }
        internal void FinishIntro()
        {
            risen=true;
            if(upperPart){upperPart.localPosition=Vector3.zero;upperPart.localRotation=Quaternion.identity;}
            if(basePart)basePart.localScale=Vector3.one;
            foreach(Transform e in eruptParts)if(e){e.localScale=Vector3.one;e.localPosition=Vector3.zero;}
            SetLayer(0);
            Apply(1f,1f);
        }
        /// <summary>Model-space point on top of the front of the shrine (the roof ridge above the main mouth).</summary>
        internal static readonly Vector3 TopFrontLocal=new Vector3(0f,7.9f,5.0f);
        /// <summary>Ground point at which the shrine must stand so `feet` is at `local` (model space, front facing yaw).</summary>
        internal static Vector3 GroundFor(Vector3 feet,float facingYaw,Vector3 local)
        {
            float s=ShrineDomainConfig.ModelScale;
            Quaternion q=Quaternion.Euler(0f,facingYaw,0f);
            Vector3 l=local*s;
            Vector3 g=feet-q*new Vector3(l.x,0f,l.z);
            float sink=-modelBottom*s-.35f;
            g.y=feet.y-l.y-sink;
            return g;
        }
        internal bool Alive{get{return root;}}
        /// <summary>World position of a model-space point on the live (rising) shrine.</summary>
        internal bool WorldPoint(Vector3 local,out Vector3 world)
        {
            world=Vector3.zero;if(!root)return false;
            world=root.transform.TransformPoint(local);return true;
        }
        /// <summary>t = seconds since domain start. burn 0..1 turns the stone ember-orange; sink 0..1 sinks it away.</summary>
        internal void Tick(float t,float burn,float sink)
        {
            if(!root)return;
            float rise=risen?1f:ShrineDomainShared.Smooth(ShrineDomainShared.EaseOutCubic(t/ShrineDomainConfig.ShrineRiseSeconds));
            Apply(rise,1f);
            if(sink>0f)
            {
                float height=modelHeight*ShrineDomainConfig.ModelScale;
                root.transform.position+=Vector3.down*(height+2f)*ShrineDomainShared.Smooth(sink);
            }
            if(burn>0f)
            {
                Color c=Color.Lerp(BaseTint,new Color(1.0f,.55f,.18f),burn);
                for(int i=0;i<mats.Length;i++)ShrineDomainShared.SetTint(mats[i],c);
            }
        }
        internal void Despawn()
        {
            if(mats!=null)foreach(Material material in mats)ShrineDomainShared.ReleaseMaterial(material);
            if(mirrorMats!=null)foreach(Material material in mirrorMats)ShrineDomainShared.ReleaseMaterial(material);
            if(mirror)UnityEngine.Object.Destroy(mirror);
            mirror=null;mirrorMats=null;
            if(root)UnityEngine.Object.Destroy(root);
            if(glow)UnityEngine.Object.Destroy(glow.gameObject);
            if(throatMat){ShrineDomainShared.ReleaseMaterial(throatMat);throatMat=null;}
            pads.Clear();
            root=null;mats=null;glow=null;upperPart=basePart=null;risen=false;colliders.Clear();solid=false;
        }
    }
}
