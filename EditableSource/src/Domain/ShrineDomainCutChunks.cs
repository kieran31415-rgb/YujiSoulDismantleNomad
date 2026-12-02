using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R76: the red debris drifting through the domain's cuts (approved in the slash preview, domain_slashes.py chunks):
    /// 46 flat chipped pieces - half bright red, half maroon in shadow - each turning slowly and drifting, cel two-tone lit.
    /// Each piece lives ~8 s round where you are when it appears, then shrinks away and reappears near you again, so
    /// they are never locked to your head. One mesh, one draw call; faces turned away are culled on the CPU and the
    /// pieces drawn far to near, so the alpha-blended (Sprites/Default) material still reads as solid.
    /// </summary>
    internal sealed class ShrineDomainCutChunks
    {
        private const int Count=140,Life=8;   // R81: was 46
        private struct Chunk
        {
            internal Vector3[] local;internal Vector3 offset,vel,axis;internal Quaternion rot0;
            internal float spin,phase;internal bool dark;internal Vector3 anchor;internal int cycle;
        }
        private readonly Chunk[] chunks=new Chunk[Count];
        private readonly int[] order=new int[Count];
        private readonly float[] depth=new float[Count];
        private readonly Vector3[] world=new Vector3[42];
        private readonly List<Vector3> verts=new List<Vector3>(Count*240);
        private readonly List<Color> cols=new List<Color>(Count*240);
        private readonly List<int> tris=new List<int>(Count*240);
        private static int[] faces;
        private static Vector3[] ico;
        private Mesh mesh;private Material material;private bool built;

        private static void BuildIco()
        {
            if(ico!=null)return;
            float t=(1f+Mathf.Sqrt(5f))*.5f;
            var v=new List<Vector3>{new Vector3(-1,t,0),new Vector3(1,t,0),new Vector3(-1,-t,0),new Vector3(1,-t,0),new Vector3(0,-1,t),new Vector3(0,1,t),
                new Vector3(0,-1,-t),new Vector3(0,1,-t),new Vector3(t,0,-1),new Vector3(t,0,1),new Vector3(-t,0,-1),new Vector3(-t,0,1)};
            int[] f={0,11,5,0,5,1,0,1,7,0,7,10,0,10,11,1,5,9,5,11,4,11,10,2,10,7,6,7,1,8,3,9,4,3,4,2,3,2,6,3,6,8,3,8,9,4,9,5,2,4,11,6,2,10,8,6,7,9,8,1};
            var mid=new Dictionary<long,int>();var nf=new List<int>(240);
            Func<int,int,int> M=(a,b)=>{long key=a<b?((long)a<<32)|(uint)b:((long)b<<32)|(uint)a;int i;if(mid.TryGetValue(key,out i))return i;v.Add((v[a]+v[b])*.5f);mid[key]=v.Count-1;return v.Count-1;};
            for(int i=0;i<f.Length;i+=3)
            {
                int a=f[i],b=f[i+1],c=f[i+2],ab=M(a,b),bc=M(b,c),ca=M(c,a);
                nf.AddRange(new[]{a,ab,ca,b,bc,ab,c,ca,bc,ab,bc,ca});
            }
            ico=new Vector3[v.Count];for(int i=0;i<v.Count;i++)ico[i]=v[i].normalized;
            faces=nf.ToArray();
        }

        private void Build()
        {
            BuildIco();
            var rng=new System.Random(21);
            Func<float,float,float> U=(a,b)=>a+(b-a)*(float)rng.NextDouble();
            Func<Vector3> N=()=>{Vector3 r;do{r=new Vector3(U(-1,1),U(-1,1),U(-1,1));}while(r.sqrMagnitude>1f||r.sqrMagnitude<1e-4f);return r.normalized;};
            for(int i=0;i<Count;i++)
            {
                float th=U(0f,6.283f),dist=U(1.3f,9f);
                float size=U(.10f,.38f)*Mathf.Sqrt(dist/4f);
                Vector3 sc=new Vector3(U(.6f,1.5f),U(.45f,1.1f),U(.6f,1.5f))*size;
                var loc=new Vector3[ico.Length];
                for(int k=0;k<ico.Length;k++)loc[k]=Vector3.Scale(ico[k],sc)*(1f+.18f*(U(0f,1f)-.5f));
                for(int c=0;c<3;c++)
                {
                    Vector3 n=N();float mx=0f;
                    for(int k=0;k<loc.Length;k++)mx=Mathf.Max(mx,Mathf.Abs(Vector3.Dot(loc[k],n)));
                    float d=U(.15f,.55f)*mx;
                    for(int k=0;k<loc.Length;k++){float over=Vector3.Dot(loc[k],n)-d;if(over>0f)loc[k]-=n*over;}
                }
                for(int k=0;k<loc.Length;k++)loc[k].y*=.6f;      // flatter: petals and flakes, not boulders
                chunks[i]=new Chunk{local=loc,offset=new Vector3(Mathf.Cos(th)*dist,U(-1f,3f),Mathf.Sin(th)*dist),
                    vel=N()*(.3f*U(.3f,1.6f)),axis=N(),rot0=Quaternion.LookRotation(N(),N()),spin=U(.15f,.6f)*(rng.NextDouble()<.5?-1f:1f),
                    phase=U(0f,Life),dark=rng.NextDouble()<.5,cycle=int.MinValue};
            }
            mesh=new Mesh{name="SHRINE cut chunks"};mesh.MarkDynamic();
            material=ShrineDomainShared.MakeMaterial("SHRINE cut chunks",3149);
            built=true;
        }

        internal void Draw(float t,float fade,Vector3 eye)
        {
            if(fade<=.01f)return;
            if(!built)Build();
            if(!material)return;
            Vector3 Ld=new Vector3(.3f,1f,.5f).normalized;
            for(int i=0;i<Count;i++)
            {
                float clock=t+chunks[i].phase;int cyc=Mathf.FloorToInt(clock/Life);
                if(chunks[i].cycle!=cyc)
                {
                    // reappear round where you are now, at a fresh bearing
                    chunks[i].cycle=cyc;
                    float a=ShrineFxKit.H(i,cyc)*6.283f;
                    Vector3 o=chunks[i].offset;float r=new Vector2(o.x,o.z).magnitude;
                    chunks[i].anchor=eye+new Vector3(Mathf.Cos(a)*r,o.y,Mathf.Sin(a)*r);
                }
                order[i]=i;depth[i]=(chunks[i].anchor+chunks[i].vel*(clock-cyc*Life)-eye).sqrMagnitude;
            }
            for(int i=1;i<Count;i++){int k=order[i];float d=depth[k];int j=i-1;while(j>=0&&depth[order[j]]<d){order[j+1]=order[j];j--;}order[j+1]=k;}
            verts.Clear();cols.Clear();tris.Clear();
            for(int oi=0;oi<Count;oi++)
            {
                ref Chunk ck=ref chunks[order[oi]];
                float age=t+ck.phase-ck.cycle*Life;
                float grow=ShrineFxKit.Smooth(age/.6f)*(1f-ShrineFxKit.Smooth((age-(Life-.8f))/.8f));
                if(grow<=.01f)continue;
                Vector3 c=ck.anchor+ck.vel*age;
                Quaternion q=Quaternion.AngleAxis(ck.spin*(t*2f)*Mathf.Rad2Deg,ck.axis)*ck.rot0;
                for(int k=0;k<ck.local.Length;k++)world[k]=c+q*(ck.local[k]*grow);
                Color baseC=ck.dark?new Color(.45f,.03f,.04f,1f):new Color(.95f,.07f,.06f,1f);
                for(int f=0;f<faces.Length;f+=3)
                {
                    Vector3 p0=world[faces[f]],p1=world[faces[f+1]],p2=world[faces[f+2]];
                    Vector3 nrm=Vector3.Cross(p1-p0,p2-p0);
                    if(nrm.sqrMagnitude<1e-14f)continue;
                    nrm.Normalize();
                    if(Vector3.Dot(nrm,p0-c)<0f)nrm=-nrm;
                    if(Vector3.Dot(nrm,eye-p0)<=0f)continue;   // turned away: culled
                    float k=ShrineFxKit.Smooth((Vector3.Dot(nrm,Ld)+.25f)/.5f);
                    float l=.55f+.45f*k;Color col=new Color(baseC.r*l,baseC.g*l,baseC.b*l,fade);
                    int at=verts.Count;
                    verts.Add(p0);verts.Add(p1);verts.Add(p2);cols.Add(col);cols.Add(col);cols.Add(col);
                    tris.Add(at);tris.Add(at+1);tris.Add(at+2);
                }
            }
            mesh.Clear(false);
            if(verts.Count==0)return;
            mesh.SetVertices(verts);mesh.SetColors(cols);mesh.SetTriangles(tris,0,true);
            Graphics.DrawMesh(mesh,Matrix4x4.identity,material,0,null,0,null,false,false);
        }

        internal void Destroy()
        {
            if(mesh){UnityEngine.Object.Destroy(mesh);mesh=null;}
            if(material){ShrineDomainShared.ReleaseMaterial(material);material=null;}
            built=false;
        }
    }
}
