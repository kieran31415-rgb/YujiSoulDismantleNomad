using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>Domain deaths: the body breaks into bits that fly off and shrink to
    /// nothing while the model is progressively hidden, then the creature is removed.
    /// Shards are drawn with Graphics.DrawMesh (no GameObjects), with a global cap.</summary>
    internal static class ShrineDomainVanish
    {
        private sealed class Job
        {
            internal Creature creature;
            internal float start;
            internal Renderer[] renderers;
            internal float[] hideAt;
            internal bool[] wasEnabled, hiddenByUs;
            internal Vector3[] p,v;internal Vector3[] spinAxis;
            internal float[] size,life,spin;internal int[] kind;
            internal bool despawned;
        }
        private static readonly List<Job> jobs=new List<Job>();
        private static readonly HashSet<Creature> done=new HashSet<Creature>();
        private static Mesh cube;private static Material mat;
        private static MaterialPropertyBlock block;
        private const int ShardBudget=700;
        private const float BodySeconds=.70f;
        private static readonly Color[] palette=
        {
            new Color(.27f,.25f,.23f),new Color(.38f,.36f,.33f),new Color(.18f,.17f,.16f),new Color(.49f,.46f,.42f)
        };
        internal static bool Handled(Creature c){return c && done.Contains(c);}
        private static int Active
        {get{int n=0;foreach(Job j in jobs)n+=j.p.Length;return n;}}

        internal static void Begin(Creature c)
        {
            if(!c||c.isPlayer||done.Contains(c))return;
            done.Add(c);
            try
            {
                if(cube==null)
                {
                    GameObject g=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    cube=g.GetComponent<MeshFilter>().sharedMesh;UnityEngine.Object.Destroy(g);
                }
                if(mat==null)mat=ShrineDomainShared.MakeMaterial("SHRINE vanish bits",3130);
                if(block==null)block=new MaterialPropertyBlock();
                Renderer[] rs=Array.FindAll(c.GetComponentsInChildren<Renderer>(false),
                    r=>r && r.enabled && !r.GetComponentInParent<Item>() && r.GetComponentInParent<Creature>()==c);
                int budget=Mathf.Clamp(ShardBudget-Active,0,100);
                Job j=new Job{creature=c,start=ShrineNomad.ShrineFocusTime.Now,renderers=rs,hideAt=new float[rs.Length],wasEnabled=new bool[rs.Length],hiddenByUs=new bool[rs.Length]};
                for(int i=0;i<rs.Length;i++)
                {
                    j.wasEnabled[i]=rs[i].enabled;
                    j.hideAt[i]=.12f+ShrineDomainShared.Hash(i,c.GetInstanceID())*BodySeconds*.7f;
                }
                // Sample the posed skin, rather than spraying chunks through a bounding sphere.
                List<Vector3> surface=new List<Vector3>();
                Mesh baked=new Mesh();
                try
                {
                    foreach(Renderer r in rs)
                    {
                        SkinnedMeshRenderer skin=r as SkinnedMeshRenderer;
                        if(!skin || !skin.sharedMesh || surface.Count>=200)continue;
                        skin.BakeMesh(baked);
                        Vector3[] vertices=baked.vertices;
                        int samples=Mathf.Min(32,vertices.Length);
                        for(int n=0;n<samples;n++)
                            surface.Add(skin.transform.TransformPoint(vertices[UnityEngine.Random.Range(0,vertices.Length)]));
                        baked.Clear();
                    }
                }
                finally{UnityEngine.Object.Destroy(baked);}
                Bounds all=new Bounds(c.transform.position+Vector3.up,Vector3.one*.5f);
                bool any=false;
                foreach(Renderer r in rs)if(r&&r.enabled){if(!any){all=r.bounds;any=true;}else all.Encapsulate(r.bounds);}
                j.p=new Vector3[budget];j.v=new Vector3[budget];j.spinAxis=new Vector3[budget];
                j.size=new float[budget];j.life=new float[budget];j.spin=new float[budget];j.kind=new int[budget];
                for(int i=0;i<budget;i++)
                {
                    Vector3 at=all.center+Vector3.Scale(UnityEngine.Random.insideUnitSphere,all.extents);
                    if(surface.Count>0)at=surface[UnityEngine.Random.Range(0,surface.Count)];
                    else if(rs.Length>0)
                    {
                        Renderer r=rs[UnityEngine.Random.Range(0,rs.Length)];
                        if(r&&r.bounds.size.sqrMagnitude>.0001f)
                            at=r.bounds.center+Vector3.Scale(UnityEngine.Random.insideUnitSphere,r.bounds.extents);
                    }
                    Vector3 outward=(at-all.center);if(outward.sqrMagnitude<.01f)outward=UnityEngine.Random.onUnitSphere;
                    j.p[i]=at;
                    j.v[i]=outward.normalized*UnityEngine.Random.Range(.15f,.65f)+Vector3.up*UnityEngine.Random.Range(.15f,.55f)+
                        UnityEngine.Random.insideUnitSphere*.15f;
                    j.spinAxis[i]=UnityEngine.Random.onUnitSphere;j.spin[i]=UnityEngine.Random.Range(40f,120f);
                    j.size[i]=UnityEngine.Random.Range(.006f,.018f);
                    j.life[i]=UnityEngine.Random.Range(.85f,1.35f);
                    j.kind[i]=UnityEngine.Random.Range(0,palette.Length);
                }
                jobs.Add(j);
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Domain] Vanish setup: "+e.Message);Immediate(c);}
        }
        private static void Immediate(Creature c)
        {
            try{c.Despawn();}catch(Exception){try{c.gameObject.SetActive(false);}catch(Exception){}}
        }
        internal static void Update()
        {
            if(jobs.Count==0)return;
            for(int i=jobs.Count-1;i>=0;i--)
            {
                Job j=jobs[i];
                float age=ShrineNomad.ShrineFocusTime.Now-j.start;
                if(!j.despawned && (!j.creature || j.creature.isPlayer || !j.creature.isKilled || !j.creature.gameObject.activeInHierarchy))
                {Restore(j);done.Remove(j.creature);jobs.RemoveAt(i);continue;}
                for(int r=0;r<j.renderers.Length;r++)
                    if(!j.despawned && j.renderers[r]&&age>=j.hideAt[r])
                    {j.renderers[r].enabled=false;j.hiddenByUs[r]=true;}
                float maxLife=0f;
                float dt=ShrineNomad.ShrineFocusTime.Delta;
                for(int s=0;s<j.p.Length;s++)
                {
                    float a=age/j.life[s];
                    if(a>=1f)continue;
                    maxLife=Mathf.Max(maxLife,j.life[s]);
                    j.v[s]+=Vector3.down*.35f*dt;
                    j.v[s]*=Mathf.Exp(-1.2f*dt);
                    j.p[s]+=j.v[s]*dt;
                    float fade=1f-ShrineDomainShared.Smooth(a);
                    Color c=palette[j.kind[s]];c.a=fade;
                    block.SetColor("_Color",c);
                    Matrix4x4 m=Matrix4x4.TRS(j.p[s],Quaternion.AngleAxis(j.spin[s]*age,j.spinAxis[s]),
                        Vector3.one*j.size[s]*(.4f+.6f*fade));
                    if(mat)Graphics.DrawMesh(cube,m,mat,0,null,0,block);
                }
                if(!j.despawned&&age>=BodySeconds)
                {
                    j.despawned=true;
                    Restore(j);
                    Immediate(j.creature);
                    done.Remove(j.creature);
                }
                if(age>1.4f)jobs.RemoveAt(i);
            }
        }
        private static void Restore(Job job)
        {
            for(int i=0;i<job.renderers.Length;i++)
                if(job.hiddenByUs[i] && job.renderers[i])
                {job.renderers[i].enabled=job.wasEnabled[i];job.hiddenByUs[i]=false;}
        }
        internal static void Clear()
        {
            foreach(Job job in jobs)
            {
                Restore(job);
                if(!job.despawned && job.creature && !job.creature.isPlayer && job.creature.isKilled)
                    Immediate(job.creature);
            }
            jobs.Clear();done.Clear();
        }
    }
}
