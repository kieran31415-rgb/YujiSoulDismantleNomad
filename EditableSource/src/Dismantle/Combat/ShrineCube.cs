using System;
using System.Collections.Generic;
using System.IO;
using ThunderRoad;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>
    /// R66: the Cube - Sukuna dicing the girl (JJK S02E15). With the hand down at your side, grip then hold the
    /// trigger for 0.2s: whoever you are looking at (within 10 degrees, 30m) is diced, if they are dead or on 150 HP
    /// or less. Corpses and the loose pieces of earlier cuts go too.
    ///
    /// Built from the clip, frame by frame (the offline preview is EditableSource/tools/cube_preview):
    ///  1. the body freezes and turns black, with a tight white grid on it (where a 3D lattice of planes a few cm
    ///     apart crosses its surface) and a bright white rim round its outline;
    ///  2. 0.07s later it bursts from the head down (0.4s to the feet, ragged edge): each grid cell becomes a small
    ///     black shard with bright white edges that hangs for an instant in a dense cloud, then flings away with
    ///     speed streaks and fades (~0.3-0.55s);
    ///  3. blood is thrown the way the pieces go: a big splat where the spray meets the first wall or floor behind
    ///     the body, a second one beside it, one on the floor running from the feet, and red drops in the cloud.
    /// The frozen body is cut into 32 time slices built once (no per-frame rebuild); only the flying shards are
    /// rebuilt each frame. The grid gets coarser with distance so it stays readable and the cost stays bounded.
    /// </summary>
    internal sealed class ShrineCube : MonoBehaviour
    {
        // ---- tuning (matches tools/cube_preview/cube_proto.py) -------------------------------------------------
        private const float Range=30f,ConeDegrees=10f,MaxHealth=150f;
        private const float CellNear=.03f,CellFar=.10f;
        private const float FrontDelay=.07f,Sweep=.40f,Jitter=.035f;
        private const float PieceLifeMin=.30f,PieceLifeMax=.55f;
        private const int Slices=32,MaxPieces=600,MaxTris=90000;
        private const float Lift=.0025f;          // lines sit this far off the surface
        private const float PixelAngle=.0011f;    // ~one headset pixel, in radians
        private const float RimK=2.4f;
        private const float End=1.15f;

        private static readonly HashSet<int> busy=new HashSet<int>();
        private static Material lineMat,glowMat,shardMat,bloodMat;
        private static Texture2D bloodTex;

        // ---- the activation ----------------------------------------------------------------------------------
        /// <summary>Finds who you are looking at and dices them. False (and a short buzz) if nobody qualifies.</summary>
        internal static bool TryCast(RagdollHand hand)
        {
            Camera cam=Camera.main;
            if(!cam)return false;
            Vector3 eye=cam.transform.position,look=cam.transform.forward;
            Creature bestCreature=null;Component bestPiece=null;float best=ConeDegrees;
            List<Creature> all=Creature.allActive;
            if(all!=null)
                foreach(Creature c in all)
                {
                    if(!c || c.isPlayer || !c.gameObject.activeInHierarchy || busy.Contains(c.GetInstanceID()))continue;
                    if(!c.isKilled && c.currentHealth>MaxHealth)continue;
                    float a=AngleTo(c,eye,look);
                    if(a<best){best=a;bestCreature=c;}
                }
            Component[] pieces=ShrineZandatsuBridge.AllPieces();
            foreach(Component p in pieces)
            {
                if(!p || busy.Contains(p.GetInstanceID()))continue;
                Bounds b;if(!RendererBounds(p.gameObject,out b))continue;
                float a=Angle(b.center,eye,look);
                if(a<best){best=a;bestPiece=p;bestCreature=null;}
            }
            if(!bestCreature && !bestPiece)
            {
                ShrineVfx.Haptic(hand,.25f);
                Debug.Log("[SHRINE] Cube: nobody in your sights (dead, or on "+MaxHealth+" HP or less, within "+Range+"m)");
                return false;
            }
            // Everything that goes: the target, plus loose pieces near it (a corpse's own severed parts) and, for a
            // piece, the corpse it came off.
            var creatures=new List<Creature>();var parts=new List<Component>();
            Vector3 centre;float gather;
            if(bestCreature){creatures.Add(bestCreature);centre=Centre(bestCreature);gather=4f;}
            else
            {
                parts.Add(bestPiece);Bounds b;RendererBounds(bestPiece.gameObject,out b);centre=b.center;gather=2f;
                if(all!=null)
                    foreach(Creature c in all)
                        if(c && !c.isPlayer && c.isKilled && !busy.Contains(c.GetInstanceID()) &&
                           (Centre(c)-centre).magnitude<gather)creatures.Add(c);
            }
            foreach(Component p in pieces)
            {
                if(!p || parts.Contains(p) || busy.Contains(p.GetInstanceID()))continue;
                Bounds b;if(!RendererBounds(p.gameObject,out b))continue;
                if((b.ClosestPoint(centre)-centre).magnitude<gather)parts.Add(p);
            }
            var go=new GameObject("SHRINE Cube");
            var cube=go.AddComponent<ShrineCube>();
            try{cube.Begin(creatures,parts,eye,hand);}
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] Cube failed, removing them plainly: "+e);
                foreach(Creature c in creatures)Remove(c);
                foreach(Component p in parts)if(p)Destroy(p.gameObject);
                Destroy(go);
            }
            return true;
        }

        private static float AngleTo(Creature c,Vector3 eye,Vector3 look)
        {
            float best=180f;
            if(c.ragdoll!=null && c.ragdoll.parts!=null)
                foreach(RagdollPart part in c.ragdoll.parts)
                {
                    if(!part)continue;
                    Vector3 p=part.transform.position;
                    if((p-eye).magnitude>Range)continue;
                    best=Mathf.Min(best,Angle(p,eye,look));
                }
            else if((c.transform.position-eye).magnitude<=Range)best=Angle(c.transform.position+Vector3.up,eye,look);
            return best;
        }
        private static float Angle(Vector3 p,Vector3 eye,Vector3 look)
        {
            Vector3 d=p-eye;
            if(d.magnitude>Range || d.sqrMagnitude<.01f)return 180f;
            return Vector3.Angle(look,d);
        }
        private static Vector3 Centre(Creature c)
        {
            if(c.ragdoll!=null && c.ragdoll.targetPart)return c.ragdoll.targetPart.transform.position;
            return c.transform.position+Vector3.up;
        }
        private static bool RendererBounds(GameObject g,out Bounds b)
        {
            b=new Bounds();bool any=false;
            foreach(Renderer r in g.GetComponentsInChildren<Renderer>(false))
            {
                if(!r || !r.enabled)continue;
                if(!any){b=r.bounds;any=true;}else b.Encapsulate(r.bounds);
            }
            return any;
        }
        private static void Remove(Creature c)
        {
            if(!c)return;
            try{if(!c.isKilled)c.Kill();}catch(Exception){}
            try{c.Despawn();}catch(Exception){try{c.gameObject.SetActive(false);}catch(Exception){}}
        }

        // ---- the frozen body ---------------------------------------------------------------------------------
        private readonly List<Creature> creatures=new List<Creature>();
        private readonly List<GameObject> hiddenPieces=new List<GameObject>();
        private readonly List<int> pieceIds=new List<int>();
        private readonly List<GameObject> owned=new List<GameObject>();
        private readonly List<Mesh> meshes=new List<Mesh>();
        private GameObject[] slice;
        private float[] sliceTime;
        private float born;
        private Vector3 eye,fwd,right;
        private float cell;
        private Material black;

        private struct Shard
        {
            internal Vector3 p,v,axis;internal float t0,life,size,spin,phase;internal int edges;internal bool streak;
        }
        private struct Drop{internal Vector3 p,v;internal float t0,life,size;}
        private struct Cell{internal Vector3 p,n;internal float tb;internal bool spawned;}
        private Cell[] cells;
        private readonly List<Shard> shards=new List<Shard>();
        private readonly List<Drop> drops=new List<Drop>();
        private Mesh flying;
        private readonly List<Vector3> fv=new List<Vector3>(20000);
        private readonly List<Color> fc=new List<Color>(20000);
        private readonly List<Vector2> fu=new List<Vector2>(20000);
        private readonly List<int> fShard=new List<int>(12000),fLine=new List<int>(30000);
        private System.Random rng;

        private struct Splat{internal Vector3 p,u,w;internal float size,t0;}
        private readonly List<Splat> pendingSplats=new List<Splat>();

        private void Begin(List<Creature> targets,List<Component> pieceList,Vector3 viewer,RagdollHand hand)
        {
            born=ShrineFocusTime.Now;eye=viewer;
            rng=new System.Random(Environment.TickCount);
            EnsureMaterials();
            // 1. snapshot every surface: posed skin (baked), clothes and loose pieces, in world space
            var pos=new List<Vector3>(60000);var tri=new List<int>(180000);
            Material donor=null;
            foreach(Creature c in targets)
            {
                busy.Add(c.GetInstanceID());creatures.Add(c);
                try{if(c.handLeft)c.handLeft.UnGrab(false);}catch(Exception){}
                try{if(c.handRight)c.handRight.UnGrab(false);}catch(Exception){}
                foreach(Renderer r in c.GetComponentsInChildren<Renderer>(false))
                {
                    if(!r || !r.enabled || r.GetComponentInParent<Item>() || r.GetComponentInParent<Creature>()!=c)continue;
                    if(Snapshot(r,pos,tri) && !donor && r is SkinnedMeshRenderer)donor=r.sharedMaterial;
                    r.enabled=false;
                }
            }
            foreach(Component p in pieceList)
            {
                if(!p)continue;
                busy.Add(p.GetInstanceID());pieceIds.Add(p.GetInstanceID());
                foreach(Renderer r in p.GetComponentsInChildren<Renderer>(false))
                {
                    if(!r || !r.enabled)continue;
                    if(Snapshot(r,pos,tri) && !donor)donor=r.sharedMaterial;
                }
                hiddenPieces.Add(p.gameObject);
                p.gameObject.SetActive(false);
            }
            if(tri.Count<3)throw new InvalidOperationException("nothing to snapshot");
            // the living die now (nothing survives it); bodies are removed when it ends
            foreach(Creature c in creatures){try{if(!c.isKilled)c.Kill();}catch(Exception){}}
            black=MakeBlack(donor);
            // 2. the lattice: up, and square to / along your view, coarser further away
            Bounds all=new Bounds(pos[0],Vector3.zero);
            for(int i=1;i<pos.Count;i++)all.Encapsulate(pos[i]);
            Vector3 f=all.center-eye;f.y=0f;
            fwd=f.sqrMagnitude>.0001f?f.normalized:Vector3.forward;right=Vector3.Cross(Vector3.up,fwd).normalized;
            float distance=Vector3.Distance(eye,all.center);
            cell=Mathf.Clamp(CellNear*Mathf.Max(1f,distance/3.5f),CellNear,CellFar);
            Build(pos,tri,all,distance);
            // 3. blood and sound
            PlaceSplats(all);
            ShrineSoundBank.Play("heavy-slash.wav",ShrineFurnaceSpell.ModRoot,all.center,1f);
            ShrineSoundBank.Play("light-slash.wav",ShrineFurnaceSpell.ModRoot,all.center,.8f);
            ShrineVfx.Haptic(hand,.8f);
            Debug.Log("[SHRINE] Cube: "+creatures.Count+" bodies, "+hiddenPieces.Count+" pieces, "+tri.Count/3+
                      " triangles, cells "+cells.Length+" at "+(cell*100f).ToString("F1")+"cm, "+distance.ToString("F1")+"m away");
        }

        private bool Snapshot(Renderer r,List<Vector3> pos,List<int> tri)
        {
            Mesh m=null;bool temp=false;
            SkinnedMeshRenderer skin=r as SkinnedMeshRenderer;
            if(skin)
            {
                if(!skin.sharedMesh)return false;
                m=new Mesh();temp=true;
                try{skin.BakeMesh(m);}catch(Exception){Destroy(m);return false;}
            }
            else
            {
                MeshFilter mf=r.GetComponent<MeshFilter>();
                if(!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable)return false;
                m=mf.sharedMesh;
            }
            try
            {
                Vector3[] v=m.vertices;int[] t=m.triangles;
                if(v.Length==0 || t.Length<3 || tri.Count+t.Length>MaxTris*3)return false;
                Matrix4x4 w=r.transform.localToWorldMatrix;
                int baseIndex=pos.Count;
                for(int i=0;i<v.Length;i++)pos.Add(w.MultiplyPoint3x4(v[i]));
                for(int i=0;i<t.Length;i++)tri.Add(baseIndex+t[i]);
                return true;
            }
            finally{if(temp)Destroy(m);}
        }

        private void Build(List<Vector3> pos,List<int> tri,Bounds all,float distance)
        {
            int n=tri.Count/3;
            float top=all.max.y,bottom=all.min.y,height=Mathf.Max(top-bottom,.1f);
            Vector3[] axes={Vector3.up,right,fwd};
            var normals=new Vector3[n];var triCell=new int[n];
            var cellIndex=new Dictionary<long,int>();var cellList=new List<Cell>();var cellSum=new List<Vector3>();var cellNrm=new List<Vector3>();var cellCount=new List<int>();
            for(int i=0;i<n;i++)
            {
                Vector3 a=pos[tri[i*3]],b=pos[tri[i*3+1]],c=pos[tri[i*3+2]];
                Vector3 nn=Vector3.Cross(b-a,c-a);normals[i]=nn.sqrMagnitude>1e-14f?nn.normalized:Vector3.up;
                Vector3 cen=(a+b+c)/3f;
                long k=Key(Mathf.FloorToInt(Vector3.Dot(cen,axes[0])/cell),Mathf.FloorToInt(Vector3.Dot(cen,axes[1])/cell),Mathf.FloorToInt(Vector3.Dot(cen,axes[2])/cell));
                int ci;
                if(!cellIndex.TryGetValue(k,out ci)){ci=cellList.Count;cellIndex[k]=ci;cellList.Add(new Cell());cellSum.Add(Vector3.zero);cellNrm.Add(Vector3.zero);cellCount.Add(0);}
                cellSum[ci]+=cen;cellNrm[ci]+=normals[i];cellCount[ci]++;triCell[i]=ci;
            }
            cells=new Cell[cellList.Count];
            for(int ci=0;ci<cells.Length;ci++)
            {
                Vector3 p=cellSum[ci]/cellCount[ci];
                float h=(top-p.y)/height;
                cells[ci]=new Cell{p=p,n=cellNrm[ci].sqrMagnitude>1e-8f?cellNrm[ci].normalized:Vector3.up,
                    tb=Mathf.Max(0f,FrontDelay+Sweep*h+Rand(-Jitter,Jitter))};
            }
            // time slices: everything in a slice disappears together at the slice's time
            sliceTime=new float[Slices];
            float last=FrontDelay+Sweep+Jitter;
            for(int s=0;s<Slices;s++)sliceTime[s]=FrontDelay-Jitter+(last-(FrontDelay-Jitter))*(s+1)/Slices;
            Func<float,int> SliceOf=tb=>{for(int s=0;s<Slices;s++)if(tb<=sliceTime[s])return s;return Slices-1;};
            var bodyV=new List<Vector3>[Slices];var bodyT=new List<int>[Slices];
            var lineV=new List<Vector3>[Slices];var lineU=new List<Vector2>[Slices];var lineC=new List<Color>[Slices];var lineT=new List<int>[Slices];
            var glowV=new List<Vector3>[Slices];var glowU=new List<Vector2>[Slices];var glowC=new List<Color>[Slices];var glowT=new List<int>[Slices];
            for(int s=0;s<Slices;s++)
            {
                bodyV[s]=new List<Vector3>();bodyT[s]=new List<int>();
                lineV[s]=new List<Vector3>();lineU[s]=new List<Vector2>();lineC[s]=new List<Color>();lineT[s]=new List<int>();
                glowV[s]=new List<Vector3>();glowU[s]=new List<Vector2>();glowC[s]=new List<Color>();glowT[s]=new List<int>();
            }
            var triSlice=new int[n];
            float lineWidth=Mathf.Max(.0016f,distance*PixelAngle*.7f);
            Color white=new Color(1.15f,1.15f,1.15f,.95f);
            var hits=new Vector3[2];
            for(int i=0;i<n;i++)
            {
                int s=SliceOf(cells[triCell[i]].tb);triSlice[i]=s;
                Vector3 a=pos[tri[i*3]],b=pos[tri[i*3+1]],c=pos[tri[i*3+2]];
                int k0=bodyV[s].Count;
                bodyV[s].Add(a);bodyV[s].Add(b);bodyV[s].Add(c);
                bodyT[s].Add(k0);bodyT[s].Add(k0+1);bodyT[s].Add(k0+2);
                Vector3 off=normals[i]*Lift;
                // the grid: where each family of planes crosses this triangle
                for(int ax=0;ax<3;ax++)
                {
                    float da=Vector3.Dot(a,axes[ax])/cell,db=Vector3.Dot(b,axes[ax])/cell,dc=Vector3.Dot(c,axes[ax])/cell;
                    int lo=Mathf.FloorToInt(Mathf.Min(da,Mathf.Min(db,dc)))+1,hi=Mathf.FloorToInt(Mathf.Max(da,Mathf.Max(db,dc)));
                    for(int k=lo;k<=hi;k++)
                    {
                        int h=0;
                        if((da-k)*(db-k)<0f && h<2)hits[h++]=Vector3.Lerp(a,b,(k-da)/(db-da));
                        if((db-k)*(dc-k)<0f && h<2)hits[h++]=Vector3.Lerp(b,c,(k-db)/(dc-db));
                        if((dc-k)*(da-k)<0f && h<2)hits[h++]=Vector3.Lerp(c,a,(k-dc)/(da-dc));
                        if(h==2)Segment(lineV[s],lineU[s],lineC[s],lineT[s],hits[0]+off,hits[1]+off,lineWidth,white,white);
                    }
                }
            }
            // the rim: the outline as you see it now (edges between a face toward you and one away)
            var edges=new Dictionary<long,int>(n*2);
            Func<Vector3,long> Q=p=>Key(Mathf.RoundToInt(p.x*1000f),Mathf.RoundToInt(p.y*1000f),Mathf.RoundToInt(p.z*1000f));
            var vkey=new long[pos.Count];for(int i=0;i<pos.Count;i++)vkey[i]=Q(pos[i]);
            Color rim=new Color(1.2f,1.2f,1.2f,1f),rimGlow=new Color(1f,1f,1f,.14f);
            for(int i=0;i<n;i++)
                for(int e=0;e<3;e++)
                {
                    long ka=vkey[tri[i*3+e]],kb=vkey[tri[i*3+(e+1)%3]];
                    long key=ka<kb?ka*1000003L^kb:kb*1000003L^ka;
                    int other;
                    if(!edges.TryGetValue(key,out other)){edges[key]=i;continue;}
                    edges.Remove(key);
                    Vector3 a=pos[tri[i*3+e]],b=pos[tri[i*3+(e+1)%3]];
                    Vector3 mid=(a+b)*.5f;
                    bool fa=Vector3.Dot(normals[i],mid-eye)<0f,fb=Vector3.Dot(normals[other],mid-eye)<0f;
                    if(fa==fb)continue;
                    int front=fa?i:other;
                    int s=triSlice[front];
                    Vector3 off=normals[front]*Lift*1.5f;
                    float w=lineWidth*RimK;
                    Segment(lineV[s],lineU[s],lineC[s],lineT[s],a+off,b+off,w,rim,rim);
                    Segment(glowV[s],glowU[s],glowC[s],glowT[s],a+off,b+off,w*3f,rimGlow,rimGlow);
                }
            // one object per slice: black body, white lines, rim glow
            slice=new GameObject[Slices];
            for(int s=0;s<Slices;s++)
            {
                if(bodyT[s].Count==0 && lineT[s].Count==0){slice[s]=null;continue;}
                var mesh=new Mesh{name="SHRINE Cube slice",indexFormat=IndexFormat.UInt32};
                var v=new List<Vector3>(bodyV[s].Count+lineV[s].Count+glowV[s].Count);
                var uv=new List<Vector2>(v.Capacity);var col=new List<Color>(v.Capacity);
                v.AddRange(bodyV[s]);for(int i=0;i<bodyV[s].Count;i++){uv.Add(Vector2.zero);col.Add(Color.black);}
                int lb=v.Count;v.AddRange(lineV[s]);uv.AddRange(lineU[s]);col.AddRange(lineC[s]);
                int gb=v.Count;v.AddRange(glowV[s]);uv.AddRange(glowU[s]);col.AddRange(glowC[s]);
                mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetColors(col);
                mesh.subMeshCount=3;
                mesh.SetTriangles(bodyT[s],0,false);
                mesh.SetTriangles(Shift(lineT[s],lb),1,false);
                mesh.SetTriangles(Shift(glowT[s],gb),2,false);
                mesh.RecalculateBounds();
                // the black body is lit by nothing that matters: its normals point at you
                var nrm=new Vector3[v.Count];Vector3 toEye=(eye-all.center).normalized;for(int i=0;i<nrm.Length;i++)nrm[i]=toEye;
                mesh.normals=nrm;
                meshes.Add(mesh);
                var go=new GameObject("SHRINE Cube slice "+s);
                go.transform.SetParent(transform,false);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=go.AddComponent<MeshRenderer>();
                r.sharedMaterials=new[]{black,lineMat,glowMat};
                r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
                slice[s]=go;
            }
            flying=new Mesh{name="SHRINE Cube shards",indexFormat=IndexFormat.UInt32};flying.MarkDynamic();meshes.Add(flying);
            var fgo=new GameObject("SHRINE Cube shards");fgo.transform.SetParent(transform,false);
            fgo.AddComponent<MeshFilter>().sharedMesh=flying;
            var fr=fgo.AddComponent<MeshRenderer>();fr.sharedMaterials=new[]{shardMat,lineMat};
            fr.shadowCastingMode=ShadowCastingMode.Off;fr.receiveShadows=false;
        }

        private static List<int> Shift(List<int> t,int by){var o=new List<int>(t.Count);foreach(int i in t)o.Add(i+by);return o;}
        private static long Key(int x,int y,int z){return ((long)(x&0x1FFFFF)<<42)|((long)(y&0x1FFFFF)<<21)|(long)(z&0x1FFFFF);}
        private float Rand(float a,float b){return a+(float)rng.NextDouble()*(b-a);}
        private Vector3 RandDir(){Vector3 v;do{v=new Vector3(Rand(-1f,1f),Rand(-1f,1f),Rand(-1f,1f));}while(v.sqrMagnitude>1f || v.sqrMagnitude<.01f);return v.normalized;}
        private Vector3 Gauss3(float s){return new Vector3(Gauss()*s,Gauss()*s,Gauss()*s);}
        private float Gauss(){double u1=1.0-rng.NextDouble(),u2=rng.NextDouble();return (float)(Math.Sqrt(-2.0*Math.Log(u1))*Math.Sin(2.0*Math.PI*u2));}

        /// <summary>A strip facing the viewer from a to b; u runs across it (the AA blade texture).</summary>
        private void Segment(List<Vector3> v,List<Vector2> uv,List<Color> c,List<int> t,Vector3 a,Vector3 b,float w,Color ca,Color cb)
        {
            Vector3 side=Vector3.Cross(b-a,(a+b)*.5f-eye);
            if(side.sqrMagnitude<1e-14f)return;
            side=side.normalized*w;
            int k=v.Count;
            v.Add(a-side);v.Add(a+side);v.Add(b+side);v.Add(b-side);
            uv.Add(new Vector2(0,0));uv.Add(new Vector2(1,0));uv.Add(new Vector2(1,1));uv.Add(new Vector2(0,1));
            c.Add(ca);c.Add(ca);c.Add(cb);c.Add(cb);
            t.Add(k);t.Add(k+1);t.Add(k+2);t.Add(k);t.Add(k+2);t.Add(k+3);
        }

        // ---- the break-up ---------------------------------------------------------------------------------------
        private void LateUpdate()
        {
            float t=ShrineFocusTime.Now-born;
            float dt=ShrineFocusTime.Delta;
            if(slice!=null)
                for(int s=0;s<Slices;s++)
                    if(slice[s] && slice[s].activeSelf && t>=sliceTime[s])slice[s].SetActive(false);
            Spawn(t);
            DrawFlying(t,dt);
            for(int i=pendingSplats.Count-1;i>=0;i--)
                if(t>=pendingSplats[i].t0){ShrineCubeSplat.Spawn(pendingSplats[i].p,pendingSplats[i].u,pendingSplats[i].w,pendingSplats[i].size,bloodMat);pendingSplats.RemoveAt(i);}
            if(t>=End)Destroy(gameObject);
        }

        private void Spawn(float t)
        {
            if(cells==null)return;
            float keep=cells.Length>MaxPieces?MaxPieces/(float)cells.Length:1f;
            for(int i=0;i<cells.Length;i++)
            {
                if(cells[i].spawned || cells[i].tb>t)continue;
                cells[i].spawned=true;
                if(rng.NextDouble()>keep)continue;
                Cell c=cells[i];
                Vector3 jitter=(fwd+Vector3.Scale(Gauss3(.45f),new Vector3(1f,.6f,1f))).normalized;
                Vector3 v=jitter*Rand(1.6f,4.2f)+c.n*Rand(.3f,1.1f)+Vector3.up*Rand(0f,.6f);
                shards.Add(new Shard{p=c.p,v=v,t0=t,life=Rand(PieceLifeMin,PieceLifeMax),size=cell*Rand(.7f,1.05f),
                    axis=RandDir(),spin=Rand(250f,700f)*Mathf.Deg2Rad,phase=Rand(0f,6.28f),edges=rng.Next(8),streak=rng.NextDouble()<.45});
                if(rng.NextDouble()<.16)
                    drops.Add(new Drop{p=c.p,v=v*Rand(.7f,1.1f),t0=t,life=Rand(.35f,.6f),size=Rand(.006f,.016f)});
            }
        }

        // which edges of the square shard are bright (2 or 3 in a row: the L and Z strokes of the clip)
        private static readonly int[][] ShardEdges={new[]{0,1},new[]{1,2},new[]{0,1,2},new[]{1,2,3},new[]{2,3,0},new[]{3,0,1},new[]{0,1,2},new[]{2,3}};
        private static readonly Vector2[] Corner={new Vector2(-1,-1),new Vector2(1,-1),new Vector2(1,1),new Vector2(-1,1)};

        private void DrawFlying(float t,float dt)
        {
            fv.Clear();fc.Clear();fu.Clear();fShard.Clear();fLine.Clear();
            Camera cam=Camera.main;Vector3 view=cam?cam.transform.position:eye;
            var gravity=new Vector3(0f,-3f,0f);
            var corners=new Vector3[4];
            for(int i=0;i<shards.Count;i++)
            {
                Shard s=shards[i];
                float age=t-s.t0,a=age/s.life;
                if(a>=1f)continue;
                // hang in a dense cloud for an instant, then fling away (as in the clip)
                float ramp=.22f+.78f*Smooth(age/.12f);
                s.v+=gravity*dt;s.v*=Mathf.Exp(-.6f*dt);s.p+=s.v*dt*ramp;shards[i]=s;
                float fade=1f-Smooth((a-.55f)/.45f);
                Quaternion q=Quaternion.AngleAxis((s.phase+s.spin*age)*Mathf.Rad2Deg,s.axis);
                float hs=s.size*.5f*(.75f+.25f*fade);
                Vector3 ax=q*Vector3.right*hs,ay=q*Vector3.up*hs;
                for(int k=0;k<4;k++)corners[k]=s.p+ax*Corner[k].x+ay*Corner[k].y;
                int b=fv.Count;
                Color dark=new Color(.01f,.01f,.012f,fade);
                for(int k=0;k<4;k++){fv.Add(corners[k]);fc.Add(dark);fu.Add(new Vector2(.5f,.5f));}
                fShard.Add(b);fShard.Add(b+1);fShard.Add(b+2);fShard.Add(b);fShard.Add(b+2);fShard.Add(b+3);
                float dist=(s.p-view).magnitude;
                float w=Mathf.Max(.0018f,dist*PixelAngle*.8f);
                Color edge=new Color(1.35f,1.35f,1.35f,fade);
                foreach(int e in ShardEdges[s.edges])Seg(view,corners[e],corners[(e+1)%4],w,edge,edge);
                if(s.streak && age<.16f)
                {
                    float k=1f-age/.16f;
                    Vector3 vd=s.v.sqrMagnitude>1e-6f?s.v.normalized:fwd;
                    float len=s.v.magnitude*.045f*k;
                    Vector3 side=Vector3.Cross(vd,s.p-view);side=side.sqrMagnitude>1e-10f?side.normalized:Vector3.up;
                    Color sc=new Color(1f,1f,1f,.55f*k*fade),clear=new Color(1f,1f,1f,0f);
                    for(int m=-1;m<=1;m++)
                    {
                        Vector3 o=s.p+side*m*hs*.7f;
                        Seg(view,o-vd*hs,o-vd*(hs+len),w*.55f,sc,clear);
                    }
                }
            }
            for(int i=0;i<drops.Count;i++)
            {
                Drop d=drops[i];
                float age=t-d.t0,a=age/d.life;
                if(a>=1f)continue;
                float ramp=.22f+.78f*Smooth(age/.12f);
                d.v+=gravity*dt;d.v*=Mathf.Exp(-.6f*dt);d.p+=d.v*dt*ramp;drops[i]=d;
                float fade=1f-Smooth((a-.5f)/.5f);
                Vector3 along=(d.v.sqrMagnitude>1e-6f?d.v.normalized:Vector3.down)*d.size*(1.5f+1.5f*Mathf.Min(1f,d.v.magnitude/3f));
                Color red=new Color(.32f,.012f,.02f,.95f*fade);
                Seg(view,d.p-along,d.p+along*.3f,d.size*.45f,red,red);
            }
            flying.Clear();
            if(fv.Count==0)return;
            flying.SetVertices(fv);flying.SetColors(fc);flying.SetUVs(0,fu);
            flying.subMeshCount=2;
            flying.SetTriangles(fShard,0,false);flying.SetTriangles(fLine,1,false);
            flying.RecalculateBounds();
        }
        private void Seg(Vector3 view,Vector3 a,Vector3 b,float w,Color ca,Color cb)
        {
            Vector3 side=Vector3.Cross(b-a,(a+b)*.5f-view);
            if(side.sqrMagnitude<1e-14f)return;
            side=side.normalized*w;
            int k=fv.Count;
            fv.Add(a-side);fv.Add(a+side);fv.Add(b+side);fv.Add(b-side);
            fu.Add(new Vector2(0,0));fu.Add(new Vector2(1,0));fu.Add(new Vector2(1,1));fu.Add(new Vector2(0,1));
            fc.Add(ca);fc.Add(ca);fc.Add(cb);fc.Add(cb);
            fLine.Add(k);fLine.Add(k+1);fLine.Add(k+2);fLine.Add(k);fLine.Add(k+2);fLine.Add(k+3);
        }
        private static float Smooth(float x){x=Mathf.Clamp01(x);return x*x*(3f-2f*x);}

        // ---- blood ------------------------------------------------------------------------------------------------
        private static readonly RaycastHit[] rayHits=new RaycastHit[16];
        private void PlaceSplats(Bounds body)
        {
            if(!bloodMat)return;
            Vector3 feet=new Vector3(body.center.x,body.min.y,body.center.z);
            float h=body.size.y;
            // the spray: from the chest straight on, and from lower down off to one side
            float[][] shots={new[]{.70f,1.55f,0f},new[]{.50f,.95f,rng.NextDouble()<.5?-.35f:.35f}};
            for(int k=0;k<shots.Length;k++)
            {
                Vector3 o=feet+Vector3.up*h*shots[k][0];
                Vector3 d=(fwd+right*shots[k][2]+Vector3.up*Rand(-.12f,.05f)).normalized;
                RaycastHit hit;
                if(!Surface(o,d,7f,out hit))continue;
                Vector3 n=hit.normal;
                Vector3 flat=d-n*Vector3.Dot(d,n);
                if(flat.magnitude<.35f){Vector3 down=Vector3.down*.5f;flat+=down-n*Vector3.Dot(down,n);}   // square-on: it runs down
                Vector3 u=flat.normalized,w=Vector3.Cross(n,u).normalized;
                float size=shots[k][1]*(1f+.08f*hit.distance);
                pendingSplats.Add(new Splat{p=hit.point+n*.006f+u*size*.30f,u=u,w=w,size=size,t0=.12f+.06f*k+hit.distance/6f});
            }
            // the floor, from under the feet, thrown the same way
            RaycastHit floor;
            if(Surface(body.center,Vector3.down,h+1.5f,out floor))
            {
                Vector3 n=floor.normal;Vector3 u=(fwd-n*Vector3.Dot(fwd,n)).normalized;Vector3 w=Vector3.Cross(n,u).normalized;
                pendingSplats.Add(new Splat{p=floor.point+n*.006f+u*.55f,u=u,w=w,size=1.1f,t0=.40f});
            }
        }
        /// <summary>The first real surface along a ray: not a creature, an item, a loose piece or a trigger.</summary>
        private static bool Surface(Vector3 o,Vector3 d,float range,out RaycastHit best)
        {
            best=default(RaycastHit);
            int n=Physics.RaycastNonAlloc(o,d,rayHits,range,~0,QueryTriggerInteraction.Ignore);
            float bestDistance=float.MaxValue;bool found=false;
            for(int i=0;i<n;i++)
            {
                RaycastHit h=rayHits[i];
                if(!h.collider || h.distance>=bestDistance)continue;
                if(h.collider.GetComponentInParent<Creature>() || h.collider.GetComponentInParent<Item>() || ShrineZandatsuBridge.IsPiece(h.collider))continue;
                best=h;bestDistance=h.distance;found=true;
            }
            return found;
        }

        // ---- materials and clean-up -----------------------------------------------------------------------------
        private static void EnsureMaterials()
        {
            if(!lineMat){lineMat=ShrineDomainShared.MakeMaterial("SHRINE Cube lines",3102,ShrineVfxTextures.Blade(false));}
            if(!glowMat){glowMat=ShrineDomainShared.MakeMaterial("SHRINE Cube glow",3101,ShrineVfxTextures.GlowAcrossU());}
            if(!shardMat){shardMat=ShrineDomainShared.MakeMaterial("SHRINE Cube shards",3100);}
            if(!bloodTex)
            {
                try
                {
                    string path=Path.Combine(ShrineFurnaceSpell.ModRoot??"","Assets","Cube","blood_splat.png");
                    if(File.Exists(path))
                    {
                        bloodTex=new Texture2D(2,2,TextureFormat.RGBA32,true){name="SHRINE Cube blood",wrapMode=TextureWrapMode.Clamp};
                        if(!ImageConversion.LoadImage(bloodTex,File.ReadAllBytes(path),false)){Destroy(bloodTex);bloodTex=null;}
                    }
                    else Debug.LogWarning("[SHRINE] Cube: missing "+path);
                }
                catch(Exception e){Debug.LogWarning("[SHRINE] Cube blood texture: "+e.Message);bloodTex=null;}
            }
            if(!bloodMat && bloodTex)bloodMat=ShrineDomainShared.MakeMaterial("SHRINE Cube blood",3050,bloodTex);
        }

        /// <summary>The body's own (opaque, depth-writing) shader made flat black, so the lines behind it are hidden.</summary>
        private Material MakeBlack(Material donor)
        {
            Material m;
            if(donor){m=new Material(donor);}
            else m=ShrineDomainShared.MakeMaterial("SHRINE Cube black",2000,null,true);
            m.name="SHRINE Cube black";
            try
            {
                Shader sh=m.shader;
                for(int p=0;p<sh.GetPropertyCount();p++)
                {
                    int id=sh.GetPropertyNameId(p);string n=sh.GetPropertyName(p).ToLowerInvariant();
                    ShaderPropertyType type=sh.GetPropertyType(p);
                    if(type==ShaderPropertyType.Texture)m.SetTexture(id,null);
                    else if(type==ShaderPropertyType.Color && (n.Contains("color") || n.Contains("tint")))m.SetColor(id,n.Contains("emission")?Color.black:new Color(0f,0f,0f,1f));
                    else if((type==ShaderPropertyType.Float || type==ShaderPropertyType.Range) &&
                            (n.Contains("smooth") || n.Contains("gloss") || n.Contains("metal") || n.Contains("spec")))m.SetFloat(id,0f);
                }
                m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            }
            catch(Exception){}
            return m;
        }

        private void OnDestroy()
        {
            foreach(Creature c in creatures){if(c){busy.Remove(c.GetInstanceID());Remove(c);}}
            foreach(GameObject g in hiddenPieces)if(g)Destroy(g);
            foreach(Mesh m in meshes)if(m)Destroy(m);
            if(black)Destroy(black);
            foreach(int id in pieceIds)busy.Remove(id);
        }
    }

    /// <summary>R66: a blood splat left by the Cube. It grows in over 0.1s, stays a minute, then fades over 3s;
    /// at most 12 at once (the oldest goes first).</summary>
    internal sealed class ShrineCubeSplat : MonoBehaviour
    {
        private const int Cap=12;
        private const float Grow=.10f,Stay=60f,Fade=3f;
        private static readonly List<ShrineCubeSplat> live=new List<ShrineCubeSplat>();
        private Mesh mesh;private float born;private Vector3 p,u,w;private float size;
        private readonly Color[] cols=new Color[4];

        internal static void Spawn(Vector3 p,Vector3 u,Vector3 w,float size,Material material)
        {
            if(!material)return;
            while(live.Count>=Cap){if(live[0])Destroy(live[0].gameObject);live.RemoveAt(0);}
            var go=new GameObject("SHRINE Cube blood");
            var s=go.AddComponent<ShrineCubeSplat>();
            s.p=p;s.u=u;s.w=w;s.size=size;s.born=ShrineFocusTime.Now;
            s.mesh=new Mesh{name="SHRINE Cube blood"};s.mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh=s.mesh;
            var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
            live.Add(s);
            s.Shape(0f,1f);
        }
        private void Shape(float grow,float alpha)
        {
            float hw=size*(.35f+.65f*grow);
            Vector3 a=u*hw,b=w*hw*.75f;
            mesh.vertices=new[]{p-a-b,p+a-b,p+a+b,p-a+b};
            mesh.uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
            Color c=new Color(1f,1f,1f,alpha);for(int i=0;i<4;i++)cols[i]=c;
            mesh.colors=cols;
            mesh.triangles=new[]{0,1,2,0,2,3,0,2,1,0,3,2};
            mesh.RecalculateBounds();
        }
        private void LateUpdate()
        {
            float age=ShrineFocusTime.Now-born;
            if(age<Grow+.05f){float g=Mathf.Clamp01(age/Grow);Shape(g*g*(3f-2f*g),1f);}
            else if(age>Stay)
            {
                float a=1f-(age-Stay)/Fade;
                if(a<=0f){Destroy(gameObject);return;}
                Shape(1f,a);
            }
        }
        private void OnDestroy(){live.Remove(this);if(mesh)Destroy(mesh);}
    }
}
