using System;
using System.Collections.Generic;
using System.IO;
using ThunderRoad;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>
    /// Sukuna's head (from the uploaded model, set to a neutral expression: mouth closed, corners and cheeks lowered)
    /// REPLACES the player's head while True Form shows: the player's head, eye, lash, brow, teeth and tongue meshes
    /// stop drawing (forceRenderingOff, so the game's own enabled flags are untouched) and Sukuna's skin, face growth,
    /// eyes, brows and ear ring draw in their place. The head is scaled uniformly to the player's skull and placed
    /// eyes-on-eyes; its neck is blended over its last 5cm onto the player's own neck edge (the seam with the body
    /// mesh) so there is no gap, and the neck takes the player's own neck bone weights so it bends with the body.
    /// </summary>
    internal sealed partial class ShrineTrueForm
    {
        // Median face colour of the model's skin texture (for matching this body's skin tone).
        private static readonly Color ModelHeadSkin=new Color(.5059f,.3686f,.3294f);
        private readonly List<Renderer> hiddenHead=new List<Renderer>();
        private float headScale;          // 0 = head not replaced
        private bool builtWithHead;

        private sealed class NeckRing
        {
            internal float cx,cd;internal float[] angle;internal Vector3[] point;   // model metres, sorted by angle
            internal Vector3 At(float a)
            {
                int n=angle.Length;
                int hi=Array.BinarySearch(angle,a);if(hi>=0)return point[hi];
                hi=~hi;int lo=hi-1;
                float a0,a1;Vector3 p0,p1;
                if(hi>=n){p0=point[n-1];a0=angle[n-1];p1=point[0];a1=angle[0]+2f*Mathf.PI;}
                else if(lo<0){p0=point[n-1];a0=angle[n-1]-2f*Mathf.PI;p1=point[0];a1=angle[0];}
                else{p0=point[lo];a0=angle[lo];p1=point[hi];a1=angle[hi];}
                return Vector3.Lerp(p0,p1,Mathf.Clamp01((a-a0)/Mathf.Max(1e-6f,a1-a0)));
            }
            internal static NeckRing From(List<Vector3> pts)
            {
                if(pts.Count<8)return null;
                var r=new NeckRing();
                foreach(Vector3 p in pts){r.cx+=p.x;r.cd+=p.z;}
                r.cx/=pts.Count;r.cd/=pts.Count;
                var order=new List<KeyValuePair<float,Vector3>>();
                foreach(Vector3 p in pts)order.Add(new KeyValuePair<float,Vector3>(Mathf.Atan2(p.x-r.cx,p.z-r.cd),p));
                order.Sort((a,b)=>a.Key.CompareTo(b.Key));
                r.angle=new float[order.Count];r.point=new Vector3[order.Count];
                for(int i=0;i<order.Count;i++){r.angle[i]=order[i].Key;r.point[i]=order[i].Value;}
                return r;
            }
        }

        /// <summary>Builds the replacement head. False (and nothing changed) if this body's head can't be replaced.</summary>
        private bool AddHead(string dir,List<SkinnedMeshRenderer> all,SkinnedMeshRenderer head,Transform headBone,Frame f)
        {
            headScale=0f;
            if(!File.Exists(Path.Combine(dir,"head_skin.mesh"))){Debug.LogWarning("[SHRINE TrueForm] missing head asset");return false;}
            int bone=Index(head,headBone);if(bone<0)return false;
            float top,back,half,bridge;
            if(!HeadSize(head,f,out top,out back,out half,out bridge))return false;
            float s=Mathf.Clamp(Mathf.Pow((half/ModelHalf)*(top/ModelTop)*(back/ModelBack),1f/3f),.8f,1.15f);

            // The player's neck edge: the longest open loop low on the head mesh (where it meets the body mesh).
            Mesh hm=head.sharedMesh;Vector3[] hv=hm.vertices;BoneWeight[] hw=hm.boneWeights;
            var model=new Vector3[hv.Length];
            for(int i=0;i<hv.Length;i++){float x,y,d;f.Model(hv[i],out x,out y,out d);model[i]=new Vector3(x,y,d-bridge);}
            NeckRing playerRing=NeckRing.From(NeckEdge(head,model));
            if(playerRing==null){Debug.LogWarning("[SHRINE TrueForm] no neck edge on the head mesh; head not replaced");return false;}

            // The nearest skin vertex of the player's own head (for neck bone weights).
            var skinIdx=new List<int>();
            {
                Material[] mats=head.sharedMaterials;var seen=new bool[hv.Length];
                for(int sm=0;sm<hm.subMeshCount;sm++)
                {
                    if(sm<mats.Length && mats[sm] && ShrineFallenMarkings.IsClothingMaterial(mats[sm].name))continue;
                    foreach(int i in hm.GetTriangles(sm))if(!seen[i] && model[i].y<.02f){seen[i]=true;skinIdx.Add(i);}
                }
            }
            var rigid=new BoneWeight{boneIndex0=bone,weight0=1f};
            Color tone=Color.white;Color game;
            if(GameSkin(head,out game))
                tone=new Color(Mathf.Clamp(game.r/ModelHeadSkin.r,.5f,1.6f),Mathf.Clamp(game.g/ModelHeadSkin.g,.5f,1.6f),Mathf.Clamp(game.b/ModelHeadSkin.b,.5f,1.6f),1f);

            int made=0;
            made+=HeadPart(dir,"head_skin",head,f,s,bridge,playerRing,skinIdx,model,hw,rigid,tone,.25f)?1:0;
            if(made==0)return false;
            HeadPart(dir,"head_mask",head,f,s,bridge,null,null,null,null,rigid,Color.white,.35f);
            HeadPart(dir,"head_eyes",head,f,s,bridge,null,null,null,null,rigid,Color.white,.85f);
            HeadPart(dir,"head_brows",head,f,s,bridge,null,null,null,null,rigid,Color.white,.1f);
            HeadPart(dir,"head_ring",head,f,s,bridge,null,null,null,null,rigid,Color.white,.7f);

            // The player's own head meshes stop drawing while Sukuna's shows (helmets and other worn items stay).
            Transform root=bound?bound.transform:head.transform.root;
            foreach(SkinnedMeshRenderer r in all)
            {
                if(!r || r.name.StartsWith("SHRINE") || Index(r,headBone)<0 || WearsClothing(r))continue;
                string n=((r.sharedMesh?r.sharedMesh.name:"")+" "+r.name).ToLowerInvariant();
                bool headish=r==head || ShrineFallenMarkings.IsHead(r) || n.Contains("eye") || n.Contains("lash") || n.Contains("brow") ||
                             n.Contains("teeth") || n.Contains("tongue") || n.Contains("beard");
                if(headish && HeadOnly(r,f))hiddenHead.Add(r);
            }
            foreach(MeshRenderer r in headBone.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n=r.name.ToLowerInvariant();
                if(n.Contains("eye") || n.Contains("lash") || n.Contains("brow") || n.Contains("teeth") || n.Contains("tongue"))hiddenHead.Add(r);
            }
            headScale=s;
            Debug.Log("[SHRINE TrueForm] Sukuna head: scale "+s.ToString("0.00")+", neck edge "+playerRing.angle.Length+" points, tone "+tone+
                      ", player head meshes hidden: "+hiddenHead.Count);
            return true;
        }

        private bool HeadPart(string dir,string name,SkinnedMeshRenderer head,Frame f,float s,float bridge,NeckRing playerRing,
                              List<int> skinIdx,Vector3[] playerModel,BoneWeight[] playerWeights,BoneWeight rigid,Color tint,float smooth)
        {
            string meshPath=Path.Combine(dir,name+".mesh"),texPath=Path.Combine(dir,name+".png");
            if(!File.Exists(meshPath) || !File.Exists(texPath)){Debug.LogWarning("[SHRINE TrueForm] missing asset "+name);return false;}
            int count;float[] data;int[] tris;
            using(var reader=new BinaryReader(File.OpenRead(meshPath)))
            {
                if(new string(reader.ReadChars(4))!="SHTF" || reader.ReadInt32()!=2)throw new InvalidDataException("bad head mesh "+name);
                count=reader.ReadInt32();int indices=reader.ReadInt32();
                data=new float[count*9];for(int i=0;i<data.Length;i++)data[i]=reader.ReadSingle();
                tris=new int[indices];for(int i=0;i<indices;i++)tris[i]=reader.ReadInt32();
            }
            var p=new Vector3[count];
            for(int i=0;i<count;i++)p[i]=new Vector3(data[i*9]*s,data[i*9+1]*s,data[i*9+2]*s);
            // Neck: move the model's cut edge onto the player's neck edge, fading out over the last 5cm.
            if(playerRing!=null)
            {
                var ringPts=new List<Vector3>();
                for(int i=0;i<count;i++)if(data[i*9+8]>1.5f)ringPts.Add(p[i]);
                NeckRing modelRing=NeckRing.From(ringPts);
                if(modelRing!=null)
                    for(int i=0;i<count;i++)
                    {
                        float w=Mathf.Min(1f,data[i*9+8]);if(w<=0f)continue;
                        float a=Mathf.Atan2(p[i].x-modelRing.cx,p[i].z-modelRing.cd);
                        p[i]+=(playerRing.At(a)-modelRing.At(a))*w;
                    }
            }
            var pos=new Vector3[count];var nrm=new Vector3[count];var uv=new Vector2[count];var weights=new BoneWeight[count];var colors=new Color32[count];
            for(int i=0;i<count;i++)
            {
                int o=i*9;
                pos[i]=f.Rest(p[i].x,p[i].y,bridge+p[i].z);
                nrm[i]=(f.right*data[o+3]+f.up*data[o+4]+f.forward*data[o+5]).normalized;
                uv[i]=new Vector2(data[o+6],data[o+7]);colors[i]=new Color32(255,255,255,255);
                weights[i]=rigid;
                // Below the mouth the head takes the weights of the player's nearest head vertex (neck bones).
                if(skinIdx!=null && p[i].y<-.04f)
                {
                    int best=-1;float bd=float.MaxValue;
                    foreach(int j in skinIdx){float dd=(playerModel[j]-p[i]).sqrMagnitude;if(dd<bd){bd=dd;best=j;}}
                    if(best>=0 && best<playerWeights.Length)weights[i]=playerWeights[best];
                }
            }
            if(name=="head_brows")mesh_RecalcNormals(pos,tris,nrm);
            var mesh=new Mesh{name="SHRINE TrueForm "+name};
            if(count>65535)mesh.indexFormat=IndexFormat.UInt32;
            mesh.vertices=pos;mesh.normals=nrm;mesh.uv=uv;mesh.uv2=uv;mesh.colors32=colors;mesh.triangles=tris;
            mesh.boneWeights=weights;mesh.bindposes=head.sharedMesh.bindposes;
            mesh.RecalculateBounds();mesh.RecalculateTangents();owned.Add(mesh);
            var image=new Texture2D(2,2,TextureFormat.RGBA32,true);
            if(!ImageConversion.LoadImage(image,File.ReadAllBytes(texPath),false))throw new InvalidDataException("bad texture "+name);
            image.wrapMode=TextureWrapMode.Clamp;image.name="SHRINE TrueForm "+name;owned.Add(image);
            Material material=MakeMaterial(image,head,tint,smooth);owned.Add(material);
            var go=new GameObject("SHRINE_TrueForm_"+name);owned.Add(go);
            go.transform.SetParent(head.transform.parent,false);
            go.transform.localPosition=head.transform.localPosition;go.transform.localRotation=head.transform.localRotation;go.transform.localScale=head.transform.localScale;
            go.layer=head.gameObject.layer;
            var smr=go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh=mesh;smr.sharedMaterial=material;smr.bones=head.bones;smr.rootBone=head.rootBone;
            Bounds b=head.localBounds;b.Expand(.4f);smr.localBounds=b;
            smr.shadowCastingMode=head.shadowCastingMode;smr.receiveShadows=true;smr.enabled=false;
            pieces.Add(new Piece{renderer=smr,reference=head});
            return true;
        }

        private static void mesh_RecalcNormals(Vector3[] pos,int[] tris,Vector3[] nrm)
        {
            for(int i=0;i<nrm.Length;i++)nrm[i]=Vector3.zero;
            int half=tris.Length/2;   // second half is the same faces reversed (double-sided brows)
            for(int t=0;t+2<half;t+=3)
            {
                Vector3 n=Vector3.Cross(pos[tris[t+1]]-pos[tris[t]],pos[tris[t+2]]-pos[tris[t]]);
                nrm[tris[t]]+=n;nrm[tris[t+1]]+=n;nrm[tris[t+2]]+=n;
            }
            for(int i=0;i<nrm.Length;i++)nrm[i]=nrm[i].sqrMagnitude>0f?nrm[i].normalized:Vector3.up;
        }

        /// <summary>Points of the lowest open edge loop in the lower head (model metres, depth from the bridge).</summary>
        private static List<Vector3> NeckEdge(SkinnedMeshRenderer r,Vector3[] model)
        {
            Mesh mesh=r.sharedMesh;Vector3[] v=mesh.vertices;Material[] mats=r.sharedMaterials;
            // Weld split (texture seam) vertices by position.
            var weld=new Dictionary<Vector3Int,int>();var id=new int[v.Length];
            for(int i=0;i<v.Length;i++)
            {
                var key=new Vector3Int(Mathf.RoundToInt(v[i].x*20000f),Mathf.RoundToInt(v[i].y*20000f),Mathf.RoundToInt(v[i].z*20000f));
                int w;if(!weld.TryGetValue(key,out w)){w=i;weld[key]=i;}id[i]=w;
            }
            var edges=new Dictionary<long,int>();
            for(int sm=0;sm<mesh.subMeshCount;sm++)
            {
                if(sm<mats.Length && mats[sm] && ShrineFallenMarkings.IsClothingMaterial(mats[sm].name))continue;
                int[] t=mesh.GetTriangles(sm);
                for(int i=0;i+2<t.Length;i+=3)
                    for(int e=0;e<3;e++)
                    {
                        int a=id[t[i+e]],b=id[t[i+(e+1)%3]];if(a==b)continue;
                        long key=a<b?((long)a<<32)|(uint)b:((long)b<<32)|(uint)a;
                        int c;edges.TryGetValue(key,out c);edges[key]=c+1;
                    }
            }
            var adj=new Dictionary<int,List<int>>();
            foreach(var kv in edges)
            {
                if(kv.Value!=1)continue;
                int a=(int)(kv.Key>>32),b=(int)(kv.Key&0xffffffffL);
                if(model[a].y>-.05f || model[b].y>-.05f)continue;   // only the lower head
                List<int> l;
                if(!adj.TryGetValue(a,out l))adj[a]=l=new List<int>();l.Add(b);
                if(!adj.TryGetValue(b,out l))adj[b]=l=new List<int>();l.Add(a);
            }
            var done=new HashSet<int>();List<int> bestLoop=null;float bestMean=0f;
            foreach(int start in adj.Keys)
            {
                if(done.Contains(start))continue;
                var comp=new List<int>();var stack=new Stack<int>();stack.Push(start);done.Add(start);
                while(stack.Count>0){int c=stack.Pop();comp.Add(c);foreach(int n in adj[c])if(done.Add(n))stack.Push(n);}
                // The neck edge is the LOWEST loop (the mouth opening can have more points: SDK male, 42 vs 24).
                if(comp.Count<8)continue;
                float mean=0f;foreach(int c in comp)mean+=model[c].y;mean/=comp.Count;
                if(bestLoop==null || mean<bestMean){bestLoop=comp;bestMean=mean;}
            }
            var pts=new List<Vector3>();
            if(bestLoop!=null)foreach(int i in bestLoop)pts.Add(model[i]);
            return pts;
        }

        private static bool WearsClothing(Renderer r)
        {
            foreach(Material m in r.sharedMaterials)if(m && ShrineFallenMarkings.IsClothingMaterial(m.name) && m.name.IndexOf("hair",StringComparison.OrdinalIgnoreCase)<0)return true;
            return false;
        }

        /// <summary>True if nearly all of the renderer sits in the head (not a whole-body mesh).</summary>
        private static bool HeadOnly(SkinnedMeshRenderer r,Frame f)
        {
            Vector3[] v=r.sharedMesh?r.sharedMesh.vertices:null;
            if(v==null || v.Length==0)return false;
            int inHead=0,step=Mathf.Max(1,v.Length/2000),seen=0;
            for(int i=0;i<v.Length;i+=step){float x,y,d;f.Model(v[i],out x,out y,out d);seen++;if(y>-.25f && Mathf.Abs(x)<.2f)inHead++;}
            return inHead>=seen*.9f;
        }

        private void ShowHead(bool show)
        {
            foreach(Renderer r in hiddenHead)if(r && r.forceRenderingOff!=show)r.forceRenderingOff=show;
        }

        private void RestoreHead()
        {
            foreach(Renderer r in hiddenHead)if(r)r.forceRenderingOff=false;
            hiddenHead.Clear();headScale=0f;
        }
    }
}
